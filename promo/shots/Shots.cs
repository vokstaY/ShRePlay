using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using ShRePlay;

// Draws the page (client area) of the real ShRePlay window, the app's own SettingsForm, at a high scale into PNG files,
// on a desktop nobody sees. Drawn twice as large and reduced. Compiled and run by shots.ps1.
static class Shots
{
    const BindingFlags Inst = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    const int Super = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SI { public int cb; public string r, desktop, title; public int x, y, xs, ys, xc, yc, fill, flags; public short show, cb2; public IntPtr r2, i, o, e; }
    [StructLayout(LayoutKind.Sequential)] struct PI { public IntPtr p, t; public int pid, tid; }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string app, StringBuilder cmd, IntPtr a, IntPtr b, bool inherit, int flags, IntPtr env, string dir, ref SI si, out PI pi);
    [DllImport("kernel32.dll")] static extern int WaitForSingleObject(IntPtr h, int ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out int code);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr h, int code);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr CreateDesktop(string name, IntPtr dev, IntPtr mode, int flags, uint access, IntPtr sa);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);

    static FieldInfo Field(Type t, string n)
    {
        for (; t != null; t = t.BaseType) { var f = t.GetField(n, Inst); if (f != null) return f; }
        throw new MissingFieldException(n);
    }
    static object Get(object o, string n) { return Field(o.GetType(), n).GetValue(o); }
    static void Set(object o, string n, object v) { Field(o.GetType(), n).SetValue(o, v); }
    static object Call(object o, string n, params object[] a) { return o.GetType().GetMethods(Inst).First(m => m.Name == n && m.GetParameters().Length == a.Length).Invoke(o, a); }
    static void Pump(int ms) { for (int i = 0; i < ms / 20; i++) { Application.DoEvents(); Thread.Sleep(20); } }
    static IEnumerable<Control> All(Control c) { foreach (Control x in c.Controls) { yield return x; foreach (Control y in All(x)) yield return y; } }

    // args: <folder> <lang,lang;lang,lang;...>   one process per group, side by side
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 3 && args[2] == "child") return Child(args[0], args[1].Split(','));
        if (CreateDesktop("ShRePlayShots", IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero) == IntPtr.Zero)
        { Console.WriteLine("no separate desktop: " + Marshal.GetLastWin32Error()); return 1; }
        var running = new List<KeyValuePair<string, PI>>();
        foreach (string group in args[1].Split(';'))
        {
            var si = new SI { desktop = "ShRePlayShots" }; si.cb = Marshal.SizeOf(typeof(SI));
            PI pi;
            var cmd = new StringBuilder("\"" + Application.ExecutablePath + "\" \"" + args[0] + "\" " + group + " child");
            if (!CreateProcess(null, cmd, IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero, null, ref si, out pi))
            { Console.WriteLine("start failed: " + Marshal.GetLastWin32Error()); return 1; }
            running.Add(new KeyValuePair<string, PI>(group, pi));
        }
        int worst = 0;
        foreach (var r in running)
        {
            int code = 1;
            if (WaitForSingleObject(r.Value.p, 90000) != 0) { TerminateProcess(r.Value.p, 2); Console.WriteLine(r.Key + ": timed out"); }
            else GetExitCodeProcess(r.Value.p, out code);
            string log = LogFile(args[0], r.Key.Split(','));
            if (File.Exists(log)) { Console.Write(File.ReadAllText(log)); File.Delete(log); }
            worst = Math.Max(worst, Math.Abs(code));
        }
        return worst;
    }

    static string LogFile(string dir, string[] langs) { return Path.Combine(dir, "log-" + langs[0] + ".txt"); }

    static int Child(string dir, string[] langs)
    {
        using (var w = new StreamWriter(LogFile(dir, langs)) { AutoFlush = true })
        {
            Console.SetOut(w);
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                foreach (string lang in langs)
                {
                    Render(lang, "main", 4f, dir);
                    Render(lang, "recording", 4f, dir);
                    Render(lang, "settings", 2.5f, dir);
                }
                return 0;
            }
            catch (Exception ex) { Console.WriteLine(ex); return 1; }
        }
    }

    static readonly Dictionary<string, string> MicWord = new Dictionary<string, string>
    {
        { "ru", "Микрофон" }, { "en", "Microphone" }, { "es", "Micrófono" }, { "de", "Mikrofon" }, { "fr", "Microphone" },
        { "it", "Microfono" }, { "pt", "Microfone" }, { "uk", "Мікрофон" }, { "nb", "Mikrofon" }, { "hi", "माइक्रोफ़ोन" },
    };

    static void Render(string lang, string state, float final, string dir)
    {
        float k = final * Super;
        Ui.TestScale = k;
        L.Set(lang);
        var app = (TrayApp)FormatterServices.GetUninitializedObject(typeof(TrayApp));
        var s = new Settings { MonitorDevice = "", Resolution = 1080, Codec = "h264", BufferSeconds = 120, Language = lang, Sound = false, RamBuffer = false, IdlePauseMinutes = 0 };
        Set(app, "settings", s);
        var mon = new MonitorInfo { Number = 1, Primary = true, FriendlyName = "VG249QL3A", DeviceName = @"\\.\DISPLAY1", DevicePath = @"\\?\DISPLAY#AAA#1", Bounds = new Rectangle(0, 0, 1920, 1080) };
        var rec = new Recorder("ffmpeg");
        Set(rec, "cfg", s); Set(rec, "mon", mon); Set(rec, "outHeight", 1080);
        typeof(TrayApp).GetProperty("Recorder").SetValue(app, rec);

        var f = new SettingsForm(app, state == "settings") { ShowInTaskbar = false, AcceptButton = null };
        f.Show();
        Pump(120);

        // the same neutral example data everywhere
        Set(f, "monitors", new List<MonitorInfo> { mon });
        Call(f, "FillMonitors", 0);
        Type item = typeof(SettingsForm).GetNestedType("MicItem", BindingFlags.NonPublic);
        object mi = Activator.CreateInstance(item, true);
        item.GetField("Id").SetValue(mi, "");
        item.GetField("Text").SetValue(mi, L.F("mic.default", MicWord[lang] + " (BlackShark V3 X)"));
        Call(f, "FillPair", Get(f, "mic"), Get(f, "micSet"), new List<object> { mi }, 0);
        ((TextBox)Get(f, "folder")).Text = @"C:\Users\...\Videos\ShRePlay";
        ((TextBox)Get(f, "tempFolder")).Text = @"C:\Users\...\AppData\Local\ShRePlay";

        // lists and fields: 23.2 units tall, as in the real window (Windows adds fixed pixels there, lost at a high scale)
        int tall = (int)Math.Round(23.2 * k);
        foreach (Control c in All(f).ToList())
        {
            var box = c as ComboBox;
            if (box != null)
            {
                SendMessage(box.Handle, 0x0153, (IntPtr)(-1), (IntPtr)(tall - 6));
                SendMessage(box.Handle, 0x0153, (IntPtr)(-1), (IntPtr)(tall - 6 - (box.Height - tall)));
            }
            var text = c as TextBox;
            if (text != null) { text.AutoSize = false; text.Height = tall; }
        }
        Set(f, "savedState", (string)typeof(SettingsForm).GetMethod("StateOf", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new[] { Call(f, "FromForm") }));
        Call(f, "UpdateHints");
        if (state == "recording")
        {
            Set(rec, "recActive", true);
            Set(rec, "recStartedUtc", DateTime.UtcNow.AddSeconds(-83.05));
        }
        f.RefreshStatus();
        f.ActiveControl = null;
        Call(f, "FitToScreen", false);
        Pump(120);
        if (state == "recording") { Set(rec, "recStartedUtc", DateTime.UtcNow.AddSeconds(-83.3)); f.RefreshStatus(); }

        using (var all = new Bitmap(f.Width, f.Height, PixelFormat.Format24bppRgb))
        {
            f.DrawToBitmap(all, new Rectangle(Point.Empty, f.Size));
            using (Graphics g = Graphics.FromImage(all))
                foreach (Control c in All(f)) Redraw(g, f, c, k);
            Point at = f.PointToScreen(Point.Empty);
            var client = new Rectangle(at.X - f.Left, at.Y - f.Top, f.ClientSize.Width, f.ClientSize.Height);
            int w = client.Width / Super, h = client.Height / Super;
            string file = Path.Combine(dir, lang + "-" + state + ".png");
            using (var page = all.Clone(new Rectangle(client.X, client.Y, w * Super, h * Super), PixelFormat.Format24bppRgb))
            using (var small = new Bitmap(w, h, PixelFormat.Format24bppRgb))
            using (Graphics g = Graphics.FromImage(small))
            using (var edge = new ImageAttributes())
            {
                edge.SetWrapMode(WrapMode.TileFlipXY);      // no darker line along the edge
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(page, new Rectangle(0, 0, w, h), 0, 0, page.Width, page.Height, GraphicsUnit.Pixel, edge);
                small.Save(file, ImageFormat.Png);
            }
            var scroller = (Panel)Get(f, "scroller");
            var error = (Label)Get(f, "error"); var notice = (Label)Get(f, "notice");
            Console.WriteLine("{0} {1}x{2} bars={3}/{4} error={5} notice={6}", Path.GetFileName(file), w, h,
                scroller.VerticalScroll.Visible ? "V" : "-", scroller.HorizontalScroll.Visible ? "H" : "-", error.Visible, notice.Visible);
        }
        f.CloseWithoutAsking();
        Pump(40);
    }

    // Lists, fields and check boxes are Windows' own controls: printed at a high scale they keep small arrows and boxes, and
    // lists lose their colours. Drawn here with the colours and proportions measured in the real window (at 125 %).
    // If their look changes in the app, this must follow, or the pictures show the old look.
    static void Redraw(Graphics g, Form f, Control c, float k)
    {
        if (!c.Visible) return;
        Point p = c.PointToScreen(Point.Empty);
        if (c is TextBox) p.Offset(-1, -1);     // its frame lies outside its client area
        var r = new Rectangle(p.X - f.Left, p.Y - f.Top, c.Width, c.Height);
        int line = Math.Max(1, (int)Math.Round(0.8 * k));
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        if (c is Panel && c.BackColor == Color.FromArgb(60, 60, 68))      // the line above the buttons
        {
            using (var b = new SolidBrush(c.BackColor)) g.FillRectangle(b, r.X, r.Y, r.Width, line);
        }
        else if (c is ComboBox)
        {
            r.Height = (int)Math.Round(23.2 * k);
            using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, r);
            int button = (int)Math.Round(17.6 * k);
            var field = Rectangle.FromLTRB(r.Left + line, r.Top + line, r.Right - button, r.Bottom - line);
            using (var b = new SolidBrush(Theme.Input)) g.FillRectangle(b, field);
            using (var b = new SolidBrush(Color.FromArgb(240, 240, 240)))
                g.FillRectangle(b, Rectangle.FromLTRB(r.Right - button + line, r.Top + line, r.Right - line, r.Bottom - line));
            float cx = r.Right - button / 2f, cy = r.Top + r.Height / 2f, hw = 2.3f * k, hh = 1.25f * k;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Color.Black))
                g.FillPolygon(b, new[] { new PointF(cx - hw, cy - hh), new PointF(cx + hw, cy - hh), new PointF(cx, cy + hh) });
            g.SmoothingMode = SmoothingMode.None;
            var text = Rectangle.FromLTRB(field.Left + (int)(3.2 * k), field.Top, field.Right, field.Bottom);
            TextRenderer.DrawText(g, c.Text, c.Font, text, Theme.Text, Theme.Input, flags | TextFormatFlags.Left);
        }
        else if (c is TextBox)
        {
            using (var b = new SolidBrush(Color.FromArgb(100, 100, 100))) g.FillRectangle(b, r);
            var field = Rectangle.Inflate(r, -line, -line);
            using (var b = new SolidBrush(Theme.Input)) g.FillRectangle(b, field);
            bool centre = ((TextBox)c).TextAlign == HorizontalAlignment.Center;
            var text = centre ? field : Rectangle.FromLTRB(field.Left + (int)(1.2 * k), field.Top, field.Right, field.Bottom);
            TextRenderer.DrawText(g, c.Text, c.Font, text, Theme.Text, Theme.Input, flags | (centre ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
        }
        else if (c is CheckBox)
        {
            using (var b = new SolidBrush(Theme.Back)) g.FillRectangle(b, r);
            float side = 12.6f * k, y = r.Top + (r.Height - side) / 2f, pen = 0.8f * k;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Rounded(new RectangleF(r.Left + pen / 2, y + pen / 2, side - pen, side - pen), 2.2f * k))
            using (var b = new SolidBrush(Color.FromArgb(246, 246, 246)))
            using (var line2 = new Pen(Color.FromArgb(138, 138, 138), pen)) { g.FillPath(b, path); g.DrawPath(line2, path); }
            g.SmoothingMode = SmoothingMode.None;
            var text = new Rectangle(r.Left + (int)(18.4 * k), r.Top, (int)(600 * k), r.Height);
            TextRenderer.DrawText(g, c.Text, c.Font, text, Theme.Text, Theme.Back, flags | TextFormatFlags.Left);
        }
    }

    static GraphicsPath Rounded(RectangleF r, float d)
    {
        d *= 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
