using System;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;
using ShRePlay;

// The "show this window" hotkey (Alt+Z) works both ways (1.6.6): it closes the ShRePlay window when that window is the
// one in front; behind another window or minimized, it brings it to the front and does not close it.
// First with the window in front as the test says (TrayApp.ForegroundWindow), then, on Windows, for real if Windows
// lets the test put its window in front (a process that is not the foreground one may not: then that part is skipped).
// The windows are invisible (opacity 0, not in the taskbar) but real windows for a second; the window that was in front
// before gets the focus back at the end.
static class ToggleTest
{
    static int failures, skipped;
    const BindingFlags Inst = BindingFlags.NonPublic | BindingFlags.Instance;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures++;
    }

    static void SetF(object o, string name, object v) { o.GetType().GetField(name, Inst).SetValue(o, v); }

    static void Pump()
    {
        for (int i = 0; i < 10; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
    }

    static IntPtr RealForeground()
    {
        try { return Native.GetForegroundWindow(); }
        catch (DllNotFoundException) { return IntPtr.Zero; }           // mono on Linux
        catch (EntryPointNotFoundException) { return IntPtr.Zero; }
    }

    static void ToFront(Form f)
    {
        f.Activate();
        try { Native.SetForegroundWindow(f.Handle); }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        Pump();
    }

    /// <summary>The hotkey is pressed.</summary>
    static void Press(TrayApp app)
    {
        try { app.ToggleWindow(); }
        catch (EntryPointNotFoundException) { }     // mono on Linux has no SetForegroundWindow (bringing to the front)
        Pump();
    }

    static SettingsForm Open(TrayApp app)
    {
        var f = new SettingsForm(app);
        f.ShowInTaskbar = false;
        f.Opacity = 0;
        f.Show();
        SetF(app, "settingsForm", f);
        Pump();
        return f;
    }

    static bool Closed(Form f) { return f.IsDisposed || !f.Visible; }

    [STAThread]
    static int Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        L.Set("ru");
        var app = (TrayApp)FormatterServices.GetUninitializedObject(typeof(TrayApp));
        SetF(app, "settings", new Settings { MonitorDevice = "", Resolution = 1440, Codec = "h264", BufferSeconds = 150, Language = "ru" });
        typeof(TrayApp).GetProperty("Recorder").SetValue(app, new Recorder("ffmpeg"));
        IntPtr before = RealForeground();
        var real = TrayApp.ForegroundWindow;

        // ---- the window in front as the test says ----
        SettingsForm f = Open(app);
        var other = new Form { ShowInTaskbar = false, Opacity = 0, Text = "other" };
        other.Show();
        Pump();

        TrayApp.ForegroundWindow = () => other.Handle;
        Press(app);
        Check(!Closed(f), "another window in front: the hotkey does not close ShRePlay's");

        f.WindowState = FormWindowState.Minimized;
        Pump();
        if (f.WindowState != FormWindowState.Minimized)
        {
            Console.WriteLine("  skip minimized: the window did not get minimized (mono without a window manager)");
            skipped++;
        }
        else
        {
            TrayApp.ForegroundWindow = () => f.Handle;      // Windows can call a minimized window the foreground one
            Press(app);
            Check(!Closed(f) && f.WindowState == FormWindowState.Normal, "minimized: the hotkey restores it, does not close it");
        }

        TrayApp.ForegroundWindow = () => f.Handle;
        Press(app);
        Check(Closed(f), "ShRePlay's window in front: the hotkey closes it (nothing changed, nothing asked)");
        Pump();

        // ---- for real, on Windows ----
        TrayApp.ForegroundWindow = real;
        f = Open(app);
        ToFront(f);
        if (RealForeground() != f.Handle)
        {
            Console.WriteLine("  skip for real: Windows did not let the test window to the front");
            skipped++;
        }
        else
        {
            ToFront(other);
            if (RealForeground() == other.Handle)
            {
                Press(app);
                Check(!Closed(f) && RealForeground() == f.Handle, "for real: behind another window, the hotkey brings it to the front");
            }
            Press(app);
            Check(Closed(f), "for real: in front, the hotkey closes it");
        }
        if (!f.IsDisposed) f.CloseWithoutAsking();
        other.Close();
        Pump();

        if (before != IntPtr.Zero) Native.SetForegroundWindow(before);
        Console.WriteLine(failures == 0 ? (skipped == 0 ? "ALL PASSED" : "PASSED, " + skipped + " skipped") : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
