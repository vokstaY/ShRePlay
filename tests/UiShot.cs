using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;
using ShRePlay;

static class UiShot
{
    static Padding ScalePad(Padding p, float k) { return new Padding((int)Math.Round(p.Left * k), (int)Math.Round(p.Top * k), (int)Math.Round(p.Right * k), (int)Math.Round(p.Bottom * k)); }
    static void SetF(object o, string n, object v) { o.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(o, v); }

    [STAThread]
    static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        L.Set(args[0]);
        Log.Init();     // "window fit" / "window scaling" lines go to $XDG_DATA_HOME/ShRePlay/logs/app.log
        // SHREPLAY_TEST_SCALE=1.5: the window acts as if its screen had 150 % while Windows signed in at 100 %
        float scale;
        if (float.TryParse(Environment.GetEnvironmentVariable("SHREPLAY_TEST_SCALE") ?? "", System.Globalization.NumberStyles.Float,
                           System.Globalization.CultureInfo.InvariantCulture, out scale)) Ui.TestScale = scale;
        Form f;
        if (args[1] == "pick") f = new LanguageForm("ru");
        else if (args[1] == "crash") f = new CrashOfferForm();
        else if (args[1] == "about") f = new AboutForm();
        else if (args[1] == "unsaved") f = new SaveChangesForm();      // closing with changes not saved
        else if (args[1].StartsWith("gpu"))
        {
            var g = new GpuInfo { VendorId = args[1] == "gpu-amd" ? 0x1002u : GpuInfo.Nvidia,
                                  Name = args[1] == "gpu-amd" ? "AMD Radeon RX 7800 XT" : args[1] == "gpu-old" ? "NVIDIA GeForce GTX 1060 6GB" : "NVIDIA GeForce RTX 5070" };
            g.SetDriver(args[1] == "gpu-old" ? ((32L << 48) | (15L << 16) | 8162) : ((32L << 48) | (16L << 16) | 1012));
            f = new GpuNoticeForm(new System.Collections.Generic.List<GpuInfo> { g });
        }
        else
        {
            var app = (TrayApp)FormatterServices.GetUninitializedObject(typeof(TrayApp));
            var s = new Settings { MonitorDevice = "", Resolution = 1440, Codec = "h264", BufferSeconds = 150, Language = args[0] };
            typeof(TrayApp).GetField("settings", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(app, s);
            var rec = new Recorder("ffmpeg");
            if (args[1] == "blocked") typeof(Recorder).GetProperty("BlockedFolder").SetValue(rec, @"C:\Users\Mykola\Videos\ShRePlay");
            if (args[1] == "border") typeof(TrayApp).GetProperty("BorderDenied").SetValue(app, true);
            // "cursor": a game was in exclusive fullscreen (Windows hides the pointer); "cursor-fso": and its
            // "Disable fullscreen optimizations" is ticked (button shows the file)
            if (args[1].StartsWith("cursor"))
            {
                var fs = new FullscreenWatch();
                typeof(FullscreenWatch).GetProperty("Game").SetValue(fs, "cs2.exe");
                typeof(FullscreenWatch).GetProperty("GamePath").SetValue(fs, @"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe");
                typeof(FullscreenWatch).GetProperty("OptimizationsOff").SetValue(fs, args[1] == "cursor-fso");
                SetF(app, "fullscreen", fs);
            }
            if (args[1] == "temp")
            {
                // temporary files on D:, which is not plugged in: notice + the chosen folder in the box
                s.TempFolder = @"D:\Buffer";
                SetF(rec, "tempFallbackFor", s.TempFolder);
                SetF(rec, "tempProblem", L.F("temp.err.drive", "D:"));
            }
            // "ram": buffer in memory (16 GB PC); "ram-much": a 10-minute 4K buffer, more than a quarter of the memory;
            // "ram-fail": it fell back to the disk; "idle": paused because nobody is at the computer
            if (args[1].StartsWith("ram") || args[1] == "idle")
            {
                long gb = args[1] == "ram-much" ? 4 : 16;      // "ram-much": a 4 GB PC
                MemoryBuffer.Probe = () => new MemoryBuffer.MemoryStatus { Total = gb << 30, Available = (gb / 2) << 30, CommitLeft = gb << 30 };
                s.IdlePauseMinutes = 10;
                s.RamBuffer = args[1] != "idle";
                if (args[1] == "ram-much") { s.BufferSeconds = 600; s.Resolution = 2160; }
                if (args[1] == "ram-fail") SetF(rec, "ramProblem", L.F("ram.err.low", L.MemoryGigabytes(600L << 20)));
                if (args[1] == "idle") SetF(rec, "idlePaused", true);
            }
            bool idle = args[1] == "settings" || args[1] == "changed" || args[1] == "saved"      // not recording a video
                        || args[1].StartsWith("ram") || args[1] == "idle";
            if (!idle && args[1] != "blocked" && args[1] != "border" && args[1] != "temp" && !args[1].StartsWith("report")
                && !args[1].StartsWith("cursor"))
            {
                SetF(rec, "recActive", true);
                SetF(rec, "recStartedUtc", DateTime.UtcNow.AddSeconds(-83));
                if (args[1] == "paused") { SetF(rec, "recPaused", true); SetF(rec, "recPausedAtUtc", DateTime.UtcNow.AddSeconds(-10)); }
            }
            typeof(TrayApp).GetProperty("Recorder").SetValue(app, rec);
            if (args[1].StartsWith("report"))
            {
                Log.Init();
                f = new ReportForm(app, args[1] == "report-crash" ? "2026-12-15 19:41:07 ShRePlay 1.6.6 crashed:\r\nSystem.NullReferenceException: Object reference not set to an instance of an object." : null);
                if (args[1] == "report-sent")
                    typeof(ReportForm).GetMethod("ShowStatus", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(f, new object[] { L.F("report.sent", BugReport.Email), Theme.Accent });
            }
            else
            {
                f = new SettingsForm(app, args.Length > 2 && args[2] == "page");   // "page": open on the settings page
                const BindingFlags inst = BindingFlags.NonPublic | BindingFlags.Instance;
                // "changed": something differs from what is saved (green "Save"); "saved": just saved ("Saved ✓")
                if (args[1] == "changed")
                    ((ComboBox)typeof(SettingsForm).GetField("codec", inst).GetValue(f)).SelectedIndex = 1;
                if (args[1] == "saved")
                {
                    SetF(f, "savedHere", true);
                    typeof(SettingsForm).GetMethod("UpdateSaveButton", inst).Invoke(f, null);
                }
            }
        }
        f.StartPosition = FormStartPosition.Manual;
        f.Location = new Point(10, 10);
        f.Shown += (o, e) => f.Location = new Point(10, 10);    // forms that centre themselves in OnLoad (About)
        // SHREPLAY_TEST_MOVE=1.0:double — 2.5 s after opening, act as if the window was dragged to a screen with that
        // scaling: WinForms' own part ("none", "layout" = sizes only, "both" = sizes and fonts, "double" = fonts and
        // sizes twice, as app.log showed on the author's PC), then what the window does on WM_DPICHANGED
        string move = Environment.GetEnvironmentVariable("SHREPLAY_TEST_MOVE");
        if (!string.IsNullOrEmpty(move) && f is SettingsForm)
        {
            // several moves, comma separated, 0.6 s apart: "1.0:double,1.5:double,1.0:double"
            var steps = new System.Collections.Generic.Queue<string>(move.Split(','));
            var mt = new Timer { Interval = 2500 };
            mt.Tick += (o, e) =>
            {
                mt.Interval = 600;
                string step = steps.Dequeue();
                if (steps.Count == 0) mt.Stop();
                string[] parts = step.Split(':');
                float to = float.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
                float k = to / Ui.Scale(f);
                Ui.TestScale = to;
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                Type sf = typeof(SettingsForm);
                if (parts.Length > 1 && parts[1] != "none")
                {
                    var own = new System.Collections.Generic.List<Control>(
                        ((System.Collections.Generic.Dictionary<Control, float>)sf.GetField("designFonts", flags).GetValue(f)).Keys);
                    var all = (System.Collections.Generic.List<Control>)sf.GetMethod("AllControls", flags).Invoke(f, null);
                    f.SuspendLayout();
                    f.Size = new Size((int)(f.Width * k), (int)(f.Height * k));      // the rectangle Windows suggests
                    // like .NET's Scale(): sizes, columns, margins, paddings, wrap widths ("double": twice, as seen on Windows)
                    for (int n = parts[1] == "double" ? 2 : 1; n > 0; n--)
                    {
                        f.Scale(new SizeF(k, k));
                        foreach (Control c in all)
                        {
                            c.Margin = ScalePad(c.Margin, k);
                            c.Padding = ScalePad(c.Padding, k);
                            if (c.MaximumSize != Size.Empty) c.MaximumSize = new Size((int)Math.Round(c.MaximumSize.Width * k), (int)Math.Round(c.MaximumSize.Height * k));
                        }
                        f.Padding = ScalePad(f.Padding, k);
                    }
                    if (parts[1] == "both" || parts[1] == "double")
                    {
                        f.Font = new Font(f.Font.FontFamily, f.Font.Size * k, f.Font.Style);
                        foreach (Control c in own) c.Font = new Font(c.Font.FontFamily, c.Font.Size * k, c.Font.Style);
                    }
                    f.ResumeLayout(true);
                }
                sf.GetMethod("ScreenDpiChanged", flags).Invoke(f, new object[] { (int)Math.Round(96 * to), null, null, null });
            };
            mt.Start();
        }
        var t = new Timer { Interval = 7000 };
        t.Tick += (o, e) => Application.Exit();
        t.Start();
        Application.Run(f);
    }
}
