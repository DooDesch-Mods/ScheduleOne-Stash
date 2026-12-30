using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace DooDesch.Localization
{
    /// <summary>
    /// Minimal gettext-style localization for DooDesch mods, compiled per mod as linked source.
    /// Canonical home: https://github.com/DooDesch-Mods/ScheduleOne-L10n
    ///
    /// The English source string IS the key: wrap player-facing literals in L10n.T(...). Unknown keys
    /// (and unknown languages) fall back to the English literal unchanged, so a mod without tables
    /// behaves exactly as before.
    ///
    /// Translations can come from four places; later sources win per entry:
    ///   1. JSON files shipped inside the mod: every embedded resource named "*.l10n.&lt;code&gt;.json"
    ///      (L10n.props embeds Localization/&lt;code&gt;.json under that name), loaded without any code,
    ///   2. tables registered in code with Register(code, table),
    ///   3. translation-mod packs: Mods/Localization/&lt;ModName&gt;/&lt;code&gt;.json - lets anyone
    ///      publish a translation as its own code-less Thunderstore/Nexus package,
    ///   4. the player's own file: UserData/DooDesch/Localization/&lt;ModName&gt;/&lt;code&gt;.json.
    /// Files are flat JSON objects mapping the English source text to the translation. On
    /// startup the mod writes _template.&lt;code&gt;.json into the UserData folder listing every
    /// translatable string - copy it, rename it to a language code and translate the values.
    /// A file alone is enough to add a whole new language.
    ///
    /// Language: the shared MelonPreferences entry "DooDesch"/"Language" (auto | en | de | ...) wins.
    /// On "auto" the mod follows the game's own language setting (Settings &gt; Language, game 0.4.8
    /// and later), which the game saves to PlayerPrefs "Locale" the moment the player picks one.
    /// Games without that setting (0.4.7 and older), or a player who never picked one, fall back to
    /// the OS language. Codes are cut to two letters ("pt-BR" -&gt; "pt", "zh-Hans" -&gt; "zh").
    /// The language is checked again about once a second on the main thread, so a switch in the
    /// game's settings reaches every string looked up afterwards; Changed tells UI that is already
    /// on screen to rebuild.
    /// </summary>
    internal static class L10n
    {
        // Present from game 0.4.8 on, same name on Mono and IL2CPP. Looked up by name so the mod
        // needs no compile-time reference and still loads on games without it.
        private const string GameLocalizationType =
            "UnityEngine.Localization.Settings.LocalizationSettings, Unity.Localization";

        private const string EmbeddedMarker = ".l10n.";
        private const string EmbeddedSuffix = ".json";

        private static readonly Dictionary<string, Dictionary<string, string>> _tables = new Dictionary<string, Dictionary<string, string>>();
        private static Dictionary<string, Dictionary<string, string>> _embedded;
        private static Dictionary<string, string> _active;
        private static string _lang;
        private static MelonPreferences_Entry<string> _pref;
        private static bool _prefTried;
        private static bool? _gameHasLanguages;
        private static int _nextCheck;
        private static int _mainThread = -1;

        /// <summary>
        /// Raised on the main thread when the language changes during a session (the game's language
        /// setting or the "Language" preference). Not raised for the first resolve.
        /// </summary>
        internal static event Action Changed;

        /// <summary>Resolved two-letter language code ("en", "de", ...).</summary>
        internal static string Language
        {
            get
            {
                CheckLanguage();
                return _lang ?? (_lang = Detect());
            }
        }

        /// <summary>Register the English-to-translation table for a language code. Call from OnInitializeMelon.</summary>
        internal static void Register(string lang, Dictionary<string, string> table)
        {
            if (_mainThread == -1) _mainThread = Thread.CurrentThread.ManagedThreadId;
            _tables[Normalize(lang)] = table;
            _active = null;   // re-resolve on the next T()
        }

        /// <summary>Translate an English source string; returns it unchanged when no translation exists.</summary>
        internal static string T(string en)
        {
            if (en == null) return null;
            CheckLanguage();
            if (_active == null) _active = BuildActiveTable();
            return _active.TryGetValue(en, out string s) ? s : en;
        }

        /// <summary>Translate + string.Format for lines with runtime values, e.g. T("Pay ${0}", fee).</summary>
        internal static string T(string en, params object[] args) => string.Format(T(en), args);

        /// <summary>
        /// Marks text this mod hands to another mod's API (a gamemode name, a key hint, a pack label) for the key list
        /// and returns it unchanged. The receiving API translates it when it shows it, from this mod's tables
        /// (see <see cref="TFor(System.Reflection.Assembly, string)"/>), so a language switch reaches it too.
        /// </summary>
        internal static string N(string en) => en;

        /// <summary>
        /// Translate text another mod handed to this one, from THAT mod's tables: its embedded Localization/&lt;code&gt;.json,
        /// a translation pack in Mods/Localization/&lt;its name&gt;/ and the player's file in
        /// UserData/DooDesch/Localization/&lt;its name&gt;/. A missing line falls back to this mod's own table, then to English.
        /// An API remembers the owner when the text is registered (the consumer's type's Assembly, or
        /// Assembly.GetCallingAssembly() inside the public method) and calls this when the text is shown.
        /// </summary>
        internal static string TFor(System.Reflection.Assembly owner, string en)
        {
            if (en == null) return null;
            if (owner == null || owner == typeof(L10n).Assembly) return T(en);
            string lang = Language;
            if (_foreignLang != lang)
            {
                _foreign.Clear();
                _foreignLang = lang;
            }
            string id = owner.FullName;
            if (!_foreign.TryGetValue(id, out var table))
                _foreign[id] = table = BuildForeignTable(owner, lang);
            return table.TryGetValue(en, out string s) ? s : T(en);
        }

        /// <summary><see cref="TFor(System.Reflection.Assembly, string)"/> + string.Format for lines with runtime values.</summary>
        internal static string TFor(System.Reflection.Assembly owner, string en, params object[] args) => string.Format(TFor(owner, en), args);

        private static readonly Dictionary<string, Dictionary<string, string>> _foreign = new Dictionary<string, Dictionary<string, string>>();
        private static string _foreignLang;

        // Same sources and order as this mod's own table, read for another assembly.
        private static Dictionary<string, string> BuildForeignTable(System.Reflection.Assembly owner, string lang)
        {
            var table = new Dictionary<string, string>();
            string name = owner.GetName().Name;
            if (ReadEmbedded(owner, name).TryGetValue(lang, out var shipped))
                foreach (var kv in shipped) table[kv.Key] = kv.Value;
            try
            {
                Overlay(table, Path.Combine(PackDir(name), lang + ".json"));
                Overlay(table, Path.Combine(UserDir(name), lang + ".json"));
            }
            catch (Exception e) { MelonLogger.Warning("[L10n] " + ModName + ": user translations of " + name + " failed: " + e.Message); }
            MelonLogger.Msg("[L10n] " + ModName + ": " + table.Count + " line(s) in " + lang + " for text from " + name);
            return table;
        }

        // At most once a second, and only on the main thread: PlayerPrefs and MelonPreferences are not
        // thread-safe, so other threads keep the language resolved last.
        private static void CheckLanguage()
        {
            if (_mainThread == -1) _mainThread = Thread.CurrentThread.ManagedThreadId;
            if (Thread.CurrentThread.ManagedThreadId != _mainThread) return;
            int now = Environment.TickCount;
            if (_lang != null && now - _nextCheck < 0) return;
            _nextCheck = now + 1000;

            string lang = Detect();
            if (lang == _lang) return;
            bool first = _lang == null;
            _lang = lang;
            _active = null;
            MelonLogger.Msg("[L10n] " + ModName + ": language " + lang + (first ? "" : " (changed)"));
            if (first) return;
            try { Changed?.Invoke(); }
            catch (Exception e) { MelonLogger.Error("[L10n] " + ModName + ": a language-change handler failed: " + e); }
        }

        // Shipped JSON, then the tables registered in code, then translation-mod packs, then the
        // player's own file (the player wins). Also drops the key templates into the UserData
        // folder so translators always have a current list of this mod's strings.
        private static Dictionary<string, string> BuildActiveTable()
        {
            string lang = Language;
            var table = new Dictionary<string, string>();
            if (Embedded().TryGetValue(lang, out var shipped))
                foreach (var kv in shipped) table[kv.Key] = kv.Value;
            if (_tables.TryGetValue(lang, out var builtIn))
                foreach (var kv in builtIn) table[kv.Key] = kv.Value;
            try
            {
                ExportTemplate();
                Overlay(table, Path.Combine(PackDir(), lang + ".json"));   // installed translation mods
                Overlay(table, Path.Combine(UserDir(), lang + ".json"));   // the player's own edits win
            }
            catch (Exception e) { MelonLogger.Warning("[L10n] " + ModName + ": user translations failed: " + e.Message); }
            return table;
        }

        // Every "<anything>.l10n.<code>.json" resource of this mod's own assembly, read once.
        private static Dictionary<string, Dictionary<string, string>> Embedded()
        {
            if (_embedded != null) return _embedded;
            return _embedded = ReadEmbedded(typeof(L10n).Assembly, ModName);
        }

        // Every "<anything>.l10n.<code>.json" resource of one assembly, by language code.
        private static Dictionary<string, Dictionary<string, string>> ReadEmbedded(System.Reflection.Assembly asm, string label)
        {
            var found = new Dictionary<string, Dictionary<string, string>>();
            string[] names;
            try { names = asm.GetManifestResourceNames(); }
            catch (Exception e)
            {
                MelonLogger.Warning("[L10n] " + label + ": could not list embedded translations: " + e.Message);
                return found;
            }
            foreach (string name in names)
            {
                if (!name.EndsWith(EmbeddedSuffix, StringComparison.OrdinalIgnoreCase)) continue;
                int at = name.LastIndexOf(EmbeddedMarker, StringComparison.OrdinalIgnoreCase);
                if (at < 0) continue;
                string code = name.Substring(at + EmbeddedMarker.Length, name.Length - at - EmbeddedMarker.Length - EmbeddedSuffix.Length);
                if (code.Length == 0 || code.StartsWith("_") || code.IndexOf('.') >= 0) continue;
                try
                {
                    using (var s = asm.GetManifestResourceStream(name))
                    using (var r = new StreamReader(s, Encoding.UTF8))
                    {
                        var entries = ParseJsonObject(r.ReadToEnd());
                        if (entries == null)
                        {
                            MelonLogger.Warning("[L10n] " + label + ": ignoring invalid embedded translation " + name);
                            continue;
                        }
                        entries.Remove("_readme");
                        string lang = Normalize(code);
                        if (found.TryGetValue(lang, out var existing))
                            foreach (var kv in entries) existing[kv.Key] = kv.Value;
                        else
                            found[lang] = entries;
                    }
                }
                catch (Exception e) { MelonLogger.Warning("[L10n] " + label + ": embedded translation " + name + " failed: " + e.Message); }
            }
            if (found.Count > 0)
                MelonLogger.Msg("[L10n] " + label + ": shipped languages " + string.Join(", ", new List<string>(found.Keys).ToArray()));
            return found;
        }

        private static void Overlay(Dictionary<string, string> table, string file)
        {
            if (!File.Exists(file)) return;
            var entries = ParseJsonObject(File.ReadAllText(file));
            if (entries == null)
                MelonLogger.Warning("[L10n] ignoring invalid translation file (flat JSON object of \"english\": \"translated\" strings expected): " + file);
            else
                foreach (var kv in entries) table[kv.Key] = kv.Value;
        }

        private static string ModName => typeof(L10n).Assembly.GetName().Name;

        // Translation-mod packs install here (a code-less package shipping Mods/Localization/...).
        private static string PackDir(string name = null) => Path.Combine(
            MelonEnvironment.ModsDirectory, "Localization", name ?? ModName);

        private static string UserDir(string name = null) => Path.Combine(
            MelonEnvironment.UserDataDirectory, "DooDesch", "Localization", name ?? ModName);

        // One _template.<code>.json per language the mod ships (plus "en", whose values are the
        // keys themselves - every key is the English source, so a fresh copy is a valid file
        // as-is). Templates are rewritten every session so they always match the installed mod
        // version; that is exactly why they are templates and not live <code>.json files - a
        // live file would either shadow updated built-in texts or wipe the player's edits.
        // The "_readme" entry is an ordinary unused key that never matches a source string.
        private static bool _templatesWritten;
        private static void ExportTemplate()
        {
            if (_templatesWritten) return;
            var langs = new Dictionary<string, Dictionary<string, string>>();
            foreach (var kv in Embedded()) langs[kv.Key] = new Dictionary<string, string>(kv.Value);
            foreach (var kv in _tables)
            {
                if (!langs.TryGetValue(kv.Key, out var t)) langs[kv.Key] = t = new Dictionary<string, string>();
                foreach (var e in kv.Value) t[e.Key] = e.Value;
            }
            if (langs.Count == 0) return;   // no table - no key list to offer
            var keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var t in langs.Values)
                foreach (var k in t.Keys)
                    keys.Add(k);
            if (keys.Count == 0) return;

            Directory.CreateDirectory(UserDir());
            WriteTemplate("en", keys, null);
            foreach (var kv in langs)
                if (kv.Key != "en")
                    WriteTemplate(kv.Key, keys, kv.Value);
            _templatesWritten = true;
        }

        private static void WriteTemplate(string lang, SortedSet<string> keys, Dictionary<string, string> table)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  ").Append(Quote("_readme")).Append(": ").Append(Quote(
                "This file is regenerated on every game start - do not edit it. To change or add a" +
                " translation, copy it to <language code>.json (for example " + lang + ".json), keep only" +
                " the lines you want to change, and translate the VALUES only - the keys are the mod's" +
                " English source strings and must stay unchanged. Keep placeholders like {0}." +
                " Set Language in MelonPreferences.cfg under [DooDesch] to force a language (auto = the game's language)." +
                " To share your translation as an installable mod, see" +
                " https://github.com/DooDesch-Mods/ScheduleOne-L10n/wiki")).Append(",\n");
            foreach (var k in keys)
            {
                string v = table != null && table.TryGetValue(k, out string s) ? s : k;
                sb.Append("  ").Append(Quote(k)).Append(": ").Append(Quote(v)).Append(",\n");
            }
            sb.Length -= 2;   // trailing comma of the last entry
            sb.Append("\n}\n");
            File.WriteAllText(Path.Combine(UserDir(), "_template." + lang + ".json"), sb.ToString(), new UTF8Encoding(false));
        }

        private static string Detect()
        {
            string pref = Preference();
            if (pref.Length > 0 && pref != "auto") return Normalize(pref);

            string game = GameLanguage();
            if (game != null) return game;

            switch (Application.systemLanguage)
            {
                case SystemLanguage.German: return "de";
                case SystemLanguage.French: return "fr";
                case SystemLanguage.Spanish: return "es";
                case SystemLanguage.Italian: return "it";
                case SystemLanguage.Portuguese: return "pt";
                case SystemLanguage.Polish: return "pl";
                case SystemLanguage.Russian: return "ru";
                case SystemLanguage.Turkish: return "tr";
                case SystemLanguage.Japanese: return "ja";
                case SystemLanguage.Korean: return "ko";
                case SystemLanguage.Chinese:
                case SystemLanguage.ChineseSimplified:
                case SystemLanguage.ChineseTraditional: return "zh";
                default: return "en";
            }
        }

        private static string Preference()
        {
            if (_pref == null && !_prefTried)
            {
                _prefTried = true;
                try
                {
                    var cat = MelonPreferences.CreateCategory("DooDesch", "DooDesch Mods");
                    _pref = cat.GetEntry<string>("Language")
                            ?? cat.CreateEntry("Language", "auto", "Language",
                                "Language for all DooDesch mods: auto (= the game's language, else the OS language), en, de, ...");
                }
                catch (Exception e) { MelonLogger.Warning("[L10n] " + ModName + ": Language preference unavailable, using auto: " + e.Message); }
            }
            return (_pref?.Value ?? "auto").Trim().ToLowerInvariant();
        }

        // The game's Settings > Language, or null when the game has no such setting (0.4.7 and older)
        // or the player never picked one (the game then follows the Steam language).
        private static string GameLanguage()
        {
            if (_gameHasLanguages == null)
            {
                try { _gameHasLanguages = Type.GetType(GameLocalizationType, false) != null; }
                catch (Exception e)
                {
                    _gameHasLanguages = false;
                    MelonLogger.Warning("[L10n] " + ModName + ": game localization lookup failed: " + e.Message);
                }
                MelonLogger.Msg("[L10n] " + ModName + ": game language setting " +
                                (_gameHasLanguages == true ? "found" : "not in this game version, using the OS language"));
            }
            if (_gameHasLanguages != true) return null;
            string code;
            try { code = PlayerPrefs.GetString("Locale", ""); }
            catch (Exception e)
            {
                // PlayerPrefs is main-thread only; a first lookup from another thread uses the OS language.
                MelonLogger.Warning("[L10n] " + ModName + ": game language unreadable here, using the OS language: " + e.Message);
                return null;
            }
            return string.IsNullOrEmpty(code) ? null : Normalize(code);
        }

        private static string Normalize(string code)
        {
            if (string.IsNullOrEmpty(code)) return "en";
            int dash = code.IndexOfAny(new[] { '-', '_' });
            return (dash > 0 ? code.Substring(0, dash) : code).Trim().ToLowerInvariant();
        }

        // --- tiny flat-JSON reader/writer -------------------------------------------------
        // Translation files are a single JSON object whose keys and values are strings. A
        // hand-rolled parser keeps this dependency-free and identical on the IL2CPP (net6)
        // and Mono (netstandard2.1) backends. Tolerates a UTF-8 BOM and a trailing comma;
        // anything else non-standard makes the file be ignored with a console warning.

        private static Dictionary<string, string> ParseJsonObject(string json)
        {
            if (json == null) return null;
            int i = 0;
            var result = new Dictionary<string, string>();
            SkipWs(json, ref i);
            if (i >= json.Length || json[i] != '{') return null;
            i++;
            SkipWs(json, ref i);
            if (i < json.Length && json[i] == '}') return result;
            while (true)
            {
                string key = ParseString(json, ref i);
                if (key == null) return null;
                SkipWs(json, ref i);
                if (i >= json.Length || json[i] != ':') return null;
                i++;
                SkipWs(json, ref i);
                string val = ParseString(json, ref i);
                if (val == null) return null;
                result[key] = val;
                SkipWs(json, ref i);
                if (i >= json.Length) return null;
                if (json[i] == ',')
                {
                    i++;
                    SkipWs(json, ref i);
                    if (i < json.Length && json[i] == '}') return result;   // trailing comma
                    continue;
                }
                return json[i] == '}' ? result : null;
            }
        }

        private static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == '﻿')) i++;
        }

        private static string ParseString(string s, ref int i)
        {
            SkipWs(s, ref i);
            if (i >= s.Length || s[i] != '"') return null;
            i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) return null;
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) return null;
                        try { sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); } catch { return null; }
                        i += 4;
                        break;
                    default: return null;
                }
            }
            return null;   // unterminated string
        }

        private static string Quote(string s)
        {
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
