using System;
using System.IO;
using System.Linq;
using System.Reflection;
using ShRePlay;

static class RecTest
{
    static int Main(string[] args)
    {
        string src = args[0], work = args[1];
        if (Directory.Exists(work)) Directory.Delete(work, true);
        string recDir = Path.Combine(work, "buffer", "rec_20261215_041500");
        Directory.CreateDirectory(recDir);
        foreach (string f in Directory.GetFiles(src, "seg_*.ts").OrderBy(x => x).Skip(1).Take(5)) File.Copy(f, Path.Combine(recDir, Path.GetFileName(f)));
        File.WriteAllLines(Path.Combine(recDir, "info.txt"), new[] { "Dota 2", "2026-12-15T04:15:00.0000000+01:00", "h264", Path.Combine(work, "Videos") });

        var rec = new Recorder("ffmpeg");
        string got = null;
        rec.Notify += (k, t, d) => { got = k + " | " + t + " | " + d; Console.WriteLine("    toast: " + got); };
        L.Set("ru");
        var q = typeof(Recorder).GetMethod("QueueFinalize", BindingFlags.NonPublic | BindingFlags.Instance);
        q.Invoke(rec, new object[] { recDir, new Settings(), true });
        for (int i = 0; i < 100 && got == null; i++) System.Threading.Thread.Sleep(100);

        string[] outs = Directory.Exists(Path.Combine(work, "Videos", "Dota 2")) ? Directory.GetFiles(Path.Combine(work, "Videos", "Dota 2")) : new string[0];
        Console.WriteLine("    files: " + string.Join(", ", outs.Select(Path.GetFileName)));
        bool ok = outs.Length == 1 && outs[0].EndsWith("15.12.2026 - 04.15.00 (восстановлено).mp4") && !Directory.Exists(recDir) && got.StartsWith("Success");
        Console.WriteLine(Recorder.FormatDuration(3725) == "1:02:05" ? "  ok   hours format" : "  FAIL hours format");
        Console.WriteLine(ok ? "  ok   recovered recording -> mp4, pieces folder removed" : "  FAIL recovery");
        return ok ? 0 : 1;
    }
}
