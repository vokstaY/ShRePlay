using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ShRePlay;

// Problem report: personal data removed, log tails, mailto length, crash marker.
// Run with XDG_DATA_HOME pointing to an empty folder (logs and reports go there on Linux).
static class ReportTest
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures++;
    }

    static int Main()
    {
        Console.WriteLine("Scrubber");
        var sc = new Scrubber(new[] { @"C:\Users\Mykola" }, "Mykola", new[] { "DESKTOP-MYK0LA1" },
                              new[] { "Headset (Mykola's AirPods Pro)", "Микрофон (Realtek(R) Audio)" });
        string log = string.Join("\r\n", new[]
        {
            @"2026-12-15 19:00:01.000 saved C:\Users\Mykola\Videos\ShRePlay\Counter-Strike 2\15.12.2026 - 19.00.00.mp4 (120 s)",
            @"START ffmpeg -i ""C:/Users/Mykola/AppData/Local/ShRePlay/buffer/seg%05d.ts""",
            @"temp C:\Users\MYKOLA~1\AppData\Local\Temp\x.tmp and c:\users\mykola\desktop",
            @"Windows blocked saving to C:\Users\Mykola2\Videos (controlled folder access?)",
            @"other profile D:\Users\anna\Videos; public C:\Users\Public\Videos",
            @"audio: microphone ""Headset (Mykola's AirPods Pro)"" 48000 Hz, 1 ch",
            @"audio: microphone ""USB Mic of Mykola (unplugged)"" 44100 Hz, 2 ch",
            @"device Микрофон (Realtek(R) Audio) lost",
            @"host DESKTOP-MYK0LA1 user mykola, MykolaFps stays, \\DESKTOP-MYK0LA1\share",
        });
        string clean = sc.Apply(log);
        Console.WriteLine(Indent(clean));
        Check(clean.IndexOf("Mykola", StringComparison.OrdinalIgnoreCase) < 0 || clean.Contains("MykolaFps"), "user name gone (except inside other words)");
        Check(clean.Contains("MykolaFps"), "whole words only: MykolaFps untouched");
        Check(clean.Contains(@"%USERPROFILE%\Videos\ShRePlay\Counter-Strike 2\"), "profile path → %USERPROFILE%, rest of the path kept");
        Check(clean.Contains("%USERPROFILE%/AppData/Local/ShRePlay"), "forward-slash path");
        Check(clean.Contains(@"%USERPROFILE%\AppData\Local\Temp") && !clean.Contains("MYKOLA~1"), "short 8.3 profile path");
        Check(clean.Contains(@"%USERPROFILE%\desktop"), "different letter case");
        Check(clean.Contains(@"to %USERPROFILE%\Videos (controlled"), "another user starting with the same name: whole folder name replaced");
        var spaced = new Scrubber(new[] { @"C:\Users\Mykola Petrenko" }, "Mykola Petrenko", new string[0], new string[0]);
        Check(spaced.Apply(@"C:\Users\Mykola Petrenko\Videos, Mykola Petrenko") == @"%USERPROFILE%\Videos, <user>", "user name with a space");
        Check(clean.Contains(@"D:\Users\anna") == false && clean.Contains(@"%USERPROFILE%\Videos; public C:\Users\Public\Videos"), "any user's folder; Public stays");
        Check(clean.Contains("microphone \"<microphone>\" 48000") && clean.Contains("microphone \"<microphone>\" 44100"), "microphone names in the log, also unplugged ones");
        Check(clean.Contains("device <microphone> lost") && !clean.Contains("Realtek"), "known microphone names anywhere");
        Check(clean.Contains("host <computer> user <user>") && clean.Contains(@"\\<computer>\share"), "computer name and user name");

        var shortName = new Scrubber(new string[0], "Al", new[] { "PC" }, new string[0]);
        Check(shortName.Apply("Alpha PC Al") == "Alpha PC Al", "names shorter than 3 letters are left alone");
        var cyr = new Scrubber(new[] { @"C:\Users\Микола" }, "Микола", new string[0], new string[0]);
        Check(cyr.Apply(@"C:\Users\Микола\Видео, Микола, Миколаїв") == @"%USERPROFILE%\Видео, <user>, Миколаїв", "Cyrillic user name");

        Console.WriteLine("Log tail");
        string dir = Path.Combine(Path.GetTempPath(), "shreplay-report-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "app.log");
        var oldLines = new List<string>();
        for (int i = 1; i <= 300; i++) oldLines.Add("old " + i);
        File.WriteAllLines(path + ".old", oldLines.ToArray());
        File.WriteAllLines(path, new[] { "new 1", "new 2", "new 3" });
        List<string> tail = BugReport.TailLines(path, 10);
        Check(tail.Count == 10 && tail[0] == "old 294" && tail[6] == "old 300" && tail[9] == "new 3", "short log is filled from .old");
        var many = new List<string>();
        for (int i = 1; i <= 500; i++) many.Add("line " + i);
        File.WriteAllLines(path, many.ToArray());
        tail = BugReport.TailLines(path, 200);
        Check(tail.Count == 200 && tail[0] == "line 301" && tail[199] == "line 500", "last 200 lines");
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            Check(BugReport.TailLines(path, 5).Count == 5, "readable while the app writes to it");
        Check(BugReport.TailLines(Path.Combine(dir, "missing.log"), 5).Count == 0 && BugReport.TailLines(null, 5).Count == 0, "missing log: nothing");

        Console.WriteLine("E-mail");
        string m = BugReport.Mailto("ShRePlay 1.6.6: отчёт об ошибке", "Hello world\nline 2");
        Check(m.StartsWith("mailto:shreplay.support@gmail.com?subject=ShRePlay%201.6.6%3A%20", StringComparison.Ordinal), "address and encoded subject: " + m.Substring(0, 70));
        Check(m.EndsWith("&body=Hello%20world%0D%0Aline%202", StringComparison.Ordinal), "short body kept, CRLF, spaces as %20");
        var longText = new StringBuilder();
        for (int i = 0; i < 400; i++) longText.Append("Длинное описание проблемы 😀 ");
        string lm = BugReport.Mailto("Тема", longText.ToString());
        Check(lm.Length <= BugReport.MaxMailto && lm.Length > BugReport.MaxMailto - 40, "long Cyrillic body cut to fit: " + lm.Length + " chars");
        Check(Uri.UnescapeDataString(lm.Substring(lm.IndexOf("&body=") + 6)).EndsWith("…"), "cut body ends with …");
        bool decodes = true;
        try { Uri.UnescapeDataString(lm); } catch { decodes = false; }
        Check(decodes, "no broken surrogate pairs");

        Console.WriteLine("Report");
        Log.Init();
        Check(Log.Dir != null && Log.Dir.StartsWith(Environment.GetEnvironmentVariable("XDG_DATA_HOME") ?? "/nonexistent"), "logs go to the test folder: " + Log.Dir);
        string user = Environment.UserName;
        Log.Info("test: saved " + Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Videos", "x.mp4") + " on " + Environment.MachineName);
        Log.Write(Log.FfmpegLog, "ffmpeg line one");
        L.Set("ru");
        var s = new Settings { RecordKey = 0, RecordMods = 0, Mic = "{0.0.1.00000000}.{6c1a7e3c-secret}", SaveFolder = "" };
        var rec = new Recorder("ffmpeg");
        string report = BugReport.Build(s, rec, true, "2026-12-15 crashed:\r\nSystem.NullReferenceException", null);
        Console.WriteLine(Indent(report));
        Check(report.Contains("== System ==") && report.Contains("== Settings ==") && report.Contains("== State ==") && report.Contains("== Last crash ==")
              && report.Contains("== app.log (last 200 lines) ==") && report.Contains("== ffmpeg.log (last 200 lines) =="), "all sections");
        Check(report.Contains("record none") && !report.Contains("record Нет"), "removed hotkey shown as none, in English");
        Check(report.Contains("Microphone: a chosen one") && !report.Contains("secret"), "microphone device id not in the report");
        Check(report.Contains("Language: ru") && report.Contains("Capture border: Windows did not allow"), "language and border state");
        Check(report.Contains("ffmpeg line one") && report.Contains("NullReferenceException"), "ffmpeg log and crash text included");
        if (Environment.MachineName.Length >= 3)
            Check(!report.Contains(Environment.MachineName) && report.Contains("on <computer>"), "computer name removed from the log");
        else Console.WriteLine("  skip computer name check: this machine is called \"" + Environment.MachineName + "\" (under 3 letters are left alone)");
        Check(report.Contains(@"%USERPROFILE%") && !report.Contains(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + Path.DirectorySeparatorChar), "user folder removed (Linux path)");
        string full = BugReport.Compose("  клип не сохранился  ", report);
        Check(full.StartsWith("ShRePlay problem report, ") && full.Contains("== What happened ==" + Environment.NewLine + "клип не сохранился" + Environment.NewLine), "user's words first");
        Check(BugReport.Compose("", report).Contains("(not filled in)"), "empty description marked");
        string sum = BugReport.Summary(report);
        Check(sum.StartsWith("ShRePlay: ") && sum.Contains("Windows: ") && !sum.Contains("app.log"), "summary line for the e-mail: " + sum.Replace("\r\n", " | "));
        string saved = BugReport.Save(full);
        Check(File.Exists(saved) && File.ReadAllText(saved, Encoding.UTF8) == full && Path.GetFileName(saved).StartsWith("ShRePlay-report-"), "saved: " + saved);
        for (int i = 0; i < 12; i++) File.WriteAllText(Path.Combine(BugReport.ReportsDir, "ShRePlay-report-2000-01-01_00-00-" + i.ToString("D2") + ".txt"), "x");
        BugReport.Save(full);
        Check(Directory.GetFiles(BugReport.ReportsDir, "ShRePlay-report-*.txt").Length == 10, "only the 10 newest reports kept");

        Console.WriteLine("Crash marker");
        CrashGuard.End();
        File.Delete(Path.Combine(Log.Dir, "crash.txt"));
        CrashGuard.Begin();
        Check(CrashGuard.FindPreviousCrash() == null && File.Exists(Path.Combine(Log.Dir, "running.txt")), "clean previous run: nothing to offer, marker written");
        CrashGuard.RecordCrash(new InvalidOperationException("boom"));
        CrashGuard.Begin();      // next start
        string crash = CrashGuard.FindPreviousCrash();
        Check(crash != null && crash.Contains("InvalidOperationException: boom") && !File.Exists(Path.Combine(Log.Dir, "crash.txt")), "crash recorded, offered once on next start");
        CrashGuard.End();
        Check(!File.Exists(Path.Combine(Log.Dir, "running.txt")), "clean exit removes the marker");

        Console.WriteLine("Strings");
        bool all = true;
        foreach (string code in L.Codes)
        {
            L.Set(code);
            foreach (string k in new[] { "report.button", "tray.report", "report.title", "report.intro", "report.crash", "report.what", "report.what.hint",
                                          "report.body", "report.send", "report.show", "report.copy", "report.copied", "report.copyfail", "report.sent",
                                          "report.nomail", "report.savefail", "report.address", "report.mail.subject", "report.mail.paste",
                                          "crash.title", "crash.text", "crash.view", "crash.later" })
                if (L.T(k) == k || L.T(k).Length == 0) { all = false; Console.WriteLine("    missing " + code + " " + k); }
            if (!L.F("report.intro", BugReport.Email).Contains(BugReport.Email) || !L.F("report.sent", BugReport.Email).Contains(BugReport.Email)) all = false;
        }
        Check(all, "report strings in ru / en / es");

        try { Directory.Delete(dir, true); } catch { }
        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }

    static string Indent(string s)
    {
        var sb = new StringBuilder();
        foreach (string l in s.Split('\n')) sb.Append("      | ").Append(l.TrimEnd('\r')).Append('\n');
        return sb.ToString().TrimEnd('\n');
    }
}
