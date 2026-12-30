// GameCompat - one mod DLL for Schedule I 0.4.7 and 0.4.8.
//
// A mod compiles against the 0.4.7 reference assemblies. Every game member it names directly must exist in both
// versions, or the method that names it throws MissingMethodException/MissingFieldException on 0.4.8 the moment it
// is JIT-compiled. Members that exist in only one version are reached through this class, by name at runtime.
//
// Rules for callers:
//   1. Prefer a member that exists in both versions (InteractableObject.SetMessage instead of the message field).
//   2. Otherwise list the candidate names, newest first: GameCompat.Get<string>(npc, "LongDisplayName", "FullName").
//      The first name the running game has wins; the lookup is cached per type.
//   3. A Harmony patch on a member whose signature changed resolves its target in TargetMethod() with
//      GameCompat.FindMethod and returns null when neither shape exists (Harmony then skips the patch; we log it).
//
// Works on IL2CPP (Il2CppInterop exposes native fields as properties) and Mono (plain fields) alike. A name that
// matches nothing logs one warning per type and name list, so "no effect" is never silent.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MelonLoader;

namespace DooDesch.Compat
{
    internal static class GameCompat
    {
        private const BindingFlags Inst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Stat = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly ConcurrentDictionary<string, MemberInfo> Members = new ConcurrentDictionary<string, MemberInfo>();
        private static readonly ConcurrentDictionary<string, bool> Warned = new ConcurrentDictionary<string, bool>();
        private static bool? _is048;

        /// <summary>True on game 0.4.8 or later: the build ships Unity Localization, which 0.4.7 does not.</summary>
        internal static bool Is048
        {
            get
            {
                if (_is048.HasValue) return _is048.Value;
                bool found;
                try
                {
                    found = Type.GetType("UnityEngine.Localization.Settings.LocalizationSettings, Unity.Localization") != null
                         || AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "Unity.Localization");
                }
                catch (Exception e)
                {
                    MelonLogger.Warning($"[GameCompat] version probe failed, assuming 0.4.7: {e.Message}");
                    found = false;
                }
                _is048 = found;
                MelonLogger.Msg($"[GameCompat] game {(found ? "0.4.8+" : "0.4.7")} detected");
                return found;
            }
        }

        // ---------------------------------------------------------------- generic member access

        /// <summary>Reads the first property or field of <paramref name="obj"/> named in <paramref name="names"/>.
        /// Returns default and logs once when none exists or the read throws.</summary>
        internal static T Get<T>(object obj, params string[] names)
        {
            if (obj == null) return default;
            var m = Find(obj.GetType(), Inst, names);
            if (m == null) { WarnOnce(obj.GetType(), names, "read"); return default; }
            try { return Cast<T>(Read(m, obj)); }
            catch (Exception e) { WarnOnce(obj.GetType(), names, "read", e); return default; }
        }

        /// <summary>Like <see cref="Get{T}"/>, but tells the caller whether a member was found and read.</summary>
        internal static bool TryGet<T>(object obj, out T value, params string[] names)
        {
            value = default;
            if (obj == null) return false;
            var m = Find(obj.GetType(), Inst, names);
            if (m == null) return false;
            try { value = Cast<T>(Read(m, obj)); return true; }
            catch (Exception e) { WarnOnce(obj.GetType(), names, "read", e); return false; }
        }

        /// <summary>Writes the first settable property or field named in <paramref name="names"/>. False (and one
        /// warning) when none exists or the write throws.</summary>
        internal static bool Set(object obj, object value, params string[] names)
        {
            if (obj == null) return false;
            var m = Find(obj.GetType(), Inst, names, writable: true);
            if (m == null) { WarnOnce(obj.GetType(), names, "write"); return false; }
            try { Write(m, obj, value); return true; }
            catch (Exception e) { WarnOnce(obj.GetType(), names, "write", e); return false; }
        }

        /// <summary>Static read on <paramref name="type"/>.</summary>
        internal static T GetStatic<T>(Type type, params string[] names)
        {
            var m = Find(type, Stat, names);
            if (m == null) { WarnOnce(type, names, "static read"); return default; }
            try { return Cast<T>(Read(m, null)); }
            catch (Exception e) { WarnOnce(type, names, "static read", e); return default; }
        }

        /// <summary>Calls the first instance method named in <paramref name="names"/> whose parameter count matches
        /// <paramref name="args"/>. Returns the result, or default (and one warning) when none matches.</summary>
        internal static object Call(object obj, string[] names, params object[] args)
        {
            if (obj == null) return null;
            var mi = FindMethod(obj.GetType(), names, args?.Length ?? 0, Inst);
            if (mi == null) { WarnOnce(obj.GetType(), names, $"call/{args?.Length ?? 0}"); return null; }
            try { return mi.Invoke(obj, args); }
            catch (TargetInvocationException e) { WarnOnce(obj.GetType(), names, "call", e.InnerException ?? e); return null; }
        }

        /// <summary>Static method call on <paramref name="type"/>.</summary>
        internal static object CallStatic(Type type, string[] names, params object[] args)
        {
            var mi = FindMethod(type, names, args?.Length ?? 0, Stat);
            if (mi == null) { WarnOnce(type, names, $"static call/{args?.Length ?? 0}"); return null; }
            try { return mi.Invoke(null, args); }
            catch (TargetInvocationException e) { WarnOnce(type, names, "static call", e.InnerException ?? e); return null; }
        }

        /// <summary>First method named in <paramref name="names"/> with <paramref name="paramCount"/> parameters
        /// (any count when negative). For Harmony TargetMethod() where a signature changed between versions.</summary>
        internal static MethodInfo FindMethod(Type type, string[] names, int paramCount = -1, BindingFlags flags = Inst | Stat)
        {
            if (type == null) return null;
            foreach (var n in names)
            {
                var hit = type.GetMethods(flags | BindingFlags.FlattenHierarchy)
                    .FirstOrDefault(x => x.Name == n && (paramCount < 0 || x.GetParameters().Length == paramCount));
                if (hit != null) return hit;
            }
            return null;
        }

        /// <summary>First method named <paramref name="name"/> whose parameter types match one of the given shapes
        /// (types compared by name, so the 0.4.8-only types need no compile-time reference).</summary>
        internal static MethodInfo FindMethodByShape(Type type, string name, params string[][] shapes)
        {
            if (type == null) return null;
            var all = type.GetMethods(Inst | Stat).Where(m => m.Name == name).ToList();
            foreach (var shape in shapes)
            {
                var hit = all.FirstOrDefault(m =>
                {
                    var p = m.GetParameters();
                    if (p.Length != shape.Length) return false;
                    for (int i = 0; i < p.Length; i++)
                        if (p[i].ParameterType.Name != shape[i] && p[i].ParameterType.FullName != shape[i]) return false;
                    return true;
                });
                if (hit != null) return hit;
            }
            return null;
        }

        /// <summary>Type by full name from any loaded assembly (for types only one version has).</summary>
        internal static Type FindType(string fullName)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t;
                try { t = a.GetType(fullName, false); }
                catch (Exception) { continue; }
                if (t != null) return t;
            }
            return null;
        }

        // ---------------------------------------------------------------- members that changed often

        /// <summary>Sets display text on a game object whose string member became a LocalizableString in 0.4.8.
        /// 0.4.7 writes <paramref name="legacyName"/> (a string). 0.4.8 writes a fresh plain-text instance of the type
        /// of <paramref name="localizedName"/> (the LocalizableString has no setter and would otherwise be shared with
        /// the object it was cloned from). Returns false and logs when the member or the instance is unusable.</summary>
        internal static bool SetText(object obj, string text, string legacyName, string localizedName)
        {
            if (obj == null) return false;
            if (!Is048) return Set(obj, text, legacyName);

            var m = Find(obj.GetType(), Inst, new[] { localizedName }, writable: true);
            if (m == null) { WarnOnce(obj.GetType(), new[] { localizedName }, "write"); return false; }
            Type valueType = m is PropertyInfo p ? p.PropertyType : ((FieldInfo)m).FieldType;
            if (valueType.GetMethod("SetNonLocalizedString", Inst) == null)
            {
                // A Unity LocalizedString (LandVehicle._localizedName, Effect._localizedName, ...) only points into a
                // string table and cannot hold plain text; a fresh one would show an empty name.
                MelonLogger.Warning($"[GameCompat] {obj.GetType().Name}.{localizedName} is a {valueType.Name} without plain text; " +
                                    "text not set (vehicles: use GameCompat.SetVehicleName)");
                return false;
            }
            object value;
            try { value = Activator.CreateInstance(valueType); }
            catch (Exception e) { WarnOnce(obj.GetType(), new[] { localizedName }, "create", e); return false; }

            Call(value, new[] { "SetNonLocalizedString" }, text ?? string.Empty);
            Type modeType = valueType.GetNestedType("EMode");
            if (modeType != null) Call(value, new[] { "SetMode" }, Enum.ToObject(modeType, 0)); // EMode.NonLocalized
            return Set(obj, value, localizedName);
        }

        private static readonly ConcurrentDictionary<string, Func<string>> VehicleNames = new ConcurrentDictionary<string, Func<string>>();
        private static bool _vehicleNamePatched;

        /// <summary>Display name of a LandVehicle type, by its vehicle code (all copies of the vehicle share it).
        /// 0.4.7 writes the vehicleName string. On 0.4.8 the name comes from a Unity LocalizedString that cannot hold
        /// plain text, so a postfix on the VehicleName getter answers for this code. <paramref name="name"/> is called
        /// each time the name is read, so an L10n.T inside it follows a language switch.</summary>
        internal static bool SetVehicleName(object vehicle, Func<string> name)
        {
            if (vehicle == null || name == null) { MelonLogger.Warning("[GameCompat] SetVehicleName: no vehicle or no name"); return false; }
            if (!Is048) return Set(vehicle, name(), "vehicleName");
            string code = Get<string>(vehicle, "VehicleCode", "vehicleCode");
            if (string.IsNullOrEmpty(code)) { MelonLogger.Warning("[GameCompat] SetVehicleName: the vehicle has no code, name not set"); return false; }
            VehicleNames[code] = name;
            return EnsureVehicleNamePatch();
        }

        /// <summary><see cref="SetVehicleName(object, Func{string})"/> with a fixed name.</summary>
        internal static bool SetVehicleName(object vehicle, string name) => SetVehicleName(vehicle, () => name);

        /// <summary>Names this one vehicle only, for a stock vehicle the mod repurposes (other vehicles with the same
        /// code keep their name). Copies made from it later are not covered; use the code-based overload for a
        /// vehicle type of its own. Pass null to drop the name again.</summary>
        internal static bool SetThisVehicleName(object vehicle, Func<string> name)
        {
            if (vehicle == null) { MelonLogger.Warning("[GameCompat] SetThisVehicleName: no vehicle"); return false; }
            if (!Is048) return name == null || Set(vehicle, name(), "vehicleName");
            object id = Identity(vehicle);
            if (name == null) { VehicleInstanceNames.TryRemove(id, out _); return true; }
            VehicleInstanceNames[id] = name;
            return EnsureVehicleNamePatch();
        }

        private static readonly ConcurrentDictionary<object, Func<string>> VehicleInstanceNames = new ConcurrentDictionary<object, Func<string>>();

        // IL2CPP hands out a new managed wrapper for the same native object, so the native pointer is the identity
        // there; on Mono the object itself is.
        private static object Identity(object obj)
        {
            var p = obj.GetType().GetProperty("Pointer", Inst);
            if (p != null && p.PropertyType == typeof(IntPtr)) return (IntPtr)p.GetValue(obj);
            return obj;
        }

        // Patched once per mod assembly; every mod answers only for the codes it registered.
        private static bool EnsureVehicleNamePatch()
        {
            if (_vehicleNamePatched) return true;
            var type = FindType("Il2CppScheduleOne.Vehicles.LandVehicle") ?? FindType("ScheduleOne.Vehicles.LandVehicle");
            var getter = type?.GetProperty("VehicleName", Inst)?.GetGetMethod(true);
            if (getter == null)
            {
                MelonLogger.Warning("[GameCompat] LandVehicle.VehicleName not found; custom vehicles show the name of the vehicle they were cloned from");
                return false;
            }
            try
            {
                var harmony = new HarmonyLib.Harmony("DooDesch.Compat.VehicleName." + typeof(GameCompat).Assembly.GetName().Name);
                harmony.Patch(getter, postfix: new HarmonyLib.HarmonyMethod(typeof(GameCompat).GetMethod(nameof(VehicleNamePostfix), Stat)));
                _vehicleNamePatched = true;
                MelonLogger.Msg("[GameCompat] LandVehicle.VehicleName patched for custom vehicle names");
                return true;
            }
            catch (Exception e)
            {
                MelonLogger.Error($"[GameCompat] patching LandVehicle.VehicleName failed, custom vehicles keep the stock name: {e}");
                return false;
            }
        }

        private static void VehicleNamePostfix(object __instance, ref string __result)
        {
            Func<string> name = null;
            if (!VehicleInstanceNames.IsEmpty) VehicleInstanceNames.TryGetValue(Identity(__instance), out name);
            if (name == null && !VehicleNames.IsEmpty)
            {
                string code = Get<string>(__instance, "VehicleCode", "vehicleCode");
                if (code != null) VehicleNames.TryGetValue(code, out name);
            }
            if (name == null) return;
            try { __result = name() ?? __result; }
            catch (Exception e) { WarnOnce(__instance.GetType(), new[] { "VehicleName" }, "name", e); }
        }

        /// <summary>First plus last name of an NPC, employee or dealer. 0.4.7: FullName, 0.4.8: LongDisplayName.</summary>
        internal static string NpcFullName(object npc) => Get<string>(npc, "LongDisplayName", "FullName", "fullName") ?? string.Empty;

        /// <summary>Quest title as shown to the player. 0.4.7: Title, 0.4.8: DisplayTitle.</summary>
        internal static string QuestTitle(object quest) => Get<string>(quest, "DisplayTitle", "Title", "title") ?? string.Empty;

        // ---------------------------------------------------------------- internals

        private static MemberInfo Find(Type type, BindingFlags flags, string[] names, bool writable = false)
        {
            if (type == null || names == null || names.Length == 0) return null;
            string key = $"{type.AssemblyQualifiedName}|{flags}|{writable}|{string.Join(",", names)}";
            if (Members.TryGetValue(key, out var cached)) return cached;
            MemberInfo found = null;
            foreach (var n in names)
            {
                for (var t = type; t != null && found == null; t = t.BaseType)
                {
                    var p = t.GetProperty(n, flags | BindingFlags.DeclaredOnly);
                    if (p != null && (writable ? p.CanWrite : p.CanRead) && p.GetIndexParameters().Length == 0) { found = p; break; }
                    var f = t.GetField(n, flags | BindingFlags.DeclaredOnly);
                    if (f != null && (!writable || !f.IsInitOnly)) { found = f; break; }
                }
                if (found != null) break;
            }
            Members[key] = found; // null is cached too: a missing member stays missing for this game build
            return found;
        }

        private static object Read(MemberInfo m, object obj) =>
            m is PropertyInfo p ? p.GetValue(obj) : ((FieldInfo)m).GetValue(obj);

        private static void Write(MemberInfo m, object obj, object value)
        {
            if (m is PropertyInfo p) p.SetValue(obj, value);
            else ((FieldInfo)m).SetValue(obj, value);
        }

        private static T Cast<T>(object v)
        {
            if (v == null) return default;
            if (v is T t) return t;
            if (typeof(T) == typeof(string)) return (T)(object)v.ToString();
            return (T)Convert.ChangeType(v, typeof(T));
        }

        private static void WarnOnce(Type type, string[] names, string what, Exception e = null)
        {
            string key = $"{type?.FullName}|{what}|{string.Join(",", names ?? Array.Empty<string>())}";
            if (!Warned.TryAdd(key, true)) return;
            string tail = e == null ? "no such member in this game build" : $"{e.GetType().Name}: {e.Message}";
            MelonLogger.Warning($"[GameCompat] {what} {type?.Name}.{{{string.Join("|", names ?? Array.Empty<string>())}}} failed: {tail}");
        }
    }
}
