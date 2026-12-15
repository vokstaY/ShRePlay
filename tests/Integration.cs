using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using ShRePlay;

// Runs the real ffmpeg command line (with the Windows-only capture/encoder swapped for test equivalents)
// and feeds it audio through AudioTimeline, exactly like the app does. Two sessions share one origin,
// like after an ffmpeg restart.
static class Integration
{
    static long Now() { return (DateTime.UtcNow.Ticks - 621355968000000000L) / 10; }

    static int Main(string[] args)
    {
        string dir = args[0];
        Directory.CreateDirectory(dir);
        long origin = Now();
        File.WriteAllText(Path.Combine(dir, "origin.txt"), origin.ToString());
        int start = 0;
        for (int session = 0; session < 2; session++)
        {
            start = Session(dir, origin, start, session == 0 ? 9 : 7);
            Thread.Sleep(1500);
        }
        return 0;
    }

    static int Session(string dir, long origin, int startNumber, int seconds)
    {
        string fifo = Path.Combine(dir, "fifo" + startNumber);
        Process.Start("mkfifo", fifo).WaitForExit();
        long launch = Now();
        string a = Recorder.BuildArgs(true, 0, 0, false, 640, 360, false, origin, launch, "X", startNumber, Path.Combine(dir, "seg_%08d.ts"));
        string vfifo = fifo + "v";
        Process.Start("mkfifo", vfifo).WaitForExit();
        a = a.Replace("-f lavfi -i \"ddagrab=output_idx=0:framerate=60:draw_mouse=1\"", "-f rawvideo -pix_fmt gray -video_size 64x36 -framerate 60 -i \"" + vfifo + "\"");
        bool stopVideo = false;
        var vt = new Thread(() =>
        {
            // Emulates desktop capture: a frame every 1/60 s, white while the wall clock is in the first 50 ms of a second.
            try {
            using (var vs = new FileStream(vfifo, FileMode.Open, FileAccess.Write))
            {
                var frame = new byte[64 * 36];
                long nextFrame = Now();
                try
                {
                    while (!stopVideo)
                    {
                        long now = Now();
                        if (now < nextFrame) { Thread.Sleep(1); continue; }
                        nextFrame += 16667;
                        byte val = ((now / 1e6) % 1.0) < 0.05 ? (byte)255 : (byte)0;
                        for (int i = 0; i < frame.Length; i++) frame[i] = val;
                        vs.Write(frame, 0, frame.Length);
                        vs.Flush();
                    }
                }
                catch (IOException) { }
            }
            } catch (IOException) { }
        });
        vt.Start();
        a = a.Replace("\"\\\\.\\pipe\\X\"", "\"" + fifo + "\"");
        int v0 = a.IndexOf("-c:v h264_nvenc"), v1 = a.IndexOf("-colorspace");
        a = a.Replace(" -xerror", ""); v0 = a.IndexOf("-c:v h264_nvenc"); v1 = a.IndexOf("-colorspace");
        a = a.Substring(0, v0) + "-c:v libx264 -preset ultrafast -bf 2 -g 120 -sc_threshold 0 " + a.Substring(v1);
        Console.WriteLine("LAUNCH_REL " + ((launch - origin) / 1e6).ToString("F6"));
        var p = Process.Start(new ProcessStartInfo("ffmpeg", a) { UseShellExecute = false, RedirectStandardInput = true });

        try {
        using (var pipe = new FileStream(fifo, FileMode.Open, FileAccess.Write))
        {
            var tl = new AudioTimeline(pipe);
            var chunk = new FloatBuf();
            double devicePos = 0;
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                long now = Now();
                double target = (now - launch - 20000) * 48000 / 1e6;           // device renders with 20 ms latency
                chunk.Clear();
                while (devicePos + 1 <= target)
                {
                    double abs = launch / 1e6 + devicePos / 48000.0;             // absolute wall time of this sample
                    float v = (abs % 1.0) < 0.05 ? (float)(0.5 * Math.Sin(2 * Math.PI * 1000 * abs)) : 0f;
                    chunk.Add(v, v);
                    devicePos++;
                }
                long expected = (now - launch) * 48000 / 1000000;
                if (chunk.Frames > 0) tl.Push(chunk, expected); else tl.Tick(expected);
                Thread.Sleep(5);
            }
            p.StandardInput.Write("q");
            p.StandardInput.Flush();
            try { while (!p.HasExited) { tl.Tick((Now() - launch) * 48000 / 1000000); Thread.Sleep(5); } } catch (IOException) { }
        }
        } catch (IOException) { }
        p.WaitForExit();
        stopVideo = true;
        vt.Join(2000);
        File.Delete(fifo);
        File.Delete(vfifo);
        int next = 0;
        foreach (string f in Directory.GetFiles(dir, "seg_*.ts"))
        {
            int idx;
            if (Recorder.TryParseIndex(Path.GetFileName(f), out idx)) next = Math.Max(next, idx + 1);
        }
        return next;
    }
}
