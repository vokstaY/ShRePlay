using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using ShRePlay;

// "Keep the buffer in RAM" with a real (Linux) ffmpeg: the same input is cut into pieces once by ffmpeg's segment muxer
// (files, as on the disk) and once by MemoryBuffer from one MPEG-TS stream on standard output. The pieces must match;
// then a clip and a manual recording are saved from memory, and the recorder falls back to the disk when memory is short.
// Run: mono RamTest.exe <empty work folder>   (needs ffmpeg and ffprobe in PATH; XDG_DATA_HOME = an empty folder)
static class RamTest
{
    static int failures;
    static Recorder rec;

    static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures++;
    }

    static object Field(string name) { return typeof(Recorder).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rec); }
    static void Field(string name, object v) { typeof(Recorder).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(rec, v); }
    static object Call(string name, params object[] a)
    {
        var m = typeof(Recorder).GetMethods(BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public)
                                .First(x => x.Name == name && x.GetParameters().Length == a.Length);
        return m.Invoke(rec, a);
    }

    static string Run(string exe, string args, string stdoutFile = null)
    {
        var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using (var p = Process.Start(psi))
        {
            string err = null;
            var t = new Thread(() => err = p.StandardError.ReadToEnd());
            t.Start();
            string output = null;
            if (stdoutFile != null) using (var f = File.Create(stdoutFile)) p.StandardOutput.BaseStream.CopyTo(f);
            else output = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            t.Join();
            if (p.ExitCode != 0) Console.WriteLine("    " + exe + " failed: " + err);
            return output;
        }
    }

    static byte[] Bytes(MemoryPiece p)
    {
        using (Stream s = p.OpenRead())
        using (var ms = new MemoryStream())
        {
            s.CopyTo(ms);
            return ms.ToArray();
        }
    }

    static int Pid(byte[] b, int off) { return ((b[off + 1] & 0x1F) << 8) | b[off + 2]; }

    static double Seconds(string file)
    {
        string d = Run("ffprobe", "-v error -show_entries format=duration -of csv=p=0 \"" + file + "\"").Trim();
        double v;
        return double.TryParse(d, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : -1;
    }

    static int Frames(string file)
    {
        string d = Run("ffprobe", "-v error -count_frames -select_streams v:0 -show_entries stream=nb_read_frames -of csv=p=0 \"" + file + "\"")
                   .Split('\n').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0) ?? "";      // MPEG-TS lists it under the program too
        int v;
        return int.TryParse(d, out v) ? v : -1;
    }

    static int Main(string[] args)
    {
        string work = args[0];
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        L.Set("en");

        // ---- the same encoder settings as the app (x264 instead of NVENC): 60 fps, a key frame every 120 frames
        string src = Path.Combine(work, "src.nut");
        Run("ffmpeg", "-hide_banner -loglevel error -f lavfi -i testsrc=size=320x180:rate=60 -f lavfi -i sine=frequency=1000:sample_rate=48000 "
                      + "-t 21 -c:v rawvideo -c:a pcm_s16le \"" + src + "\"");
        const string encode = "-map 0:v:0 -map 0:a:0 -copyts -r 60 -c:v libx264 -preset ultrafast -bf 2 -g 120 -sc_threshold 0 -c:a aac -b:a 192k";
        string files = Path.Combine(work, "files");
        Directory.CreateDirectory(files);
        Run("ffmpeg", "-hide_banner -loglevel error -itsoffset 1000 -i \"" + src + "\" " + encode
                      + " -f segment -segment_format mpegts -segment_time 2 -segment_time_delta 0.05 -segment_start_number 0"
                      + " -reset_timestamps 0 -max_muxing_queue_size 4096 \"" + Path.Combine(files, "seg_%08d.ts") + "\"");
        string stream = Path.Combine(work, "stream.ts");
        Run("ffmpeg", "-hide_banner -loglevel error -itsoffset 1000 -i \"" + src + "\" " + encode + " -max_muxing_queue_size 4096 -f mpegts pipe:1", stream);
        string[] segFiles = Directory.GetFiles(files, "seg_*.ts").OrderBy(f => f).ToArray();
        byte[] all = File.ReadAllBytes(stream);

        Console.WriteLine("Cutting one stream into pieces");
        var mem = new MemoryBuffer();
        var cutter = mem.Begin(0);
        var rnd = new Random(7);
        for (int off = 0; off < all.Length;)
        {
            int n = Math.Min(all.Length - off, 1 + rnd.Next(70000));      // pipe reads of any size, not whole packets
            cutter.Feed(all, off, n);
            off += n;
        }
        cutter.End();
        List<MemoryPiece> pieces = mem.List();
        Check(pieces.Count == segFiles.Length && pieces.Count >= 10, pieces.Count + " pieces in memory, " + segFiles.Length + " piece files from the segment muxer");
        Check(pieces.All(p => p.Complete), "every piece is complete after the end of the stream");
        Check(pieces.Select(p => p.Index).SequenceEqual(Enumerable.Range(0, pieces.Count)), "numbered 0, 1, 2… without holes");
        Check(mem.Bytes >= all.Length && mem.Bytes < all.Length + pieces.Count * (long)MemoryBuffer.ChunkSize, "memory held: " + mem.Bytes / 1024 + " KB for a " + all.Length / 1024 + " KB stream");

        var joined = new MemoryStream();
        foreach (MemoryPiece p in pieces) { byte[] b = Bytes(p); joined.Write(b, 0, b.Length); }
        Check(joined.ToArray().SequenceEqual(all), "pieces joined again are exactly ffmpeg's stream (tables before key frames went with them)");

        bool firstPts = true, headers = true, startTables = true;
        for (int i = 0; i < pieces.Count && i < segFiles.Length; i++)
        {
            long a, b;
            using (Stream s = pieces[i].OpenRead()) a = TsCut.FirstVideoPts(s);
            b = TsCut.FirstVideoPts(segFiles[i]);
            if (a != b) { firstPts = false; Console.WriteLine("    piece " + i + ": memory " + a + ", file " + b); }
            byte[] bytes = Bytes(pieces[i]);
            string tmp = Path.Combine(work, "piece.ts");
            File.WriteAllBytes(tmp, bytes);
            if (!TsCut.StartsWithHeaders(tmp)) headers = false;
            // PAT and PMT before the first audio or video packet
            bool pat = false, pmt = false;
            for (int off = 0; off + 188 <= bytes.Length; off += 188)
            {
                int pid = Pid(bytes, off);
                if (pid == 0) pat = true;
                else if (pid == 0x1000) pmt = pat;
                else if (pid != 0x11) break;
            }
            if (!(pat && pmt)) startTables = false;
        }
        Check(firstPts, "each piece starts at the same video frame as the segment muxer's file");
        Check(headers, "each piece starts with the stream headers (SPS), like a file");
        Check(startTables, "each piece starts with PAT and PMT");
        long p0, p1;
        using (Stream s = pieces[3].OpenRead()) p0 = TsCut.FirstVideoPts(s);
        using (Stream s = pieces[4].OpenRead()) p1 = TsCut.FirstVideoPts(s);
        Check(p1 - p0 == 2 * TsCut.TicksPerSecond, "pieces are 2 s apart (" + (p1 - p0) / 90000.0 + " s)");

        // a stream whose tables do not come right before the key frames: copies are put at the start of each piece
        var sparse = new MemoryStream();
        for (int off = 0; off + 188 <= all.Length; off += 188)
        {
            int pid = Pid(all, off);
            bool table = pid == 0 || pid == 0x1000 || pid == 0x11;
            if (table && off > 188 * 8) continue;       // only the first tables stay
            sparse.Write(all, off, 188);
        }
        var mem2 = new MemoryBuffer();
        var c2 = mem2.Begin(5);
        byte[] sp = sparse.ToArray();
        c2.Feed(sp, 0, sp.Length);
        c2.End();
        List<MemoryPiece> p2 = mem2.List();
        bool copies = p2.Count == pieces.Count && p2[0].Index == 5;
        foreach (MemoryPiece p in p2.Skip(1))
        {
            byte[] b = Bytes(p);
            if (Pid(b, 0) != 0 || Pid(b, 188) != 0x1000) copies = false;
        }
        Check(copies, "without tables before key frames each piece still starts with copies of PAT and PMT (from piece 5)");
        string clip2 = Path.Combine(work, "sparse.ts");
        using (var f = File.Create(clip2)) foreach (MemoryPiece p in p2.Skip(4).Take(3)) { byte[] b = Bytes(p); f.Write(b, 0, b.Length); }
        Check(Frames(clip2) == 360, "three such pieces play as 6 s of video (" + Frames(clip2) + " frames)");

        Console.WriteLine("Reading and dropping");
        using (Stream held = pieces[0].OpenRead())
        {
            pieces[0].Remove();
            Check(!mem.List().Contains(pieces[0]), "a dropped piece leaves the list");
            var tmpbuf = new byte[188];
            Check(held.Read(tmpbuf, 0, 188) == 188 && tmpbuf[0] == 0x47, "a reader that had it open still reads it whole");
        }
        try { pieces[0].OpenRead(); Check(false, "a dropped piece cannot be opened"); }
        catch (FileNotFoundException) { Check(true, "a dropped piece cannot be opened (FileNotFoundException, like a deleted file)"); }

        Console.WriteLine("Pump: ffmpeg's standard output read like the app does");
        var mem3 = new MemoryBuffer();
        var psi = new ProcessStartInfo("ffmpeg", "-hide_banner -loglevel error -itsoffset 1000 -i \"" + src + "\" " + encode + " -max_muxing_queue_size 4096 -f mpegts pipe:1")
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardInput = true };
        using (var proc = Process.Start(psi))
        {
            var pump = new Thread(() => mem3.Pump(proc.StandardOutput.BaseStream, 40));
            pump.Start();
            proc.WaitForExit();
            Check(pump.Join(5000), "the reader ends with ffmpeg");
        }
        Check(mem3.List().Count == pieces.Count && mem3.List()[0].Index == 40 && mem3.Failure == null, mem3.List().Count + " pieces from the pipe, numbered from 40");

        Console.WriteLine("Recorder with the buffer in memory");
        string buffer = Path.Combine(work, "temp", "buffer"), videos = Path.Combine(work, "Videos");
        Directory.CreateDirectory(buffer);
        rec = new Recorder("ffmpeg");
        var toasts = new List<string>();
        rec.Notify += (k, t, d) => { lock (toasts) toasts.Add(k + " | " + t + " | " + d); Console.WriteLine("    toast: " + k + " | " + t + " | " + d); };
        var full = new MemoryBuffer();
        var cf = full.Begin(0);
        cf.Feed(all, 0, all.Length);
        cf.End();
        Field("memory", full);
        Field("bufferDir", buffer);
        var cfg = new Settings { BufferSeconds = 15, SaveFolder = videos, Codec = "h264", RamBuffer = true };
        Field("cfg", cfg);
        Field("mon", new MonitorInfo { Bounds = new Rectangle(0, 0, 320, 180), Number = 1 });
        Field("running", true);
        Field("sessionFirstSegment", Path.Combine(buffer, "seg_00000000.ts"));
        Check(rec.InMemory && rec.Describe().EndsWith("buffer in RAM"), "status says so: " + rec.Describe());
        full.List().Last().Remove();        // the stream's last piece is only 1 s long
        Call("SaveClip");
        string[] clips = Directory.Exists(videos) ? Directory.GetFiles(videos, "*.mp4", SearchOption.AllDirectories) : new string[0];
        Check(clips.Length == 1, "a clip was saved from memory");
        if (clips.Length == 1)
        {
            double sec = Seconds(clips[0]);
            Check(Math.Abs(sec - 16) < 0.2, "15 s clip = 8 pieces = " + sec.ToString("F2", CultureInfo.InvariantCulture) + " s");
            Check(Frames(clips[0]) == 960, "with every frame (" + Frames(clips[0]) + " frames)");
        }
        Check(Directory.GetFiles(buffer, "seg_*").Length == 0, "nothing of the buffer was written to the temporary files folder");

        // manual recording: pieces are written to the recording's folder as they go, then put together as usual
        Field("lastSegmentChangeUtc", DateTime.UtcNow.AddDays(1));
        Process sleeper = Process.Start(new ProcessStartInfo("sleep", "600") { UseShellExecute = false });
        Field("ff", sleeper);
        // the recording starts at the newest piece, as if pieces 0..4 were the buffer and 5 is being written
        full.List().Where(p => p.Index > 5).ToList().ForEach(p => p.Remove());
        Call("StartRecording");
        Check(rec.ManualRecording && (int)Field("recStartIndex") == 5, "recording starts at piece 5");
        var more = full.Begin(6);
        byte[] rest = Bytes(pieces[6]);     // feed pieces 6..9 again as new ones
        foreach (int i in new[] { 6, 7, 8, 9 }) { byte[] b = Bytes(pieces[i]); more.Feed(b, 0, b.Length); }
        more.End();
        Call("LinkRecording", false);
        string recDir = (string)Field("recDir");
        Check(Directory.GetFiles(recDir, "seg_*.ts").Length >= 4, Directory.GetFiles(recDir, "seg_*.ts").Length + " pieces of the recording written to its folder");
        try { sleeper.Kill(); } catch { }
        sleeper.WaitForExit();
        Call("StopRecording");
        string[] recs = Directory.GetFiles(videos, "*.mp4", SearchOption.AllDirectories).Except(clips).ToArray();
        Check(recs.Length == 1 && !Directory.Exists(recDir), "the recording was saved and its folder removed");
        if (recs.Length == 1) Check(Math.Abs(Seconds(recs[0]) - 10) < 0.2, "recording of pieces 5..9 = " + Seconds(recs[0]).ToString("F2", CultureInfo.InvariantCulture) + " s");
        Field("ff", null);

        Console.WriteLine("Not enough memory");
        MemoryBuffer.Probe = () => new MemoryBuffer.MemoryStatus { Total = 8L << 30, Available = 600L << 20, CommitLeft = 4L << 30 };
        bool fellBack;
        try { fellBack = (bool)Call("MemoryFailed"); }
        catch (TargetInvocationException ex) when (ex.InnerException is EntryPointNotFoundException)
        {
            fellBack = true;     // the restart itself needs Windows (precise wall clock); everything before it is done
            Console.WriteLine("    (restart stops at the Windows clock under mono)");
        }
        Check(fellBack && rec.RamProblem != null && rec.RamProblem.Contains("GB"), "little memory left: back to the disk (" + rec.RamProblem + ")");
        Check(toasts.Any(t => t.Contains("Buffer moved to the disk")), "with a message");
        Check(!rec.InMemory, "the buffer is on the disk now");
        // a start with RAM chosen but not enough free memory for the buffer
        Field("ramProblem", null);
        Field("cfg", new Settings { BufferSeconds = 600, Codec = "h264", Resolution = 2160, RamBuffer = true });
        MemoryBuffer.Probe = () => new MemoryBuffer.MemoryStatus { Total = 8L << 30, Available = 3L << 30, CommitLeft = 6L << 30 };
        Check(!(bool)Call("UseMemory", 2160), "10 min at 2160p does not fit in 3 GB free: disk (" + rec.RamProblem + ")");
        Field("ramProblem", null);
        MemoryBuffer.Probe = () => new MemoryBuffer.MemoryStatus { Total = 32L << 30, Available = 20L << 30, CommitLeft = 30L << 30 };
        Check((bool)Call("UseMemory", 2160), "it does in 20 GB free: memory");

        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        return failures == 0 ? 0 : 1;
    }
}
