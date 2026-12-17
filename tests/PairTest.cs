using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.Serialization;
using System.Windows.Forms;
using ShRePlay;

// Monitor and microphone on both pages of the ShRePlay window (1.6.6): the main page and the settings page each have
// a list, and the two lists of a pair always show the same choice, whichever one was changed. What is saved, the hints
// and the "Save" button follow either list; a language change and a re-fill keep the choice in both.
// The window is invisible (opacity 0, not in the taskbar) but it is a real window for a second.
static class PairTest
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
    static object Call(object o, string name, params object[] args) { return o.GetType().GetMethod(name, Inst).Invoke(o, args); }

    static void Pump()
    {
        for (int i = 0; i < 5; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
    }

    [STAThread]
    static int Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        L.Set("ru");
        var app = (TrayApp)FormatterServices.GetUninitializedObject(typeof(TrayApp));
        var settings = new Settings { MonitorDevice = "", Resolution = 1440, Codec = "h264", BufferSeconds = 150, Language = "ru" };
        SetF(app, "settings", settings);
        typeof(TrayApp).GetProperty("Recorder").SetValue(app, new Recorder("ffmpeg"));

        var f = new SettingsForm(app, true);
        f.ShowInTaskbar = false;
        f.Opacity = 0;
        f.Show();
        Pump();
        var monitor = (ComboBox)Get(f, "monitor");
        var monitorSet = (ComboBox)Get(f, "monitorSet");
        var mic = (ComboBox)Get(f, "mic");
        var micSet = (ComboBox)Get(f, "micSet");
        var save = (Button)Get(f, "save");
        var resolutionHint = (Label)Get(f, "resolutionHint");
        var sizeHint = (Label)Get(f, "sizeHint");
        Func<Settings> fromForm = () => (Settings)Call(f, "FromForm");
        Func<bool> green = () => save.BackColor == Theme.Accent;

        Check(monitor.Parent == Get(f, "mainPage") && mic.Parent == Get(f, "mainPage"), "main page: monitor and microphone");
        Check(monitorSet.Parent == Get(f, "settingsPage") && micSet.Parent == Get(f, "settingsPage"), "settings page: monitor and microphone");

        // two monitors: the main one (1440p) and a 1080p one beside it
        var monitors = new List<MonitorInfo>
        {
            new MonitorInfo { Number = 1, Primary = true, DeviceName = @"\\.\DISPLAY1", DevicePath = @"\\?\DISPLAY#AAA#1", Bounds = new Rectangle(0, 0, 2560, 1440) },
            new MonitorInfo { Number = 2, DeviceName = @"\\.\DISPLAY2", DevicePath = @"\\?\DISPLAY#BBB#2", Bounds = new Rectangle(2560, 0, 1920, 1080) },
        };
        SetF(f, "monitors", monitors);
        Call(f, "FillMonitors", 0);
        SetF(f, "savedState", (string)typeof(SettingsForm).GetMethod("StateOf", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { fromForm() }));
        Call(f, "UpdateSaveButton");
        Check(monitor.Items.Count == 2 && monitorSet.Items.Count == 2, "both monitor lists have both monitors");
        Check(monitor.SelectedIndex == 0 && monitorSet.SelectedIndex == 0 && !green(), "both on the main monitor, nothing to save");

        // chosen on the settings page: the main page, what is saved, the resolution hint and "Save" follow
        monitorSet.SelectedIndex = 1;
        Pump();
        Check(monitor.SelectedIndex == 1, "monitor 2 on the settings page -> main page shows monitor 2");
        Check(fromForm().MonitorDevice == @"\\?\DISPLAY#BBB#2", "what would be saved is monitor 2");
        Check(resolutionHint.Text == L.F("res.lower", 1920, 1080), "resolution hint for the 1080p monitor");
        Check(green(), "\"Save\" is green");

        // and back on the main page: the settings page follows, nothing left to save
        monitor.SelectedIndex = 0;
        Pump();
        Check(monitorSet.SelectedIndex == 0 && fromForm().MonitorDevice == "", "main monitor on the main page -> settings page too");
        Check(!green(), "\"Save\" grey again");

        // microphone: "no microphone" on the settings page
        int none = micSet.Items.Count - 1;
        Check(mic.Items.Count == micSet.Items.Count && mic.Items.Count >= 2, "both microphone lists have the same items (" + mic.Items.Count + ")");
        micSet.SelectedIndex = none;
        Pump();
        Check(mic.SelectedIndex == none && fromForm().Mic == AudioPipeWriter.MicNone, "\"no microphone\" on the settings page -> main page and what is saved");
        Check(sizeHint.Text == L.F("size.hint", Recorder.MegabytesPerMinute(false, 1440)), "size hint without the microphone");

        // another language: the lists are filled again, both keep their choice and the labels change on both pages
        monitorSet.SelectedIndex = 1;
        Pump();
        L.Set("en");
        Call(f, "ApplyTexts");
        Pump();
        Check(monitor.SelectedIndex == 1 && monitorSet.SelectedIndex == 1, "language change keeps monitor 2 in both lists");
        Check(mic.SelectedIndex == mic.Items.Count - 1 && micSet.SelectedIndex == micSet.Items.Count - 1, "language change keeps \"no microphone\" in both lists");
        Check(((Label)Get(f, "monitorSetLabel")).Text == "Monitor" && ((Label)Get(f, "micSetLabel")).Text == "Microphone"
              && monitorSet.Text.StartsWith("Monitor 2"), "settings page in English: " + monitorSet.Text);

        // the chosen microphone is unplugged: shown as such in both lists, still the one that is saved
        Call(f, "FillMics", "{0.0.1.00000000}.{gone}");
        Check(mic.SelectedIndex == 1 && micSet.SelectedIndex == 1 && mic.Text == L.T("mic.missing") && micSet.Text == L.T("mic.missing"),
              "unplugged microphone in both lists");
        Check(fromForm().Mic == "{0.0.1.00000000}.{gone}", "the unplugged microphone is still what is saved");

        f.CloseWithoutAsking();
        Pump();
        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
