// DooDesch.Transition.ScreenTransition - the shared "close the veil -> act while black -> open" orchestrator that
// replaces the hand-rolled copies in the mods.
//
// Robustness baseline (always on, NOT configurable - adopted from PropHunt, the multiplayer gold standard):
//   * try/finally guarantees the veil re-opens and input is restored on EVERY exit path (exception, abort, ...).
//   * If NO veil is available, the action runs immediately - it is never lost behind a fade that can't happen.
//   * A keyed re-entrancy guard (bucketed per Key) stops a caller stacking its own transition, WITHOUT one mod's
//     transition blocking another's.
//   * Purely client-local (Veil touches only local Singletons); safe to fire per-client in multiplayer.
//
// Configurable PER CALL (no blessed default - the aesthetic is deliberately caller-owned):
//   * Mechanism: eyelids (soft "your own eyes"), black (hard cut), or both (eyelids over a guaranteed-black backing).
//   * LockMovement / LockCamera: each independent.
//
// The ACTION itself (teleport / object swap) stays caller-supplied via DuringBlack - teleport seams differ per mod
// (PlayerTeleporter vs PlayerMovement.Teleport + warp-guard ordering) and are intentionally NOT unified here.

using System;
using System.Collections;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;

namespace DooDesch.Transition
{
    /// <summary>Which veil the transition draws. Chosen explicitly per call - there is no default.</summary>
    internal enum VeilMode
    {
        /// <summary>Soft eyelids (the player's own eyes). No guaranteed-black backing.</summary>
        Eyelids,
        /// <summary>Hard black screen fade (BlackOverlay / HUD). A deliberate "cut".</summary>
        Black,
        /// <summary>Eyelids over a guaranteed-black backing - the richest, degrades gracefully.</summary>
        EyelidsAndBlack,
    }

    /// <summary>One transition. Only <see cref="Mechanism"/> and <see cref="DuringBlack"/> are typically essential;
    /// everything else has a sensible zero-value.</summary>
    // CS0649: these are optional per-call fields set via object initializer; any given consumer only uses a subset,
    // so the unused ones look "never assigned" in that assembly. That is by design.
#pragma warning disable CS0649
    internal struct TransitionRequest
    {
        public VeilMode Mechanism;          // required: which veil
        public float CloseSeconds;          // fade-out duration
        public float OpenSeconds;           // fade-in duration (may differ from close - "arriving")
        public float HoldSeconds;           // extra fully-black hold AFTER the action (OnMidHold fires at its midpoint)
        public bool LockMovement;           // freeze PlayerMovement.CanMove while black
        public bool LockCamera;             // freeze camera look while black
        public Action DuringBlack;          // THE action (teleport / swap), run at full black
        public Action OnMidHold;            // optional: fires at the midpoint of HoldSeconds
        public Action OnDone;               // optional: fires after the veil is fully open again
        public Func<bool> WaitUntilReady;   // optional: hold black until this returns true (e.g. destination chunk built)
        public float WaitDeadlineSeconds;   // cap for WaitUntilReady so a never-true predicate can't hang the screen
        public Action WhileWaiting;         // optional: runs every frame during the wait (e.g. re-pin a ragdoll)
        public Func<bool> KeepClosedAfter;  // optional: if true after the action, skip the open (a blindfold took over)
        public string Key;                  // re-entrancy bucket ("PropHunt.Blink", "RV.Repair", ...); null -> "default"
    }
#pragma warning restore CS0649

    internal static class ScreenTransition
    {
        /// <summary>Where diagnostics go. Defaults to MelonLogger; a mod may point it at its own logger.</summary>
        public static Action<string> Warn = msg => { try { MelonLogger.Warning(msg); } catch { } };

        private static readonly HashSet<string> Active = new HashSet<string>();

        /// <summary>True while a transition with this key is animating (mirrors the old per-mod _running flags).</summary>
        public static bool IsRunning(string key) => Active.Contains(Bucket(key));

        /// <summary>
        /// Start a transition. Returns false if one with the same <see cref="TransitionRequest.Key"/> is already
        /// running (the caller's request is ignored, exactly like the old stacked-blink guards). When no veil is
        /// available the action still runs immediately and this returns true.
        /// </summary>
        public static bool Play(TransitionRequest req)
        {
            string key = Bucket(req.Key);
            if (Active.Contains(key)) return false;

            bool eye = req.Mechanism == VeilMode.Eyelids || req.Mechanism == VeilMode.EyelidsAndBlack;
            bool black = req.Mechanism == VeilMode.Black || req.Mechanism == VeilMode.EyelidsAndBlack;
            bool canVeil = (eye && Veil.EyelidsAvailable) || (black && Veil.BlackAvailable);

            if (!canVeil)
            {
                // Nothing to fade behind -> never lose the action.
                Safe(req.DuringBlack);
                Safe(req.OnDone);
                return true;
            }

            Active.Add(key);
            try
            {
                MelonCoroutines.Start(Run(req, key, eye, black));
            }
            catch (Exception e)
            {
                Warn?.Invoke("ScreenTransition.Play start failed: " + e.Message);
                Active.Remove(key);
                Safe(req.DuringBlack);   // still never lose the action
                Safe(req.OnDone);
            }
            return true;
        }

        /// <summary>Defensively un-veil + restore input (call on scene load / session teardown so an interrupted
        /// transition can never strand the player black or frozen). Pass a key to also clear that guard.</summary>
        public static void ForceReset(string key = null)
        {
            if (key == null) Active.Clear(); else Active.Remove(Bucket(key));
            try
            {
                Veil.BlackClose(0f);
                Veil.SetEyelids(1f);
                Veil.ReleaseEyelids();
                Veil.SetCanMove(true);
                Veil.SetCanLook(true);
            }
            catch (Exception e) { Warn?.Invoke("ScreenTransition.ForceReset failed: " + e.Message); }
        }

        private static IEnumerator Run(TransitionRequest req, string key, bool eye, bool black)
        {
            bool lockedMove = false, lockedLook = false;
            try
            {
                // Lock BEFORE the fade so the player can't walk/look during the close.
                if (req.LockMovement) { Veil.SetCanMove(false); lockedMove = true; }
                if (req.LockCamera) { Veil.SetCanLook(false); lockedLook = true; }

                // ---- close the veil ----
                if (black) Veil.BlackOpen(req.CloseSeconds);
                if (eye) yield return Veil.CloseEyelids(req.CloseSeconds);
                else yield return Wait(req.CloseSeconds);

                // ---- act while fully black, then let the move settle a couple of frames (PropHunt precedent) ----
                Safe(req.DuringBlack);
                yield return null;
                yield return null;

                // ---- optional: hold black until the destination is ready (state-based, never a blind delay) ----
                if (req.WaitUntilReady != null)
                {
                    float deadline = Time.time + Mathf.Max(0f, req.WaitDeadlineSeconds);
                    while (Time.time < deadline && !SafeReady(req.WaitUntilReady))
                    {
                        Safe(req.WhileWaiting);
                        yield return null;
                    }
                    Safe(req.WhileWaiting);
                }

                // ---- hold (OnMidHold at the midpoint) ----
                if (req.HoldSeconds > 0f)
                {
                    float half = req.HoldSeconds * 0.5f;
                    yield return Wait(half);
                    Safe(req.OnMidHold);
                    yield return Wait(req.HoldSeconds - half);
                }
                else
                {
                    Safe(req.OnMidHold);
                }

                // ---- open the veil (unless something asked to stay closed, e.g. a blindfold took over) ----
                if (!(req.KeepClosedAfter != null && SafeReady(req.KeepClosedAfter)))
                {
                    if (black) Veil.BlackClose(req.OpenSeconds);
                    if (eye) yield return Veil.OpenEyelidsToTarget(req.OpenSeconds);
                    else yield return Wait(req.OpenSeconds);
                }

                Safe(req.OnDone);
            }
            finally
            {
                // Safety net: guarantee the veil + input never strand the player, on any exit path.
                bool stayClosed = req.KeepClosedAfter != null && SafeReady(req.KeepClosedAfter);
                if (eye)
                {
                    if (stayClosed) Veil.SetEyelids(0f);                     // held shut on purpose, keep AutoUpdate off
                    else { Veil.SetEyelids(Veil.EyelidTargetOpen()); Veil.ReleaseEyelids(); }
                }
                if (black && !stayClosed) Veil.BlackClose(0.25f);
                if (lockedMove) Veil.SetCanMove(true);
                if (lockedLook) Veil.SetCanLook(true);
                Active.Remove(key);
            }
        }

        private static string Bucket(string key) => string.IsNullOrEmpty(key) ? "default" : key;

        private static IEnumerator Wait(float sec)
        {
            if (sec <= 0f) yield break;
            for (float t = 0f; t < sec; t += Time.deltaTime) yield return null;
        }

        private static bool SafeReady(Func<bool> f) { try { return f(); } catch { return false; } }

        private static void Safe(Action a)
        {
            if (a == null) return;
            try { a(); } catch (Exception e) { Warn?.Invoke("ScreenTransition callback failed: " + e.Message); }
        }
    }
}
