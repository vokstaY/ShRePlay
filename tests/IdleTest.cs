using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using ShRePlay;

// "Pause when idle": IdleWatch with simulated input, gamepad and sound; the recorder pausing and going on again;
// the settings. Run under Xvfb (the recorder's restart looks at the monitors).
static class IdleTest
{
    static int failures;
    static Recorder rec;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures++;
    }

    static bool Gone(int pid)
    {
        try { using (var p = Process.GetProcessById(pid)) return p.HasExited; }
        catch (ArgumentException) { return true; }
    }

    static object Field(string name) { return typeof(Recorder).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rec); }
    static void Field(string name, object v) { typeof(Recorder).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(rec, v); }

    /// <summary>Calls the recorder; a restart under mono stops at the Windows-only precise clock, after the state changed.</summary>
    static object Call(string name, params object[] a)
    {
        var m = typeof(Recorder).GetMethods(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public)
                                .First(x => x.Name == name && x.GetParameters().Length == a.Length);
        try { return m.Invoke(rec, a); }
        catch (TargetInvocationException ex) when (ex.InnerException is EntryPointNotFoundException)
        {
            Console.WriteLine("    (" + name + ": restart stops at the Windows clock under mono)");
            return null;
        }
    }

    /// <summary>The idle check of the recorder's 2-second maintenance (the rest of it needs Windows' clock).</summary>
    static bool Tick()
    {
        // Maintain: "if (!running || idlePaused) return;" first, then PauseIfIdle
        if (!(bool)Field("running") || rec.IdlePaused) return false;
        return (bool)Call("PauseIfIdle");
    }

    static int Main()
    {
        L.Set("en");

        Console.WriteLine("Settings");
        var s = new Settings { RamBuffer = true, IdlePauseMinutes = 10 };
        var t = new Settings();
        t.Parse(s.Serialize().Split('\n'));
        t.Validate();
        Check(t.RamBuffer && t.IdlePauseMinutes == 10, "rambuffer=1 and idlepause=10 are kept");
        t = new Settings();
        t.Parse(new[] { "idlepause=7", "rambuffer=0" });
        t.Validate();
        Check(!t.RamBuffer && t.IdlePauseMinutes == 0, "idlepause=7 (not a choice) becomes 0 = never");
        t = new Settings();
        t.Parse(new[] { "buffer=120" });
        t.Validate();
        Check(!t.RamBuffer && t.IdlePauseMinutes == 0, "an older settings.ini: disk buffer, never pauses");

        Console.WriteLine("IdleWatch");
        long now = 1000000;
        uint input = 500;
        bool pad = false;
        float peak = 0;
        var w = new IdleWatch(false) { NowMs = () => now, LastInputTick = () => input, GamepadActive = () => pad, SoundPeak = () => peak };
        Check(w.IdleMilliseconds == 0 && w.Poll() == null, "off: never idle, nothing looked at");
        w.Minutes = 5;
        Check(w.Poll() == null, "first look only learns the last input time");
        now += 4 * 60000;
        Check(w.Poll() == null && w.IdleMilliseconds == 4 * 60000, "4 min of nothing: idle for 4 min");
        input += 4 * 60000;
        Check(w.Poll() == "mouse or keyboard" && w.IdleMilliseconds == 0, "a key or the mouse: active again");
        now += 6 * 60000;
        peak = 0.0008f;       // about −62 dB: hiss, dither
        Check(w.Poll() == null && w.IdleMilliseconds == 6 * 60000, "near-silence (" + IdleWatch.Decibels(peak) + ") does not count");
        peak = 0.05f;
        string what = w.Poll();
        Check(what != null && what.StartsWith("sound") && w.IdleMilliseconds == 0, "sound counts: " + what);
        peak = 0;
        now += 60000;
        pad = true;
        Check(w.Poll() == "gamepad" && w.IdleMilliseconds == 0, "the gamepad counts (Windows itself does not count it as input)");
        pad = false;
        now += 30000;
        w.Minutes = 0;
        Check(w.IdleMilliseconds == 0 && w.Poll() == null, "turned off: not idle");
        now += 60 * 60000;
        w.Minutes = 10;
        Check(w.IdleMilliseconds == 0, "turned on again: counting starts now, not from the last input an hour ago");
        w.Dispose();

        Console.WriteLine("Recorder");
        rec = new Recorder("ffmpeg");
        rec.Notify += (k, ti, d) => Console.WriteLine("    toast: " + k + " | " + ti + " | " + d);
        long idle = 0;
        rec.IdleMilliseconds = () => idle;
        string buffer = (string)Field("bufferDir");
        var mem = new MemoryBuffer();
        var c = mem.Begin(0);
        var packet = new byte[188];
        packet[0] = 0x47; packet[1] = 0x01; packet[2] = 0x00; packet[3] = 0x10;    // one packet of something: piece 0
        c.Feed(packet, 0, 188);
        Field("memory", mem);
        var cfg = new Settings { BufferSeconds = 120, IdlePauseMinutes = 5 };
        Field("cfg", cfg);
        Field("mon", new MonitorInfo { Bounds = new Rectangle(0, 0, 320, 180), Number = 1 });
        Field("running", true);
        Field("sessionFirstSegment", Path.Combine(buffer, "seg_00000000.ts"));
        Field("lastSegmentChangeUtc", DateTime.UtcNow.AddDays(1));
        Process sleeper = Process.Start(new ProcessStartInfo("sleep", "600") { UseShellExecute = false });
        int sleeperId = sleeper.Id;
        Field("ff", sleeper);
        MethodInfo maintain = typeof(Recorder).GetMethod("Maintain", BindingFlags.NonPublic | BindingFlags.Instance);
        try
        {

        idle = 4 * 60000 + 59000;
        Tick();
        Check(!rec.IdlePaused && Field("ff") != null, "4:59 of nothing with 5 min chosen: still recording");

        Field("recActive", true);
        idle = 60 * 60000;
        Tick();
        Check(!rec.IdlePaused, "a recording (Start recording) is never paused, even after an hour");
        Field("recActive", false);

        int gen = (int)Field("generation");
        Tick();
        Check(rec.IdlePaused, "5 min of nothing: buffer paused");
        Check(Field("ff") == null && Gone(sleeperId), "ffmpeg stopped (no capture, no encoder, no writing)");
        Check(mem.List().Count == 0, "the buffer is emptied (in memory: its memory goes back)");
        Check((int)Field("generation") == gen + 1 && (int)Field("lastSavedIndex") == -1, "a new buffer begins when it goes on");
        Check(!rec.IsRecording && !rec.IsStarting, "status is neither recording nor starting (the window says paused)");
        maintain.Invoke(rec, new object[] { null });
        Check(rec.IdlePaused && Field("ff") == null, "the watchdog does not start ffmpeg again while paused");

        Call("ActivitySeen", "mouse or keyboard");
        Check(!rec.IdlePaused, "any activity: it goes on (a full start)");
        Check((DateTime.UtcNow - (DateTime)Field("idleResumedUtc")).TotalSeconds < 5, "and remembers when");
        Field("running", true);
        Field("ff", null);
        Field("nextRestartUtc", DateTime.MaxValue);
        Tick();
        Check(!rec.IdlePaused, "not paused again in the first seconds, while IdleWatch may not have seen the key yet");

        Field("idleResumedUtc", DateTime.UtcNow.AddMinutes(-1));
        Tick();
        Check(rec.IdlePaused, "still nothing a minute later: paused again");
        Field("cfg", cfg);
        var off = cfg.Clone();
        off.IdlePauseMinutes = 0;
        Field("running", true);
        Call("Update", off);
        Check(!rec.IdlePaused, "turning the setting off goes on at once");

        Field("cfg", cfg);
        Field("running", true);
        Field("idleResumedUtc", DateTime.MinValue);
        Tick();
        Check(rec.IdlePaused, "paused again");
        Field("running", true);
        Call("SaveClip");
        Check(!rec.IdlePaused, "the clip hotkey wakes it (and says the buffer was paused)");
        }
        finally { try { if (!Gone(sleeperId)) Process.GetProcessById(sleeperId).Kill(); } catch { } }

        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
