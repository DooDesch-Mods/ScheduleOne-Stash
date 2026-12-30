// ForeignPatches - remove exactly the direct Harmony patches of another mod from a vanilla method our mod needs.
//
// Two mods that patch the same vanilla method (a dialogue choice list, Employee.AssignProperty, ...) can undo each
// other: one mod's postfix drops the entries the other added. Our rule is S1API first. Where S1API has no API yet, our
// mod keeps its direct patch and calls this helper for that method. A foreign mod that does not go through S1API gets
// no priority at our spot, so its patch on that one method is removed, and the player is told whom to report it to.
//
// What it does for one target method:
//   - lists the prefixes, postfixes, transpilers and finalizers on it (HarmonyLib.Harmony.GetPatchInfo)
//   - skips our own Harmony id, every mod whose MelonInfo author is DooDesch, and S1API
//   - unpatches each remaining patch method on that target and nothing else (Harmony.Unpatch(target, patchMethod))
//   - logs one warning per removed patch: foreign mod, owner id, patch method, target method, and a request to report
//     it to that mod's author
//   - logs an info line when there was nothing to remove, so "ran, found nothing" differs from "never ran"
//   - logs an error for a patch that could not be removed, or a target that could not be read; never throws
//
// Call it after the game has patched everything, ideally once at a point where other mods have already loaded (the first
// frame of the main menu or the world), and again later if a mod can load late.
//
// Same source for IL2CPP and Mono: it needs only MelonLoader and HarmonyLib. The class is INTERNAL and compiled into each
// consumer separately, so two mods never clash (no CS0436).

#nullable disable

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MelonLoader;

namespace DooDesch.Patching
{
    /// <summary>One direct patch of another mod on a method.</summary>
    internal sealed class ForeignPatch
    {
        /// <summary>prefix, postfix, transpiler or finalizer.</summary>
        public string Kind;
        /// <summary>Harmony id the patch was applied under.</summary>
        public string Owner;
        /// <summary>The patch method (the foreign mod's code).</summary>
        public MethodInfo PatchMethod;
        /// <summary>The foreign mod's name and version when it can be resolved, else the quoted owner id.</summary>
        public string ModName;
    }

    /// <summary>What one <see cref="ForeignPatches.Remove(MethodBase, string, MelonLogger.Instance, string, string)"/> call did.</summary>
    internal readonly struct ForeignPatchResult
    {
        public readonly int Removed;
        public readonly int Failed;
        /// <summary>Patches left alone because they are ours or S1API's.</summary>
        public readonly int Skipped;

        public ForeignPatchResult(int removed, int failed, int skipped)
        {
            Removed = removed;
            Failed = failed;
            Skipped = skipped;
        }
    }

    internal static class ForeignPatches
    {
        /// <summary>
        /// Removes every foreign direct patch on <paramref name="target"/>, for the mod <paramref name="ownMod"/>.
        /// <paramref name="reason"/> says what the mod needs the method for ("the choice list of Ray's menu"); it goes into the log.
        /// </summary>
        internal static ForeignPatchResult Remove(MethodBase target, MelonBase ownMod, string reason = null)
        {
            if (ownMod == null)
            {
                MelonLogger.Error("ForeignPatches.Remove: no own mod given for " + Describe(target) + "; nothing was removed.");
                return new ForeignPatchResult(0, 0, 0);
            }
            string ownId = ownMod.HarmonyInstance != null ? ownMod.HarmonyInstance.Id : null;
            return Remove(target, ownId, ownMod.LoggerInstance, ownMod.Info.Name, reason);
        }

        /// <summary>
        /// Removes every foreign direct patch on <paramref name="target"/>. <paramref name="ownHarmonyId"/> is the Harmony id of
        /// the calling mod and stays untouched, like every DooDesch mod and S1API.
        /// </summary>
        internal static ForeignPatchResult Remove(MethodBase target, string ownHarmonyId, MelonLogger.Instance log,
            string ownModName, string reason = null)
        {
            if (log == null) log = new MelonLogger.Instance("ForeignPatches");
            string who = string.IsNullOrEmpty(ownModName) ? "this mod" : ownModName;
            string why = string.IsNullOrEmpty(reason) ? "" : " (" + reason + ")";
            if (target == null)
            {
                log.Error("ForeignPatches: the method " + who + " needs" + why + " was not found; its foreign patches were not checked.");
                return new ForeignPatchResult(0, 0, 0);
            }

            string where = Describe(target);
            Patches info;
            try { info = HarmonyLib.Harmony.GetPatchInfo(target); }
            catch (Exception error)
            {
                log.Error("ForeignPatches: the patches on " + where + " could not be read: " + error.Message);
                return new ForeignPatchResult(0, 1, 0);
            }
            if (info == null)
            {
                log.Msg("ForeignPatches: " + where + " has no Harmony patches; nothing to remove.");
                return new ForeignPatchResult(0, 0, 0);
            }

            int removed = 0, failed = 0;
            List<ForeignPatch> foreign = List(info, ownHarmonyId, out int skipped);
            foreach (ForeignPatch patch in foreign)
            {
                string patchName = (patch.PatchMethod != null && patch.PatchMethod.DeclaringType != null
                    ? patch.PatchMethod.DeclaringType.FullName : "?") + "." + (patch.PatchMethod != null ? patch.PatchMethod.Name : "?");
                string line = "the " + patch.Kind + " " + patchName + " of " + patch.ModName + " (owner '" + patch.Owner + "') on " + where;
                if (patch.PatchMethod == null)
                {
                    failed++;
                    log.Error("ForeignPatches: " + line + " has no patch method and cannot be removed.");
                    continue;
                }
                try
                {
                    // Only this patch method of this foreign owner leaves this one target; the owner's other patches stay.
                    new HarmonyLib.Harmony(patch.Owner).Unpatch(target, patch.PatchMethod);
                    removed++;
                    log.Warning("ForeignPatches: removed " + line + ", which conflicts with " + who + why
                        + ". Please report this to the author of " + patch.ModName + ".");
                }
                catch (Exception error)
                {
                    failed++;
                    log.Error("ForeignPatches: " + line + " conflicts with " + who + why + " and could not be removed: " + error.Message);
                }
            }
            if (removed == 0 && failed == 0)
                log.Msg("ForeignPatches: " + where + " carries no foreign direct patch" + (skipped > 0 ? " (" + skipped + " of ours or S1API's stay)" : "") + "; nothing to remove.");
            return new ForeignPatchResult(removed, failed, skipped);
        }

        /// <summary>The foreign patches on <paramref name="target"/>, without removing anything. Empty when there are none.</summary>
        internal static List<ForeignPatch> Find(MethodBase target, string ownHarmonyId)
        {
            Patches info = target != null ? HarmonyLib.Harmony.GetPatchInfo(target) : null;
            return info == null ? new List<ForeignPatch>() : List(info, ownHarmonyId, out _);
        }

        private static List<ForeignPatch> List(Patches info, string ownHarmonyId, out int ours)
        {
            var found = new List<ForeignPatch>();
            int own = 0;
            foreach (var kind in new[] { ("prefix", info.Prefixes), ("postfix", info.Postfixes), ("transpiler", info.Transpilers), ("finalizer", info.Finalizers) })
            {
                foreach (Patch patch in kind.Item2)
                {
                    if (IsOurs(patch, ownHarmonyId) || IsS1Api(patch)) { own++; continue; }
                    found.Add(new ForeignPatch { Kind = kind.Item1, Owner = patch.owner, PatchMethod = patch.PatchMethod, ModName = ModName(patch) });
                }
            }
            ours = own;
            return found;
        }

        // Our own id, or the Harmony instance or assembly of a registered mod whose author is DooDesch.
        private static bool IsOurs(Patch patch, string ownHarmonyId)
        {
            if (!string.IsNullOrEmpty(ownHarmonyId) && patch.owner == ownHarmonyId) return true;
            Assembly assembly = patch.PatchMethod != null && patch.PatchMethod.DeclaringType != null ? patch.PatchMethod.DeclaringType.Assembly : null;
            foreach (MelonBase melon in MelonBase.RegisteredMelons)
            {
                string author = melon.Info != null ? melon.Info.Author : null;
                if (author == null || author.IndexOf("DooDesch", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (melon.HarmonyInstance != null && melon.HarmonyInstance.Id == patch.owner) return true;
                if (assembly != null && melon.MelonAssembly != null && melon.MelonAssembly.Assembly == assembly) return true;
            }
            return false;
        }

        private static bool IsS1Api(Patch patch)
        {
            string assembly = patch.PatchMethod != null && patch.PatchMethod.DeclaringType != null
                ? patch.PatchMethod.DeclaringType.Assembly.GetName().Name : "";
            return assembly.StartsWith("S1API", StringComparison.OrdinalIgnoreCase)
                || (patch.owner != null && patch.owner.StartsWith("S1API", StringComparison.OrdinalIgnoreCase));
        }

        // The registered mod that owns the Harmony id, or whose assembly holds the patch method (a mod that patches
        // through a Harmony instance of its own); the quoted owner id when neither is found.
        private static string ModName(Patch patch)
        {
            foreach (MelonBase melon in MelonBase.RegisteredMelons)
                if (melon.HarmonyInstance != null && melon.HarmonyInstance.Id == patch.owner) return melon.Info.Name + " " + melon.Info.Version;
            Assembly assembly = patch.PatchMethod != null && patch.PatchMethod.DeclaringType != null ? patch.PatchMethod.DeclaringType.Assembly : null;
            foreach (MelonBase melon in MelonBase.RegisteredMelons)
                if (assembly != null && melon.MelonAssembly != null && melon.MelonAssembly.Assembly == assembly) return melon.Info.Name + " " + melon.Info.Version;
            return "'" + patch.owner + "'";
        }

        private static string Describe(MethodBase method) =>
            method == null ? "(no method)" : (method.DeclaringType != null ? method.DeclaringType.Name : "?") + "." + method.Name;
    }
}
