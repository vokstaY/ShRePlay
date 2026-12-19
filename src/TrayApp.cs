using System.Collections.Generic;
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ShRePlay
{
    internal sealed class TrayApp : ApplicationContext
    {
        static Icon appIcon;
        public static Icon AppIcon
        {
            get
            {
                if (appIcon == null)
                {
                    try
                    {
                        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ShRePlay.app.ico"))
                            appIcon = s != null ? new Icon(s) : SystemIcons.Application;
                    }
                    catch { appIcon = SystemIcons.Application; }
                }
                return appIcon;
            }
        }

        readonly NotifyIcon tray;
        readonly ToolStripMenuItem saveItem;
        readonly HotkeyWindow hotkey = new HotkeyWindow();
        readonly Toast toast = new Toast();
        readonly IdleWatch idle = new IdleWatch();     // "Pause when idle": is anyone at the computer
        readonly FullscreenWatch fullscreen = new FullscreenWatch();   // a game in exclusive fullscreen: Windows hides the pointer
        readonly SynchronizationContext ui;
        readonly System.Windows.Forms.Timer displayDebounce = new System.Windows.Forms.Timer { Interval = 2500 };
        readonly System.Windows.Forms.Timer stateTimer = new System.Windows.Forms.Timer { Interval = 2000 };
        readonly ToolStripMenuItem openItem, settingsItem, exitItem, recordItem, pauseItem, reportItem, aboutItem;
        Icon trayIcon, trayRecIcon, trayPauseIcon;
        bool recordOk, pauseOk, showOk;
        Settings settings;
        SettingsForm settingsForm;
        ReportForm reportForm;
        AboutForm aboutForm;
        bool hotkeyOk;
        bool exiting;

        public Recorder Recorder { get; private set; }
        public Settings CurrentSettings { get { return settings; } }

        /// <summary>A game was in exclusive fullscreen on the recorded monitor while Windows Graphics Capture ran.</summary>
        public FullscreenWatch Fullscreen { get { return fullscreen; } }

        public TrayApp(bool startInTray)
        {
            bool firstRun = !File.Exists(Settings.FilePath) && !File.Exists(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReClip", "settings.ini"));
            // The Store version cannot pass "--tray" from its startup task: it always starts in the tray,
            // except on the very first run.
            if (Native.IsPackaged) startInTray = !firstRun;
            IntPtr h = toast.Handle;                       // creates the UI thread's synchronization context
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

            settings = Settings.Load();
            if (string.IsNullOrEmpty(settings.Language))
            {
                // First start: pick the language.
                string pre = L.SystemDefault();
                using (var pick = new LanguageForm(pre))
                {
                    pick.ShowDialog();
                    settings.Language = pick.Chosen ?? pre;
                }
            }
            L.Set(settings.Language);
            if (!settings.GpuNoticeHidden)
            {
                // which graphics cards work; shown on every start until "don't show again" is ticked
                using (var notice = new GpuNoticeForm(Monitors.Gpus()))
                {
                    notice.ShowDialog();
                    if (notice.DontShowAgain) settings.GpuNoticeHidden = true;
                }
            }
            if (!settings.LoadedFromFile)
            {
                // First start: record what the main monitor can do.
                var primary = Screen.PrimaryScreen;
                settings.Resolution = primary != null && primary.Bounds.Height < 1440 ? 1080 : 1440;
            }
            settings.Save();

            // the capture program: FFmpeg, named so it is recognizable in Task Manager (older folders: ffmpeg.exe)
            string appDir = Path.GetDirectoryName(Application.ExecutablePath) ?? "";
            string ffmpeg = Path.Combine(appDir, Recorder.CaptureExe);
            string fallback = Path.Combine(appDir, "ffmpeg.exe");
            if (!File.Exists(ffmpeg)) { ffmpeg = fallback; fallback = null; }
            else if (!File.Exists(fallback)) fallback = null;
            if (!File.Exists(ffmpeg))
            {
                MessageBox.Show(L.T("nofmpeg"), "ShRePlay", MessageBoxButtons.OK, MessageBoxIcon.Error);
                CrashGuard.End();
                Environment.Exit(1);
            }
            Autostart.Apply(settings.AutoStart);
            try { Directory.CreateDirectory(settings.EffectiveSaveFolder); } catch (Exception ex) { Log.Error("clips folder", ex); }
            try
            {
                string oldBuffer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReClip", "buffer");
                if (Directory.Exists(oldBuffer)) Directory.Delete(oldBuffer, true);
            }
            catch { }

            saveItem = new ToolStripMenuItem("", null, (s, e) => SaveClip());
            recordItem = new ToolStripMenuItem("", null, (s, e) => ToggleRecording());
            pauseItem = new ToolStripMenuItem("", null, (s, e) => TogglePause()) { Visible = false };
            saveItem.Font = new Font(saveItem.Font, FontStyle.Bold);
            openItem = new ToolStripMenuItem("", null, (s, e) => OpenClips());
            settingsItem = new ToolStripMenuItem("", null, (s, e) => ShowSettings(true));
            reportItem = new ToolStripMenuItem("", null, (s, e) => ShowReport(null));
            aboutItem = new ToolStripMenuItem("", null, (s, e) => ShowAbout());
            exitItem = new ToolStripMenuItem("", null, (s, e) => Exit());
            var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), ShowImageMargin = false };
            menu.Items.Add(saveItem);
            menu.Items.Add(recordItem);
            menu.Items.Add(pauseItem);
            menu.Items.Add(openItem);
            menu.Items.Add(settingsItem);
            menu.Items.Add(reportItem);
            menu.Items.Add(aboutItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            try { trayIcon = new Icon(AppIcon, SystemInformation.SmallIconSize); } catch { trayIcon = AppIcon; }
            trayRecIcon = MakeRecordingIcon(trayIcon, false);
            trayPauseIcon = MakeRecordingIcon(trayIcon, true);
            tray = new NotifyIcon { Icon = trayIcon, Text = "ShRePlay", ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowSettings(); };

            hotkey.Pressed += id =>
            {
                if (id == HotkeyWindow.RecordId) ToggleRecording();
                else if (id == HotkeyWindow.PauseId) TogglePause();
                else if (id == HotkeyWindow.ShowId) ToggleWindow();
                else SaveClip();
            };
            RegisterHotkey();

            try
            {
                List<GpuInfo> gpus = Monitors.Gpus();
                foreach (GpuInfo g in gpus) Log.Info("graphics card: " + g.Name + (g.DriverVersion.Length > 0 ? ", driver " + g.DriverVersion : ""));
                if (GpuPreference.IsHybrid(gpus))
                {
                    GpuPreference.EnsureHighPerformance(ffmpeg);
                    if (fallback != null) GpuPreference.EnsureHighPerformance(fallback);
                    if (Native.IsPackaged)
                    {
                        // Store version: Windows may look the preference up by the app's id instead of the exe path
                        GpuPreference.EnsureHighPerformance(Native.PackageFamilyName + "!ShRePlay");
                        GpuPreference.RemoveStale(ffmpeg);
                        if (fallback != null) GpuPreference.RemoveStale(fallback);
                    }
                }
            }
            catch (Exception ex) { Log.Error("graphics cards", ex); }
            Recorder = new Recorder(ffmpeg) { FallbackPath = fallback };
            Recorder.Notify += (kind, title, details) => ui.Post(_ => ShowToast(kind, title, details), null);
            Recorder.StateChanged += () => ui.Post(_ => OnRecorderState(), null);
            Recorder.IdleMilliseconds = () => idle.IdleMilliseconds;
            idle.Active += what => Recorder.ActivitySeen(what);
            idle.Minutes = settings.IdlePauseMinutes;
            if (Native.IsPackaged)
            {
                // Store version: ask once to capture without the yellow border. Usually answered at once (the user
                // agreed earlier); otherwise capture starts now and restarts without the border after the answer.
                var ask = new Thread(AskBorderless) { IsBackground = true, Name = "ShRePlay capture border" };
                ask.Start();
                borderAnsweredEarly = ask.Join(1500);
            }
            Recorder.Start(settings);

            displayDebounce.Tick += (s, e) =>
            {
                displayDebounce.Stop();
                // Restart only if the recorded monitor really changed (another screen, turned, unplugged, a new desktop
                // resolution). A fullscreen game switching the monitor to its own resolution and back keeps the capture
                // and the buffer: the picture keeps its size (Recorder.FollowDisplayChange).
                MonitorInfo now = Monitors.Pick(Monitors.Enumerate(), settings.MonitorDevice);
                if (!Recorder.FollowDisplayChange(now, FullscreenWatch.FullscreenInFront(now)))
                {
                    Log.Info("recorded monitor changed, restarting capture");
                    Recorder.Start(settings);
                }
            };
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            SystemEvents.SessionEnding += OnSessionEnding;

            stateTimer.Interval = 1000;
            stateTimer.Tick += (s, e) =>
            {
                UpdateTrayText();
                CheckFullscreen();
            };
            stateTimer.Start();

            string taken = TakenHotkey();
            if (taken != null)
                ShowToast(ToastKind.Error, L.F("toast.hotkey", taken), L.T("toast.hotkey.d"));
            else if (Native.IsPackaged && startInTray && Environment.TickCount > 3 * 60 * 1000)
                ShowToast(ToastKind.Success, L.T("tray.hint"), L.F("tray.hint.d", settings.HotkeyText, settings.RecordText));
            if (!startInTray) ShowSettings();

            // the previous run crashed: offer a report (looking into the Windows event log can take a moment)
            var crashCheck = new Thread(() =>
            {
                string crash = CrashGuard.FindPreviousCrash();
                if (crash != null) ui.Post(_ => OfferReport(crash), null);
            }) { IsBackground = true, Name = "ShRePlay crash check" };
            crashCheck.Start();
        }

        // ---------- problem report ----------

        public void ShowReport(string crash)
        {
            if (exiting) return;
            if (reportForm == null || reportForm.IsDisposed)
            {
                reportForm = new ReportForm(this, crash);
                reportForm.FormClosed += (s, e) => reportForm = null;
                reportForm.Show();
            }
            if (reportForm.WindowState == FormWindowState.Minimized) reportForm.WindowState = FormWindowState.Normal;
            reportForm.Activate();
            Native.SetForegroundWindow(reportForm.Handle);
        }

        // ---------- about ----------

        public void ShowAbout()
        {
            if (exiting) return;
            if (aboutForm == null || aboutForm.IsDisposed)
            {
                aboutForm = new AboutForm();
                aboutForm.FormClosed += (s, e) => aboutForm = null;
                aboutForm.Show();
            }
            if (aboutForm.WindowState == FormWindowState.Minimized) aboutForm.WindowState = FormWindowState.Normal;
            aboutForm.Activate();
            Native.SetForegroundWindow(aboutForm.Handle);
        }

        void OfferReport(string crash)
        {
            if (exiting) return;
            Log.Info("offering a problem report about the previous crash");
            var offer = new CrashOfferForm();
            offer.ViewReport += () => ShowReport(crash);
            offer.Show();
            offer.Activate();
        }

        // ---------- capture border (Store version) ----------

        bool borderAnsweredEarly;

        /// <summary>Windows refused to capture without the yellow border (Store version).</summary>
        public bool BorderDenied { get; private set; }

        void AskBorderless()
        {
            int answer = CaptureAccess.RequestBorderless(10 * 60 * 1000);
            Log.Info("capture border: borderless capture " + CaptureAccess.Describe(answer));
            ui.Post(_ => OnBorderAnswer(answer), null);
        }

        void OnBorderAnswer(int answer)
        {
            if (exiting) return;
            if (answer == CaptureAccess.Allowed)
            {
                BorderDenied = false;
                if (!borderAnsweredEarly)
                {
                    Log.Info("capture border: restarting capture without the border");
                    Recorder.Start(settings);
                }
            }
            else if (answer == CaptureAccess.DeniedByUser || answer == CaptureAccess.DeniedBySystem)
            {
                BorderDenied = true;
                ShowToast(ToastKind.Error, L.T("border.denied"), L.T("border.denied.d"));
            }
            OnRecorderState();
        }

        // ---------- hotkey ----------

        void RegisterHotkey()
        {
            RegisterAll(settings);
            UpdateTrayText();
            string taken = TakenHotkey();
            if (taken != null) Log.Info("hotkey " + taken + " is taken by another program");
        }

        void RegisterAll(Settings s)
        {
            hotkeyOk = hotkey.Register(HotkeyWindow.ClipId, s.HotkeyMods, s.HotkeyKey);
            recordOk = hotkey.Register(HotkeyWindow.RecordId, s.RecordMods, s.RecordKey);
            pauseOk = hotkey.Register(HotkeyWindow.PauseId, s.PauseMods, s.PauseKey);
            showOk = hotkey.Register(HotkeyWindow.ShowId, s.ShowMods, s.ShowKey);
        }

        /// <summary>The first hotkey another program already uses, or null.</summary>
        string TakenHotkey()
        {
            Settings s = settings;
            if (!hotkeyOk) return s.HotkeyText;
            if (!recordOk) return s.RecordText;
            if (!pauseOk) return s.PauseText;
            if (!showOk) return Settings.HotkeyFormat(s.ShowMods, s.ShowKey);
            return null;
        }

        /// <summary>A combination that is set for two actions, or null.</summary>
        internal static string DuplicateHotkey(Settings s)
        {
            var keys = new[]
            {
                new[] { s.HotkeyMods, s.HotkeyKey }, new[] { s.RecordMods, s.RecordKey },
                new[] { s.PauseMods, s.PauseKey }, new[] { s.ShowMods, s.ShowKey },
            };
            for (int i = 0; i < keys.Length; i++)
                for (int j = i + 1; j < keys.Length; j++)
                    if (keys[i][1] != 0 && keys[i][0] == keys[j][0] && keys[i][1] == keys[j][1])
                        return Settings.HotkeyFormat(keys[i][0], keys[i][1]);
            return null;
        }

        public void SuspendHotkey() { hotkey.UnregisterAll(); }
        public void ResumeHotkey() { RegisterHotkey(); }

        void SaveClip()
        {
            Recorder.SaveClipAsync();
        }

        void ToggleRecording()
        {
            Recorder.ToggleRecordingAsync();
        }

        void TogglePause()
        {
            Recorder.TogglePauseAsync();
        }

        // buttons in the settings window
        public void QuickClip() { SaveClip(); }
        public void StartRecording() { Recorder.StartRecordingAsync(); }
        public void PauseOrResume() { TogglePause(); }
        public void StopRecording() { Recorder.StopRecordingAsync(); }

        static Icon MakeRecordingIcon(Icon baseIcon, bool paused)
        {
            try
            {
                Size sz = SystemInformation.SmallIconSize;
                using (var bmp = new Bitmap(sz.Width, sz.Height))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        g.DrawIcon(baseIcon, new Rectangle(0, 0, sz.Width, sz.Height));
                        float d = sz.Width * 0.5f;
                        using (var b = new SolidBrush(paused ? Color.FromArgb(240, 190, 50) : Color.FromArgb(229, 57, 53)))
                        using (var p = new Pen(Color.White, Math.Max(1f, sz.Width / 16f)))
                        {
                            g.FillEllipse(b, sz.Width - d - 0.5f, sz.Height - d - 0.5f, d, d);
                            g.DrawEllipse(p, sz.Width - d - 0.5f, sz.Height - d - 0.5f, d, d);
                            if (paused)
                                using (var bars = new SolidBrush(Color.FromArgb(40, 30, 0)))
                                {
                                    float bw = Math.Max(1f, d / 6f), bh = d * 0.45f;
                                    float cx = sz.Width - d / 2f - 0.5f, cy = sz.Height - d / 2f - 0.5f;
                                    g.FillRectangle(bars, cx - bw * 1.5f, cy - bh / 2f, bw, bh);
                                    g.FillRectangle(bars, cx + bw * 0.5f, cy - bh / 2f, bw, bh);
                                }
                        }
                    }
                    return Icon.FromHandle(bmp.GetHicon());
                }
            }
            catch { return baseIcon; }
        }

        // ---------- settings ----------

        /// <summary>
        /// Opens the window (or brings it to the front). "Settings…" in the tray menu opens it on the settings page;
        /// a click on the icon and the hotkey open it as it was, on the main page if it was closed.
        /// </summary>
        public void ShowSettings(bool settingsPage = false)
        {
            if (exiting) return;
            if (settingsForm == null || settingsForm.IsDisposed)
            {
                settingsForm = new SettingsForm(this, settingsPage);
                settingsForm.FormClosed += (s, e) => { settingsForm = null; ResumeHotkey(); };
                settingsForm.Show();
            }
            else if (settingsPage) settingsForm.ShowPage(true);
            if (settingsForm.WindowState == FormWindowState.Minimized) settingsForm.WindowState = FormWindowState.Normal;
            settingsForm.Activate();
            settingsForm.BringToFront();
            Native.SetForegroundWindow(settingsForm.Handle);
        }

        /// <summary>
        /// The "show this window" hotkey (Alt+Z): opens the window, and closes it again when it is the window in front,
        /// like a toggle. Closing is what the X does: ShRePlay stays in the tray and keeps recording, and changes not
        /// saved are asked about. Open but behind other windows or minimized, it comes to the front instead.
        /// </summary>
        public void ToggleWindow()
        {
            if (WindowInFront())
            {
                Log.Info("show hotkey: the window is in front, closing it");
                settingsForm.Close();
            }
            else ShowSettings();
        }

        /// <summary>The window the keyboard goes to now (tests put their own answer here).</summary>
        internal static Func<IntPtr> ForegroundWindow = () => Native.GetForegroundWindow();

        /// <summary>The window is open and is the active one, the one the keyboard goes to.</summary>
        bool WindowInFront()
        {
            SettingsForm f = settingsForm;
            if (f == null || f.IsDisposed || !f.Visible || f.WindowState == FormWindowState.Minimized) return false;
            try { return ForegroundWindow() == f.Handle; }
            catch (DllNotFoundException) { return Form.ActiveForm == f; }      // mono on Linux (tests)
            catch (EntryPointNotFoundException) { return Form.ActiveForm == f; }
        }

        /// <summary>Returns an error to show, or null when everything was applied.</summary>
        public string ApplySettings(Settings s)
        {
            string dup = DuplicateHotkey(s);
            if (dup != null) return L.F("hotkey.same", dup);
            Settings old = settings;
            settings = s;
            hotkey.UnregisterAll();
            RegisterAll(s);
            string taken = TakenHotkey();
            if (taken != null)
            {
                settings = old;
                hotkey.UnregisterAll();
                RegisterHotkey();
                return L.F("hotkey.taken", taken);
            }
            s.Save();
            Autostart.Apply(s.AutoStart);
            try { Directory.CreateDirectory(s.EffectiveSaveFolder); } catch (Exception ex) { Log.Error("clips folder", ex); }
            idle.Minutes = s.IdlePauseMinutes;
            Recorder.Update(s);
            UpdateTrayText();
            return null;
        }

        // ---------- notifications / state ----------

        void ShowToast(ToastKind kind, string title, string details)
        {
            if (exiting) return;
            if (settings.Sound && (kind == ToastKind.Success || kind == ToastKind.Recording || kind == ToastKind.Paused)) Sounds.PlaySaved();
            MonitorInfo m = Recorder != null ? Recorder.Monitor : null;
            Rectangle area = m != null ? m.Bounds : Screen.PrimaryScreen.Bounds;
            toast.ShowMessage(kind, title, details, area);
        }

        void CheckFullscreen()
        {
            if (Recorder == null) return;
            try
            {
                if (fullscreen.Check(Recorder.Monitor, Recorder.CapturesWithWgc)
                    && settingsForm != null && !settingsForm.IsDisposed) settingsForm.RefreshStatus();
            }
            catch (Exception ex) { Log.Error("fullscreen check", ex); }
        }

        void OnRecorderState()
        {
            UpdateTrayText();
            if (settingsForm != null && !settingsForm.IsDisposed) settingsForm.RefreshStatus();
        }

        void UpdateTrayText()
        {
            if (tray == null) return;
            bool manual = Recorder != null && Recorder.ManualRecording;
            bool paused = manual && Recorder.ManualPaused;
            string elapsed = manual ? Recorder.FormatDuration((int)Recorder.ManualElapsed.TotalSeconds) : "";
            string state = paused ? L.F("tray.paused", elapsed)
                : manual ? L.F("tray.recording", elapsed)
                : Recorder != null && Recorder.IdlePaused ? L.T("tray.idle")
                : Recorder != null && Recorder.IsRecording
                    ? L.F("tray.on", L.Duration(settings.BufferSeconds))
                    : L.T("tray.off");
            Icon want = paused ? trayPauseIcon : manual ? trayRecIcon : trayIcon;
            if (want != null && tray.Icon != want) tray.Icon = want;
            if (recordItem != null)
                recordItem.Text = L.T(manual ? "tray.rec.stop" : "tray.rec.start") + (recordOk && settings.RecordKey != 0 ? "   " + settings.RecordText : "");
            if (pauseItem != null)
            {
                pauseItem.Visible = manual;
                pauseItem.Text = L.T(paused ? "tray.rec.resume" : "tray.rec.pause") + (pauseOk && settings.PauseKey != 0 ? "   " + settings.PauseText : "");
            }
            string text = "ShRePlay — " + state + (hotkeyOk && settings.HotkeyKey != 0 ? " · " + settings.HotkeyText : "");
            tray.Text = text.Length > 63 ? text.Substring(0, 63) : text;
            if (saveItem != null) saveItem.Text = L.T("tray.save") + (hotkeyOk && settings.HotkeyKey != 0 ? "   " + settings.HotkeyText : "");
            if (openItem != null) openItem.Text = L.T("tray.open");
            if (settingsItem != null) settingsItem.Text = L.T("tray.settings");
            if (reportItem != null) reportItem.Text = L.T("tray.report");
            if (aboutItem != null) aboutItem.Text = L.T("about");
            if (exitItem != null) exitItem.Text = L.T("tray.exit");
        }

        void OpenClips()
        {
            try
            {
                string path = settings.EffectiveSaveFolder;
                Directory.CreateDirectory(path);
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception ex) { Log.Error("open clips", ex); }
        }

        void OnDisplayChanged(object sender, EventArgs e)
        {
            ui.Post(_ => { displayDebounce.Stop(); displayDebounce.Start(); }, null);
        }

        void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            try { Recorder.Dispose(false); } catch { }   // no time to finish a recording: it is recovered on next start
            CrashGuard.End();                              // Windows is shutting down: not a crash
        }

        public void Exit()
        {
            if (exiting) return;
            exiting = true;
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            SystemEvents.SessionEnding -= OnSessionEnding;
            stateTimer.Stop();
            idle.Dispose();
            try { if (settingsForm != null) settingsForm.CloseWithoutAsking(); } catch { }
            try { if (reportForm != null) reportForm.Close(); } catch { }
            try { if (aboutForm != null) aboutForm.Close(); } catch { }
            tray.Visible = false;
            hotkey.Dispose();
            try { Recorder.Dispose(); } catch (Exception ex) { Log.Error("exit", ex); }
            toast.Dispose();
            tray.Dispose();
            ExitThread();
        }

        /// <summary>Switch the interface language right away and remember it.</summary>
        public void SetLanguage(string code)
        {
            L.Set(code);
            settings.Language = L.Code;
            settings.Save();
            UpdateTrayText();
        }

        public void PostShowSettings()
        {
            ui.Post(_ => ShowSettings(), null);
        }
    }

    internal static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Name = "ShRePlay";

        public static void Apply(bool enable)
        {
            if (Native.IsPackaged) return;   // the Store version uses its package's startup task instead
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true) ?? Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (enable) k.SetValue(Name, "\"" + Application.ExecutablePath + "\" --tray");
                    else if (k.GetValue(Name) != null) k.DeleteValue(Name, false);
                    if (k.GetValue("ReClip") != null) k.DeleteValue("ReClip", false);   // old name of the app
                }
            }
            catch (Exception ex) { Log.Error("autostart", ex); }
        }
    }
}
