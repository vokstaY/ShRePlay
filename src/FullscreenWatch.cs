using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace ShRePlay
{
    /// <summary>
    /// Watches games in exclusive fullscreen on the recorded monitor. Windows has a bug there: while Windows Graphics
    /// Capture runs, it does not draw the mouse pointer over a game in TRUE exclusive mode (OpenGL games, or Direct3D
    /// with "Disable fullscreen optimizations" ticked). The pointer is gone on the screen, OBS and Discord do the same,
    /// and turning cursor capture off changes nothing (microsoft/Windows.UI.Composition-Win32-Samples issue 128).
    /// Windows does not tell true exclusive mode from "fullscreen optimizations": SHQueryUserNotificationState says
    /// "D3D fullscreen" for both, and CS2 in "Fullscreen" (pointer fine) looks just like Geometry Dash (pointer gone).
    /// So the notice in the ShRePlay window comes only where the cause is certain and fixable: the game's exe has
    /// "Disable fullscreen optimizations" ticked. Every fullscreen game still gets a line in the log.
    /// Desktop duplication does not hide the pointer, so nothing is said while ddagrab captures.
    /// </summary>
    internal sealed class FullscreenWatch
    {
        // SHQueryUserNotificationState
        const int QUNS_BUSY = 2;                    // a fullscreen window that is not exclusive D3D (borderless game, F11 browser)
        const int QUNS_RUNNING_D3D_FULL_SCREEN = 3; // a Direct3D game in exclusive fullscreen

        [DllImport("shell32.dll")]
        static extern int SHQueryUserNotificationState(out int state);     // Windows Vista+

        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        const uint MONITOR_DEFAULTTONULL = 0;

        const string LayersKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

        /// <summary>
        /// File name (cs2.exe) of the game last seen in exclusive fullscreen on the recorded monitor, with "Disable
        /// fullscreen optimizations" ticked, while Windows Graphics Capture was running; or null. Cleared once that game
        /// is in front there without the tick (unticked, game restarted) or has been there for a while without
        /// exclusive fullscreen (switched to borderless): then the pointer is back.
        /// </summary>
        public string Game { get; private set; }

        /// <summary>Full path of <see cref="Game"/>, for showing it in Explorer.</summary>
        public string GamePath { get; private set; }

        /// <summary>How long the game has to be in front without exclusive fullscreen before the notice goes:
        /// Alt+Tab passes through that state for a second on its way back into the game.</summary>
        internal static readonly TimeSpan AwayBeforeClear = TimeSpan.FromSeconds(10);

        int lastState = -1;
        IntPtr lastFront = IntPtr.Zero;
        long lastMonitor;
        bool lastWgc;
        // what the last change showed: is the window in front on the recorded monitor, its file, exclusive fullscreen,
        // "Disable fullscreen optimizations" ticked for it
        bool frontOnMonitor, frontExclusive, frontFsoOff;
        string frontName;
        DateTime awaySince = DateTime.MinValue;

        /// <summary>Called every second. True when <see cref="Game"/> changed (the settings window shows it).</summary>
        public bool Check(MonitorInfo monitor, bool wgc)
        {
            int state;
            try { if (SHQueryUserNotificationState(out state) != 0) return false; }
            catch (Exception) { return false; }     // not there (never on Windows 10+), nothing to watch
            IntPtr front = Native.GetForegroundWindow();
            long mon = monitor != null ? monitor.Handle : 0;
            if (state != lastState || front != lastFront || mon != lastMonitor || wgc != lastWgc)
            {
                bool stateChanged = state != lastState;
                int wasState = lastState;
                lastState = state;
                lastFront = front;
                lastMonitor = mon;
                lastWgc = wgc;

                bool onMonitor = front != IntPtr.Zero && mon != 0 && MonitorFromWindow(front, MONITOR_DEFAULTTONULL).ToInt64() == mon;
                string path = null;
                if (front != IntPtr.Zero)
                {
                    uint pid;
                    Native.GetWindowThreadProcessId(front, out pid);
                    if (pid != 0) path = Native.ProcessPath(pid);
                }
                string name = path != null ? Path.GetFileName(path) : null;
                bool exclusive = state == QUNS_RUNNING_D3D_FULL_SCREEN && onMonitor;
                bool fsoOff = exclusive && path != null && FullscreenOptimizationsOff(path);

                // in the log every time a fullscreen game comes or goes (a line or two per game, not per second): what
                // Windows reports for it tells later whether the pointer problem could have been there
                if (stateChanged && (IsFullscreen(state) || IsFullscreen(wasState)))
                    Log.Info("fullscreen: " + Describe(state) + ", in front " + (name ?? "?")
                             + (onMonitor ? " on the recorded monitor" : " on another monitor")
                             + (fsoOff ? ", fullscreen optimizations disabled for it" : "")
                             + (fsoOff && wgc ? " (Windows hides the mouse pointer over it while capturing)" : ""));

                SetFront(onMonitor, exclusive, fsoOff, name);
                if (exclusive && fsoOff && wgc && name != null) return Seen(name, path);
            }
            return Update(DateTime.UtcNow);
        }

        /// <summary>A game in exclusive fullscreen with "Disable fullscreen optimizations" ticked, on the recorded
        /// monitor while Windows Graphics Capture runs: the notice.</summary>
        internal bool Seen(string name, string path)
        {
            awaySince = DateTime.MinValue;
            if (name == Game) return false;
            Game = name;
            GamePath = path;
            return true;
        }

        /// <summary>What the window in front is now (tests call it instead of <see cref="Check"/>).</summary>
        internal void SetFront(bool onMonitor, bool exclusive, bool fsoOff, string name)
        {
            frontOnMonitor = onMonitor;
            frontExclusive = exclusive;
            frontFsoOff = fsoOff;
            frontName = name;
        }

        /// <summary>
        /// The notice goes once the game is in front on the recorded monitor without the tick (unticked and restarted:
        /// at once) or has been there without exclusive fullscreen for <see cref="AwayBeforeClear"/> (switched to
        /// borderless or windowed). Another window in front (Alt+Tab to the desktop) keeps it: the game will be
        /// exclusive again when it is back.
        /// </summary>
        internal bool Update(DateTime now)
        {
            if (Game == null) return false;
            bool gameInFront = frontOnMonitor && string.Equals(frontName, Game, StringComparison.OrdinalIgnoreCase);
            if (gameInFront && frontExclusive && !frontFsoOff)
            {
                Log.Info("fullscreen: " + Game + " runs without \"Disable fullscreen optimizations\" now");
                return Clear();
            }
            bool away = gameInFront && !frontExclusive;
            if (!away) { awaySince = DateTime.MinValue; return false; }
            if (awaySince == DateTime.MinValue) { awaySince = now; return false; }
            if (now - awaySince < AwayBeforeClear) return false;
            Log.Info("fullscreen: " + Game + " has been in front without exclusive fullscreen for " + (int)AwayBeforeClear.TotalSeconds + " s");
            return Clear();
        }

        bool Clear()
        {
            Game = GamePath = null;
            awaySince = DateTime.MinValue;
            return true;
        }

        static bool IsFullscreen(int state) { return state == QUNS_BUSY || state == QUNS_RUNNING_D3D_FULL_SCREEN; }

        static string Describe(int state)
        {
            switch (state)
            {
                case QUNS_RUNNING_D3D_FULL_SCREEN: return "exclusive (Direct3D)";
                case QUNS_BUSY: return "fullscreen window, not exclusive";
                default: return "none (state " + state + ")";
            }
        }

        /// <summary>
        /// A fullscreen program (exclusive, "fullscreen optimizations" or a fullscreen window) is in front on this
        /// monitor. When the monitor's resolution changes at such a moment, the game did it (CS2 "Fullscreen" 4:3),
        /// not the user in the display settings.
        /// </summary>
        public static bool FullscreenInFront(MonitorInfo monitor)
        {
            if (monitor == null || monitor.Handle == 0) return false;
            int state;
            try
            {
                if (SHQueryUserNotificationState(out state) != 0) return false;
            }
            catch (Exception) { return false; }
            if (state != QUNS_RUNNING_D3D_FULL_SCREEN && state != QUNS_BUSY) return false;
            IntPtr front = Native.GetForegroundWindow();
            return front != IntPtr.Zero && MonitorFromWindow(front, MONITOR_DEFAULTTONULL).ToInt64() == monitor.Handle;
        }

        /// <summary>"Disable fullscreen optimizations" in the file's Properties → Compatibility (for this user or all).</summary>
        internal static bool FullscreenOptimizationsOff(string exePath)
        {
            foreach (RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            {
                try
                {
                    using (RegistryKey k = root.OpenSubKey(LayersKey))
                    {
                        string flags = k != null ? k.GetValue(exePath) as string : null;
                        if (flags != null && flags.IndexOf("DISABLEDXMAXIMIZEDWINDOWEDMODE", StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                    }
                }
                catch (Exception ex) { Log.Error("compatibility flags", ex); }
            }
            return false;
        }
    }
}
