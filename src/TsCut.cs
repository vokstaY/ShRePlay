using System;
using System.IO;

namespace ShRePlay
{
    /// <summary>
    /// Small MPEG-TS helpers for the 2-second buffer pieces: the start time of a piece, and copying a piece only up
    /// to a moment (used to cut a recording exactly where pause was pressed, without re-encoding).
    /// Times are MPEG-TS PTS in 90 kHz ticks.
    /// </summary>
    internal static class TsCut
    {
        public const int PacketSize = 188;
        public const long TicksPerSecond = 90000;

        /// <summary>
        /// ffmpeg's MPEG-TS muxer writes every timestamp 2 × muxdelay (2 × 0.7 s) later than the encoder's.
        /// With -copyts our encoder timestamps are seconds since the recorder's origin, so a wall-clock moment
        /// maps to this PTS.
        /// </summary>
        public const long MuxDelayTicks = 126000;

        public static long TicksAt(long wallMicros, long originMicros)
        {
            return (wallMicros - originMicros) * 9 / 100 + MuxDelayTicks;
        }

        /// <summary>PTS of the first video frame in a piece (its keyframe), or -1 if there is none yet.</summary>
        public static long FirstVideoPts(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    return FirstVideoPts(fs);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return -1;
        }

        /// <summary>The same for a piece held in memory (or any stream at the start of a piece).</summary>
        public static long FirstVideoPts(Stream s)
        {
            var buf = new byte[PacketSize * 512];      // the keyframe starts within the first few packets
            int n = ReadFull(s, buf, buf.Length);
            for (int off = 0; off + PacketSize <= n; off += PacketSize)
            {
                if (buf[off] != 0x47) return -1;
                int sid;
                long pts = PesStart(buf, off, out sid);
                if (pts >= 0 && IsVideo(sid)) return pts;
            }
            return -1;
        }

        /// <summary>True if the piece contains at least one video frame.</summary>
        public static bool HasVideo(string path)
        {
            return FirstVideoPts(path) >= 0;
        }

        /// <summary>
        /// True if the first video frame of the piece carries the stream headers (H.264/HEVC SPS), as every piece cut
        /// by the recorder does. A piece without them (capture that never got going, a file cut short) cannot start
        /// a video: the picture size would be unknown.
        /// </summary>
        public static bool StartsWithHeaders(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    var buf = new byte[PacketSize * 1024];
                    int n = ReadFull(fs, buf, buf.Length);
                    var pes = new MemoryStream();
                    int videoPid = -1;
                    for (int off = 0; off + PacketSize <= n; off += PacketSize)
                    {
                        if (buf[off] != 0x47) return false;
                        int pid = ((buf[off + 1] & 0x1F) << 8) | buf[off + 2];
                        bool start = (buf[off + 1] & 0x40) != 0;
                        int afc = (buf[off + 3] >> 4) & 3;
                        int p = off + 4;
                        if ((afc & 2) != 0) p += 1 + buf[off + 4];
                        if ((afc & 1) == 0 || p >= off + PacketSize) continue;
                        if (videoPid < 0)
                        {
                            int sid;
                            if (start && PesStart(buf, off, out sid) >= 0 && IsVideo(sid))
                            {
                                videoPid = pid;
                                int headerLen = 9 + buf[p + 8];
                                pes.Write(buf, p + headerLen, off + PacketSize - p - headerLen);
                            }
                        }
                        else if (pid == videoPid)
                        {
                            if (start) break;                      // the first frame is complete
                            pes.Write(buf, p, off + PacketSize - p);
                        }
                        if (pes.Length > 256 * 1024) break;
                    }
                    return HasSps(pes.GetBuffer(), (int)pes.Length);
                }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>An H.264 (NAL type 7) or HEVC (NAL type 33) sequence parameter set in an Annex B byte stream.</summary>
        internal static bool HasSps(byte[] b, int n)
        {
            return HasSps(b, 0, n);
        }

        /// <summary>The same for b[from..to).</summary>
        internal static bool HasSps(byte[] b, int from, int to)
        {
            for (int i = from; i + 3 < to; i++)
            {
                if (b[i] != 0 || b[i + 1] != 0 || b[i + 2] != 1) continue;
                byte nal = b[i + 3];
                if ((nal & 0x1F) == 7 && (nal & 0x80) == 0) return true;            // H.264 SPS
                if (((nal >> 1) & 0x3F) == 33 && (nal & 0x80) == 0) return true;    // HEVC SPS
            }
            return false;
        }

        /// <summary>
        /// Copy a piece but leave out every frame shown after <paramref name="cutoff"/>.
        /// Video stops at the first frame (in file order) that is later than the cutoff, so no kept frame refers to a
        /// dropped one; audio is cut per PES packet. Tables (PAT/PMT) are always kept.
        /// </summary>
        public static void CopyUntil(Stream src, Stream dst, long cutoff)
        {
            var buf = new byte[PacketSize * 2048];
            var dropping = new bool[8192];     // per PID: the current PES is left out
            var ended = new bool[8192];        // per PID: everything from here on is left out
            int carry = 0;
            while (true)
            {
                int n = src.Read(buf, carry, buf.Length - carry);
                int total = carry + n;
                if (n <= 0 && total < PacketSize) break;
                int usable = total - total % PacketSize;
                int outStart = 0, outLen = 0;
                for (int off = 0; off < usable; off += PacketSize)
                {
                    bool keep = true;
                    if (buf[off] == 0x47)
                    {
                        int pid = ((buf[off + 1] & 0x1F) << 8) | buf[off + 2];
                        if (pid >= 0x20 && pid != 0x1FFF)       // elementary streams (tables use low PIDs)
                        {
                            if ((buf[off + 1] & 0x40) != 0)    // a new PES starts here
                            {
                                int sid;
                                long pts = PesStart(buf, off, out sid);
                                if (ended[pid]) dropping[pid] = true;
                                else if (pts >= 0 && pts > cutoff)
                                {
                                    dropping[pid] = true;
                                    ended[pid] = true;
                                }
                                else dropping[pid] = false;
                            }
                            keep = !dropping[pid];
                        }
                    }
                    if (keep)
                    {
                        if (outLen == 0) outStart = off;
                        if (outStart + outLen == off) outLen += PacketSize;
                        else { dst.Write(buf, outStart, outLen); outStart = off; outLen = PacketSize; }
                    }
                }
                if (outLen > 0) dst.Write(buf, outStart, outLen);
                carry = total - usable;
                if (carry > 0) Buffer.BlockCopy(buf, usable, buf, 0, carry);
                if (n <= 0) break;
            }
        }

        internal static bool IsVideo(int streamId) { return streamId >= 0xE0 && streamId <= 0xEF; }

        /// <summary>If a PES with a PTS starts in this TS packet, its PTS (and stream id); otherwise -1.</summary>
        internal static long PesStart(byte[] b, int off, out int streamId)
        {
            streamId = -1;
            if ((b[off + 1] & 0x40) == 0) return -1;              // no payload unit start
            int afc = (b[off + 3] >> 4) & 3;
            if ((afc & 1) == 0) return -1;                         // no payload
            int p = off + 4;
            if ((afc & 2) != 0) p += 1 + b[off + 4];               // adaptation field
            int end = off + PacketSize;
            if (p + 14 > end) return -1;
            if (b[p] != 0 || b[p + 1] != 0 || b[p + 2] != 1) return -1;
            streamId = b[p + 3];
            if ((b[p + 7] & 0x80) == 0) return -1;                 // no PTS
            int q = p + 9;
            long pts = ((long)(b[q] >> 1) & 0x07) << 30;
            pts |= (long)b[q + 1] << 22;
            pts |= ((long)b[q + 2] >> 1) << 15;
            pts |= (long)b[q + 3] << 7;
            pts |= (long)b[q + 4] >> 1;
            return pts;
        }

        static int ReadFull(Stream s, byte[] buf, int count)
        {
            int total = 0;
            while (total < count)
            {
                int n = s.Read(buf, total, count - total);
                if (n <= 0) break;
                total += n;
            }
            return total;
        }
    }
}
