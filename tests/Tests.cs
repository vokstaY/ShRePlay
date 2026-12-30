using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ShRePlay;

static class Tests
{
    static int failures;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures++;
    }

    static int Main()
    {
        Console.WriteLine("Settings");
        var s = new Settings { HotkeyMods = Native.MOD_CONTROL | Native.MOD_SHIFT, HotkeyKey = 0x53,
                               MonitorDevice = @"\\.\DISPLAY2", Resolution = 1080, Codec = "hevc", SaveFolder = @"D:\Клипы", AutoStart = false, Language = "es", BufferSeconds = 150 };
        var t = new Settings();
        t.Parse(s.Serialize().Split('\n'));
        t.Validate();
        Check(t.Language == "es" && t.BufferSeconds == 150 && t.HotkeyMods == s.HotkeyMods && t.HotkeyKey == 0x53 && t.MonitorDevice == @"\\.\DISPLAY2"
              && t.Resolution == 1080 && t.Codec == "hevc" && t.SaveFolder == @"D:\Клипы" && !t.AutoStart, "serialize/parse round trip");
        var bad = new Settings();
        bad.Parse(new[] { "buffer=77", "resolution=999", "codec=vp9", "hotkeykey=999" });
        bad.Validate();
        Check(bad.BufferSeconds == 120 && bad.Resolution == 1440 && bad.Codec == "h264" && bad.HotkeyText == "Alt+F10", "invalid values fall back to defaults");
        var d0 = new Settings();
        Check(d0.PauseText == "Alt+P" && Settings.HotkeyFormat(d0.ShowMods, d0.ShowKey) == "Alt+Z" && d0.RecordText == "Alt+F9" && !d0.GpuNoticeHidden, "defaults: Alt+P pause, Alt+Z window, notice shown");
        var u = new Settings { RecordKey = 0, RecordMods = 0, ShowKey = 0x4B, ShowMods = Native.MOD_CONTROL, GpuNoticeHidden = true };
        var u2 = new Settings(); u2.Parse(u.Serialize().Split('\n')); u2.Validate();
        L.Set("ru");
        Check(u2.RecordKey == 0 && u2.RecordText == "Нет" && u2.ShowKey == 0x4B && u2.ShowMods == Native.MOD_CONTROL && u2.GpuNoticeHidden && u2.PauseText == "Alt+P",
              "removed hotkey (Backspace) stays removed; new fields round trip");
        var dup = new Settings { PauseKey = 0x79, PauseMods = Native.MOD_ALT };
        Check(TrayApp.DuplicateHotkey(dup) == "Alt+F10" && TrayApp.DuplicateHotkey(new Settings()) == null, "same hotkey on two actions is caught");
        var two0 = new Settings { PauseKey = 0, PauseMods = 0, ShowKey = 0, ShowMods = 0 };
        Check(TrayApp.DuplicateHotkey(two0) == null, "two removed hotkeys are not a conflict");
        Console.WriteLine("Graphics card");
        Check(GpuInfo.NvidiaVersion(16, 1012) == 61012 && GpuInfo.NvidiaVersion(15, 6109) == 56109 && GpuInfo.NvidiaVersion(15, 9186) == 59186, "NVIDIA driver from Windows version");
        var g = new GpuInfo { VendorId = GpuInfo.Nvidia, Name = "NVIDIA GeForce RTX 5070" };
        g.SetDriver((32L << 48) | (0L << 32) | (16L << 16) | 1012);
        System.Drawing.Color col;
        string line = GpuNoticeForm.Describe(new System.Collections.Generic.List<GpuInfo> { g }, out col);
        Check(g.NvidiaDriverText == "610.12" && line.Contains("610.12") && line.Contains("подходит") && col == Theme.Accent, "new driver: supported (" + line + ")");
        var old = new GpuInfo { VendorId = GpuInfo.Nvidia, Name = "NVIDIA GeForce GTX 1060" };
        old.SetDriver((32L << 48) | (15L << 16) | 8162);
        line = GpuNoticeForm.Describe(new System.Collections.Generic.List<GpuInfo> { old }, out col);
        Check(line.Contains("581.62") && line.Contains("610") && col == Theme.Starting, "old driver: warning (" + line + ")");
        line = GpuNoticeForm.Describe(new System.Collections.Generic.List<GpuInfo> { new GpuInfo { VendorId = 0x1002, Name = "AMD Radeon RX 7800 XT" } }, out col);
        Check(line.Contains("AMD Radeon") && col == Theme.Error, "no NVIDIA: error (" + line + ")");
        Check(GpuNoticeForm.Describe(new System.Collections.Generic.List<GpuInfo>(), out col) == null, "nothing detected: no line");
        Check(new Settings().HotkeyText == "Alt+F10", "default hotkey Alt+F10");
        Check(new Settings().EffectiveSaveFolder.EndsWith("ShRePlay"), "default folder is Videos/ShRePlay: " + new Settings().EffectiveSaveFolder);
        var odd = new Settings(); odd.Parse(new[] { "buffer=630", "language=zz" }); odd.Validate();
        Check(odd.BufferSeconds == 120 && odd.Language == "", "buffer over 10 min / unknown language rejected");
        var steps = new Settings(); steps.Parse(new[] { "buffer=135" }); steps.Validate();
        var old30 = new Settings(); old30.Parse(new[] { "buffer=270" }); old30.Validate();
        var min = new Settings(); min.Parse(new[] { "buffer=15" }); min.Validate();
        Check(steps.BufferSeconds == 135 && old30.BufferSeconds == 270 && min.BufferSeconds == 120,
              "clip length in 15 s steps (2:15 kept), old 30 s values still valid, below 30 s rejected");
        L.Set("ru"); string ru = L.Duration(90) + " | " + L.Duration(600) + " | " + L.Duration(30);
        L.Set("en"); string en = L.Duration(150) + " | " + L.Duration(135);
        L.Set("es"); string es = L.Duration(150) + " | " + L.T("toast.saved");
        L.Set("en");
        Console.WriteLine("    " + ru + " / " + en + " / " + es);
        Check(ru == "1 мин 30 сек | 10 мин | 30 сек" && en == "2 min 30 sec | 2 min 15 sec" && es == "2 min 30 s | Clip guardado", "durations in 3 languages");
        Check(Settings.HotkeyFormat(Native.MOD_CONTROL | Native.MOD_SHIFT, 0x53) == "Ctrl+Shift+S", "Ctrl+Shift+S text");
        Check(Settings.KeyName(0x31) == "1" && Settings.KeyName(0x7B) == "F12" && Settings.KeyName(0x2D) == "Insert", "key names");

        Console.WriteLine("Segments");
        Check(Recorder.TryParseIndex("seg_00000042.ts", out int idx) && idx == 42, "parse segment index");
        Check(!Recorder.TryParseIndex(@"C:\x\other.ts", out idx), "ignore foreign files");
        var segs = Enumerable.Range(10, 100).Select(i => new Recorder.Segment { Index = i, Path = "p" + i }).ToList();
        var pick = Recorder.PickSegments(segs, 109, 60, -1);
        Check(pick.Count == 60 && pick[0].Index == 50 && pick.Last().Index == 109, "first clip = last 60 pieces (2 min)");
        pick = Recorder.PickSegments(segs, 109, 60, 101);
        Check(pick.Count == 8 && pick[0].Index == 102, "second clip starts right after the previous one (no overlap)");
        pick = Recorder.PickSegments(segs, 109, 60, 109);
        Check(pick.Count == 0, "nothing new -> empty");
        pick = Recorder.PickSegments(segs.Where(x => x.Index != 70).ToList(), 109, 60, -1);
        Check(pick.Count == 59, "gap in pieces (ffmpeg restart) is tolerated");
        Check(Recorder.FormatDuration(124) == "2:04" && Recorder.FormatDuration(30) == "0:30", "duration text");
        Check(Recorder.ClipPieces(120) == 60 && Recorder.ClipPieces(135) == 68 && Recorder.ClipPieces(45) == 23
              && Recorder.ClipPieces(30) == 15 && Recorder.ClipPieces(600) == 300, "odd lengths get one more piece, never less (2:15 = 68 pieces)");
        var cont = new System.Collections.Generic.List<Recorder.Segment> { new Recorder.Segment { Index = 5 }, new Recorder.Segment { Index = 6 } };
        var holes = new System.Collections.Generic.List<Recorder.Segment> { new Recorder.Segment { Index = 5 }, new Recorder.Segment { Index = 9 } };
        Check(!Recorder.HasGaps(cont) && Recorder.HasGaps(holes), "pause leaves a hole in piece numbers");
        Check(Recorder.RemuxArgs(false, true, true, "x.part").Contains("-dts_delta_threshold 1 -f mpegts -i pipe:0")
              && !Recorder.RemuxArgs(true, false, false, "x.part").Contains("dts_delta") && Recorder.RemuxArgs(true, false, false, "x.part").Contains("-tag:v hvc1"),
              "remux closes pause gaps only for recordings with holes");

        Console.WriteLine("Command line");
        string a = Recorder.BuildArgs(false, 1, 65537, 1920, 1080, true, 1765758000123456L, 1765758012500000L, "ShRePlay_1_1", 7, @"C:\buf\seg_%08d.ts");
        Console.WriteLine("    " + a);
        Check(a.Contains("-itsoffset -1765758000.123456 "), "video offset = -origin, exact microseconds");
        Check(a.Contains("-itsoffset 12.376544 "), "audio offset = launch - origin");
        Check(a.Contains("gfxcapture=hmonitor=65537:") && a.Contains(":width=1920:height=1080:resize_mode=scale:scale_mode=bicubic") && !a.Contains("ddagrab"), "downscale via Windows Graphics Capture on the selected monitor");
        string w = Recorder.BuildArgs(false, 0, 99, 2560, 1440, false, 1000000L, 3000000L, "p", 0, "s");
        Check(w.Contains("\"gfxcapture=hmonitor=99:max_framerate=60:capture_cursor=1:width=2560:height=1440:resize_mode=scale:scale_mode=bicubic\"") && w.Contains("-xerror"),
              "native size via Windows Graphics Capture, picture size fixed (a game's resolution is stretched to it); -xerror");
        Check(w.Contains(" -r 60 ") && !w.Contains("fps_mode") && !w.Contains("setpts"), "constant 60 fps (exact 2 s pieces)");
        Check(Recorder.ScaledWidth(2560, 1440, 1080) == 1920 && Recorder.ScaledWidth(3440, 1440, 1080) == 2580 && Recorder.ScaledWidth(1920, 1200, 1080) == 1728, "scaled width keeps aspect, even");
        Check(a.Contains("hevc_nvenc") && a.Contains("-b:v 14M -maxrate 21M"), "HEVC 1080p bitrate");
        Check(a.Contains("-segment_start_number 7"), "continues numbering");
        Check(!a.Contains("thread_queue_size") && a.Contains("-f f32le -ar 48000 -ch_layout stereo -i"), "audio input uses only input options (ffmpeg 8 rule)");
        string b = Recorder.BuildArgs(true, 0, 0, 2560, 1440, false, 1000000L, 3000000L, "p", 0, "s");
        Check(b.Contains("ddagrab=output_idx=0:framerate=60") && !b.Contains("gfxcapture") && b.Contains("h264_nvenc") && b.Contains("-b:v 32M -maxrate 48M") && b.Contains("-preset p4") && b.Contains("-multipass disabled") && !b.Contains("lookahead") && b.Contains("-stats -stats_period 2"), "native 1440p H.264");
        Check(Recorder.MegabytesPerMinute(false, 1440) == 241 && Recorder.MegabytesPerMinute(true, 1440) == 166, "size estimate");

        Console.WriteLine("Game folders");
        Check(GameDetector.LibraryFolderName(@"D:\SteamLibrary\steamapps\common\The Witcher 3\bin\x64\witcher3.exe") == "The Witcher 3", "Steam library name");
        Check(GameDetector.LibraryFolderName(@"C:\Program Files\Epic Games\Fortnite\FortniteGame\Binaries\Win64\x.exe") == "Fortnite", "Epic name");
        Check(GameDetector.LibraryFolderName(@"C:\XboxGames\Forza Horizon 5\Content\ForzaHorizon5.exe") == "Forza Horizon 5", "Xbox name");
        Check(GameDetector.LibraryFolderName(@"C:\Program Files\Google\Chrome\chrome.exe") == null, "non-game path");
        Check(GameDetector.GameName(@"C:\Stuff\game.exe", "game", "Kingdom Come: Deliverance II") == "Kingdom Come Deliverance II", "title sanitized (no ':')");
        Check(GameDetector.Sanitize("  Bad|Name?  . ") == "BadName" && GameDetector.Sanitize("CON") == "CON_", "sanitize");

        string acf = "\"AppState\"\n{\n\t\"appid\"\t\t\"570\"\n\t\"name\"\t\t\"Dota 2\"\n\t\"installdir\"\t\t\"dota 2 beta\"\n}";
        Check(GameDetector.AcfValue(acf, "name") == "Dota 2" && GameDetector.AcfValue(acf, "installdir") == "dota 2 beta", "Steam appmanifest parsing");
        Console.WriteLine("Monitors");
        Check(Monitors.TrailingNumber(@"\\.\DISPLAY12", 1) == 12 && Monitors.TrailingNumber("", 3) == 3, "display number");
        var mons = new System.Collections.Generic.List<MonitorInfo>
        {
            new MonitorInfo { DeviceName = @"\\.\DISPLAY6", DevicePath = @"\\?\DISPLAY#SAM7392#5&1", Primary = true },
            new MonitorInfo { DeviceName = @"\\.\DISPLAY7", DevicePath = @"\\?\DISPLAY#ACI27F1#5&2" },
        };
        Check(Monitors.Pick(mons, @"\\?\DISPLAY#ACI27F1#5&2") == mons[1] && Monitors.Pick(mons, @"\\.\DISPLAY7") == mons[1]
              && Monitors.Pick(mons, @"\\.\DISPLAY2") == mons[0], "monitor chosen by its own id, renamed DISPLAYn falls back to main");
        {
            // display settings changed: what happens to the capture (log of 15.12.2026: game at 1440×1080 on the same HMONITOR)
            System.Func<int, int, int, int, MonitorInfo> m = (x, y, wd, ht) => new MonitorInfo
            {
                DeviceName = @"\\.\DISPLAY1", DevicePath = @"\\?\DISPLAY#SAM7392#5&1", Handle = 55772629, Rotation = 1,
                Bounds = new System.Drawing.Rectangle(x, y, wd, ht),
            };
            var start = new System.Drawing.Size(2560, 1440);
            MonitorInfo desk = m(0, 0, 2560, 1440), game = m(0, 0, 1440, 1080);
            Check(Recorder.Classify(desk, m(0, 0, 2560, 1440), start, false, false) == Recorder.DisplayChange.Same, "nothing changed: capture goes on");
            Check(Recorder.Classify(desk, game, start, false, true) == Recorder.DisplayChange.Follow
                  && Recorder.Classify(game, m(0, 0, 2560, 1440), start, false, false) == Recorder.DisplayChange.Follow,
                  "game in fullscreen switches the resolution and back: capture and buffer stay");
            Check(Recorder.Classify(desk, m(0, 0, 1920, 1080), start, false, false) == Recorder.DisplayChange.Restart,
                  "new desktop resolution with no fullscreen program in front: restart at the new size");
            Check(Recorder.Classify(desk, m(1280, 0, 2560, 1440), start, false, false) == Recorder.DisplayChange.Follow,
                  "only moved (another monitor changed): capture goes on");
            Check(Recorder.Classify(desk, game, start, true, true) == Recorder.DisplayChange.Restart, "desktop duplication cannot follow a new size");
            MonitorInfo other = m(0, 0, 1920, 1080); other.Handle = 383388515; other.DevicePath = @"\\?\DISPLAY#ACI27F1#5&2";
            MonitorInfo turned = m(0, 0, 1440, 2560); turned.Rotation = 2;
            MonitorInfo renamed = m(0, 0, 2560, 1440); renamed.DeviceName = @"\\.\DISPLAY6";
            Check(Recorder.Classify(desk, other, start, false, true) == Recorder.DisplayChange.Restart
                  && Recorder.Classify(desk, turned, start, false, true) == Recorder.DisplayChange.Restart
                  && Recorder.Classify(desk, renamed, start, false, false) == Recorder.DisplayChange.Restart
                  && Recorder.Classify(desk, null, start, false, false) == Recorder.DisplayChange.Restart
                  && Recorder.Classify(null, desk, start, false, false) == Recorder.DisplayChange.Restart,
                  "another screen, turned, renamed, unplugged: restart");
        }
        Console.WriteLine("ffmpeg errors / two GPUs");
        L.Set("ru");
        Check(Recorder.ExplainFfmpeg(new[] { "x", "[h264_nvenc @ 0] Driver does not support the required nvenc API version. Required: 13.1 Found: 13.0" }) == L.T("ff.driver")
              && Recorder.ExplainFfmpeg(new[] { "[h264_nvenc @ 0] OpenEncodeSessionEx failed: no encode device (1): (no details)" }) == L.T("ff.otherGpu")
              && Recorder.ExplainFfmpeg(new[] { "[out#0/segment] Nothing was written into output file" }) == null, "known ffmpeg failures explained");
        var hybrid = new System.Collections.Generic.List<GpuInfo> { new GpuInfo { VendorId = 0x8086, Name = "Intel" }, new GpuInfo { VendorId = GpuInfo.Nvidia, Name = "RTX PRO 500" } };
        Check(GpuInfo.IsHybrid(hybrid) && !GpuInfo.IsHybrid(new System.Collections.Generic.List<GpuInfo> { hybrid[1] })
              && !GpuInfo.IsHybrid(new System.Collections.Generic.List<GpuInfo> { hybrid[0] }), "laptop with Intel + NVIDIA recognized");
        {
            string two = Recorder.BuildArgs(false, 0, 99, 2560, 1440, false, 1765758000123456L, 1765758012500000L, "p", 0, "s", false, true);
            Console.WriteLine("    " + two);
            Check(two.Contains("-init_hw_device d3d11va=nv,vendor_id=0x10de -filter_hw_device nv "), "two GPUs: the capture is put on the NVIDIA card by name");
            Check(two.Contains("-filter_complex \"gfxcapture=hmonitor=99:max_framerate=60:capture_cursor=1:width=2560:height=1440:resize_mode=scale:scale_mode=bicubic"
                               + ",setpts=(RTCTIME-1765758000123456)/1000000/TB[v]\" -map \"[v]\" -map 0:a:0 -copyts -r 60 "),
                  "two GPUs: same capture and wall-clock timestamps in a filter graph (an \"-f lavfi\" input cannot be given a device)");
            Check(!two.Contains("-f lavfi") && !two.Contains("use_wallclock") && two.Contains("-itsoffset 12.376544 -f f32le"), "two GPUs: audio is the only input, same offset");
            string twoDda = Recorder.BuildArgs(true, 0, 99, 2560, 1440, false, 1000000L, 3000000L, "p", 0, "s", false, true);
            Check(twoDda == Recorder.BuildArgs(true, 0, 99, 2560, 1440, false, 1000000L, 3000000L, "p", 0, "s"), "two GPUs: desktop duplication stays on the monitor's card");
            Check(!w.Contains("init_hw_device") && !w.Contains("filter_complex") && w.Contains(" -map 0:v:0 -map 1:a:0 -copyts -r 60 "), "one GPU: command line as before");
            Check(Recorder.ExplainFfmpeg(new[] { "[AVHWDeviceContext @ 0] Failed to find d3d11va adapter by vendor id 0x10de" }) == L.T("ff.noNvidia"), "NVIDIA card gone: explained");
        }
        Console.WriteLine("Microphone / pieces");
        var mic = new Settings { Mic = "{0.0.1.00000000}.{abc}" };
        var mic2 = new Settings(); mic2.Parse(mic.Serialize().Split('\n')); mic2.Validate();
        var mic3 = new Settings(); mic3.Parse(new[] { "mic=none" });
        Check(mic2.Mic == "{0.0.1.00000000}.{abc}" && new Settings().Mic == "" && mic3.Mic == "none", "microphone setting round trip (default = Windows default)");
        Check(TsCut.HasSps(new byte[] { 0, 0, 0, 1, 0x67, 0x64 }, 6) && TsCut.HasSps(new byte[] { 0, 0, 1, 0x42, 1 }, 5)
              && !TsCut.HasSps(new byte[] { 0, 0, 1, 0x65, 0x88, 0, 0, 1, 0x41 }, 9), "SPS found in H.264 / HEVC, not in a plain frame");

        Console.WriteLine("Audio");
        Resampler();
        Timeline();

        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }

    static void Resampler()
    {
        // 44.1 kHz sine -> 48 kHz, fed in uneven chunks; check length and continuity.
        var r = new LinearResampler(44100, 48000);
        var outBuf = new FloatBuf();
        int total = 0;
        var rnd = new Random(1);
        long n = 0;
        while (total < 44100)
        {
            int frames = Math.Min(rnd.Next(100, 900), 44100 - total);
            var inp = new float[frames * 2];
            for (int i = 0; i < frames; i++) { float v = (float)Math.Sin(2 * Math.PI * 440 * (n + i) / 44100.0); inp[2 * i] = v; inp[2 * i + 1] = v; }
            n += frames; total += frames;
            r.Process(inp, frames, outBuf);
        }
        Check(Math.Abs(outBuf.Frames - 48000) <= 2, "1 s at 44.1 kHz -> " + outBuf.Frames + " frames at 48 kHz");
        double maxErr = 0;
        for (int i = 0; i < outBuf.Frames - 2; i++)
        {
            double expect = Math.Sin(2 * Math.PI * 440 * i / 48000.0);
            maxErr = Math.Max(maxErr, Math.Abs(outBuf.Data[2 * i] - expect));
        }
        Check(maxErr < 0.01, "resampled sine matches (max error " + maxErr.ToString("F4") + ")");
    }

    static void Timeline()
    {
        // Virtual 10-minute run: device clock 150 ppm fast, 10 ms packets with jitter, 20 ms latency,
        // silence periods without packets, one 400 ms stall. The stream must stay locked to the clock.
        var ms = new MemoryStream();
        var tl = new AudioTimeline(ms);
        var rnd = new Random(7);
        const int R = 48000;
        double devicePos = 0;          // frames produced by the "device"
        long maxDev = 0, maxDevAfterWarmup = 0;
        var chunk = new FloatBuf();
        for (long tMs = 0; tMs < 600000; tMs += 5)
        {
            long expected = tMs * R / 1000;
            bool silentPeriod = (tMs / 1000) % 60 >= 40 && (tMs / 1000) % 60 < 50;   // 10 s of nothing every minute
            bool stall = tMs >= 300000 && tMs < 300400;
            chunk.Clear();
            double target = (tMs - 20) * R / 1000.0 * 1.00015;                         // what the device has rendered
            if (!silentPeriod && !stall && rnd.NextDouble() < 0.6)
            {
                int frames = (int)(target - devicePos);
                if (frames > 0) { for (int i = 0; i < frames; i++) chunk.Add(0.1f, 0.1f); devicePos += frames; }
            }
            else if (silentPeriod) devicePos = Math.Max(devicePos, target);           // device skips while silent
            if (chunk.Frames > 0) tl.Push(chunk, expected); else tl.Tick(expected);
            long dev = Math.Abs(tl.Written - expected);
            maxDev = Math.Max(maxDev, dev);
            if (tMs > 1000) maxDevAfterWarmup = Math.Max(maxDevAfterWarmup, dev);
        }
        Check(ms.Length == tl.Written * 8, "bytes written match frame count");
        Check(maxDevAfterWarmup < R * 0.5, "stays within " + (maxDevAfterWarmup * 1000 / R) + " ms of the clock over 10 min (limit 500)");
        long finalDev = Math.Abs(tl.Written - 600000L * R / 1000);
        Check(finalDev < R * 0.1, "ends " + (finalDev * 1000 / R) + " ms from the clock");
        double corrected = (tl.Dropped + 0.0) / R;
        Console.WriteLine("    dropped " + tl.Dropped + " frames, inserted " + tl.Inserted + " frames (silence + duplicates)");
    }
}
