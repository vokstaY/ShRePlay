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
// video is being recorded) and the settings page, taken from the screen exactly as Windows draws them. Windows only.
//   build.cmd -Test StoreShot <out folder> [ru en ...]          (all 10 languages when none are given)
// The window opens on top for about two seconds per picture (30 pictures: about a minute) and nothing is saved:
// no settings, no log, no recording. The microphone shows as Windows names a headset microphone in that language.
// SHREPLAY_TEST_SCALE=2 draws the page at 200 % on a 100 % screen (the title bar stays at 100 %).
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
        var s = new Settings { MonitorDevice = "", Resolution = 1440, Codec = "h264", BufferSeconds = 120, Language = lang };
        typeof(TrayApp).GetField("settings", Inst).SetValue(app, s);
        var rec = new Recorder("ffmpeg");
        // what the status line describes: the main monitor, 1440p H.264
        SetF(rec, "cfg", s);
        SetF(rec, "mon", Monitors.Pick(Monitors.Enumerate(), ""));
        SetF(rec, "outHeight", 1440);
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

    /// <summary>The window as it is on the screen: its visible frame (no invisible resize border), rounded corners included.</summary>
    static void Capture(Form f, string path)
    {
        if (OnMono)
        {
            // mono draws no child controls into DrawToBitmap: take the X screen (ImageMagick), as UiShot's notes say
            Rectangle b = f.Bounds;
            var p = System.Diagnostics.Process.Start("import", string.Format("-window root -crop {0}x{1}+{2}+{3} \"{4}\"",
                                                                             b.Width, b.Height, b.X, b.Y, path));
            p.WaitForExit();
            return;
        }
        RECT r;
        if (DwmGetWindowAttribute(f.Handle, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(RECT))) != 0)
        {
            Rectangle b = f.Bounds;
            r = new RECT { Left = b.Left, Top = b.Top, Right = b.Right, Bottom = b.Bottom };
        }
        using (var bmp = new Bitmap(r.Right - r.Left, r.Bottom - r.Top, PixelFormat.Format24bppRgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
                g.CopyFromScreen(r.Left, r.Top, 0, 0, bmp.Size);
            bmp.Save(path, ImageFormat.Png);
        }
    }
}
