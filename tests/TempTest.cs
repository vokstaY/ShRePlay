using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using ShRePlay;

// Folder for temporary files (buffer pieces, clips being put together): settings, checks, fallback to the default
// folder, tidying up the folder that is no longer used.
// Linux: run with XDG_DATA_HOME pointing to an empty folder (the default folder, %LOCALAPPDATA%\ShRePlay, is there).
// Windows (build.cmd -Test TempTest): uses the real %LOCALAPPDATA%\ShRePlay, so ShRePlay must be closed; also starts
// the recorder for real with a capture program that does not exist (nothing is captured, a few lines go to the logs).
static class TempTest
{
    static int failures;
    static Recorder rec;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures++;
    }

    static object Call(string name, params object[] args)
    {
        return typeof(Recorder).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static).Invoke(rec, args);
    }

    static object Field(string name) { return typeof(Recorder).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rec); }
    static void Field(string name, object v) { typeof(Recorder).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(rec, v); }

    static bool WaitFor(Func<bool> done, int ms)
    {
        for (int i = 0; i < ms / 50 && !done(); i++) Thread.Sleep(50);
        return done();
    }

    static int Main()
    {
        L.Set("en");
        bool windows = Environment.OSVersion.Platform == PlatformID.Win32NT;
        string work;
        if (windows)
        {
            if (Process.GetProcessesByName("ShRePlay").Length > 0)
            {
                Console.WriteLine("Close ShRePlay first: this test uses " + Recorder.DefaultTempRoot);
                return 2;
            }
            string realBuffer = Path.Combine(Recorder.DefaultTempRoot, "buffer");
            if (Directory.Exists(realBuffer) && Directory.GetDirectories(realBuffer, "rec_*").Length > 0)
            {
                Console.WriteLine("An unsaved recording is waiting in " + realBuffer + ": start ShRePlay once (it saves it), close it, run again");
                return 2;
            }
            work = Path.Combine(Path.GetTempPath(), "ShRePlay-TempTest");
            if (Directory.Exists(work)) Directory.Delete(work, true);
        }
        else
        {
            string data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            if (string.IsNullOrEmpty(data) || !Recorder.DefaultTempRoot.StartsWith(data))
            {
                Console.WriteLine("Run with XDG_DATA_HOME=<empty folder>");
                return 2;
            }
            work = Path.Combine(data, "work");
        }
        Directory.CreateDirectory(work);

        Console.WriteLine("Settings");
        var s = new Settings { TempFolder = @"D:\Буфер" };
        var t = new Settings();
        t.Parse(s.Serialize().Split('\n'));
        t.Validate();
        Check(t.TempFolder == @"D:\Буфер", "tempfolder round trip");
        var blank = new Settings();
        blank.Parse(new[] { "tempfolder=   " });
        blank.Validate();
        Check(new Settings().TempFolder == "" && blank.TempFolder == "", "default is empty (= ShRePlay's AppData folder)");
        Check(Recorder.TempRootFor("") == Recorder.DefaultTempRoot && Recorder.TempRootFor(" /x/y ") == Path.Combine("/x/y", "ShRePlay temp"),
              "own subfolder inside the chosen one, never the chosen folder itself");

        Console.WriteLine("Sizes");
        // 1440p H.264 = 32 Mbit/s + 192k audio = 241 MB/min
        long tenMin = Recorder.BufferBytes(false, 1440, 600);
        Check(Math.Abs(tenMin - 2434100000L) < 5000000, "10 min at 1440p H.264 ≈ 2.4 GB (" + tenMin + ")");
        Check(L.Gigabytes(tenMin) == "2.4" && L.Gigabytes(Recorder.MegabytesPerMinute(false, 1440) * 60L * 1000000) == "14",
              "hint numbers: " + L.Gigabytes(tenMin) + " GB, " + L.Gigabytes(Recorder.MegabytesPerMinute(false, 1440) * 60L * 1000000) + " GB/h");
        L.Set("ru");
        Check(L.Gigabytes(tenMin) == "2,4", "decimal comma in Russian: " + L.Gigabytes(tenMin));
        Console.WriteLine("    " + L.F("temp.hint", L.Gigabytes(tenMin), L.Gigabytes(Recorder.MegabytesPerMinute(false, 1440) * 60L * 1000000)));
        L.Set("en");
        Check(Recorder.TempBytesNeeded(false, 1440, 600) > 2 * tenMin, "free space needed: buffer + one clip being put together");

        Console.WriteLine("Checking a folder");
        string a = Path.Combine(work, "a");
        Directory.CreateDirectory(a);
        File.WriteAllText(Path.Combine(a, "users-own-file.txt"), "keep me");
        Check(Recorder.CheckTempFolder(a, 1000, false) == null && !Directory.Exists(Recorder.TempRootFor(a)),
              "usable; only checking leaves nothing behind");
        Check(Recorder.CheckTempFolder(a, 1000, true) == null && Directory.Exists(Recorder.TempRootFor(a))
              && Directory.GetFiles(Recorder.TempRootFor(a)).Length == 0, "kept when used, test file removed");
        string space = Recorder.CheckTempFolder(a, long.MaxValue / 4, false);
        Check(space != null && space.Contains("GB free"), "not enough space: " + space);
        Check(Recorder.CheckTempFolder("relative", 0, false) == L.T("temp.err.local")
              && Recorder.CheckTempFolder(@"\\server\share", 0, false) == L.T("temp.err.local"), "relative and network paths refused");
        string file = Path.Combine(work, "file.txt");
        File.WriteAllText(file, "x");
        string broken = Path.Combine(file, "sub");
        string why = Recorder.CheckTempFolder(broken, 0, false);
        Check(why != null && (why.StartsWith("Can't write to") || why.StartsWith("Windows doesn't let")), "folder that cannot be made: " + why);
        Check(Recorder.CaptureCannotWrite(new[] { "x", "[segment @ 0x1] Failed to open segment 'D:\\a\\seg_00000005.ts'" })
              && Recorder.CaptureCannotWrite(new[] { "Error submitting a packet to the muxer: No space left on device" })
              && !Recorder.CaptureCannotWrite(new[] { "OpenEncodeSessionEx failed: no encode device" }), "ffmpeg write errors recognized");

        Console.WriteLine("Choosing the folder at start");
        rec = new Recorder("/nonexistent/ffmpeg");
        var toasts = new List<string>();
        rec.Notify += (k, title, d) => { lock (toasts) toasts.Add(title + " | " + d); Console.WriteLine("    toast: " + title + " | " + d); };
        Check(Recorder.SamePath(rec.TempRoot, Recorder.DefaultTempRoot), "default folder before the first start");
        string root = (string)Call("PickTempRoot", new Settings { TempFolder = a }, 1440, false);
        Check(root == Recorder.TempRootFor(a) && rec.TempFallbackFor == null && toasts.Count == 0, "chosen folder used");
        root = (string)Call("PickTempRoot", new Settings { TempFolder = broken }, 1440, false);
        Check(Recorder.SamePath(root, Recorder.DefaultTempRoot) && rec.TempFallbackFor == broken && rec.TempProblem == why
              && toasts.Count == 1 && toasts[0].StartsWith(L.T("temp.fallback")), "broken folder: default one, one toast");
        root = (string)Call("PickTempRoot", new Settings { TempFolder = broken }, 1440, false);
        Check(Recorder.SamePath(root, Recorder.DefaultTempRoot) && toasts.Count == 1, "not retried on every restart (no second toast)");
        root = (string)Call("PickTempRoot", new Settings(), 1440, false);
        Check(Recorder.SamePath(root, Recorder.DefaultTempRoot) && rec.TempFallbackFor == null, "back to default: problem forgotten");

        Console.WriteLine("Tidying up the old folder");
        string oldRoot = Recorder.TempRootFor(a), oldBuf = Path.Combine(oldRoot, "buffer");
        Directory.CreateDirectory(oldBuf);
        for (int i = 0; i < 5; i++) File.WriteAllText(Path.Combine(oldBuf, "seg_0000000" + i + ".ts"), "piece");
        // an interrupted recording without any video: saved as "nothing to save" and deleted (no ffmpeg needed)
        string recDir = Path.Combine(oldBuf, "rec_20261215_120000");
        Directory.CreateDirectory(recDir);
        File.WriteAllLines(Path.Combine(recDir, "info.txt"), new[] { "Desktop", DateTime.Now.ToString("o"), "h264", Path.Combine(work, "clips") });
        Directory.CreateDirectory(Path.Combine(oldRoot, "saving"));
        File.WriteAllText(Path.Combine(oldRoot, "saving", "0123.mp4.part"), "half a clip");
        Field("bufferDir", Path.Combine(Recorder.DefaultTempRoot, "buffer"));
        Call("TidyTempFolders", oldRoot, new Settings(), null);
        Check(WaitFor(() => !Directory.Exists(oldRoot), 5000), "old pieces, half-made clip and recording folder removed, then the empty folder");
        Check(Directory.Exists(a) && File.Exists(Path.Combine(a, "users-own-file.txt")), "the chosen folder itself and the user's files stay");
        Check(toasts.Any(x => x.Contains(L.T("rec.novideo"))), "recording found in the old folder was handled");

        Console.WriteLine("Recording that cannot be saved stays on its drive");
        string b = Path.Combine(work, "b");
        string bRec = Path.Combine(Recorder.TempRootFor(b), "buffer", "rec_20261215_130000");
        Directory.CreateDirectory(bRec);
        string aside = (string)Call("MoveAside", bRec);
        Check(aside == Path.Combine(Recorder.TempRootFor(b), "failed", "rec_20261215_130000") && Directory.Exists(aside),
              "moved to failed next to it, not to the default folder: " + aside);

        Console.WriteLine("Folder breaks while recording");
        Field("cfg", new Settings { TempFolder = b });
        Field("bufferDir", Path.Combine(Recorder.TempRootFor(b), "buffer"));
        Check(Call("TempFolderProblem") == null, "working folder: no problem");
        var recent = (List<string>)Field("ffRecent");
        recent.Add("[segment @ 000001] Failed to open segment '" + b + "\\seg_00000042.ts'");
        string capture = (string)Call("TempFolderProblem");
        Check(capture == L.F("temp.err.capture", b), "ffmpeg cannot write there: " + capture);
        recent.Clear();
        Directory.Delete(Recorder.TempRootFor(b), true);
        File.WriteAllText(Recorder.TempRootFor(b), "a file where the folder was (like a drive that is gone)");
        string gone = (string)Call("TempFolderProblem");
        Check(gone != null && (gone.StartsWith("Can't write to") || gone.StartsWith("Windows doesn't let")), "folder gone: " + gone);
        Field("bufferDir", Path.Combine(Recorder.DefaultTempRoot, "buffer"));
        Check(Call("TempFolderProblem") == null, "default folder: never switched away from");
        File.Delete(Recorder.TempRootFor(b));

        // Start needs Windows (precise clock, monitors through DXGI)
        if (windows)
        {
            Console.WriteLine("Start / Update for real (no capture program)");
            rec = new Recorder("/nonexistent/ffmpeg");
            toasts.Clear();
            rec.Notify += (k, title, d) => { lock (toasts) toasts.Add(title + " | " + d); Console.WriteLine("    toast: " + title + " | " + d); };
            var cfg = new Settings { TempFolder = a };
            rec.Start(cfg);
            Check(rec.TempRoot == Recorder.TempRootFor(a) && Directory.Exists(Path.Combine(Recorder.TempRootFor(a), "buffer")), "Start uses the chosen folder");
            File.WriteAllText(Path.Combine(Recorder.TempRootFor(a), "buffer", "seg_00000001.ts"), "piece");
            rec.Update(new Settings());
            Check(Recorder.SamePath(rec.TempRoot, Recorder.DefaultTempRoot) && !Directory.Exists(Recorder.TempRootFor(a)),
                  "Save with the default folder: buffer moves, old folder cleaned and removed");
            rec.Update(new Settings { TempFolder = broken });
            Check(Recorder.SamePath(rec.TempRoot, Recorder.DefaultTempRoot) && rec.TempFallbackFor == broken
                  && toasts.Any(x => x.StartsWith(L.T("temp.fallback"))), "broken choice: default folder + toast");
            File.Delete(file);
            Directory.CreateDirectory(broken);
            rec.Update(new Settings { TempFolder = broken });
            Check(rec.TempRoot == Recorder.TempRootFor(broken) && rec.TempFallbackFor == null, "fixed and saved again: chosen folder used");
            rec.Dispose();
            Check(Directory.GetFiles(Path.Combine(Recorder.TempRootFor(broken), "buffer")).Length == 0, "exit clears the buffer");
        }
        else Console.WriteLine("(Start/Update with a real folder change: Windows only, skipped)");
        if (windows) try { Directory.Delete(work, true); } catch { }

        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
