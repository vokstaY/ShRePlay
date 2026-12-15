using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using ShRePlay;

// Drives the recorder's manual recording with pause/resume on real MPEG-TS pieces (made by Linux ffmpeg, piece i
// covers source time 2i..2i+2 s, PTS = 1001.4 s + t), with a simulated clock, then checks the cuts in the final MP4.
static class PauseTest
{
    static Recorder rec;
    static string src, buffer;
    static int failures;
    static double simT;    // simulated "now" in source seconds

    static object Field(string name) { return typeof(Recorder).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rec); }
    static void Field(string name, object v) { typeof(Recorder).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(rec, v); }
    static object Call(string name, params object[] a)
    {
        var m = typeof(Recorder).GetMethods(BindingFlags.NonPublic | BindingFlags.Instance)
                                .First(x => x.Name == name && x.GetParameters().Length == a.Length);
        return m.Invoke(rec, a);
    }

    static void Piece(int i)
    {
        string n = "seg_" + i.ToString("D8") + ".ts";
        File.Copy(Path.Combine(src, n), Path.Combine(buffer, n), true);
    }
    static void Pieces(int from, int to) { for (int i = from; i <= to; i++) Piece(i); }

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures++;
    }

    static int[] Linked()
    {
        string dir = (string)Field("recDir");
        return Directory.GetFiles(dir, "seg_*.ts").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f).Substring(4))).OrderBy(x => x).ToArray();
    }

    static int Main(string[] args)
    {
        src = args[0];
        string videos = args[1];
        L.Set("ru");
        if (Directory.Exists(videos)) Directory.Delete(videos, true);
        rec = new Recorder("ffmpeg");
        buffer = (string)Field("bufferDir");
        if (Directory.Exists(buffer)) Directory.Delete(buffer, true);
        Directory.CreateDirectory(buffer);
        rec.Notify += (k, t, d) => Console.WriteLine("    toast: " + k + " | " + t + " | " + d);
        rec.NowTicks = () => (long)Math.Round((1001.4 + simT) * 90000);

        long first3 = TsCut.FirstVideoPts(Path.Combine(src, "seg_00000003.ts"));
        Check(first3 == (long)Math.Round(1007.4 * 90000), "piece 3 starts at PTS " + first3 / 90000.0);

        var cfg = new Settings { BufferSeconds = 30, SaveFolder = videos, Codec = "h264", RecordKey = 0x78, RecordMods = 1, PauseKey = 0x50, PauseMods = 1 };
        Field("cfg", cfg);
        Field("mon", new MonitorInfo { Bounds = new Rectangle(0, 0, 160, 120), Number = 1 });
        Field("running", true);
        Field("sessionFirstSegment", Path.Combine(buffer, "seg_00000000.ts"));
        Field("lastSegmentChangeUtc", DateTime.UtcNow.AddDays(1));     // "healthy" for the whole test
        Process sleeper = Process.Start(new ProcessStartInfo("sleep", "600") { UseShellExecute = false });
        Field("ff", sleeper);
        try
        {
            // ---- 1: long pause: cut exactly at the press, continue 1–3 s before resume ----
            Pieces(0, 5);
            Call("StartRecording");
            Check(rec.ManualRecording && (int)Field("recStartIndex") == 5, "recording starts at the piece being written (5)");
            Pieces(6, 9);
            Call("LinkRecording", false);
            simT = 19.0;
            Call("PauseRecording");
            Check(rec.ManualPaused && (int)Field("recPausePiece") == 9 && (int)Field("recIncludeUpTo") == 10, "pause at 19.0 s: piece 9 cut, 10 kept for safety");
            Pieces(10, 40);
            Call("LinkRecording", false);
            Call("DeleteOldSegments");
            Check(Linked().SequenceEqual(Enumerable.Range(5, 6)), "while paused only pieces 5..10 are linked");
            int oldest = Directory.GetFiles(buffer, "seg_*.ts").Select(f => int.Parse(Path.GetFileNameWithoutExtension(f).Substring(4))).Min();
            Check(oldest == 23, "buffer keeps rolling during the pause (oldest " + oldest + ")");
            simT = 80.5;
            Call("ResumeRecording");
            Check(!rec.ManualPaused && (int)Field("recStartIndex") == 39, "resume at 80.5 s continues from piece 39 (78.0 s, 2.5 s lead-in)");
            Pieces(41, 44);
            Call("LinkRecording", false);
            new Thread(() => { Thread.Sleep(400); Piece(45); }).Start();
            Call("StopRecording");
            string[] outs = Directory.GetFiles(Path.Combine(videos, "Desktop"), "*.mp4");
            Check(outs.Length == 1, "file 1 saved");
            if (outs.Length == 1) Console.WriteLine("RESULT1 " + outs[0] + " expect 21.0 s: 10..19 then 78..90");

            // ---- 2: pause shorter than the lead-in (nothing to cut), then stop while paused ----
            Thread.Sleep(1100);
            Call("StartRecording");
            Check((int)Field("recStartIndex") == 45, "second recording starts at 45 (90 s)");
            simT = 90.5; Call("PauseRecording");
            simT = 91.5; Call("ResumeRecording");
            Check((int)Field("recStartIndex") == 45, "1 s pause: lead-in reaches back before the pause, nothing cut");
            Pieces(46, 47);
            Call("LinkRecording", false);
            simT = 95.0; Call("PauseRecording");
            Pieces(48, 52);
            Call("LinkRecording", false);
            Call("StopRecording");
            outs = Directory.GetFiles(Path.Combine(videos, "Desktop"), "*.mp4").OrderBy(x => x).ToArray();
            Check(outs.Length == 2, "file 2 saved (stopped while paused)");
            if (outs.Length == 2) Console.WriteLine("RESULT2 " + outs[1] + " expect 5.0 s: 90..95");

            // ---- 3: a 4-second pause like in the user's test ----
            Thread.Sleep(1100);
            Pieces(53, 53);
            Call("StartRecording");                                 // 106 s
            simT = 107.0; Call("PauseRecording");
            Pieces(54, 55);
            simT = 111.0; Call("ResumeRecording");                  // newest 55 starts at 110.0 = 1 s lead-in
            Check(File.ReadAllLines(Path.Combine((string)Field("recDir"), "info.txt")).Last() == "resume=55", "4 s pause: continues from piece 55 (110 s), 107..110 cut");
            Pieces(56, 57);
            Call("LinkRecording", false);
            new Thread(() => { Thread.Sleep(400); Piece(58); }).Start();
            Call("StopRecording");
            outs = Directory.GetFiles(Path.Combine(videos, "Desktop"), "*.mp4").OrderBy(x => x).ToArray();
            Check(outs.Length == 3, "file 3 saved");
            if (outs.Length == 3) Console.WriteLine("RESULT3 " + outs[2] + " expect 5.0 s: 106..107 then 110..114");

            // ---- 4: cuts survive a crash (from info.txt) ----
            var cuts = Recorder.ParseCuts(new[] { "Desktop", "x", "h264", "y", "pause=100,5", "resume=9", "pause=200,12", "resume=none", "pause=300,15" });
            Check(cuts.Count == 2 && Recorder.CutoffFor(cuts, 5) == 100 && Recorder.CutoffFor(cuts, 9) == -1
                  && Recorder.CutoffFor(cuts, 12) == -1 && Recorder.CutoffFor(cuts, 16) == 300, "pauses read back from info.txt");

            rec.TogglePauseAsync().Wait();
        }
        finally
        {
            try { sleeper.Kill(); } catch { }
            Field("ff", null);
        }
        Console.WriteLine(failures == 0 ? "ALL OK" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
