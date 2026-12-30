using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DooDesch.Localization;
using MelonLoader;
using MelonLoader.Utils;

namespace DooDesch.Requirements
{
    /// <summary>
    /// Checks that a mod this mod needs is installed the way MelonLoader loads it, and in a version new enough.
    /// Every check returns a player line (in the player's language through L10n) or null when the dependency is fine, and
    /// writes its details to the log of the mod it is compiled into, tagged "[Requirements]".
    /// <para>
    /// Why the install check tells cases apart: MelonLoader only loads a mod straight from Mods. It skips
    /// <c>Mods/&lt;subfolder&gt;/X.dll</c>; a mod in UserLibs or Plugins loads as an assembly but never registers as
    /// a mod, and an old copy in UserLibs keeps the same-named <c>Mods/X.dll</c> from loading ("Failed to load Melon
    /// Assembly"). A plain "X is missing" for all of these sends the player to reinstall the version they already
    /// have.
    /// </para>
    /// </summary>
    internal static partial class Require
    {
        private const string Tag = "[Requirements] ";

        private static readonly Dictionary<string, string> _versionChecked = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly HashSet<string> _recommendedChecked = new HashSet<string>(StringComparer.Ordinal);
        private static string _lastCheck = "";
        private static MelonLogger.Instance _log;

        /// <summary>
        /// The dependencies in the mod's thunderstore/manifest.json, without MelonLoader. Requirements.props writes
        /// them into obj/RequirementsManifest.g.cs before every compile.
        /// </summary>
        internal static IReadOnlyList<Dependency> Dependencies => Manifest;

        /// <summary>
        /// Checks every dependency of <see cref="Dependencies"/> with <see cref="Installed"/>, the manifest version as
        /// the hard minimum, and returns the player lines joined with a space, or null when all are usable.
        /// <paramref name="needs"/> changes the check for single dependencies: a lower hard minimum (the manifest
        /// version then only warns through <see cref="Recommended"/>), a readiness check, an explanation or the
        /// assembly name. A need that names no manifest dependency is logged as an error and ignored.
        /// </summary>
        internal static string Check(params Need[] needs)
        {
            var byDependency = new Dictionary<Dependency, Need>();
            foreach (Need need in needs ?? Array.Empty<Need>())
            {
                if (need == null) { Log.Error(Tag + "Check got a null rule - it is ignored."); continue; }
                Dependency match = null;
                foreach (Dependency d in Manifest)
                    if (d.Matches(need.Name)) { match = d; break; }
                if (match == null)
                    Log.Error(Tag + "the rule for " + need.Name + " names no dependency in thunderstore/manifest.json (" + Names() + ") - it is ignored.");
                else
                    byDependency[match] = need;
            }

            var problems = new List<string>();
            var passed = new List<string>();
            foreach (Dependency d in Manifest)
            {
                byDependency.TryGetValue(d, out Need need);
                string hard = need?.Minimum ?? d.Version;
                string problem = Installed(d.Name, hard, need?.Ready, need?.Explain, need?.AssemblyName ?? d.Assembly);
                if (problem != null) { problems.Add(problem); continue; }
                passed.Add(d.Name + " " + hard + "+");
                if (!LowerThan(hard, d.Version) || !_recommendedChecked.Add(d.Package)) continue;
                Require.Recommended(d.Name, d.Version, need.Effect ?? "it is older than the version " + d.Package + " is released against");
            }

            string line = problems.Count == 0 ? null : string.Join(" ", problems);
            // Logged when the result changes, so a check that runs on every menu open does not repeat itself.
            if (line == null && _lastCheck != null)
                Log.Msg(Tag + "every dependency in thunderstore/manifest.json is usable: " + (passed.Count == 0 ? "none listed" : string.Join(", ", passed)) + ".");
            _lastCheck = line;
            return line;
        }

        private static string Names()
        {
            var names = new List<string>();
            foreach (Dependency d in Manifest) names.Add(d.Name);
            return names.Count == 0 ? "none listed" : string.Join(", ", names);
        }

        private static bool LowerThan(string a, string b) =>
            TryParse(a, out System.Version va) && TryParse(b, out System.Version vb) && va < vb;

        /// <summary>
        /// A player line when the loaded mod <paramref name="name"/> is older than <paramref name="minimum"/>,
        /// otherwise null. A mod that is not loaded passes with a warning: use this for dependencies MelonLoader
        /// already enforces or that are optional. Development builds (0.0.0-dev) pass. The result is cached.
        /// </summary>
        internal static string Version(string name, string minimum)
        {
            string key = name + "|" + minimum;
            if (_versionChecked.TryGetValue(key, out string cached)) return cached;
            return _versionChecked[key] = CheckVersion(name, minimum);
        }

        /// <summary>
        /// Warns in the log when the loaded mod <paramref name="name"/> is older than <paramref name="minimum"/>, and
        /// returns whether it is. The mod keeps running: use this for a version that fixes something the player can
        /// live without, next to the hard minimum of <see cref="Installed"/> or <see cref="Version"/>.
        /// <paramref name="effect"/> says what an older version gets wrong ("employees can ignore storage in the new
        /// room"). A mod that is not loaded, an unreadable version and a development build (0.0.0) return false.
        /// </summary>
        internal static bool Recommended(string name, string minimum, string effect)
        {
            string installed = FindMelon(name)?.Info?.Version;
            if (installed == null)
            {
                Log.Warning(Tag + name + " is not in the loaded mods - the recommended " + minimum + " is not checked.");
                return false;
            }
            if (TooOld(installed, minimum))
            {
                Log.Warning(Tag + name + " " + installed + " is older than the recommended " + minimum + ": " + effect + ". Update " + name + " to " + minimum + " or newer.");
                return true;
            }
            Log.Msg(Tag + name + " " + installed + " meets the recommended " + minimum + ".");
            return false;
        }

        /// <summary>
        /// A player line when the mod <paramref name="name"/> is not usable, otherwise null. Tells apart: no file
        /// anywhere, the DLL in a subfolder of Mods, a copy loaded from UserLibs or Plugins, a version older than
        /// <paramref name="minimum"/>, and a mod that loaded but is not <paramref name="ready"/>. The player line
        /// names the file to move. On a failure the log lists every loaded assembly and every file of that name.
        /// </summary>
        /// <param name="name">The mod's MelonInfo name, for example "Sideload".</param>
        /// <param name="minimum">The lowest version that works, for example "1.35.0".</param>
        /// <param name="ready">Optional: whether the mod's API answers (for example a shim that bound). Null means
        /// "registered is enough".</param>
        /// <param name="explain">Optional: logs why a loaded mod is not ready. Gets the mod's assembly.</param>
        /// <param name="assemblyName">The DLL's assembly name when it differs from <paramref name="name"/>.</param>
        internal static string Installed(string name, string minimum, Func<bool> ready = null, Action<Assembly> explain = null, string assemblyName = null)
        {
            assemblyName ??= name;
            MelonBase melon = FindMelon(name);
            string version = melon?.Info?.Version;
            bool isReady = melon != null && IsReady(name, ready);
            bool tooOld = version != null && TooOld(version, minimum);
            if (melon != null && isReady && !tooOld) return null;

            var copies = new List<string>();
            string strayCopy = null;
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                AssemblyName asmName;
                try { asmName = asm.GetName(); }
                catch (Exception e) { Log.Warning(Tag + "an assembly without a readable name was skipped: " + e.Message); continue; }
                if (!string.Equals(asmName.Name, assemblyName, StringComparison.OrdinalIgnoreCase)) continue;
                string where;
                try { where = asm.IsDynamic || string.IsNullOrEmpty(asm.Location) ? null : asm.Location; }
                catch (Exception e) { Log.Warning(Tag + "a " + name + " assembly has no readable location: " + e.Message); where = null; }
                copies.Add(asmName.Version + " at " + (where ?? "(no file)"));
                if (where != null && strayCopy == null && !IsStraightInMods(where)) strayCopy = where;
            }

            string melonPath = null;
            try { melonPath = melon?.MelonAssembly?.Location; }
            catch (Exception e) { Log.Warning(Tag + "the file of the loaded " + name + " is unreadable: " + e.Message); }
            Log.Error(Tag + name + " is not usable (" + (ready == null ? "no readiness check" : isReady ? "ready" : "not ready") + "). Loaded mod: "
                + (melon == null ? "none named " + name : version + " from " + (melonPath ?? "an unknown file"))
                + ". Assemblies named " + assemblyName + ": " + (copies.Count == 0 ? "none" : string.Join("; ", copies)) + ".");
            string file = LogFiles(name, assemblyName);

            if (melon == null)
            {
                if (strayCopy != null)
                {
                    Log.Error(Tag + strayCopy + " is loaded as a library, not as a mod: " + name + " never starts from there, and a copy in Mods cannot load beside it. Remove it; " + assemblyName + ".dll belongs straight in Mods.");
                    return Text("{0} is loaded from {1}, not from the Mods folder.", name, Relative(strayCopy));
                }
                if (file != null && IsStraightInMods(file))
                {
                    // The file sits where it belongs, so moving it changes nothing: MelonLoader rejected it, and its
                    // own lines above this one say why (a broken or blocked file, a failed load, another mod's name).
                    Log.Error(Tag + file + " is straight in the Mods folder but MelonLoader did not load it as a mod; its reason is earlier in this log.");
                    return Text("{0} is in the Mods folder but did not load. Details are in MelonLoader/Latest.log.", name);
                }
                if (file != null)
                {
                    Log.Error(Tag + file + " is not loaded: MelonLoader loads mods only straight from the Mods folder.");
                    return Text("{0} is not loaded. Move {1} straight into the Mods folder.", name, Relative(file));
                }
                return Text("{0} is not installed.", name);
            }

            if (tooOld)
            {
                Log.Error(Tag + name + " " + version + " is too old: " + minimum + " or newer is needed.");
                return Text("{0} {1} is too old. {2} or newer is needed.", name, version, minimum);
            }

            if (copies.Count > 1)
                Log.Error(Tag + copies.Count + " copies of " + name + " are loaded - keep only Mods/" + assemblyName + ".dll.");
            if (explain != null)
            {
                try { explain(melon.MelonAssembly?.Assembly); }
                catch (Exception e) { Log.Error(Tag + "explaining why " + name + " is not ready failed: " + e); }
            }
            return Text("{0} {1} did not start. Details are in MelonLoader/Latest.log.", name, version);
        }

        /// <summary>
        /// Adds this library's lines for <paramref name="lang"/> to a mod's own table before the mod registers it
        /// with <see cref="L10n.Register"/>, so they show up in the exported translation template. The mod's own
        /// entries win. Without this call the lines still come out translated for the languages built in here.
        /// </summary>
        internal static void AddTranslations(string lang, Dictionary<string, string> table)
        {
            if (table == null || !BuiltIn.TryGetValue(lang, out Dictionary<string, string> mine)) return;
            foreach (KeyValuePair<string, string> kv in mine)
                if (!table.ContainsKey(kv.Key)) table[kv.Key] = kv.Value;
        }

        // ---- checks -------------------------------------------------------------------------------------------------

        private static string CheckVersion(string name, string minimum)
        {
            MelonBase melon = FindMelon(name);
            string installed = melon?.Info?.Version;
            if (installed == null)
            {
                Log.Warning(Tag + name + " is not in the loaded mods - its version is not checked.");
                return null;
            }
            if (!TryParse(installed, out System.Version have))
            {
                Log.Warning(Tag + "the " + name + " version '" + installed + "' is unreadable - not checked.");
                return null;
            }
            // A build without a release tag reports 0.0.0-dev; it is built from current source, not an old release.
            if (have == new System.Version(0, 0, 0))
            {
                Log.Msg(Tag + name + " " + installed + " is a development build - its version is not checked.");
                return null;
            }
            if (TooOld(installed, minimum))
            {
                Log.Error(Tag + name + " " + installed + " is too old: " + minimum + " or newer is needed.");
                return Text("{0} {1} or newer is missing.", name, minimum);
            }
            Log.Msg(Tag + name + " " + installed + " meets the minimum " + minimum + ".");
            return null;
        }

        private static MelonBase FindMelon(string name)
        {
            foreach (MelonBase m in MelonBase.RegisteredMelons)
                if (m?.Info != null && string.Equals(m.Info.Name, name, StringComparison.Ordinal)) return m;
            return null;
        }

        private static bool IsReady(string name, Func<bool> ready)
        {
            if (ready == null) return true;
            try { return ready(); }
            catch (Exception e)
            {
                Log.Error(Tag + "the readiness check of " + name + " threw: " + e);
                return false;
            }
        }

        /// <summary>True when <paramref name="installed"/> is a release below <paramref name="minimum"/>.
        /// Unreadable versions and development builds (0.0.0) are not too old.</summary>
        private static bool TooOld(string installed, string minimum)
        {
            if (!TryParse(installed, out System.Version have) || have == new System.Version(0, 0, 0)) return false;
            if (!TryParse(minimum, out System.Version need))
            {
                Log.Error(Tag + "the minimum version '" + minimum + "' is unreadable - not compared.");
                return false;
            }
            return have < need;
        }

        // "1.8.1", "1.8.1-beta.2" and "1.8.1.0" all read as 1.8.1.
        private static bool TryParse(string text, out System.Version version)
        {
            version = null;
            if (string.IsNullOrEmpty(text)) return false;
            int cut = text.IndexOfAny(new[] { '-', '+', ' ' });
            if (cut >= 0) text = text.Substring(0, cut);
            return System.Version.TryParse(text, out version);
        }

        // ---- files --------------------------------------------------------------------------------------------------

        /// <summary>
        /// Logs every <paramref name="assemblyName"/>*.dll under Mods, Plugins and UserLibs, wherever a mod manager or
        /// a player put it, and returns the first one of that assembly that is not straight in Mods (else the first
        /// one at all), or null when there is none. "SideloadStudio.dll" is logged but is no copy of "Sideload".
        /// </summary>
        private static string LogFiles(string name, string assemblyName)
        {
            string[] folders = { MelonEnvironment.ModsDirectory, MelonEnvironment.PluginsDirectory, MelonEnvironment.UserLibsDirectory };
            string first = null, stray = null;
            foreach (string folder in folders)
            {
                try
                {
                    if (!Directory.Exists(folder)) continue;
                    foreach (string file in Directory.GetFiles(folder, assemblyName + "*.dll", SearchOption.AllDirectories))
                    {
                        Log.Msg(Tag + name + " file on disk: " + file + " (" + new FileInfo(file).Length + " bytes).");
                        if (!IsCopyOf(file, assemblyName)) continue;
                        first ??= file;
                        if (stray == null && !IsStraightInMods(file)) stray = file;
                    }
                }
                catch (Exception e) { Log.Warning(Tag + folder + " could not be searched for " + name + ": " + e.Message); }
            }
            if (first == null) Log.Error(Tag + "no " + name + " file in Mods, Plugins or UserLibs.");
            return stray ?? first;
        }

        /// <summary>The file is named like the assembly, or its assembly carries that name ("Sideload (1).dll").</summary>
        private static bool IsCopyOf(string file, string assemblyName)
        {
            if (string.Equals(Path.GetFileNameWithoutExtension(file), assemblyName, StringComparison.OrdinalIgnoreCase)) return true;
            try { return string.Equals(AssemblyName.GetAssemblyName(file).Name, assemblyName, StringComparison.OrdinalIgnoreCase); }
            catch (Exception e)
            {
                Log.Warning(Tag + file + " has no readable assembly name, so it is not counted as " + assemblyName + ": " + e.Message);
                return false;
            }
        }

        private static bool IsStraightInMods(string path)
        {
            try
            {
                string dir = Path.GetFullPath(Path.GetDirectoryName(path) ?? "").TrimEnd(Path.DirectorySeparatorChar);
                string mods = Path.GetFullPath(MelonEnvironment.ModsDirectory).TrimEnd(Path.DirectorySeparatorChar);
                return string.Equals(dir, mods, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception e)
            {
                Log.Warning(Tag + "the folder of " + path + " could not be compared with Mods: " + e.Message);
                return true;
            }
        }

        /// <summary>A path below the game folder as the player sees it there ("Mods/mods/Sideload.dll").</summary>
        private static string Relative(string path)
        {
            try
            {
                string root = Path.GetFullPath(MelonEnvironment.GameRootDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string full = Path.GetFullPath(path);
                if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) full = full.Substring(root.Length);
                return full.Replace(Path.DirectorySeparatorChar, '/');
            }
            catch (Exception e)
            {
                Log.Warning(Tag + path + " could not be shortened: " + e.Message);
                return path;
            }
        }

        // ---- text and log -------------------------------------------------------------------------------------------

        /// <summary>
        /// L10n first, so a mod table or a player's translation file wins; the built-in table below covers mods that
        /// did not call <see cref="AddTranslations"/>.
        /// </summary>
        private static string Text(string en, params object[] args)
        {
            string line = L10n.T(en);
            if (string.Equals(line, en, StringComparison.Ordinal)
                && BuiltIn.TryGetValue(L10n.Language, out Dictionary<string, string> table)
                && table.TryGetValue(en, out string translated))
                line = translated;
            return string.Format(line, args);
        }

        private static readonly Dictionary<string, Dictionary<string, string>> BuiltIn = new Dictionary<string, Dictionary<string, string>>
        {
            ["de"] = new Dictionary<string, string>
            {
                ["{0} {1} or newer is missing."] = "{0} {1} oder neuer fehlt.",
                ["{0} is not installed."] = "{0} ist nicht installiert.",
                ["{0} is not loaded. Move {1} straight into the Mods folder."] = "{0} ist nicht geladen. Leg {1} direkt in den Mods-Ordner.",
                ["{0} is in the Mods folder but did not load. Details are in MelonLoader/Latest.log."] = "{0} liegt im Mods-Ordner, wurde aber nicht geladen. Details stehen in MelonLoader/Latest.log.",
                ["{0} is loaded from {1}, not from the Mods folder."] = "{0} wird aus {1} geladen, nicht aus dem Mods-Ordner.",
                ["{0} {1} is too old. {2} or newer is needed."] = "{0} {1} ist zu alt. Nötig ist {2} oder neuer.",
                ["{0} {1} did not start. Details are in MelonLoader/Latest.log."] = "{0} {1} ist nicht gestartet. Details stehen in MelonLoader/Latest.log.",
            },
            ["fr"] = new Dictionary<string, string>
            {
                ["{0} {1} or newer is missing."] = "{0} {1} ou plus récent est manquant.",
                ["{0} is not installed."] = "{0} n'est pas installé.",
                ["{0} is not loaded. Move {1} straight into the Mods folder."] = "{0} n'est pas chargé. Placez {1} directement dans le dossier Mods.",
                ["{0} is in the Mods folder but did not load. Details are in MelonLoader/Latest.log."] = "{0} est dans le dossier Mods mais ne s'est pas chargé. Détails dans MelonLoader/Latest.log.",
                ["{0} is loaded from {1}, not from the Mods folder."] = "{0} est chargé depuis {1}, pas depuis le dossier Mods.",
                ["{0} {1} is too old. {2} or newer is needed."] = "{0} {1} est trop ancien. {2} ou plus récent est requis.",
                ["{0} {1} did not start. Details are in MelonLoader/Latest.log."] = "{0} {1} n'a pas démarré. Détails dans MelonLoader/Latest.log.",
            },
            ["es"] = new Dictionary<string, string>
            {
                ["{0} {1} or newer is missing."] = "Falta {0} {1} o una versión más reciente.",
                ["{0} is not installed."] = "{0} no está instalado.",
                ["{0} is not loaded. Move {1} straight into the Mods folder."] = "{0} no está cargado. Mueve {1} directamente a la carpeta Mods.",
                ["{0} is in the Mods folder but did not load. Details are in MelonLoader/Latest.log."] = "{0} está en la carpeta Mods pero no se cargó. Detalles en MelonLoader/Latest.log.",
                ["{0} is loaded from {1}, not from the Mods folder."] = "{0} se carga desde {1}, no desde la carpeta Mods.",
                ["{0} {1} is too old. {2} or newer is needed."] = "{0} {1} es demasiado antiguo. Se necesita {2} o más reciente.",
                ["{0} {1} did not start. Details are in MelonLoader/Latest.log."] = "{0} {1} no se inició. Detalles en MelonLoader/Latest.log.",
            },
            ["it"] = new Dictionary<string, string>
            {
                ["{0} {1} or newer is missing."] = "Manca {0} {1} o una versione più recente.",
                ["{0} is not installed."] = "{0} non è installato.",
                ["{0} is not loaded. Move {1} straight into the Mods folder."] = "{0} non è caricato. Sposta {1} direttamente nella cartella Mods.",
                ["{0} is in the Mods folder but did not load. Details are in MelonLoader/Latest.log."] = "{0} è nella cartella Mods ma non è stato caricato. Dettagli in MelonLoader/Latest.log.",
                ["{0} is loaded from {1}, not from the Mods folder."] = "{0} viene caricato da {1}, non dalla cartella Mods.",
                ["{0} {1} is too old. {2} or newer is needed."] = "{0} {1} è troppo vecchio. Serve {2} o più recente.",
                ["{0} {1} did not start. Details are in MelonLoader/Latest.log."] = "{0} {1} non si è avviato. Dettagli in MelonLoader/Latest.log.",
            },
            ["ja"] = new Dictionary<string, string>
            {
                ["{0} {1} or newer is missing."] = "{0} {1} 以降がありません。",
                ["{0} is not installed."] = "{0} がインストールされていません。",
                ["{0} is not loaded. Move {1} straight into the Mods folder."] = "{0} が読み込まれていません。{1} を Mods フォルダーに直接移動してください。",
                ["{0} is in the Mods folder but did not load. Details are in MelonLoader/Latest.log."] = "{0} は Mods フォルダーにありますが、読み込まれませんでした。詳細は MelonLoader/Latest.log にあります。",
                ["{0} is loaded from {1}, not from the Mods folder."] = "{0} は Mods フォルダーではなく {1} から読み込まれています。",
                ["{0} {1} is too old. {2} or newer is needed."] = "{0} {1} は古すぎます。{2} 以降が必要です。",
                ["{0} {1} did not start. Details are in MelonLoader/Latest.log."] = "{0} {1} が起動しませんでした。詳細は MelonLoader/Latest.log にあります。",
            },
            ["pt"] = new Dictionary<string, string>
            {
                ["{0} {1} or newer is missing."] = "{0} {1} ou mais recente está faltando.",
                ["{0} is not installed."] = "{0} não está instalado.",
                ["{0} is not loaded. Move {1} straight into the Mods folder."] = "{0} não foi carregado. Mova {1} direto para a pasta Mods.",
                ["{0} is in the Mods folder but did not load. Details are in MelonLoader/Latest.log."] = "{0} está na pasta Mods, mas não foi carregado. Detalhes em MelonLoader/Latest.log.",
                ["{0} is loaded from {1}, not from the Mods folder."] = "{0} é carregado de {1}, não da pasta Mods.",
                ["{0} {1} is too old. {2} or newer is needed."] = "{0} {1} é antigo demais. É preciso {2} ou mais recente.",
                ["{0} {1} did not start. Details are in MelonLoader/Latest.log."] = "{0} {1} não iniciou. Detalhes em MelonLoader/Latest.log.",
            },
            ["zh"] = new Dictionary<string, string>
            {
                ["{0} {1} or newer is missing."] = "缺少 {0} {1} 或更高版本。",
                ["{0} is not installed."] = "{0} 未安装。",
                ["{0} is not loaded. Move {1} straight into the Mods folder."] = "{0} 未加载。请将 {1} 直接移到 Mods 文件夹中。",
                ["{0} is in the Mods folder but did not load. Details are in MelonLoader/Latest.log."] = "{0} 在 Mods 文件夹中，但未能加载。详情见 MelonLoader/Latest.log。",
                ["{0} is loaded from {1}, not from the Mods folder."] = "{0} 是从 {1} 加载的，而不是从 Mods 文件夹。",
                ["{0} {1} is too old. {2} or newer is needed."] = "{0} {1} 版本过旧。需要 {2} 或更高版本。",
                ["{0} {1} did not start. Details are in MelonLoader/Latest.log."] = "{0} {1} 未能启动。详情见 MelonLoader/Latest.log。",
            },
        };

        /// <summary>The logger of the mod this file is compiled into, so the lines carry that mod's name.</summary>
        private static MelonLogger.Instance Log
        {
            get
            {
                if (_log != null) return _log;
                Assembly mine = typeof(Require).Assembly;
                foreach (MelonBase m in MelonBase.RegisteredMelons)
                    if (m?.MelonAssembly?.Assembly == mine) return _log = m.LoggerInstance;
                // Not registered yet (called before OnInitializeMelon): log under the assembly name, look again later.
                return new MelonLogger.Instance(mine.GetName().Name);
            }
        }
    }

    /// <summary>One dependency from thunderstore/manifest.json, as Requirements.props writes it.</summary>
    internal sealed class Dependency
    {
        internal Dependency(string package, string name, string version, string assembly)
        {
            Package = package;
            Name = name;
            Version = version;
            Assembly = assembly;
        }

        /// <summary>The Thunderstore package, for example "DooDesch-MapExpansions".</summary>
        internal string Package { get; }
        /// <summary>The MelonInfo name, for example "MapExpansions".</summary>
        internal string Name { get; }
        /// <summary>The version the manifest names: the hard minimum of <see cref="Require.Check"/>.</summary>
        internal string Version { get; }
        /// <summary>The DLL's assembly name when it differs from <see cref="Name"/>, else null.</summary>
        internal string Assembly { get; }

        /// <summary>True for the MelonInfo name, the package ("DooDesch-MapExpansions") or its last part.</summary>
        internal bool Matches(string name) =>
            string.Equals(name, Name, StringComparison.Ordinal)
            || string.Equals(name, Package, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, Package.Substring(Package.IndexOf('-') + 1), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A mod's own rule for one dependency in <see cref="Require.Check"/>. Every property left unset keeps the default:
    /// the manifest version as the hard minimum, "registered is ready", the MelonInfo name as the assembly name.
    /// </summary>
    internal sealed class Need
    {
        /// <param name="name">The MelonInfo name or the Thunderstore package of a manifest dependency.</param>
        internal Need(string name) { Name = name; }

        internal string Name { get; }
        /// <summary>A hard minimum below the manifest version. Between the two the mod runs and the log warns.</summary>
        internal string Minimum { get; set; }
        /// <summary>What a version below the manifest gets wrong, for the warning ("employees ignore the new room").</summary>
        internal string Effect { get; set; }
        /// <summary>Whether the loaded mod's API answers. See <see cref="Require.Installed"/>.</summary>
        internal Func<bool> Ready { get; set; }
        /// <summary>Logs why a loaded mod is not ready. See <see cref="Require.Installed"/>.</summary>
        internal Action<Assembly> Explain { get; set; }
        /// <summary>The DLL's assembly name when it differs from the MelonInfo name and the manifest map.</summary>
        internal string AssemblyName { get; set; }
    }
}
