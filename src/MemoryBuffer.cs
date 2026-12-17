using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;

namespace ShRePlay
{
    /// <summary>
    /// "Keep the buffer in RAM": instead of 2-second piece files in the temporary files folder, ffmpeg writes one MPEG-TS
    /// stream to its standard output and this cuts it into the same pieces in memory. A piece starts at a video key frame
    /// at least 2 s after the previous piece's (the segment muxer cuts the files the same way) and begins with the stream
    /// tables (PAT, PMT), so any run of pieces joined byte by byte is a valid MPEG-TS stream, as with the files. The rest
    /// of the recorder handles a piece the same either way (<see cref="Recorder.Segment.Ram"/>). The buffer itself never
    /// touches the disk; a saved clip and the pieces of a manual recording are written as before.
    /// </summary>
    internal sealed class MemoryBuffer
    {
        /// <summary>Pieces are made of equal chunks that are reused, so memory does not fragment into odd big blocks.</summary>
        public const int ChunkSize = 256 * 1024;
        const int KeepFreeChunks = 64;                 // 16 MB of spare chunks: about two pieces at 1440p
        const int PacketSize = TsCut.PacketSize;
        /// <summary>No 2-second piece comes near this (2160p at its peak bit rate is ~23 MB): something is wrong, stop.</summary>
        const long MaxPieceBytes = 128L * 1024 * 1024;
        /// <summary>A key frame this long after the piece's own starts the next piece (like -segment_time 2 -segment_time_delta 0.05).</summary>
        static readonly long CutTicks = Recorder.SegmentSeconds * TsCut.TicksPerSecond - TsCut.TicksPerSecond / 20;

        readonly object sync = new object();
        readonly SortedList<int, MemoryPiece> pieces = new SortedList<int, MemoryPiece>();
        readonly Stack<byte[]> free = new Stack<byte[]>();
        long chunksInUse;
        int session;                // pieces of an older ffmpeg session that is somehow still writing are dropped
        volatile string failure;

        /// <summary>Why the buffer cannot go on in memory (out of memory, a stream that cannot be cut), or null.</summary>
        public string Failure { get { return failure; } }

        /// <summary>Memory taken by the pieces now.</summary>
        public long Bytes { get { lock (sync) return chunksInUse * ChunkSize; } }

        public List<MemoryPiece> List()
        {
            lock (sync) return pieces.Values.ToList();
        }

        public int NewestIndex
        {
            get { lock (sync) return pieces.Count == 0 ? -1 : pieces.Keys[pieces.Count - 1]; }
        }

        /// <summary>Drop a piece; its memory is reused once nobody reads it any more.</summary>
        internal void Remove(MemoryPiece p)
        {
            lock (sync)
            {
                MemoryPiece now;
                if (!pieces.TryGetValue(p.Index, out now) || now != p) return;   // already gone (numbering restarts after a clear)
                pieces.Remove(p.Index);
                p.Removed = true;
                if (p.Readers == 0) ReturnChunks(p);
            }
        }

        public void Clear()
        {
            lock (sync)
            {
                foreach (MemoryPiece p in pieces.Values.ToList()) Remove(p);
            }
        }

        /// <summary>
        /// Give the memory back to Windows: after the buffer was cleared for a pause, or when it goes to the disk.
        /// Without a full collection the freed chunks would stay with ShRePlay until .NET needs the room itself.
        /// </summary>
        public void ReleaseMemory()
        {
            lock (sync) free.Clear();
            try
            {
                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect();
            }
            catch { }
        }

        // ---------- reading ----------

        internal Stream Open(MemoryPiece p)
        {
            lock (sync)
            {
                if (p.Removed) throw new FileNotFoundException("piece " + p.Index + " is no longer in memory");
                p.Readers++;
                return new PieceStream(this, p, p.Chunks.ToArray(), p.Length);
            }
        }

        void Closed(MemoryPiece p)
        {
            lock (sync)
            {
                p.Readers--;
                if (p.Removed && p.Readers == 0) ReturnChunks(p);
            }
        }

        void ReturnChunks(MemoryPiece p)
        {
            foreach (byte[] c in p.Chunks)
            {
                if (free.Count < KeepFreeChunks) free.Push(c);
                chunksInUse--;
            }
            p.Chunks.Clear();
            p.Length = 0;
            p.MarkComplete();
        }

        // ---------- cutting ffmpeg's stream into pieces ----------

        /// <summary>
        /// Reads ffmpeg's standard output until it ends (ffmpeg stopped) and cuts it into pieces numbered from
        /// <paramref name="firstIndex"/>. Runs on its own thread, one per ffmpeg session. If memory runs out, the rest is
        /// read and dropped, so ffmpeg is never stuck writing, and <see cref="Failure"/> says so.
        /// </summary>
        public void Pump(Stream input, int firstIndex)
        {
            Cutter c = Begin(firstIndex);
            var buf = new byte[64 * 1024];
            try
            {
                int n;
                while ((n = input.Read(buf, 0, buf.Length)) > 0) c.Feed(buf, 0, n);
            }
            catch (IOException) { }                 // ffmpeg was ended
            catch (ObjectDisposedException) { }
            catch (Exception ex) { Log.Error("memory buffer", ex); Fail("memory buffer: " + ex.Message); }
            finally { c.End(); }
        }

        /// <summary>A new ffmpeg session starts (tests feed it directly).</summary>
        internal Cutter Begin(int firstIndex)
        {
            lock (sync) return new Cutter(this, ++session, firstIndex);
        }

        void Fail(string why)
        {
            if (failure == null)
            {
                failure = why;
                Log.Info("memory buffer stops: " + why);
            }
        }

        MemoryPiece NewPiece(int sessionId, int index, MemoryPiece previous)
        {
            lock (sync)
            {
                if (previous != null) previous.MarkComplete();
                if (sessionId != session || pieces.ContainsKey(index)) return null;
                var p = new MemoryPiece(this, index);
                pieces.Add(index, p);
                return p;
            }
        }

        void Append(int sessionId, MemoryPiece p, byte[] b, int off, int count)
        {
            if (p == null || count <= 0 || failure != null) return;
            lock (sync)
            {
                if (p.Removed || sessionId != session) return;      // cleared meanwhile
                try
                {
                    while (count > 0)
                    {
                        int used = (int)(p.Length - (long)(p.Chunks.Count - 1) * ChunkSize);
                        if (p.Chunks.Count == 0 || used == ChunkSize)
                        {
                            p.Chunks.Add(free.Count > 0 ? free.Pop() : new byte[ChunkSize]);
                            chunksInUse++;
                            used = 0;
                        }
                        int n = Math.Min(count, ChunkSize - used);
                        Buffer.BlockCopy(b, off, p.Chunks[p.Chunks.Count - 1], used, n);
                        p.Length += n;
                        off += n;
                        count -= n;
                    }
                }
                catch (OutOfMemoryException)
                {
                    Fail("out of memory with " + chunksInUse * ChunkSize / 1000000 + " MB in the buffer");
                    return;
                }
                if (p.Length > MaxPieceBytes) Fail("piece " + p.Index + " has no key frame after " + p.Length / 1000000 + " MB");
            }
        }

        /// <summary>
        /// Cuts one ffmpeg session's MPEG-TS stream. Stream tables (PAT, PMT, SDT) are held back until the next packet
        /// shows where they belong: ffmpeg writes them right before every key frame, and there they must start the new
        /// piece. A piece that would start without them gets copies of the last ones.
        /// </summary>
        internal sealed class Cutter
        {
            readonly MemoryBuffer store;
            readonly int sessionId;
            int nextIndex;
            MemoryPiece current;
            long currentKeyPts = -1;
            int videoPid = -1, pmtPid = -1;
            byte[] lastPat, lastPmt;
            readonly List<byte[]> tables = new List<byte[]>();
            readonly byte[] acc = new byte[PacketSize * 1024];
            int accLen;
            bool dead;

            internal Cutter(MemoryBuffer store, int sessionId, int firstIndex)
            {
                this.store = store;
                this.sessionId = sessionId;
                nextIndex = firstIndex;
            }

            public void Feed(byte[] data, int offset, int count)
            {
                while (count > 0)
                {
                    int n = Math.Min(count, acc.Length - accLen);
                    Buffer.BlockCopy(data, offset, acc, accLen, n);
                    accLen += n;
                    offset += n;
                    count -= n;
                    int used = Cut(acc, accLen);
                    if (used > 0)
                    {
                        Buffer.BlockCopy(acc, used, acc, 0, accLen - used);
                        accLen -= used;
                    }
                }
            }

            /// <summary>The stream ended: tables still held go with the last piece, which is now complete.</summary>
            public void End()
            {
                if (current != null)
                {
                    foreach (byte[] t in tables) store.Append(sessionId, current, t, 0, PacketSize);
                    current.MarkComplete();
                }
                tables.Clear();
                current = null;
            }

            /// <summary>Handles the whole packets in b; returns how many bytes were used.</summary>
            int Cut(byte[] b, int len)
            {
                if (dead) return len;       // an older session that is still writing, or numbering clashed: drop it
                int off = 0, run = -1;      // run: start of packets going into the current piece as they are
                while (off + PacketSize <= len)
                {
                    if (b[off] != 0x47)
                    {
                        // lost the packet boundary (should not happen with a pipe): look for the next sync byte
                        if (run >= 0) { store.Append(sessionId, current, b, run, off - run); run = -1; }
                        off++;
                        continue;
                    }
                    int pid = ((b[off + 1] & 0x1F) << 8) | b[off + 2];
                    bool unitStart = (b[off + 1] & 0x40) != 0;
                    if (pid == 0 || pid == pmtPid || pid == 0x11)
                    {
                        if (run >= 0) { store.Append(sessionId, current, b, run, off - run); run = -1; }
                        var copy = new byte[PacketSize];
                        Buffer.BlockCopy(b, off, copy, 0, PacketSize);
                        if (pid == 0 && unitStart) { lastPat = copy; pmtPid = PmtPid(copy); }
                        else if (pid == pmtPid && unitStart) lastPmt = copy;
                        tables.Add(copy);
                        off += PacketSize;
                        continue;
                    }

                    bool newPiece = current == null;
                    if (unitStart && pid != 0x1FFF)
                    {
                        int sid;
                        long pts = TsCut.PesStart(b, off, out sid);
                        if (videoPid < 0 && pts >= 0 && TsCut.IsVideo(sid)) videoPid = pid;
                        if (pid == videoPid && pts >= 0 && IsKeyFrame(b, off))
                        {
                            if (currentKeyPts < 0 || current == null) currentKeyPts = pts;     // the session's first
                            else if (pts - currentKeyPts >= CutTicks || pts < currentKeyPts)
                            {
                                newPiece = true;
                                currentKeyPts = pts;
                            }
                        }
                    }
                    if (newPiece || tables.Count > 0)
                    {
                        if (run >= 0) { store.Append(sessionId, current, b, run, off - run); run = -1; }
                        bool hasPat = true, hasPmt = true;
                        if (newPiece)
                        {
                            current = store.NewPiece(sessionId, nextIndex++, current);
                            if (current == null) { dead = true; return len; }
                            // a piece must be readable on its own: PAT, then PMT, before anything else
                            hasPat = tables.Any(t => Pid(t) == 0);
                            hasPmt = tables.Any(t => Pid(t) == pmtPid);
                            if (!hasPat && lastPat != null) store.Append(sessionId, current, lastPat, 0, PacketSize);
                        }
                        foreach (byte[] t in tables) store.Append(sessionId, current, t, 0, PacketSize);
                        if (!hasPmt && lastPmt != null) store.Append(sessionId, current, lastPmt, 0, PacketSize);
                        tables.Clear();
                    }
                    if (run < 0) run = off;
                    off += PacketSize;
                }
                if (run >= 0) store.Append(sessionId, current, b, run, off - run);
                return off;
            }

            static int Pid(byte[] p) { return ((p[1] & 0x1F) << 8) | p[2]; }

            /// <summary>
            /// ffmpeg marks a key frame with the random access flag. In case some build does not, a frame that carries
            /// the stream headers (SPS: every key frame of ours does, see TsCut.StartsWithHeaders) counts too.
            /// </summary>
            static bool IsKeyFrame(byte[] b, int off)
            {
                int afc = (b[off + 3] >> 4) & 3;
                int p = off + 4;
                if ((afc & 2) != 0)
                {
                    if (b[off + 4] > 0 && (b[off + 5] & 0x40) != 0) return true;
                    p += 1 + b[off + 4];
                }
                int end = off + PacketSize;
                if ((afc & 1) == 0 || p + 9 > end) return false;
                int payload = p + 9 + b[p + 8];
                return payload < end && TsCut.HasSps(b, payload, end);
            }

            /// <summary>The PMT's PID from a PAT packet: the first program that is not the network one.</summary>
            static int PmtPid(byte[] p)
            {
                int afc = (p[3] >> 4) & 3;
                int i = 4;
                if ((afc & 2) != 0) i += 1 + p[4];
                if ((afc & 1) == 0 || i >= PacketSize) return -1;
                i += 1 + p[i];                                      // pointer field
                if (i + 8 > PacketSize || p[i] != 0) return -1;     // table id 0 = PAT
                int sectionLength = ((p[i + 1] & 0x0F) << 8) | p[i + 2];
                int end = Math.Min(PacketSize, i + 3 + sectionLength - 4);    // without the CRC
                for (int e = i + 8; e + 4 <= end; e += 4)
                {
                    int program = (p[e] << 8) | p[e + 1];
                    if (program != 0) return ((p[e + 2] & 0x1F) << 8) | p[e + 3];
                }
                return -1;
            }
        }

        sealed class PieceStream : Stream
        {
            readonly MemoryBuffer owner;
            readonly MemoryPiece piece;
            readonly byte[][] chunks;
            readonly long length;
            long position;
            bool closed;

            public PieceStream(MemoryBuffer owner, MemoryPiece piece, byte[][] chunks, long length)
            {
                this.owner = owner;
                this.piece = piece;
                this.chunks = chunks;
                this.length = length;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (closed) throw new ObjectDisposedException("piece");
                int total = 0;
                while (count > 0 && position < length)
                {
                    int ci = (int)(position / ChunkSize), co = (int)(position % ChunkSize);
                    int n = (int)Math.Min(Math.Min(count, ChunkSize - co), length - position);
                    Buffer.BlockCopy(chunks[ci], co, buffer, offset, n);
                    position += n;
                    offset += n;
                    count -= n;
                    total += n;
                }
                return total;
            }

            protected override void Dispose(bool disposing)
            {
                if (!closed)
                {
                    closed = true;
                    owner.Closed(piece);
                }
                base.Dispose(disposing);
            }

            public override bool CanRead { get { return !closed; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { return length; } }
            public override long Position { get { return position; } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        }

        // ---------- how much memory there is ----------

        internal struct MemoryStatus
        {
            public long Total, Available, CommitLeft;
        }

        /// <summary>Total and available physical memory, room left for commitments (RAM + page file); null if unknown.</summary>
        internal static Func<MemoryStatus?> Probe = ProbeWindows;

        /// <summary>Below this much available memory (or room to commit) the buffer goes to the disk.</summary>
        public const long LowMemoryBytes = 1000L * 1000 * 1000;

        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

        static MemoryStatus? ProbeWindows()
        {
            try
            {
                var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
                if (!GlobalMemoryStatusEx(ref m)) return null;
                return new MemoryStatus { Total = (long)m.ullTotalPhys, Available = (long)m.ullAvailPhys, CommitLeft = (long)m.ullAvailPageFile };
            }
            catch (DllNotFoundException) { return null; }
            catch (EntryPointNotFoundException) { return null; }
        }

        public static long TotalMemory
        {
            get
            {
                MemoryStatus? s = Probe();
                return s.HasValue ? s.Value.Total : -1;
            }
        }
    }

    /// <summary>One 2-second piece of the buffer in memory.</summary>
    internal sealed class MemoryPiece
    {
        public readonly int Index;
        readonly MemoryBuffer owner;
        readonly ManualResetEventSlim complete = new ManualResetEventSlim(false);
        // under the owner's lock
        internal readonly List<byte[]> Chunks = new List<byte[]>();
        internal long Length;
        internal int Readers;
        internal bool Removed;

        internal MemoryPiece(MemoryBuffer owner, int index)
        {
            this.owner = owner;
            Index = index;
        }

        /// <summary>ffmpeg went on to the next piece (or stopped): nothing more is added.</summary>
        public bool Complete { get { return complete.IsSet; } }

        internal void MarkComplete() { complete.Set(); }

        public bool WaitComplete(int ms) { return complete.Wait(ms); }

        /// <summary>The piece as it is now. Throws FileNotFoundException if it was already dropped from the buffer.</summary>
        public Stream OpenRead() { return owner.Open(this); }

        public void Remove() { owner.Remove(this); }
    }
}
