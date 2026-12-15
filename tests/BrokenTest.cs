using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using ShRePlay;

static class BrokenTest
{
    static int Main(string[] args)
    {
        L.Set("ru");
        var rec = new Recorder("ffmpeg");
        string buffer = (string)typeof(Recorder).GetField("bufferDir", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rec);
        Directory.CreateDirectory(buffer);
        string dir = Path.Combine(buffer, "rec_20261215_125605");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        File.Copy(Path.Combine(args[0], "seg_00000088.ts"), Path.Combine(dir, "seg_00000088.ts"));
        File.WriteAllLines(Path.Combine(dir, "info.txt"), new[] { "Desktop", DateTime.Now.ToString("o"), "h264", args[1] });
        string toast = null;
        rec.Notify += (k, t, d) => { toast = k + " | " + t + " | " + d; Console.WriteLine("    toast: " + toast); };
        var m = typeof(Recorder).GetMethod("FinalizeRecording", BindingFlags.NonPublic | BindingFlags.Instance);
        m.Invoke(rec, new object[] { dir, "Desktop", DateTime.Now, args[1], false, true });
        bool ok = !Directory.Exists(dir) && toast != null && toast.Contains("нет видео");
        Console.WriteLine(ok ? "ALL OK (audio-only recording removed, one message)" : "FAILED");
        return ok ? 0 : 1;
    }
}
