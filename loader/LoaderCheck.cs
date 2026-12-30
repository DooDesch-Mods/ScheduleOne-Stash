#nullable disable
using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using MelonLoader;

// Reading any attribute of an assembly creates all of them, and MelonLoader reads MelonInfo before it creates the
// mod. So this one line runs the check in every mod that compiles this file, with no call in the mod's own code.
[assembly: MelonLoaderCheck.LoaderCheck]

namespace MelonLoaderCheck
{
    /// <summary>
    /// Tells the player that their MelonLoader is too old: one red block in the console and one Windows window with a
    /// button to the download page. Shown once per game start, no matter how many mods carry this file. The mods keep
    /// loading. On a MelonLoader that is new enough it does nothing and logs nothing.
    /// Any mod can use it: compile this one file into the mod, nothing else is needed.
    /// </summary>
    [AttributeUsage(AttributeTargets.Assembly)]
    internal sealed class LoaderCheckAttribute : Attribute
    {
        public LoaderCheckAttribute() => LoaderCheck.Run();
    }

    internal static class LoaderCheck
    {
        /// <summary>The oldest MelonLoader a mod supports when it names no minimum of its own.</summary>
        private static readonly Version DefaultMinimum = new Version(0, 7, 3);

        // [assembly: AssemblyMetadata("MelonLoaderCheck.Minimum", "0.7.5")] raises it for one mod.
        private const string MinimumKey = "MelonLoaderCheck.Minimum";

        /// <summary>The oldest MelonLoader this mod supports.</summary>
        private static Version Minimum = DefaultMinimum;

        /// <summary>The installer that MelonLoader's own README links.</summary>
        private const string DownloadPage = "https://github.com/LavaGang/MelonLoader.Installer/releases/latest";

        // Every mod has its own copy of this class, so "already shown" lives in the process, not in a static field.
        private const string ShownKey = "MelonLoaderCheck.Shown";

        private const uint YesNo = 0x00000004;
        private const uint IconWarning = 0x00000030;
        private const uint SetForeground = 0x00010000;
        private const uint TopMost = 0x00040000;
        private const int IdYes = 6;

        private static bool _ran;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);

        [DllImport("kernel32.dll")]
        private static extern ushort GetUserDefaultUILanguage();

        /// <summary>Never throws: an exception here would keep MelonLoader from reading the mod's MelonInfo.</summary>
        internal static void Run()
        {
            if (_ran) return;
            _ran = true;
            try
            {
                Minimum = ReadMinimum();
                Version found = typeof(MelonMod).Assembly.GetName().Version;
                if (found == null || found >= Minimum) return;
                if (AppDomain.CurrentDomain.GetData(ShownKey) != null) return;
                AppDomain.CurrentDomain.SetData(ShownKey, "1");

                string have = found.ToString(3);
                PrintBlock(have);
                ShowWindow(have);
            }
            catch (Exception e)
            {
                MelonLogger.Error("[LoaderCheck] the MelonLoader version check failed: " + e);
            }
        }

        private static Version ReadMinimum()
        {
            foreach (AssemblyMetadataAttribute entry in typeof(LoaderCheck).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
                if (entry.Key == MinimumKey && Version.TryParse(entry.Value, out Version own))
                    return own;
            return DefaultMinimum;
        }

        private static void PrintBlock(string have)
        {
            string[] lines =
            {
                "",
                "YOUR MELONLOADER IS TOO OLD",
                "",
                "You have " + have + ". Your installed mods need " + Minimum + " or newer.",
                "They may not load or not work until you update.",
                "",
                "1. Close the game.",
                "2. Update MelonLoader. Your mods stay where they are.",
                "   With a mod manager, update MelonLoader there.",
                "",
                DownloadPage,
                "",
            };
            const int width = 78;
            string bar = new string('#', width);
            MelonLogger.Msg(ConsoleColor.Red, bar);
            MelonLogger.Msg(ConsoleColor.Red, bar);
            foreach (string line in lines)
                MelonLogger.Msg(ConsoleColor.Red, "##  " + line.PadRight(width - 8) + "  ##");
            MelonLogger.Msg(ConsoleColor.Red, bar);
            MelonLogger.Msg(ConsoleColor.Red, bar);
        }

        // On its own thread, so a window that ends up behind a fullscreen game never holds the game up.
        private static void ShowWindow(string have)
        {
            string commandLine = Environment.CommandLine;
            if (commandLine.IndexOf("-batchmode", StringComparison.OrdinalIgnoreCase) >= 0 ||
                commandLine.IndexOf("-nographics", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                MelonLogger.Msg("[LoaderCheck] no window: the game runs without a screen.");
                return;
            }

            var thread = new Thread(() =>
            {
                try
                {
                    Text(out string title, out string body);
                    int answer = MessageBoxW(IntPtr.Zero, string.Format(body, have, Minimum), title,
                                             YesNo | IconWarning | SetForeground | TopMost);
                    if (answer == 0)
                    {
                        MelonLogger.Warning("[LoaderCheck] the update window could not be shown (error " + Marshal.GetLastWin32Error() + ").");
                        return;
                    }
                    MelonLogger.Msg("[LoaderCheck] update window answered: " + (answer == IdYes ? "open the download page" : "not now"));
                    if (answer == IdYes)
                        Process.Start(new ProcessStartInfo(DownloadPage) { UseShellExecute = true });
                }
                catch (Exception e)
                {
                    MelonLogger.Warning("[LoaderCheck] the update window failed: " + e.Message);
                }
            });
            thread.IsBackground = true;
            thread.Name = "MelonLoaderCheck";
            thread.Start();
        }

        // The Windows language: this runs before the game's language setting can be read, and MelonLoader
        // sets .NET to the invariant culture. {0} = installed version, {1} = minimum. Windows labels the buttons.
        private static void Text(out string title, out string body)
        {
            switch (GetUserDefaultUILanguage() & 0x3FF)
            {
                case 0x07:
                    title = "MelonLoader ist zu alt";
                    body = "Du hast MelonLoader {0}. Deine installierten Mods brauchen {1} oder neuer und laden sonst vielleicht nicht.\n\n" +
                           "1. Schließ das Spiel.\n2. Aktualisiere MelonLoader. Deine Mods bleiben, wo sie sind.\n" +
                           "Mit einem Mod-Manager aktualisierst du MelonLoader dort.\n\nDownload-Seite jetzt öffnen?";
                    return;
                case 0x0C:
                    title = "MelonLoader est trop ancien";
                    body = "Tu as MelonLoader {0}. Tes mods installés ont besoin de la version {1} ou plus récente, sinon ils risquent de ne pas se charger.\n\n" +
                           "1. Ferme le jeu.\n2. Mets MelonLoader à jour. Tes mods restent en place.\n" +
                           "Avec un gestionnaire de mods, mets MelonLoader à jour dedans.\n\nOuvrir la page de téléchargement ?";
                    return;
                case 0x0A:
                    title = "MelonLoader es demasiado antiguo";
                    body = "Tienes MelonLoader {0}. Tus mods instalados necesitan la versión {1} o posterior; si no, puede que no carguen.\n\n" +
                           "1. Cierra el juego.\n2. Actualiza MelonLoader. Tus mods se quedan donde están.\n" +
                           "Con un gestor de mods, actualiza MelonLoader desde ahí.\n\n¿Abrir la página de descarga?";
                    return;
                case 0x10:
                    title = "MelonLoader è troppo vecchio";
                    body = "Hai MelonLoader {0}. Le tue mod installate richiedono la versione {1} o successiva, altrimenti potrebbero non caricarsi.\n\n" +
                           "1. Chiudi il gioco.\n2. Aggiorna MelonLoader. Le tue mod restano dove sono.\n" +
                           "Con un mod manager, aggiorna MelonLoader da lì.\n\nAprire la pagina di download?";
                    return;
                case 0x16:
                    title = "O MelonLoader está desatualizado";
                    body = "Você tem o MelonLoader {0}. Seus mods instalados precisam da versão {1} ou mais recente, senão podem não carregar.\n\n" +
                           "1. Feche o jogo.\n2. Atualize o MelonLoader. Seus mods ficam onde estão.\n" +
                           "Com um gerenciador de mods, atualize o MelonLoader por ele.\n\nAbrir a página de download?";
                    return;
                case 0x11:
                    title = "MelonLoader が古すぎます";
                    body = "現在の MelonLoader は {0} です。インストール済みの Mod には {1} 以降が必要で、このままでは読み込まれないことがあります。\n\n" +
                           "1. ゲームを終了します。\n2. MelonLoader を更新します。Mod はそのままで大丈夫です。\n" +
                           "Mod マネージャーを使っている場合は、そこで MelonLoader を更新してください。\n\nダウンロードページを開きますか？";
                    return;
                case 0x04:
                    title = "MelonLoader 版本过旧";
                    body = "你的 MelonLoader 版本是 {0}。已安装的模组需要 {1} 或更高版本，否则可能无法加载。\n\n" +
                           "1. 关闭游戏。\n2. 更新 MelonLoader。你的模组保持原位即可。\n" +
                           "如果使用模组管理器，请在其中更新 MelonLoader。\n\n现在打开下载页面吗？";
                    return;
                default:
                    title = "MelonLoader is too old";
                    body = "You have MelonLoader {0}. Your installed mods need {1} or newer and may not load without it.\n\n" +
                           "1. Close the game.\n2. Update MelonLoader. Your mods stay where they are.\n" +
                           "With a mod manager, update MelonLoader there.\n\nOpen the download page now?";
                    return;
            }
        }
    }
}
