using System.Collections.Generic;
using UnityEngine;
using Avatar = Il2CppScheduleOne.AvatarFramework.Avatar;
using AvatarEffects = Il2CppScheduleOne.AvatarFramework.AvatarEffects;

namespace DooDesch.AvatarKit
{
    /// <summary>
    /// Extreme runtime body distortion for a vanilla <see cref="Avatar"/>: non-uniform bone scale/hide + full mesh
    /// hide. Linked source shared by Personify (live preview) and Personnel (NPC spawn) via
    /// Workspace/build/AvatarDistortion.props - same pattern as DooDeschUI.props. Not a vanilla AvatarSettings
    /// concept, so it's applied as a separate pass after the look (AvatarLook.Apply), not through it.
    /// </summary>
    public static class AvatarDistortion
    {
        /// <summary>
        /// Bone keys this can distort. They are the pre-0.4.7 Avatar property names, kept because pack files store them;
        /// head, feet and lower spine now live on the avatar's attachment anchor provider.
        /// </summary>
        public static readonly string[] BoneKeys =
        {
            "HeadBone", "HipBone", "LeftFootBone", "RightFootBone",
            "LeftShoulder", "RightShoulder", "MiddleSpine", "LowerSpine", "LowestSpine"
        };

        public const string FaceMeshKey = "FaceMesh";
        public const string BodyMeshKeyPrefix = "BodyMesh";

        private static Transform BoneByName(Avatar avatar, string key)
        {
            var anchors = avatar._attachmentAnchorProvider;
            return key switch
            {
                "HeadBone" => anchors != null ? anchors.Head : null,
                "HipBone" => avatar.HipBone,
                "LeftFootBone" => anchors != null ? anchors.LeftFoot : null,
                "RightFootBone" => anchors != null ? anchors.RightFoot : null,
                "LeftShoulder" => avatar.LeftShoulder,
                "RightShoulder" => avatar.RightShoulder,
                "MiddleSpine" => avatar.MiddleSpine,
                "LowerSpine" => anchors != null ? anchors.LowerSpine : null,
                "LowestSpine" => avatar.LowestSpine,
                _ => null
            };
        }

        /// <summary>The avatar's face mesh, or null.</summary>
        public static SkinnedMeshRenderer FaceMesh(Avatar avatar) =>
            avatar != null && avatar.Appearance != null ? avatar.Appearance._faceMesh : null;

        /// <summary>How many body meshes the avatar has (one hide toggle each).</summary>
        public static int BodyMeshCount(Avatar avatar)
        {
            var meshes = avatar != null && avatar.Appearance != null ? avatar.Appearance._bodyMeshes : null;
            return meshes != null ? meshes.Length : 0;
        }

        /// <summary>Applies every known bone/mesh key's scale/hide onto the live avatar. A key missing from
        /// <paramref name="entries"/> resets to identity (scale 1, visible) - so re-applying an emptied dict
        /// (e.g. on editor exit) undoes prior distortion.</summary>
        public static void Apply(Avatar avatar, IReadOnlyDictionary<string, (Vector3 scale, bool hide)> entries)
        {
            if (avatar == null) return;

            // AvatarEffects.Update() drives HeadBone/NeckBone.localScale every frame (drug-high visuals) and would
            // fight/undo our scale-once-per-edit on HeadBone. Disable it while we're distorting; re-enable once
            // there's nothing left to distort (e.g. editor exit resets to an empty dict).
            var effects = avatar.GetComponent<AvatarEffects>();
            if (effects != null) effects.enabled = entries == null || entries.Count == 0;

            foreach (string key in BoneKeys)
            {
                Transform bone = BoneByName(avatar, key);
                if (bone == null) continue;
                if (entries != null && entries.TryGetValue(key, out var e))
                    bone.localScale = e.hide ? Vector3.zero : e.scale;
                else
                    bone.localScale = Vector3.one;
            }

            var faceMesh = FaceMesh(avatar);
            if (faceMesh != null)
            {
                bool hideFace = entries != null && entries.TryGetValue(FaceMeshKey, out var f) && f.hide;
                faceMesh.enabled = !hideFace;
            }

            var bodyMeshes = avatar.Appearance != null ? avatar.Appearance._bodyMeshes : null;
            if (bodyMeshes != null)
                for (int i = 0; i < bodyMeshes.Length; i++)
                {
                    if (bodyMeshes[i] == null) continue;
                    bool hideBody = entries != null && entries.TryGetValue(BodyMeshKeyPrefix + i, out var b) && b.hide;
                    bodyMeshes[i].enabled = !hideBody;
                }
        }
    }
}
