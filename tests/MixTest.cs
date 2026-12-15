using System;
using System.Collections.Generic;
using ShRePlay;

// Simulates WASAPI-like sources feeding the mixer and checks that every sample lands where it was captured.
// Sample values encode their capture position (frame index mod 65536 / 65536).
static class MixTest
{
    static int failures;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failures++; }

    // one source: delivers 10 ms packets 'delay' ms after they were captured, its clock runs 'speed' x real time,
    // nothing between gapFrom and gapTo seconds (like loopback when nothing plays)
    static List<double> Run(double speed, double delayMs, double gapFrom, double gapTo, double seconds, out int maxLevel)
    {
        var src = new MixSource();
        var sources = new[] { src };
        const int rate = AudioMixer.Rate;
        var mix = new float[rate / 10 * 2];
        long written = 0;
        double captured = 0;          // device frames captured so far
        var errors = new List<double>();
        maxLevel = 0;
        int packet = rate / 100;
        for (double t = 0; t < seconds; t += 0.005)
        {
            // packets whose capture ended at least delay ago are delivered
            while ((captured + packet) / (rate * speed) + delayMs / 1000.0 <= t)
            {
                double startT = captured / (rate * speed);
                bool silentGap = startT >= gapFrom && startT < gapTo;
                if (!silentGap)
                {
                    var buf = new float[packet * 2];
                    for (int i = 0; i < packet; i++)
                    {
                        double realFrame = (captured + i) / speed;               // capture moment in output frames
                        float v = (float)(((long)Math.Round(realFrame) % 65536) / 65536.0) + 0.001f;
                        buf[2 * i] = v; buf[2 * i + 1] = v;
                    }
                    src.Fifo.Write(buf, buf.Length);
                }
                captured += packet;
                src.ObserveAge((int)((t - captured / (rate * speed)) * rate));
            }
            long target = (long)(t * rate) - AudioMixer.LagFrames;
            long due = target - written;
            while (due > 0)
            {
                int n = (int)Math.Min(due, mix.Length / 2);
                AudioMixer.Mix(mix, n, sources);
                for (int j = 0; j < n; j += 97)
                {
                    float v = mix[2 * j];
                    if (v == 0) continue;
                    double pos = ((v - 0.001f) * 65536.0);
                    double expect = (written + j) % 65536;
                    double e = pos - expect;
                    if (e > 32768) e -= 65536; if (e < -32768) e += 65536;
                    errors.Add(e / rate * 1000.0);    // ms; positive = sample is played too early
                }
                written += n; due -= n;
            }
            maxLevel = Math.Max(maxLevel, src.Fifo.Frames);
        }
        return errors;
    }

    static void Report(string name, List<double> errors, int maxLevel, double maxAbs)
    {
        double sum = 0, worst = 0;
        foreach (double e in errors) { sum += e; worst = Math.Max(worst, Math.Abs(e)); }
        double mean = errors.Count > 0 ? sum / errors.Count : 999;
        Console.WriteLine(string.Format("    {0}: {1} samples, mean {2:F1} ms, worst {3:F1} ms, max FIFO {4} ms",
                                        name, errors.Count, mean, worst, maxLevel * 1000 / AudioMixer.Rate));
        Check(errors.Count > 100 && Math.Abs(mean) < 12 && worst < maxAbs, name);
    }

    static int Main()
    {
        int lvl;
        Report("steady system sound (10 ms delivery delay)", Run(1.0, 10, 99, 99, 20, out lvl), lvl, 25);
        Report("sound stops 2–3 s, then plays again", Run(1.0, 10, 2.0, 3.0, 10, out lvl), lvl, 25);
        Report("microphone clock 0.1 % fast, 60 s", Run(1.001, 10, 99, 99, 60, out lvl), lvl, 35);
        Check(lvl < AudioMixer.Rate * 80 / 1000, "fast clock: FIFO stays small");
        Report("microphone clock 0.1 % slow, 60 s", Run(0.999, 10, 99, 99, 60, out lvl), lvl, 35);
        Report("late delivery (30 ms)", Run(1.0, 30, 99, 99, 10, out lvl), lvl, 40);
        Console.WriteLine(failures == 0 ? "ALL OK" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
