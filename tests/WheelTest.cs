using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Windows.Forms;
using ShRePlay;

// The ShRePlay window's "Save" button and mouse wheel (1.6.6):
// - the wheel over a drop-down list or the clip length slider scrolls the page and changes nothing
//   (a plain ComboBox shows that the test would see a change); on Windows a real WM_MOUSEWHEEL is sent;
// - "Save" is grey with nothing to save, green after a change, "Saved ✓" after saving, one width for both texts;
// - closing for ShRePlay's exit does not ask about unsaved changes.
// The window is invisible (opacity 0, not in the taskbar) but it is a real window for a second or two; the window that
// was in front before gets the focus back at the end.
static class WheelTest
{
    static int failures;
    const BindingFlags Inst = BindingFlags.NonPublic | BindingFlags.Instance;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures++;
    }

    static object Get(object o, string name) { return o.GetType().GetField(name, Inst).GetValue(o); }
    static void SetF(object o, string name, object v) { o.GetType().GetField(name, Inst).SetValue(o, v); }

    static void Pump()
    {
        for (int i = 0; i < 5; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
    }

    /// <summary>One notch of the wheel over the middle of a control (negative = towards the user = down).</summary>
    static void Wheel(Control c, int delta)
    {
        Point p = c.PointToScreen(new Point(c.Width / 2, c.Height / 2));
        IntPtr w = new IntPtr(delta << 16), l = new IntPtr((p.Y << 16) | (p.X & 0xFFFF));
        if (Type.GetType("Mono.Runtime") == null) Native.SendMessage(c.Handle, 0x020A /* WM_MOUSEWHEEL */, w, l);
        else
        {
            // mono only pretends to send it: through the control's own message handling instead
            object[] args = { Message.Create(c.Handle, 0x020A, w, l) };
            typeof(Control).GetMethod("WndProc", Inst).Invoke(c, args);
        }
        Pump();
    }

    static int ScrollY(ScrollableControl s) { return -s.AutoScrollPosition.Y; }

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [STAThread]
    static int Main()
    {
        Application.EnableVisualStyles();
        // as Program.cs: buttons measure text with GDI (TextRenderer), like SteadyButton does; with the GDI+ default
        // "Save" came out 3-4 px narrower than "Saved ✓" on Windows
        Application.SetCompatibleTextRenderingDefault(false);
        L.Set("ru");
        var app = (TrayApp)FormatterServices.GetUninitializedObject(typeof(TrayApp));
        var settings = new Settings { MonitorDevice = "", Resolution = 1440, Codec = "h264", BufferSeconds = 150, Language = "ru" };
        SetF(app, "settings", settings);
        var rec = new Recorder("ffmpeg");
        typeof(TrayApp).GetProperty("Recorder").SetValue(app, rec);

        bool mono = Type.GetType("Mono.Runtime") != null;
        IntPtr before = mono ? IntPtr.Zero : GetForegroundWindow();
        var f = new SettingsForm(app, true);    // the settings page: the long one
        f.ShowInTaskbar = false;
        f.Opacity = 0;
        f.Show();
        Pump();
        f.Height = Math.Min(f.Height, 380);     // low enough for the page to scroll
        Pump();
        var scroller = (Panel)Get(f, "scroller");
        var resolution = (ComboBox)Get(f, "resolution");
        var codec = (ComboBox)Get(f, "codec");
        var length = (LengthSlider)Get(f, "length");
        var save = (SteadyButton)Get(f, "save");

        Console.WriteLine("Mouse wheel");
        Check(scroller.VerticalScroll.Visible, "the settings page scrolls in a low window");
        Check(resolution is PageComboBox && codec is PageComboBox, "lists are PageComboBox");

        // the test can see a change: a plain list gets the same message
        var plain = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(0, 0), Width = 120 };
        plain.Items.AddRange(new object[] { "a", "b", "c" });
        f.Controls.Add(plain);
        plain.BringToFront();
        plain.SelectedIndex = 0;
        Pump();
        Wheel(plain, -120);
        Check(plain.SelectedIndex == 1, "plain ComboBox: the wheel changes it (" + plain.SelectedIndex + "), so the test can tell");
        f.Controls.Remove(plain);

        scroller.AutoScrollPosition = Point.Empty;
        Pump();
        int y0 = ScrollY(scroller);
        Wheel(codec, -120);
        int y1 = ScrollY(scroller);
        Check(codec.SelectedIndex == 0, "wheel down over the codec: still H.264 (" + codec.SelectedIndex + ")");
        Check(y1 > y0, "  and the page scrolled down (" + y0 + " -> " + y1 + ")");
        // on Windows by the wheel's 120 like the rest of the page (mono also passes the wheel up on its own: farther)
        int most = scroller.DisplayRectangle.Height - scroller.ClientSize.Height;
        if (!mono)
            Check(y1 - y0 == Math.Min(120, most), "  by one notch: " + (y1 - y0) + " px (page scrolls up to " + most + ")");

        int r0 = resolution.SelectedIndex;
        Wheel(resolution, -120);
        int y2 = ScrollY(scroller);
        Check(resolution.SelectedIndex == r0, "wheel down over the resolution: unchanged (" + r0 + " -> " + resolution.SelectedIndex + ")");
        Check(y2 >= y1, "  and the page scrolled down or is at the end (" + y1 + " -> " + y2 + ")");
        Wheel(resolution, 120);
        int y3 = ScrollY(scroller);
        Check(resolution.SelectedIndex == r0, "wheel up over the resolution: unchanged (" + resolution.SelectedIndex + ")");
        Check(y3 < y2, "  and the page scrolled up (" + y2 + " -> " + y3 + ")");

        scroller.AutoScrollPosition = new Point(0, 0);
        Pump();
        int s0 = length.Seconds, y4 = ScrollY(scroller);
        Wheel(length, -120);
        Check(length.Seconds == s0, "wheel over the clip length slider: unchanged (" + s0 + " -> " + length.Seconds + ")");
        Check(ScrollY(scroller) > y4, "  and the page scrolled down (" + y4 + " -> " + ScrollY(scroller) + ")");

        Console.WriteLine("Save button");
        MethodInfo update = typeof(SettingsForm).GetMethod("UpdateSaveButton", Inst);
        Check(save.Text == L.T("btn.save") && save.BackColor == Theme.Input, "fresh window: grey \"" + save.Text + "\"");
        codec.SelectedIndex = 1;
        Check(save.Text == L.T("btn.save") && save.BackColor == Theme.Accent, "codec changed: green \"" + save.Text + "\"");
        codec.SelectedIndex = 0;
        Check(save.BackColor == Theme.Input, "codec changed back: grey again");
        length.Seconds = 300;
        Check(save.BackColor == Theme.Accent, "clip length changed: green");
        length.Seconds = 150;
        Check(save.BackColor == Theme.Input, "clip length changed back: grey");
        // a click on the grey button changes nothing (it used to turn into "Saved ✓"); here, without the real tray
        // app, saving anything would throw
        bool threw = false;
        try { save.PerformClick(); Pump(); } catch (Exception) { threw = true; }
        Check(!threw && save.Text == L.T("btn.save") && save.BackColor == Theme.Input && !(bool)Get(f, "savedHere"),
              "click on the grey \"Save\": nothing happens (\"" + save.Text + "\")");

        SetF(f, "savedHere", true);     // what a successful SaveSettings leaves (it needs the real tray app)
        update.Invoke(f, null);
        Pump();
        Check(save.Text == L.T("btn.saved") && save.ForeColor == Theme.Accent, "after saving: \"" + save.Text + "\" in green");
        int wSaved = save.Width;
        codec.SelectedIndex = 1;
        Pump();
        Check(save.Text == L.T("btn.save") && save.BackColor == Theme.Accent, "changed after saving: green \"" + save.Text + "\"");
        Check(save.Width == wSaved, "  and the button kept its width (" + wSaved + " / " + save.Width + ")");
        codec.SelectedIndex = 0;
        Pump();
        Check(save.Text == L.T("btn.saved"), "changed back: \"" + save.Text + "\" again");
        threw = false;
        try { save.PerformClick(); Pump(); } catch (Exception) { threw = true; }
        Check(!threw && save.Text == L.T("btn.saved"), "click on \"Saved ✓\": nothing happens");

        SetF(rec, "tempFallbackFor", @"D:\Buffer");     // the notice says "Save" tries the folder again
        update.Invoke(f, null);
        Check(save.BackColor == Theme.Accent && save.Text == L.T("btn.save"), "temporary files folder not working: green \"Save\"");
        SetF(rec, "tempFallbackFor", null);
        update.Invoke(f, null);

        // every language: the button is as wide with either text
        foreach (string code in L.Codes)
        {
            L.Set(code);
            typeof(SettingsForm).GetMethod("ApplyTexts", Inst).Invoke(f, null);
            Pump();
            int a = save.Width;
            codec.SelectedIndex = 1;
            Pump();
            int b = save.Width;
            codec.SelectedIndex = 0;
            Pump();
            Check(a == b && a >= TextRenderer.MeasureText(L.T("btn.saved"), save.Font).Width,
                  code + ": \"" + L.T("btn.saved") + "\" / \"" + L.T("btn.save") + "\" both " + a + " px (" + b + ")");
        }
        L.Set("ru");

        Console.WriteLine("Closing");
        codec.SelectedIndex = 1;
        Check((bool)typeof(SettingsForm).GetMethod("HasChanges", Inst).Invoke(f, null), "a change is not saved");
        f.CloseWithoutAsking();     // what ShRePlay's exit does: no question
        Pump();
        Check(f.IsDisposed, "ShRePlay's exit closes the window without asking");
        if (before != IntPtr.Zero) Native.SetForegroundWindow(before);

        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
