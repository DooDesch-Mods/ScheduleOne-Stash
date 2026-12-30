using System;
using System.Collections.Generic;
using UnityEngine;
using Avatar = Il2CppScheduleOne.AvatarFramework.Avatar;
using AvatarSettings = Il2CppScheduleOne.AvatarFramework.AvatarSettings;
using LayerList = Il2CppSystem.Collections.Generic.List<Il2CppScheduleOne.AvatarFramework.AvatarSettings.LayerSetting>;

namespace DooDesch.AvatarKit
{
    /// <summary>
    /// Layer budget rules of the vanilla avatar: the body material has EIGHT layer slots and the face material SIX.
    /// Since 0.4.7 the game sorts the applied layers by their own order and drops everything past those counts
    /// without a message, so picking which layers give way is the only way to keep a preview honest
    /// (<see cref="TrimToBudget"/>, <see cref="TrimFaceToBudget"/>).
    ///
    /// The face roles (<see cref="OrderFaceLayers"/>) come from the pre-0.4.7 system, where entry 0 was the mouth and
    /// entry 1 the facial hair. The ordering is harmless now and keeps pack files written for either version alike.
    ///
    /// Applying a look goes through <see cref="AvatarLook"/>. Linked source shared by Personify and Personnel via
    /// Workspace/build/AvatarLayers.props.
    /// </summary>
    public static class AvatarLayerSlots
    {
        /// <summary>Layer slots the body material actually has.</summary>
        public const int BodySlots = 8;

        /// <summary>Layer slots vanilla clears on its own. Anything above this leaks between applies.</summary>
        public const int VanillaClearedSlots = 6;

        /// <summary>Layer slots the FACE material has (_Layer_1.._Layer_6 on Face.mat - two fewer than the body).</summary>
        public const int FaceSlots = 6;

        /// <summary>
        /// The first two face entries are fixed roles, not free layers: Avatar.ApplyFaceLayerSettings writes entry 0
        /// to _Layer_1 with its own tint and entry 1 to _Layer_6 with the avatar's HAIR COLOUR - entry 1's own tint is
        /// never read. That makes entry 0 the mouth/expression slot and entry 1 the facial-hair slot, which is exactly
        /// how every shipped NPC asset is laid out (an empty entry 1 when the NPC is clean-shaven).
        /// </summary>
        public const int FixedFaceEntries = 2;

        /// <summary>
        /// Face entries past the fixed two that still reach a slot of their own. Vanilla writes them to _Layer_3
        /// upwards, so the fourth one lands back on _Layer_6 and wipes the facial hair, and the fifth is written to a
        /// slot the face material does not have and disappears.
        /// </summary>
        public const int FreeFaceEntries = 3;

        /// <summary>
        /// Path for a face entry that exists only to hold one of the two fixed positions open. It resolves to no
        /// layer, and vanilla zeroes a face slot's alpha whenever Resources.Load comes back empty, so it draws
        /// nothing. The shipped NPC assets use a blank string for this, but S1API's WithFaceLayer silently drops
        /// empty paths and would collapse the positions again - hence a path that is non-empty and never resolves.
        /// </summary>
        public const string EmptyFacePath = "Avatar/Layers/None";

        private const string MouthPrefix = "Avatar/Layers/Face/Face_";
        private const string FacialHairPrefix = "Avatar/Layers/Face/FacialHair";

        /// <summary>A mouth/expression layer - the one vanilla keeps in face entry 0.</summary>
        public static bool IsMouthLayer(string path) =>
            path != null && path.StartsWith(MouthPrefix, StringComparison.OrdinalIgnoreCase);

        /// <summary>A facial-hair layer - the one vanilla keeps in face entry 1 and tints with the hair colour.</summary>
        public static bool IsFacialHairLayer(string path) =>
            path != null && path.StartsWith(FacialHairPrefix, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Move the mouth layer to entry 0 and the facial-hair layer to entry 1, padding with an empty entry where
        /// the character has neither, and keep every other layer in its existing relative order behind them. Without
        /// this the roles are handed out by list position alone: a freckle layer that happens to sit at index 1 is
        /// drawn in the hair colour, and the facial hair it displaced is drawn with a tint the game never reads.
        /// </summary>
        public static void OrderFaceLayers(LayerList list)
        {
            if (list == null) return;

            // Field values are read out first, not the interop wrappers themselves: those are handles onto memory
            // this method is about to Clear(), so anything carried across that call has to be plain managed data.
            var mouth = new List<(string path, Color tint)>();
            var hair = new List<(string path, Color tint)>();
            var rest = new List<(string path, Color tint)>();
            for (int i = 0; i < list.Count; i++)
            {
                var entry = list[i];
                string path = entry.layerPath;
                if (string.IsNullOrEmpty(path) || path == EmptyFacePath) continue;   // padding - re-added below where needed
                if (mouth.Count == 0 && IsMouthLayer(path)) mouth.Add((path, entry.layerTint));
                else if (hair.Count == 0 && IsFacialHairLayer(path)) hair.Add((path, entry.layerTint));
                else rest.Add((path, entry.layerTint));
            }

            list.Clear();
            list.Add(mouth.Count > 0 ? Setting(mouth[0].path, mouth[0].tint) : Setting(EmptyFacePath, Color.white));
            list.Add(hair.Count > 0 ? Setting(hair[0].path, hair[0].tint) : Setting(EmptyFacePath, Color.white));
            for (int i = 0; i < rest.Count; i++) list.Add(Setting(rest[i].path, rest[i].tint));
        }

        /// <summary>
        /// Drop the lowest-ranked FREE face layers until at most <see cref="FreeFaceEntries"/> of them can render,
        /// and return what was dropped. The mouth and facial-hair entries are never candidates. Call after
        /// <see cref="OrderFaceLayers"/>; see <see cref="TrimToBudget"/> for the body equivalent.
        /// </summary>
        public static List<AvatarSettings.LayerSetting> TrimFaceToBudget(LayerList list, Func<string, int> rank)
        {
            var dropped = new List<AvatarSettings.LayerSetting>();
            if (list == null || rank == null || list.Count <= FixedFaceEntries + FreeFaceEntries) return dropped;

            int over = CountRenderable(list, FixedFaceEntries) - FreeFaceEntries;
            while (over > 0)
            {
                int worstIndex = -1, worstRank = int.MaxValue;
                for (int i = FixedFaceEntries; i < list.Count; i++)
                {
                    if (!Renders(list[i].layerPath)) continue;   // costs no slot, so dropping it would not help
                    int r = rank(list[i].layerPath);
                    if (r < worstRank) { worstRank = r; worstIndex = i; }
                }
                if (worstIndex < 0) break;
                dropped.Add(list[worstIndex]);
                list.RemoveAt(worstIndex);
                over--;
            }
            return dropped;
        }

        private static AvatarSettings.LayerSetting Setting(string path, Color tint)
        {
            var ls = new AvatarSettings.LayerSetting();
            ls.layerPath = path;
            ls.layerTint = tint;
            return ls;
        }

        /// <summary>
        /// Load settings onto the avatar. Since 0.4.7 the game repaints all eight body and six face slots on every
        /// apply, so nothing is left behind to clear; the name stays for the callers that already use it.
        /// </summary>
        public static void LoadAndClean(Avatar avatar, AvatarSettings settings) => AvatarLook.Apply(avatar, settings);

        /// <summary>
        /// How many entries of the list draw something: the path is set and resolves to an avatar object.
        /// </summary>
        public static int CountRenderable(LayerList list, int startIndex = 0)
        {
            if (list == null) return 0;
            int n = 0;
            for (int i = Math.Max(0, startIndex); i < list.Count; i++)
                if (Renders(list[i].layerPath)) n++;
            return n;
        }

        /// <summary>
        /// Drop the lowest-ranked entries until at most <paramref name="max"/> of them can render, and return what
        /// was dropped (path and tint, so a caller can offer them again later). Beyond eight layers the game
        /// discards the surplus silently, so picking the victims is the only way to keep a preview honest.
        /// <paramref name="rank"/> returns a priority per layer path; the lowest rank goes first.
        /// </summary>
        public static List<AvatarSettings.LayerSetting> TrimToBudget(LayerList list, Func<string, int> rank, int max = BodySlots)
        {
            var dropped = new List<AvatarSettings.LayerSetting>();
            if (list == null || rank == null || list.Count <= max) return dropped;   // can't exceed the budget

            int over = CountRenderable(list) - max;
            while (over > 0)
            {
                int worstIndex = -1, worstRank = int.MaxValue;
                for (int i = 0; i < list.Count; i++)
                {
                    if (!Renders(list[i].layerPath)) continue;   // costs no slot, so dropping it would not help
                    int r = rank(list[i].layerPath);
                    if (r < worstRank) { worstRank = r; worstIndex = i; }
                }
                if (worstIndex < 0) break;
                dropped.Add(list[worstIndex]);
                list.RemoveAt(worstIndex);
                over--;
            }
            return dropped;
        }

        /// <summary>Append a layer once. Returns false if that path is already in the list.</summary>
        public static bool AddOnce(LayerList list, string path, Color tint)
        {
            if (list == null || string.IsNullOrEmpty(path)) return false;
            for (int i = 0; i < list.Count; i++)
                if (list[i].layerPath == path) return false;
            var ls = new AvatarSettings.LayerSetting();
            ls.layerPath = path;
            ls.layerTint = tint;
            list.Add(ls);
            return true;
        }

        /// <summary>Whether an entry occupies a slot at all - empty and unresolvable paths draw nothing.</summary>
        private static bool Renders(string layerPath) => AvatarLook.CanResolve(layerPath);
    }
}
