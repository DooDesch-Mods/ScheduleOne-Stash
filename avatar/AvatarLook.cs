using System;
using System.Collections.Generic;
using DooDesch.Compat;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;
using Accessory = Il2CppScheduleOne.AvatarFramework.Accessory;
using Avatar = Il2CppScheduleOne.AvatarFramework.Avatar;
using AvatarObject = Il2CppScheduleOne.Core.Avatar.AvatarObject;
using AvatarSettings = Il2CppScheduleOne.AvatarFramework.AvatarSettings;
using BasicAvatarSettings = Il2CppScheduleOne.AvatarFramework.Customization.BasicAvatarSettings;
using Converter = Il2CppScheduleOne.Avatar.Tools.BasicAvatarSettingsConverter;
using CoreLayer = Il2CppScheduleOne.Core.Avatar.AvatarLayer;
using LegacyLayer = Il2CppScheduleOne.AvatarFramework.AvatarLayer;
using Library = Il2CppScheduleOne.Avatar.AvatarObjectLibrary;
using NakedAppearance = Il2CppScheduleOne.Core.Avatar.NakedAppearance;
using Object = UnityEngine.Object;
using Outfit = Il2CppScheduleOne.Core.Avatar.Outfit;
using SerializedAvatarObject = Il2CppScheduleOne.Core.Avatar.SerializedAvatarObject;

namespace DooDesch.AvatarKit
{
    /// <summary>
    /// Puts a look on a live avatar under the avatar system the game uses since 0.4.7.
    ///
    /// The game no longer reads <see cref="AvatarSettings"/>: a look is a <see cref="NakedAppearance"/> (body, face,
    /// hair, tattoos) plus an outfit of worn objects, applied through <c>Avatar.Appearance</c>. Every piece is an
    /// <see cref="AvatarObject"/> looked up by id in <c>AvatarObjectLibrary</c>. The mods keep their AvatarSettings-shaped
    /// data and convert here, with the same recipe S1API uses for its NPCs, so a preview and a spawned NPC match.
    ///
    /// Custom PNG layers are cloned tattoo objects registered in the library under their own id
    /// (<see cref="RegisterCustomLayer"/>). The old route, a cloned legacy AvatarLayer served through Resources, no
    /// longer draws anything new: the game follows the legacy layer to its built-in equivalent and draws that.
    ///
    /// Linked source shared by Personify and Personnel via Workspace/build/AvatarLayers.props.
    /// </summary>
    public static class AvatarLook
    {
        /// <summary>Legacy height 1.0 is this many metres in <see cref="NakedAppearance.Height"/>.</summary>
        public const float HeightScale = 1.875f;

        /// <summary>A look as the game holds it, for putting the avatar back exactly as it was.</summary>
        public sealed class Snapshot
        {
            public NakedAppearance Naked;
            public List<SerializedAvatarObject> Worn = new List<SerializedAvatarObject>();
        }

        private static readonly Dictionary<string, AvatarObject> _resolved = new Dictionary<string, AvatarObject>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, AvatarObject> _custom = new Dictionary<string, AvatarObject>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> _warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static GameObject _holder;

        // ---- apply ---------------------------------------------------------------------------------------------

        /// <summary>Convert <paramref name="settings"/> and put it on <paramref name="avatar"/>. Returns false when nothing was applied.</summary>
        public static bool Apply(Avatar avatar, AvatarSettings settings)
        {
            if (avatar == null) { MelonLogger.Warning("[AvatarKit] apply skipped: no avatar."); return false; }
            if (settings == null) { MelonLogger.Warning("[AvatarKit] apply skipped: no settings."); return false; }
            var app = avatar.Appearance;
            if (app == null) { MelonLogger.Error("[AvatarKit] apply failed: avatar '" + avatar.name + "' has no AvatarAppearance."); return false; }

            Build(settings, out NakedAppearance naked, out Outfit outfit);
            try
            {
                app.ApplyNakedAppearance(naked);
                app.ApplyOutfit(outfit);
            }
            finally
            {
                Object.Destroy(outfit);
            }
            return true;
        }

        /// <summary>The avatar's current look, or null when it has none applied.</summary>
        public static Snapshot Capture(Avatar avatar)
        {
            var app = avatar != null ? avatar.Appearance : null;
            if (app == null) return null;
            var shot = new Snapshot();
            NakedAppearance naked = app.AppliedNakedAppearance;
            // The applied appearance of an NPC is the shared asset itself, so keep a copy rather than a reference.
            shot.Naked = naked != null ? naked.Clone() : null;
            var worn = app._wornObjects;
            if (worn != null)
                for (int i = 0; i < worn.Count; i++)
                    if (worn[i] != null) shot.Worn.Add(worn[i].Serialize());
            return shot.Naked == null && shot.Worn.Count == 0 ? null : shot;
        }

        /// <summary>Put a captured look back.</summary>
        public static bool Restore(Avatar avatar, Snapshot shot)
        {
            var app = avatar != null ? avatar.Appearance : null;
            if (app == null || shot == null) { MelonLogger.Warning("[AvatarKit] restore skipped: " + (app == null ? "no avatar." : "no snapshot.")); return false; }
            app.ApplyNakedAppearance(shot.Naked != null ? shot.Naked.Clone() : null);
            Outfit outfit = ToOutfit(shot.Worn);
            try { app.ApplyOutfit(outfit); }
            finally { Object.Destroy(outfit); }
            return true;
        }

        /// <summary>
        /// The avatar's current look in AvatarSettings shape, or null when it has none applied. Pieces the converter
        /// adds on its own (underwear, nipples, eye shadow) are left out, so an editor built on the result does not
        /// carry a second, stale copy of them; <see cref="Build"/> adds them back for the current gender.
        /// </summary>
        public static AvatarSettings CaptureSettings(Avatar avatar)
        {
            var app = avatar != null ? avatar.Appearance : null;
            NakedAppearance naked = app != null ? app.AppliedNakedAppearance : null;
            if (naked == null) return null;

            var s = ScriptableObject.CreateInstance<AvatarSettings>();
            s.hideFlags = HideFlags.DontUnloadUnusedAsset;
            s.Gender = naked.Gender;
            s.Height = naked.Height / HeightScale;
            s.Weight = naked.Weight;
            s.SkinColor = naked.SkinColor;
            s.HairColor = naked.HairColor;
            s.LeftEyeLidColor = naked.SkinColor;
            s.RightEyeLidColor = naked.SkinColor;
            s.EyeBallTint = naked.LeftEyeSettings.EyeballColor;
            s.PupilDilation = naked.LeftEyeSettings.PupilDilation;
            s.EyeballMaterialIdentifier = "Default";
            s.LeftEyeRestingState = new Il2CppScheduleOne.AvatarFramework.Eye.EyeLidConfiguration
            {
                topLidOpen = naked.LeftEyelidSettings.RestingState.TopLidOpenness,
                bottomLidOpen = naked.LeftEyelidSettings.RestingState.BottomLidOpenness
            };
            s.RightEyeRestingState = new Il2CppScheduleOne.AvatarFramework.Eye.EyeLidConfiguration
            {
                topLidOpen = naked.RightEyelidSettings.RestingState.TopLidOpenness,
                bottomLidOpen = naked.RightEyelidSettings.RestingState.BottomLidOpenness
            };
            s.EyebrowScale = naked.LeftEyebrowSettings.Scale;
            s.EyebrowThickness = naked.LeftEyebrowSettings.Thickness;
            s.EyebrowRestingHeight = naked.LeftEyebrowSettings.RestingHeight;
            s.EyebrowRestingAngle = naked.LeftEyebrowSettings.RestingAngle;
            s.HairPath = string.Empty;
            s.FaceLayerSettings = new Il2CppSystem.Collections.Generic.List<AvatarSettings.LayerSetting>();
            s.BodyLayerSettings = new Il2CppSystem.Collections.Generic.List<AvatarSettings.LayerSetting>();
            s.AccessorySettings = new Il2CppSystem.Collections.Generic.List<AvatarSettings.AccessorySetting>();

            HashSet<string> auto = ConverterIds();
            AddCaptured(s, app._nakedObjects, auto);
            AddCaptured(s, app._wornObjects, auto);
            return s;
        }

        private static void AddCaptured(AvatarSettings s, Il2CppSystem.Collections.Generic.List<AvatarObject> objects, HashSet<string> auto)
        {
            if (objects == null) return;
            for (int i = 0; i < objects.Count; i++)
            {
                AvatarObject obj = objects[i];
                if (obj == null || string.IsNullOrEmpty(obj.Id) || auto.Contains(obj.Id)) continue;
                SerializedAvatarObject ser = obj.Serialize();
                Color tint = ser.Colors != null && ser.Colors.Length > 0 && ser.Colors[0] != null ? ser.Colors[0].Value : Color.white;
                if (obj.TryCast<Il2CppScheduleOne.Core.Avatar.HairAvatarObject>() != null)
                {
                    s.HairPath = obj.Id;
                    s.HairColor = tint;
                }
                else if (obj.PrimaryType == AvatarObject.EType.Worn)
                {
                    var acc = new AvatarSettings.AccessorySetting();
                    acc.path = obj.Id;
                    acc.color = tint;
                    s.AccessorySettings.Add(acc);
                }
                else
                {
                    var ls = new AvatarSettings.LayerSetting();
                    ls.layerPath = obj.Id;
                    ls.layerTint = tint;
                    if (IsFaceObject(obj)) s.FaceLayerSettings.Add(ls);
                    else s.BodyLayerSettings.Add(ls);
                }
            }
        }

        private static bool IsFaceObject(AvatarObject obj)
        {
            if (obj.TryCast<Il2CppScheduleOne.Core.Avatar.FaceAvatarObject>() != null) return true;
            var layers = obj._layers;
            if (layers == null) return false;
            for (int i = 0; i < layers.Count; i++)
                if (layers[i] != null && layers[i]._type == CoreLayer.EType.Face) return true;
            return false;
        }

        private static HashSet<string> _converterIds;

        /// <summary>Ids the legacy converter adds by itself, for either gender.</summary>
        public static HashSet<string> ConverterIds()
        {
            if (_converterIds != null) return _converterIds;
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int gender = 0; gender <= 1; gender++)
            {
                var legacy = ScriptableObject.CreateInstance<BasicAvatarSettings>();
                legacy.Gender = gender;
                try
                {
                    NakedAppearance n = Converter.ConvertToNakedAppearance(legacy, true, true, true);
                    var objs = n != null ? n.AvatarObjects : null;
                    if (objs != null)
                        for (int i = 0; i < objs.Length; i++)
                            if (objs[i] != null && !string.IsNullOrEmpty(objs[i].Id)) ids.Add(objs[i].Id);
                }
                catch (Exception e)
                {
                    MelonLogger.Warning("[AvatarKit] reading the converter's own pieces failed (" + e.Message + ") - a captured look may list them twice.");
                }
                finally { Object.Destroy(legacy); }
            }
            MelonLogger.Msg("[AvatarKit] converter adds by itself: " + string.Join(", ", ids));
            _converterIds = ids;
            return ids;
        }

        /// <summary>
        /// The look of <paramref name="settings"/> as the game's own types. The caller owns <paramref name="outfit"/>
        /// and destroys it after applying.
        /// </summary>
        public static void Build(AvatarSettings settings, out NakedAppearance naked, out Outfit outfit)
        {
            var legacy = ScriptableObject.CreateInstance<BasicAvatarSettings>();
            legacy.Gender = settings.Gender < 0.35f ? 0 : 1;
            legacy.Weight = settings.Weight;
            legacy.SkinColor = settings.SkinColor;
            legacy.HairStyle = settings.HairPath ?? string.Empty;
            legacy.HairColor = settings.HairColor;
            legacy.EyeballColor = settings.EyeBallTint;
            legacy.PupilDilation = settings.PupilDilation;
            legacy.UpperEyeLidRestingPosition = settings.UpperEyelidRestingPosition;
            legacy.LowerEyeLidRestingPosition = settings.LowerEyelidRestingPosition;
            legacy.EyebrowScale = settings.EyebrowScale;
            legacy.EyebrowThickness = settings.EyebrowThickness;
            legacy.EyebrowRestingHeight = settings.EyebrowRestingHeight;
            legacy.EyebrowRestingAngle = settings.EyebrowRestingAngle;
            naked = Converter.ConvertToNakedAppearance(legacy, true, true, true);
            Object.Destroy(legacy);

            naked.Gender = settings.Gender;
            naked.Height = settings.Height > 0f ? settings.Height * HeightScale : HeightScale;

            // The converter already adds underwear and eye shadow; a second copy of an id is refused with a warning.
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var have = naked.AvatarObjects;
            if (have != null)
                for (int i = 0; i < have.Length; i++)
                    if (have[i] != null && !string.IsNullOrEmpty(have[i].Id)) seen.Add(have[i].Id);

            var worn = new List<SerializedAvatarObject>();
            AddPiece(naked, worn, seen, settings.HairPath, settings.HairColor, forceWorn: false);
            var face = settings.FaceLayerSettings;
            if (face != null)
                for (int i = 0; i < face.Count; i++) AddPiece(naked, worn, seen, face[i].layerPath, face[i].layerTint, forceWorn: false);
            var body = settings.BodyLayerSettings;
            if (body != null)
                for (int i = 0; i < body.Count; i++) AddPiece(naked, worn, seen, body[i].layerPath, body[i].layerTint, forceWorn: false);
            var acc = settings.AccessorySettings;
            if (acc != null)
                for (int i = 0; i < acc.Count; i++)
                    if (acc[i] != null) AddPiece(naked, worn, seen, acc[i].path, acc[i].color, forceWorn: true);

            outfit = ToOutfit(worn);
        }

        // Clothing that used to be a body layer is a worn object now; it goes to the outfit so the game treats it as
        // clothing (an outfit change replaces it) instead of as skin.
        private static void AddPiece(NakedAppearance naked, List<SerializedAvatarObject> worn, HashSet<string> seen,
            string path, Color tint, bool forceWorn)
        {
            if (string.IsNullOrWhiteSpace(path) || path == AvatarLayerSlots.EmptyFacePath) return;
            if (!TryResolve(path, out AvatarObject obj)) return;
            if (!seen.Add(obj.Id)) return;
            SerializedAvatarObject s = obj.SerializeWithPrimaryColor(tint);
            if (forceWorn || obj.PrimaryType == AvatarObject.EType.Worn) worn.Add(s);
            else naked.AddAvatarObject(s);
        }

        private static Outfit ToOutfit(List<SerializedAvatarObject> worn)
        {
            var outfit = ScriptableObject.CreateInstance<Outfit>();
            var arr = new Il2CppReferenceArray<SerializedAvatarObject>(worn.Count);
            for (int i = 0; i < worn.Count; i++) arr[i] = worn[i];
            outfit.AvatarObjects = arr;
            return outfit;
        }

        // ---- lookup --------------------------------------------------------------------------------------------

        /// <summary>
        /// The avatar object behind a layer path or id: a registered custom layer, a library id, a legacy Resources path
        /// (followed to its 0.4.7 equivalent), or the path's last segment as an id.
        /// </summary>
        public static bool TryResolve(string path, out AvatarObject obj)
        {
            obj = null;
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (_custom.TryGetValue(path, out obj) && obj != null) return true;
            if (_resolved.TryGetValue(path, out obj) && obj != null) return true;

            obj = Lookup(path);
            if (obj != null) { _resolved[path] = obj; return true; }
            if (_warned.Add(path))
                MelonLogger.Warning("[AvatarKit] no avatar object for '" + path + "' - that layer is left out.");
            return false;
        }

        /// <summary>Whether the game's avatar object library is loaded, so a failed lookup means the object is gone.</summary>
        public static bool LibraryReady => Library._avatarObjects != null && Library._avatarObjects.Count > 0;

        /// <summary>Whether a layer path draws anything at all.</summary>
        public static bool CanResolve(string path) =>
            !string.IsNullOrWhiteSpace(path) && path != AvatarLayerSlots.EmptyFacePath && TryResolve(path, out _);

        private static AvatarObject Lookup(string path)
        {
            if (Library.TryGetAvatarObjectById(path, out AvatarObject byId) && byId != null) return byId;

            var prefab = Resources.Load<GameObject>(path);
            var accessory = prefab != null ? prefab.GetComponent<Accessory>() : null;
            if (accessory != null && accessory.AvatarObjectEquivalent != null) return accessory.AvatarObjectEquivalent;

            var layer = Resources.Load<LegacyLayer>(path);
            if (layer != null && layer.AvatarObjectEquivalent != null) return layer.AvatarObjectEquivalent;

            string last = path.Substring(path.LastIndexOf('/') + 1);
            if (last.Length > 0 && last != path && Library.TryGetAvatarObjectById(last, out AvatarObject bySegment) && bySegment != null)
                return bySegment;
            return null;
        }

        // ---- custom PNG layers ---------------------------------------------------------------------------------

        /// <summary>
        /// Register <paramref name="texture"/> as an avatar object with id <paramref name="id"/>, cloned from the object
        /// behind <paramref name="sourcePath"/> (a built-in tattoo of the right kind - face or body). Afterwards
        /// <paramref name="id"/> works anywhere a layer path does, including in S1API's NPC appearance. Idempotent.
        /// </summary>
        public static bool RegisterCustomLayer(string sourcePath, string id, string displayName, Texture2D texture)
        {
            if (string.IsNullOrWhiteSpace(id)) { MelonLogger.Error("[AvatarKit] custom layer: empty id."); return false; }
            if (_custom.ContainsKey(id)) return true;
            if (texture == null) { MelonLogger.Error("[AvatarKit] custom layer '" + id + "': no texture."); return false; }
            if (!TryResolve(sourcePath, out AvatarObject source))
            {
                MelonLogger.Error("[AvatarKit] custom layer '" + id + "': source '" + sourcePath + "' has no avatar object to clone.");
                return false;
            }
            var srcLayers = source._layers;
            if (srcLayers == null || srcLayers.Count == 0 || srcLayers[0] == null)
            {
                MelonLogger.Error("[AvatarKit] custom layer '" + id + "': source '" + source.Id + "' carries no texture layer.");
                return false;
            }

            // The holder stays inactive so the template never runs Awake; the game instantiates it under the avatar,
            // and that copy is active because the template itself is.
            GameObject go = Object.Instantiate(source.gameObject, Holder().transform);
            go.name = "AvatarKit " + id;
            var clone = go.GetComponent<AvatarObject>();
            if (clone == null)
            {
                Object.Destroy(go);
                MelonLogger.Error("[AvatarKit] custom layer '" + id + "': clone lost its AvatarObject.");
                return false;
            }
            clone._id = id;
            // 0.4.7: _name string; 0.4.8: _localizedName LocalizableString without a setter.
            GameCompat.SetText(clone, string.IsNullOrEmpty(displayName) ? id : displayName, "_name", "_localizedName");

            // A fresh layer asset, so the built-in tattoo keeps its own picture.
            CoreLayer layer = Object.Instantiate(srcLayers[0]);
            layer.name = id;
            layer.hideFlags = HideFlags.DontUnloadUnusedAsset;
            layer._texture = texture;
            layer._normal = null;
            var layers = new Il2CppSystem.Collections.Generic.List<CoreLayer>();
            layers.Add(layer);
            clone._layers = layers;

            var lib = Library._avatarObjects;
            if (lib == null)
            {
                Object.Destroy(go);
                MelonLogger.Error("[AvatarKit] custom layer '" + id + "': the avatar object library is not loaded yet.");
                return false;
            }
            lib[id] = clone;
            _custom[id] = clone;
            _resolved.Remove(id);
            _warned.Remove(id);
            MelonLogger.Msg("[AvatarKit] registered custom layer '" + id + "' (cloned from " + source.Id + ", " + texture.width + "x" + texture.height + ").");
            return true;
        }

        public static bool IsCustomLayer(string id) => !string.IsNullOrEmpty(id) && _custom.ContainsKey(id);

        // The game sorts body layers by LayeringOrder, not by list position. A clone keeps its tattoo's order (8), and
        // underwear (19) and gloves (20) would cover a painted body, so a picture of a body or trousers starts above them.
        private const int LowestPictureOrder = 21;

        /// <summary>
        /// Give the custom pictures in a body layer list the draw order their list position asks for: each one above
        /// the worn clothing listed before it, and above underwear and gloves. A picture listed before a garment stays
        /// under it, so a shirt still covers a painted chest. Pass the resolved layer paths in list order.
        /// </summary>
        public static void OrderCustomBodyLayers(IEnumerable<string> pathsInListOrder)
        {
            if (pathsInListOrder == null) return;
            int next = LowestPictureOrder;
            foreach (string path in pathsInListOrder)
            {
                if (!TryResolve(path, out AvatarObject obj) || obj == null || obj._layers == null) continue;
                bool custom = IsCustomLayer(path);
                foreach (CoreLayer layer in obj._layers)
                {
                    if (layer == null) continue;
                    if (custom) layer._layeringOrder = (short)next;
                    else if (layer.Type == CoreLayer.EType.FullBody) next = Math.Max(next, layer.LayeringOrder + 1);
                }
                if (custom) next++;
            }
        }

        private static GameObject Holder()
        {
            if (_holder != null) return _holder;
            _holder = new GameObject("DooDesch.AvatarKit custom layers");
            _holder.SetActive(false);
            _holder.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(_holder);
            return _holder;
        }
    }
}
