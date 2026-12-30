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
//   build.cmd -Test StoreShot <out folder> [scales] [ru en ...]          (all 10 languages when none are given)
// "scales" switches the main screen to 200 % for the main page and to 125 % for the taller settings page and back to
// what it was: the sizes the slides use 1:1 (enlarged pictures of a 100 % window have ragged text). Without it the
// pictures are taken at the screen's own scale.
// The window opens on top for about two seconds per picture (30 pictures: about a minute) and nothing is saved:
// no settings, no log, no recording. It is the window of the Store version (its own start-with-Windows button) with an
// example set-up: a 1080p monitor and a headset microphone as Windows names it in that language.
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

    static readonly string[] AllShots = { "main", "recording", "settings" };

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
        var shots = new List<string>();
        bool scales = false;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "scales") scales = true;
            else if (Array.IndexOf(AllShots, args[i]) >= 0) shots.Add(args[i]);
            else langs.Add(args[i]);
        }
        if (langs.Count == 0) langs.AddRange(L.Codes);
        if (shots.Count == 0) shots.AddRange(AllShots);
        if (scales) return AtScales(outDir, langs);

        IntPtr before = OnMono ? IntPtr.Zero : GetForegroundWindow();
        int failures = 0;
        foreach (string lang in langs)
            foreach (string shot in shots)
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
        // a 1080p monitor recorded at its own resolution (the hint then says "native, no scaling"), H.264, 2 min clips
        var mon = new MonitorInfo { Number = 1, Primary = true, DeviceName = @"\\.\DISPLAY1", DevicePath = @"\\?\DISPLAY#AAA#1",
                                    FriendlyName = "VG249QL3A", Bounds = new Rectangle(0, 0, 1920, 1080) };
        int res = mon.Height;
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
        Packaged(true);             // the page as the Store version lays it out ...
        var f = new SettingsForm(app, shot == "settings");
        Packaged(false);            // ... but the plain path of the temporary files, not the long one inside the package
        Call(f, "ShowTempFolder");
        SetF(f, "monitors", new List<MonitorInfo> { mon });
        Call(f, "FillMonitors", 0);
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
                foreach (string box in new[] { "mic", "micSet" })
                {
                    var mic = (ComboBox)Get(f, box);
                    mic.Items.Clear();
                    mic.Items.Add(MicWord[lang] + " (BlackShark V3 X)");
                    mic.SelectedIndex = 0;
                }
                Call(f, "UpdateHints");
                // nothing to save: a grey button
                SetF(f, "savedState", (string)typeof(SettingsForm).GetMethod("StateOf", BindingFlags.NonPublic | BindingFlags.Static)
                                          .Invoke(null, new[] { Call(f, "FromForm") }));
                Call(f, "UpdateSaveButton");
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

    static object Call(object o, string name, params object[] args) { return o.GetType().GetMethod(name, Inst).Invoke(o, args); }

    static void Packaged(bool on)
    {
        const BindingFlags st = BindingFlags.NonPublic | BindingFlags.Static;
        typeof(Native).GetField("familyChecked", st).SetValue(null, true);
        typeof(Native).GetField("familyName", st).SetValue(null, on ? "vokstaY.ShRePlay_2cg3ad0686gc2" : null);
    }

    // ---------- the main screen's scale ----------

    /// <summary>The main and recording pictures at 200 %, the settings page at 125 %, each in its own process started at
    /// that scale; the screen gets its own scale back whatever happens.</summary>
    static int AtScales(string outDir, List<string> langs)
    {
        int was = ScreenScale.Get();
        Console.WriteLine("main screen: " + was + " %, highest " + ScreenScale.Highest());
        Console.CancelKeyPress += (o, e) => ScreenScale.Set(was);
        int failed = 0;
        try
        {
            failed += Run(200, outDir, "main recording", langs);
            failed += Run(125, outDir, "settings", langs);
        }
        finally
        {
            ScreenScale.Set(was);
            System.Threading.Thread.Sleep(1500);
            Console.WriteLine("main screen: back to " + ScreenScale.Get() + " %");
        }
        return failed;
    }

    static int Run(int percent, string outDir, string shots, List<string> langs)
    {
        ScreenScale.Set(Math.Min(percent, ScreenScale.Highest()));
        System.Threading.Thread.Sleep(3000);       // Windows and the open windows settle
        Console.WriteLine("main screen: " + ScreenScale.Get() + " % for " + shots);
        var psi = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath,
                                                          "\"" + outDir + "\" " + shots + " " + string.Join(" ", langs)) { UseShellExecute = false };
        using (var p = System.Diagnostics.Process.Start(psi))
        {
            if (p.WaitForExit(120000)) return p.ExitCode;
            p.Kill();
            Console.WriteLine("  FAIL took longer than 2 minutes");
            return 1;
        }
    }

    /// <summary>Settings > System > Display > Scale of the main screen. Windows has no documented call for it; this is
    /// the DisplayConfig request its own Settings page uses (steps relative to the recommended scale).</summary>
    static class ScreenScale
    {
        static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

        [StructLayout(LayoutKind.Sequential)] struct LUID { public uint Low; public int High; }
        [StructLayout(LayoutKind.Sequential)] struct Header { public int Type, Size; public LUID Adapter; public uint Id; }
        [StructLayout(LayoutKind.Sequential)] struct GetScale { public Header H; public int Min, Current, Max; }
        [StructLayout(LayoutKind.Sequential)] struct SetScale { public Header H; public int Steps; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SourceName { public Header H; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Gdi; }
        [StructLayout(LayoutKind.Sequential, Size = 72)] struct PathInfo { public LUID Adapter; public uint Source; }
        [StructLayout(LayoutKind.Sequential, Size = 64)] struct ModeInfo { public int Type; }

        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")]
        static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] PathInfo[] paths, ref uint numModes, [Out] ModeInfo[] modes, IntPtr topology);
        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")] static extern int GetInfo(ref SourceName r);
        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")] static extern int GetInfo(ref GetScale r);
        [DllImport("user32.dll", EntryPoint = "DisplayConfigSetDeviceInfo")] static extern int SetInfo(ref SetScale r);

        static GetScale Read()
        {
            uint np, nm;
            if (GetDisplayConfigBufferSizes(2, out np, out nm) != 0) throw new InvalidOperationException("no display configuration");
            var paths = new PathInfo[np];
            var modes = new ModeInfo[nm];
            if (QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) throw new InvalidOperationException("QueryDisplayConfig failed");
            for (int i = 0; i < np; i++)
            {
                var name = new SourceName();
                name.H = new Header { Type = 1, Size = Marshal.SizeOf(typeof(SourceName)), Adapter = paths[i].Adapter, Id = paths[i].Source };
                if (GetInfo(ref name) != 0 || name.Gdi != Screen.PrimaryScreen.DeviceName) continue;
                var s = new GetScale();
                s.H = new Header { Type = -3, Size = Marshal.SizeOf(typeof(GetScale)), Adapter = paths[i].Adapter, Id = paths[i].Source };
                if (GetInfo(ref s) != 0) throw new InvalidOperationException("the screen's scale cannot be read");
                return s;
            }
            throw new InvalidOperationException("main screen not found");
        }

        static int Percent(GetScale s, int steps) { return Steps[Math.Min(Steps.Length - 1, Math.Max(0, steps - s.Min))]; }
        public static int Get() { GetScale s = Read(); return Percent(s, Math.Min(s.Current, s.Max)); }
        public static int Highest() { GetScale s = Read(); return Percent(s, s.Max); }

        public static void Set(int percent)
        {
            GetScale s = Read();
            var set = new SetScale { Steps = Array.IndexOf(Steps, percent) + s.Min };
            set.H = new Header { Type = -4, Size = Marshal.SizeOf(typeof(SetScale)), Adapter = s.H.Adapter, Id = s.H.Id };
            if (SetInfo(ref set) != 0) throw new InvalidOperationException("the screen's scale cannot be changed to " + percent + " %");
        }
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
