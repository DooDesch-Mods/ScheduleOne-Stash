// DooDesch.Transition.Veil - shared low-level building blocks for the "eyes/screen close -> act -> open"
// transition, consolidated from hand-rolled copies in several mods. Each block maps to a real vanilla CLIENT-LOCAL Singleton
// (BlackOverlay / EyelidOverlay / HUD / PlayerMovement / PlayerCamera) - no networking, no FishNet, no
// Time.timeScale - so every client fades its own screen and the whole thing is inherently multiplayer-safe.
// Every call is individually guarded (never throws): a missing singleton must never strand the player.
//
// Delivered as LINKED SOURCE (compiled into each consumer via Workspace/build/ScreenTransition.props), so this
// file is self-contained: it declares its own backend-gated game-namespace imports instead of relying on the
// consumer's Compat/GlobalUsings (which import different subsets per mod). The IL2CPP/MONO constant is set by
// the consuming mod's csproj.

using System;
using System.Collections;
using UnityEngine;
#if IL2CPP
using Il2CppScheduleOne.UI;            // BlackOverlay, EyelidOverlay, HUD
using Il2CppScheduleOne.DevUtilities;  // Singleton<>, PlayerSingleton<>
using Il2CppScheduleOne.PlayerScripts; // Player, PlayerMovement, PlayerCamera
#else
using ScheduleOne.UI;
using ScheduleOne.DevUtilities;
using ScheduleOne.PlayerScripts;
#endif

namespace DooDesch.Transition
{
    /// <summary>
    /// Individually-safe primitives for the shared screen transition. High-level flows use
    /// <see cref="ScreenTransition"/>; rich cinematics compose these directly around their own
    /// beat sheets. All calls are local/client-side and never throw.
    /// </summary>
    internal static class Veil
    {
        // --- easing (asymmetric; matches Material standard/decelerate/accelerate) ---
        internal static class Ease
        {
            public static float In(float t) { t = Mathf.Clamp01(t); return t * t * t; }                        // accelerate (departing)
            public static float Out(float t) { t = Mathf.Clamp01(t); float u = 1f - t; return 1f - u * u * u; } // decelerate (arriving)
            public static float InOut(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }          // smoothstep (standard)
        }

        // ============================ eyelids (EyelidOverlay) ============================

        /// <summary>True when the vanilla eyelid overlay exists (it may not on the menu / early boot).</summary>
        internal static bool EyelidsAvailable
        {
            get { try { return Singleton<EyelidOverlay>.InstanceExists; } catch { return false; } }
        }

        private static EyelidOverlay Eyes()
        {
            try { return Singleton<EyelidOverlay>.InstanceExists ? Singleton<EyelidOverlay>.Instance : null; }
            catch { return null; }
        }

        /// <summary>openness 1 = eyes open, 0 = shut. Turns the vanilla tiredness auto-drive OFF so it can't fight the lerp.</summary>
        internal static void SetEyelids(float openness)
        {
            var e = Eyes();
            if (e == null) return;
            try { e.AutoUpdate = false; e.SetOpen(Mathf.Clamp01(openness)); } catch { }
        }

        internal static float CurrentEyelidOpen(float fallback = 1f)
        {
            var e = Eyes();
            if (e == null) return fallback;
            try { return e.CurrentOpen; } catch { return fallback; }
        }

        /// <summary>Hand the eyelids back to the game's own drive (does NOT force-open).</summary>
        internal static void ReleaseEyelids()
        {
            var e = Eyes();
            if (e == null) return;
            try { e.AutoUpdate = true; } catch { }
        }

        /// <summary>The openness the game's EyelidOverlay.Update would settle on now. Ramp wake-ups to THIS so the
        /// AutoUpdate hand-back is seamless. The game used to droop the lids toward 0.625 on low player energy, but
        /// the energy system is gone - Update now parks CurrentOpen at 1 whenever AutoUpdate is on.</summary>
        internal static float EyelidTargetOpen() => 1f;

        /// <summary>Close the eyes from their current openness to 0 over <paramref name="dur"/> (smoothstep).</summary>
        internal static IEnumerator CloseEyelids(float dur)
        {
            float start = CurrentEyelidOpen(1f);
            if (dur <= 0f) { SetEyelids(0f); yield break; }
            for (float t = 0f; t < dur; t += Time.deltaTime) { SetEyelids(Mathf.Lerp(start, 0f, Ease.InOut(t / dur))); yield return null; }
            SetEyelids(0f);
        }

        /// <summary>Open the eyes from 0 to the game's energy-based steady state over <paramref name="dur"/>
        /// (decelerate = "arriving"), then hand back to AutoUpdate with no second blink.</summary>
        internal static IEnumerator OpenEyelidsToTarget(float dur)
        {
            float target = EyelidTargetOpen();
            if (dur <= 0f) { SetEyelids(target); ReleaseEyelids(); yield break; }
            for (float t = 0f; t < dur; t += Time.deltaTime) { SetEyelids(Mathf.Lerp(0f, target, Ease.Out(t / dur))); yield return null; }
            SetEyelids(target);
            ReleaseEyelids();
        }

        /// <summary>Generic eyelid lerp to an arbitrary target (for sustained holds like PropHunt's blindfold).
        /// <paramref name="releaseToGame"/> hands the eyelids back to AutoUpdate at the end (use when opening).</summary>
        internal static IEnumerator FadeEyelids(float target, float dur, bool releaseToGame)
        {
            var e = Eyes();
            if (e == null) yield break;
            float start = CurrentEyelidOpen(target);
            if (dur > 0f)
                for (float t = 0f; t < dur; t += Time.deltaTime) { SetEyelids(Mathf.Lerp(start, target, Ease.InOut(t / dur))); yield return null; }
            SetEyelids(target);
            if (releaseToGame) ReleaseEyelids();
        }

        // ============================ black overlay (BlackOverlay, HUD fallback) ============================

        /// <summary>True when either the dedicated BlackOverlay singleton or the HUD's own overlay fader exists.</summary>
        internal static bool BlackAvailable
        {
            get { try { return Singleton<BlackOverlay>.InstanceExists || Singleton<HUD>.InstanceExists; } catch { return false; } }
        }

        /// <summary>Fade to black over <paramref name="t"/> seconds (BlackOverlay, HUD as fallback).</summary>
        internal static void BlackOpen(float t) => Black(true, t);

        /// <summary>Fade back from black over <paramref name="t"/> seconds.</summary>
        internal static void BlackClose(float t) => Black(false, t);

        private static void Black(bool toBlack, float t)
        {
            try
            {
                if (Singleton<BlackOverlay>.InstanceExists)
                {
                    var bo = Singleton<BlackOverlay>.Instance;
                    if (toBlack) bo.Open(t); else bo.Close(t);
                    return;
                }
                if (Singleton<HUD>.InstanceExists)
                    Singleton<HUD>.Instance.SetBlackOverlayVisible(toBlack, t);
            }
            catch (Exception e) { ScreenTransition.Warn?.Invoke("Veil.Black failed: " + e.Message); }
        }

        // ============================ input lock (the overlays are purely visual) ============================

        /// <summary>Enable/disable player MOVEMENT (the fade does not freeze the player on its own).</summary>
        internal static void SetCanMove(bool canMove)
        {
            try { var pm = PlayerSingleton<PlayerMovement>.Instance; if (pm != null) pm.CanMove = canMove; } catch { }
        }

        /// <summary>Enable/disable camera LOOK.</summary>
        internal static void SetCanLook(bool canLook)
        {
            try { var pc = PlayerSingleton<PlayerCamera>.Instance; if (pc != null) pc.SetCanLook(canLook); } catch { }
        }
    }
}
