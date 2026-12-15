using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace ShRePlay
{
    /// <summary>
    /// Decides which folder a clip goes to: the game shown on the recorded monitor, or "Desktop".
    /// </summary>
    internal static class GameDetector
    {
        public const string DesktopFolder = "Desktop";

        // Programs that are never games (browsers, messengers, launchers, players, editors, system).
        static readonly HashSet<string> NonGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "browser", "vivaldi", "iexplore",
            "arc", "zen", "yandex", "discord", "discordptb", "discordcanary", "telegram", "ayugram", "whatsapp", "viber",
            "skype", "teams", "ms-teams", "zoom", "slack", "signal", "spotify", "steam", "steamwebhelper",
            "epicgameslauncher", "eadesktop", "origin", "upc", "ubisoftconnect", "battle.net", "galaxyclient",
            "riotclientservices", "riotclientux", "playnite.desktopapp", "obs64", "obs32", "vlc", "mpc-hc64", "mpc-hc",
            "mpc-be64", "potplayermini64", "potplayermini", "wmplayer", "mpv", "code", "devenv", "notepad", "notepad++",
            "windowsterminal", "cmd", "powershell", "pwsh", "conhost", "taskmgr", "systemsettings", "applicationframehost",
            "photoshop", "afterfx", "adobe premiere pro", "premiere pro", "resolve", "capcut", "blender", "figma",
            "notion", "obsidian", "winrar", "7zfm", "reclip", "shreplay", "ffmpeg", "searchhost", "startmenuexperiencehost",
            "shellexperiencehost", "textinputhost", "lockapp", "nvidia app", "nvidia overlay", "nvcontainer",
            "gamebar", "msiafterburner", "rtss", "acrobat", "acrord32", "winword", "excel", "powerpnt", "outlook",
            "onenote", "mspaint", "photos", "microsoft.photos", "video.ui", "snippingtool", "screenclippinghost",
            "sharex", "qbittorrent", "utorrent", "rufus", "regedit", "mmc", "control",
        };

        // Overlay / shell windows that should be looked through, not treated as "what's on screen".
        static readonly HashSet<string> SeeThrough = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "nvidia overlay", "nvcontainer", "gamebar", "gamebarftserver", "xboxgamebarwidgets", "searchhost",
            "shellexperiencehost", "startmenuexperiencehost", "textinputhost", "rtss", "reclip", "shreplay",
        };

        static readonly HashSet<string> SeeThroughClasses = new HashSet<string>(StringComparer.Ordinal)
        {
            "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman", "WorkerW", "NotifyIconOverflowWindow",
            "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "TopLevelWindowForOverflowXamlIsland",
        };

        // Folders game launchers install into: the next path component is the game's name.
        static readonly string[] LibraryMarkers =
        {
            @"\steamapps\common\", @"\epic games\", @"\gog galaxy\games\", @"\gog games\", @"\xboxgames\",
            @"\riot games\", @"\ubisoft game launcher\games\", @"\ea games\", @"\electronic arts\", @"\rockstar games\",
            @"\battlestate games\", @"\wargaming.net\", @"\games\",
        };

        static HashSet<string> knownGameExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static DateTime knownGameExesLoaded = DateTime.MinValue;

        public static string FolderFor(Rectangle monitor)
        {
            try
            {
                RefreshKnownGames();
                uint myPid = (uint)Process.GetCurrentProcess().Id;
                long monArea = (long)monitor.Width * monitor.Height;
                string result = null;

                Native.EnumWindows((h, l) =>
                {
                    try { return Inspect(h, myPid, monitor, monArea, ref result); }
                    catch (Exception ex) { Log.Error("window inspect", ex); return true; }
                }, IntPtr.Zero);

                return string.IsNullOrEmpty(result) ? DesktopFolder : result;
            }
            catch (Exception ex)
            {
                Log.Error("game detection", ex);
                return DesktopFolder;
            }
        }

        /// <summary>Looks at one top-level window (top of the Z-order first). Returns false to stop.</summary>
        static bool Inspect(IntPtr h, uint myPid, Rectangle monitor, long monArea, ref string result)
        {
                    if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
                    int cloaked;
                    if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) return true;
                    long ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
                    if ((ex & (Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE)) != 0) return true;
                    var cls = new StringBuilder(256);
                    Native.GetClassName(h, cls, cls.Capacity);
                    if (SeeThroughClasses.Contains(cls.ToString())) return true;

                    uint pid;
                    Native.GetWindowThreadProcessId(h, out pid);
                    if (pid == myPid) return true;

                    Native.RECT r;
                    if (!Native.GetWindowRect(h, out r)) return true;
                    var wr = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                    var inter = Rectangle.Intersect(wr, monitor);
                    if (inter.Width <= 0 || inter.Height <= 0) return true;
                    double coverage = (double)inter.Width * inter.Height / monArea;
                    if (coverage < 0.10) return true;           // tiny windows don't count

                    string path = Native.ProcessPath(pid);
                    string proc = path != null ? Path.GetFileNameWithoutExtension(path) : SafeProcessName(pid);
                    if (proc != null && SeeThrough.Contains(proc)) return true;

                    string title = WindowTitle(h);
                    if (IsGame(path, proc, h, wr, monitor))
                    {
                        result = GameName(path, proc, title);
                        return false;                           // found the game
                    }
                    if (coverage >= 0.60)
                    {
                        result = DesktopFolder;                 // a big non-game window hides everything below it
                        return false;
                    }
                    return true;                                // small non-game window, look underneath
        }

        static bool IsGame(string path, string proc, IntPtr hwnd, Rectangle wr, Rectangle monitor)
        {
            if (proc != null && NonGames.Contains(proc)) return false;
            if (path != null)
            {
                string lower = path.ToLowerInvariant();
                if (knownGameExes.Contains(lower)) return true;               // Windows Game Bar knows it is a game
                if (LibraryFolderName(path) != null) return true;              // installed by a game launcher
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant();
                if (win.Length > 0 && lower.StartsWith(win + "\\")) return false;
            }
            long style = Native.GetWindowLongPtr(hwnd, Native.GWL_STYLE).ToInt64();
            bool noCaption = (style & Native.WS_CAPTION) != Native.WS_CAPTION;
            bool coversMonitor = wr.Left <= monitor.Left && wr.Top <= monitor.Top && wr.Right >= monitor.Right && wr.Bottom >= monitor.Bottom;
            if (coversMonitor && noCaption) return true;                       // fullscreen / borderless window
            if (path == null && coversMonitor) return true;                    // protected (anti-cheat) fullscreen process
            return false;
        }

        internal static string LibraryFolderName(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string lower = path.ToLowerInvariant();
            foreach (string marker in LibraryMarkers)
            {
                int i = lower.IndexOf(marker, StringComparison.Ordinal);
                if (i < 0) continue;
                int start = i + marker.Length;
                int end = path.IndexOf('\\', start);
                if (end <= start) continue;                                    // exe directly in the library folder
                string name = path.Substring(start, end - start).Trim();
                if (name.Length > 0) return name;
            }
            return null;
        }

        /// <summary>Steam installs "Dota 2" into "dota 2 beta": read the real name from the library's appmanifest.</summary>
        internal static string SteamName(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            const string marker = @"\steamapps\common\";
            int i = path.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            string installDir = LibraryFolderName(path);
            if (string.IsNullOrEmpty(installDir)) return null;
            string steamapps = path.Substring(0, i + @"\steamapps".Length);
            try
            {
                foreach (string acf in Directory.GetFiles(steamapps, "appmanifest_*.acf"))
                {
                    string text = File.ReadAllText(acf);
                    if (string.Equals(AcfValue(text, "installdir"), installDir, StringComparison.OrdinalIgnoreCase))
                    {
                        string name = AcfValue(text, "name");
                        if (!string.IsNullOrWhiteSpace(name)) return name;
                    }
                }
            }
            catch { }
            return null;
        }

        internal static string AcfValue(string acf, string key)
        {
            // lines look like:   "installdir"		"dota 2 beta"
            string needle = "\"" + key + "\"";
            int k = acf.IndexOf(needle, StringComparison.OrdinalIgnoreCase);
            if (k < 0) return null;
            int a = acf.IndexOf('"', k + needle.Length);
            if (a < 0) return null;
            int b = acf.IndexOf('"', a + 1);
            return b > a ? acf.Substring(a + 1, b - a - 1) : null;
        }

        internal static string GameName(string path, string proc, string title)
        {
            string name = SteamName(path);
            if (string.IsNullOrWhiteSpace(name)) name = LibraryFolderName(path);
            if (string.IsNullOrWhiteSpace(name)) name = title;
            if (string.IsNullOrWhiteSpace(name) && path != null)
            {
                try
                {
                    var vi = FileVersionInfo.GetVersionInfo(path);
                    name = !string.IsNullOrWhiteSpace(vi.ProductName) ? vi.ProductName : vi.FileDescription;
                }
                catch { }
            }
            if (string.IsNullOrWhiteSpace(name)) name = proc;
            name = Sanitize(name);
            return string.IsNullOrEmpty(name) ? DesktopFolder : name;
        }

        internal static string Sanitize(string name)
        {
            if (name == null) return "";
            var bad = new HashSet<char>(Path.GetInvalidFileNameChars());
            foreach (char c in "<>:\"/\\|?*") bad.Add(c);           // Windows rules on any platform
            var sb = new StringBuilder();
            foreach (char c in name)
            {
                if (bad.Contains(c) || char.IsControl(c)) continue;
                if (char.IsWhiteSpace(c)) { if (sb.Length > 0 && sb[sb.Length - 1] != ' ') sb.Append(' '); continue; }
                sb.Append(c);
            }
            string s = sb.ToString().Trim().TrimEnd('.', ' ');
            if (s.Length > 80) s = s.Substring(0, 80).TrimEnd('.', ' ');
            string upper = s.ToUpperInvariant();
            string[] reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "LPT1", "LPT2", "LPT3" };
            if (Array.IndexOf(reserved, upper) >= 0) s += "_";
            return s;
        }

        static string WindowTitle(IntPtr h)
        {
            var sb = new StringBuilder(256);
            Native.GetWindowText(h, sb, sb.Capacity);
            return sb.ToString().Trim();
        }

        static string SafeProcessName(uint pid)
        {
            try { using (var p = Process.GetProcessById((int)pid)) return p.ProcessName; }
            catch { return null; }
        }

        static void RefreshKnownGames()
        {
            if ((DateTime.UtcNow - knownGameExesLoaded).TotalSeconds < 60) return;
            knownGameExesLoaded = DateTime.UtcNow;
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var root = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                {
                    if (root != null)
                        foreach (string sub in root.GetSubKeyNames())
                            using (var k = root.OpenSubKey(sub))
                            {
                                var exe = k != null ? k.GetValue("MatchedExeFullPath") as string : null;
                                if (!string.IsNullOrEmpty(exe)) set.Add(exe.ToLowerInvariant());
                            }
                }
            }
            catch (Exception ex) { Log.Error("GameConfigStore", ex); }
            knownGameExes = set;
        }
    }
}
