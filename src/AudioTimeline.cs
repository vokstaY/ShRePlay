using System;
using System.IO;

namespace ShRePlay
{
    /// <summary>
    /// Growable interleaved stereo float buffer.
    /// </summary>
    internal sealed class FloatBuf
    {
        public float[] Data = new float[48000 * 2];
        public int Count;                    // floats, not frames
        public int Frames { get { return Count / 2; } }

        public void Clear() { Count = 0; }

        void Ensure(int extra)
        {
            if (Count + extra <= Data.Length) return;
            int n = Data.Length;
            while (n < Count + extra) n *= 2;
            Array.Resize(ref Data, n);
        }

        public void Add(float l, float r)
        {
            Ensure(2);
            Data[Count++] = l;
            Data[Count++] = r;
        }

        public void AddSilence(int frames)
        {
            if (frames <= 0) return;
            Ensure(frames * 2);
            Array.Clear(Data, Count, frames * 2);
            Count += frames * 2;
        }
    }

    /// <summary>
    /// Linear resampler for interleaved stereo float.
    /// </summary>
    internal sealed class LinearResampler
    {
        readonly double step;
        double pos;
        float prevL, prevR;
        bool hasPrev;

        public LinearResampler(int inRate, int outRate) { step = (double)inRate / outRate; }

        public void Process(float[] input, int frames, FloatBuf output)
        {
            if (frames <= 0) return;
            if (!hasPrev) { prevL = input[0]; prevR = input[1]; hasPrev = true; pos = 0; }
            while (true)
            {
                int i = (int)Math.Floor(pos);
                if (i + 1 >= frames) break;
                double f = pos - i;
                float aL, aR;
                if (i < 0) { aL = prevL; aR = prevR; }
                else { aL = input[2 * i]; aR = input[2 * i + 1]; }
                float bL = input[2 * (i + 1)], bR = input[2 * (i + 1) + 1];
                output.Add((float)(aL + (bL - aL) * f), (float)(aR + (bR - aR) * f));
                pos += step;
            }
            pos -= frames;
            prevL = input[2 * (frames - 1)];
            prevR = input[2 * (frames - 1) + 1];
        }
    }

    /// <summary>
    /// Keeps the 48 kHz stereo stream sent to ffmpeg locked to the wall clock:
    /// sample N always corresponds to (session start + N / 48000 s). Fills silence when nothing
    /// is playing (WASAPI loopback delivers no packets then) and gently corrects drift.
    /// </summary>
    internal sealed class AudioTimeline
    {
        public const int Rate = 48000;
        const int Micro = Rate * 40 / 1000;       // start micro-correction beyond 40 ms
        const int Hard = Rate * 300 / 1000;       // hard resync beyond 300 ms
        const int FillBehind = Rate * 80 / 1000;  // fill silence when 80 ms behind with no data
        const int FillTarget = Rate * 20 / 1000;  // ... up to 20 ms behind the clock
        const int CorrectEvery = 200;             // drop/duplicate 1 frame per 200 (0.5 %)

        readonly Stream output;
        byte[] bytes = new byte[0];
        readonly FloatBuf tmp = new FloatBuf();

        public long Written { get; private set; }  // frames
        public long Dropped { get; private set; }
        public long Inserted { get; private set; }

        public AudioTimeline(Stream output) { this.output = output; }

        /// <summary>Real audio arrived. expected = frames that should exist by now according to the clock.</summary>
        public void Push(FloatBuf chunk, long expected)
        {
            int n = chunk.Frames;
            if (n <= 0) { Tick(expected); return; }
            long ahead = Written + n - expected;

            if (ahead > Hard)
            {
                Dropped += n;                       // far ahead of the clock: discard this chunk
                return;
            }
            if (ahead < -Hard)
            {
                WriteSilence((int)Math.Min(-ahead - FillTarget, Rate * 5L));
                WriteFloats(chunk.Data, chunk.Count);
                return;
            }
            if (ahead > Micro || ahead < -Micro)
            {
                bool drop = ahead > Micro;
                tmp.Clear();
                for (int f = 0; f < n; f++)
                {
                    bool mark = (f % CorrectEvery) == CorrectEvery - 1;
                    if (drop && mark) { Dropped++; continue; }
                    tmp.Add(chunk.Data[2 * f], chunk.Data[2 * f + 1]);
                    if (!drop && mark) { tmp.Add(chunk.Data[2 * f], chunk.Data[2 * f + 1]); Inserted++; }
                }
                WriteFloats(tmp.Data, tmp.Count);
                return;
            }
            WriteFloats(chunk.Data, chunk.Count);
        }

        /// <summary>No audio this round: keep the stream alive with silence.</summary>
        public void Tick(long expected)
        {
            long behind = expected - Written;
            if (behind > FillBehind) WriteSilence((int)Math.Min(behind - FillTarget, Rate * 5L));
        }

        void WriteSilence(int frames)
        {
            if (frames <= 0) return;
            Inserted += frames;
            int bytesNeeded = Math.Min(frames, Rate) * 8;
            if (bytes.Length < bytesNeeded) bytes = new byte[bytesNeeded];
            int left = frames;
            while (left > 0)
            {
                int now = Math.Min(left, Rate);
                Array.Clear(bytes, 0, now * 8);
                output.Write(bytes, 0, now * 8);
                Written += now;
                left -= now;
            }
        }

        void WriteFloats(float[] data, int floatCount)
        {
            if (floatCount <= 0) return;
            int nb = floatCount * 4;
            if (bytes.Length < nb) bytes = new byte[nb];
            Buffer.BlockCopy(data, 0, bytes, 0, nb);
            output.Write(bytes, 0, nb);
            Written += floatCount / 2;
        }
    }
}
