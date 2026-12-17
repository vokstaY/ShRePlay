using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Windows.Forms;
using ShRePlay;

// Pictures of the ShRePlay window for the Microsoft Store page, in every language: the main page (ready, and while a
// video is being recorded) and the settings page, exactly as Windows draws them (also while the PC is locked).
//   build.cmd -Test StoreShot <out folder> [ru en ...]          (all 10 languages when none are given)
// The window opens on top for about two seconds per picture (30 pictures: about a minute) and nothing is saved:
// no settings, no log, no recording. The microphone shows as Windows names a headset microphone in that language.
// SHREPLAY_TEST_SCALE=2 draws the page at 200 % on a 100 % screen, but the title bar and the drop-down arrows stay
// at 100 % and a tall page gets a scroll bar: for crisp pictures set the screen itself to 200 % instead.
static class StoreShot
{
    const BindingFlags Inst = BindingFlags.NonPublic | BindingFlags.Instance;

    static readonly Dictionary<string, string> MicWord = new Dictionary<string, string>
    {
        { "ru", "Микрофон" }, { "en", "Microphone" }, { "es", "Micrófono" }, { "de", "Mikrofon" }, { "fr", "Microphone" },
        { "it", "Microfono" }, { "pt", "Microfone" }, { "uk", "Мікрофон" }, { "nb", "Mikrofon" }, { "hi", "माइक्रोफ़ोन" },
    };

    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, WM_NCACTIVATE = 0x0086;

    static readonly bool OnMono = Type.GetType("Mono.Runtime") != null;    // Linux check run: no user32/dwmapi

    static object Get(object o, string name) { return o.GetType().GetField(name, Inst).GetValue(o); }
    static void SetF(object o, string name, object v) { o.GetType().GetField(name, Inst).SetValue(o, v); }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);    // as Program.cs: GDI text
        float scale;
        if (float.TryParse(Environment.GetEnvironmentVariable("SHREPLAY_TEST_SCALE") ?? "", System.Globalization.NumberStyles.Float,
                           System.Globalization.CultureInfo.InvariantCulture, out scale)) Ui.TestScale = scale;
        string outDir = Path.GetFullPath(args.Length > 0 ? args[0] : "store-shots");
        Directory.CreateDirectory(outDir);
        var langs = new List<string>();
        for (int i = 1; i < args.Length; i++) langs.Add(args[i]);
        if (langs.Count == 0) langs.AddRange(L.Codes);

        IntPtr before = OnMono ? IntPtr.Zero : GetForegroundWindow();
        int failures = 0;
        foreach (string lang in langs)
            foreach (string shot in new[] { "main", "recording", "settings" })
            {
                string path = Path.Combine(outDir, lang + "-" + shot + ".png");
                string err = Shoot(lang, shot, path);
                Console.WriteLine((err == null ? "  ok   " : "  FAIL ") + path + (err == null ? "" : ": " + err));
                if (err != null) failures++;
            }
        if (before != IntPtr.Zero) SetForegroundWindow(before);
        return failures == 0 ? 0 : 1;
    }

    static string Shoot(string lang, string shot, string path)
    {
        L.Set(lang);
        var app = (TrayApp)FormatterServices.GetUninitializedObject(typeof(TrayApp));
        // the main monitor at its own resolution (the hint then says "native, no scaling"), H.264, 2 min clips
        MonitorInfo mon = Monitors.Pick(Monitors.Enumerate(), "");
        int res = Array.IndexOf(Settings.ResolutionChoices, mon.Height) >= 0 ? mon.Height : 1080;
        var s = new Settings { MonitorDevice = "", Resolution = res, Codec = "h264", BufferSeconds = 120, Language = lang };
        typeof(TrayApp).GetField("settings", Inst).SetValue(app, s);
        var rec = new Recorder("ffmpeg");
        SetF(rec, "cfg", s);        // what the status line describes
        SetF(rec, "mon", mon);
        SetF(rec, "outHeight", res);
        if (shot == "recording")
        {
            SetF(rec, "recActive", true);
            SetF(rec, "recStartedUtc", DateTime.UtcNow.AddSeconds(-83));
        }
        typeof(TrayApp).GetProperty("Recorder").SetValue(app, rec);

        string error = null;
        var f = new SettingsForm(app, shot == "settings");
        f.StartPosition = FormStartPosition.Manual;
        f.Location = new Point(60, 40);
        f.TopMost = true;
        var t = new Timer { Interval = 1500 };
        f.Shown += (o, e) => t.Start();
        t.Tick += (o, e) =>
        {
            t.Stop();
            try
            {
                ((Timer)Get(f, "statusTimer")).Stop();
                var status = (Label)Get(f, "status");
                if (shot != "recording")
                {
                    // the buffer is running, as it is for anyone using ShRePlay (here no capture is started)
                    status.ForeColor = Theme.Accent;
                    status.Text = L.F("status.on", rec.Describe());
                }
                else f.RefreshStatus();
                var mic = (ComboBox)Get(f, "mic");
                mic.Items.Clear();
                mic.Items.Add(MicWord[lang] + " (BlackShark V3 X)");
                mic.SelectedIndex = 0;
                ((Control)Get(f, "error")).Visible = false;
                f.Refresh();
                if (!OnMono)
                {
                    SetForegroundWindow(f.Handle);
                    SendMessage(f.Handle, WM_NCACTIVATE, (IntPtr)1, IntPtr.Zero);     // an active title bar even without focus
                }
                for (int i = 0; i < 10; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(40); }
                Capture(f, path);
            }
            catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
            f.Close();
        };
        Application.Run(f);
        f.Dispose();
        return error;
    }

    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    const uint PW_RENDERFULLCONTENT = 2;

    /// <summary>
    /// The window as Windows draws it, title bar included, cut to its visible frame (no invisible resize border).
    /// PrintWindow rather than a copy of the screen: a locked PC shows the lock screen, not the window.
    /// </summary>
    static void Capture(Form f, string path)
    {
        if (OnMono)
        {
            // mono draws no child controls into DrawToBitmap: take the X screen (ImageMagick)
            Rectangle b = f.Bounds;
            var p = System.Diagnostics.Process.Start("import", string.Format("-window root -crop {0}x{1}+{2}+{3} \"{4}\"",
                                                                             b.Width, b.Height, b.X, b.Y, path));
            p.WaitForExit();
            return;
        }
        RECT w, v;
        GetWindowRect(f.Handle, out w);
        if (DwmGetWindowAttribute(f.Handle, DWMWA_EXTENDED_FRAME_BOUNDS, out v, Marshal.SizeOf(typeof(RECT))) != 0) v = w;
        using (var all = new Bitmap(w.Right - w.Left, w.Bottom - w.Top, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(all))
            {
                IntPtr hdc = g.GetHdc();
                bool ok = PrintWindow(f.Handle, hdc, PW_RENDERFULLCONTENT);
                g.ReleaseHdc(hdc);
                if (!ok) throw new InvalidOperationException("PrintWindow failed");
            }
            var frame = new Rectangle(v.Left - w.Left, v.Top - w.Top, v.Right - v.Left, v.Bottom - v.Top);
            using (Bitmap cut = all.Clone(frame, PixelFormat.Format24bppRgb))
                cut.Save(path, ImageFormat.Png);
        }
    }
}
