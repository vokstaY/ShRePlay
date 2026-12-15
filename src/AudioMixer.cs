using System;

namespace ShRePlay
{
    /// <summary>Ring buffer of interleaved stereo float frames.</summary>
    internal sealed class FloatFifo
    {
        float[] buf = new float[48000 * 2];
        int head;          // index (in floats) of the oldest frame
        int count;         // floats stored

        public int Frames { get { return count / 2; } }

        public void Clear() { head = 0; count = 0; }

        public void Write(float[] data, int floats)
        {
            if (floats <= 0) return;
            if (count + floats > buf.Length)
            {
                int n = buf.Length;
                while (n < count + floats) n *= 2;
                var nb = new float[n];
                CopyOut(nb, 0, count);
                buf = nb;
                head = 0;
            }
            int tail = (head + count) % buf.Length;
            int first = Math.Min(floats, buf.Length - tail);
            Array.Copy(data, 0, buf, tail, first);
            if (first < floats) Array.Copy(data, first, buf, 0, floats - first);
            count += floats;
        }

        void CopyOut(float[] dst, int dstOffset, int floats)
        {
            int first = Math.Min(floats, buf.Length - head);
            Array.Copy(buf, head, dst, dstOffset, first);
            if (first < floats) Array.Copy(buf, 0, dst, dstOffset + first, floats - first);
        }

        public void Discard(int frames)
        {
            int f = Math.Min(frames * 2, count);
            head = (head + f) % buf.Length;
            count -= f;
        }

        /// <summary>Add <paramref name="outFrames"/> frames to mix, made from the next <paramref name="inFrames"/>
        /// frames (equal: plain copy; a few more or fewer: one frame dropped or repeated here and there).</summary>
        public void ReadAdd(float[] mix, int outFrames, int inFrames, float gain)
        {
            inFrames = Math.Min(inFrames, Frames);
            if (inFrames <= 0 || outFrames <= 0) return;
            for (int j = 0; j < outFrames; j++)
            {
                int i = inFrames == outFrames ? j : (int)((long)j * inFrames / outFrames);
                int p = (head + 2 * i) % buf.Length;
                mix[2 * j] += buf[p] * gain;
                mix[2 * j + 1] += buf[p + 1] * gain;
            }
            Discard(inFrames);
        }
    }

    /// <summary>
    /// One audio input (system sound or microphone) feeding the mixer. Captured audio waits in a FIFO; the mixer takes
    /// exactly as much as the clock asks for. The FIFO is kept around <see cref="AudioMixer.TargetFrames"/> deep, which
    /// puts every sample at the moment it was captured: when a source stops delivering (nothing playing), it gets
    /// silence and waits until it has that much again; small clock differences are evened out 1 frame in 200.
    /// </summary>
    internal sealed class MixSource
    {
        public readonly FloatFifo Fifo = new FloatFifo();
        public float Gain = 1f;
        bool primed;
        double avgAfter;
        int ageFrames = AudioMixer.DefaultAgeFrames;

        public bool Primed { get { return primed; } }

        public void Reset() { Fifo.Clear(); primed = false; }

        /// <summary>How old the newest captured sample was when it was handed over (from WASAPI's timestamps).</summary>
        public void ObserveAge(int frames)
        {
            if (frames < 0 || frames > AudioMixer.Rate) return;
            ageFrames = (ageFrames * 7 + frames) / 8;
        }

        /// <summary>FIFO depth that puts samples exactly at their capture time: the lag minus their age.</summary>
        public int TargetFrames
        {
            get { return Math.Max(AudioMixer.Rate * 5 / 1000, AudioMixer.LagFrames - ageFrames); }
        }

        public void MixInto(float[] mix, int frames)
        {
            int target = TargetFrames, slack = AudioMixer.SlackFrames, hard = AudioMixer.HardFrames;
            int level = Fifo.Frames;
            if (!primed)
            {
                if (level >= target + frames) { primed = true; avgAfter = level - frames; }
                else
                {
                    if (level > target + hard) Fifo.Discard(level - target);
                    return;
                }
            }
            if (level < frames)
            {
                // ran dry (e.g. nothing is playing): use what is there, then wait to fill up again
                Fifo.ReadAdd(mix, level, level, Gain);
                primed = false;
                return;
            }
            int after = level - frames;
            if (after > target + hard)
            {
                Fifo.Discard(after - target);       // far behind: jump
                after = target;
            }
            avgAfter = avgAfter * 0.95 + after * 0.05;     // packets arrive in 10 ms lumps: decide on the average
            int step = Math.Max(1, frames / 200);
            int consume = frames;
            if (avgAfter > target + slack) consume = frames + step;
            else if (avgAfter < target - slack) consume = frames - step;
            Fifo.ReadAdd(mix, frames, Math.Min(consume, Fifo.Frames), Gain);
        }
    }

    internal static class AudioMixer
    {
        public const int Rate = 48000;
        /// <summary>The stream sent to ffmpeg runs this far behind the clock, so data has time to arrive.</summary>
        public const int LagFrames = Rate * 80 / 1000;
        /// <summary>Usual age of the newest sample when WASAPI hands a packet over (until measured).</summary>
        public const int DefaultAgeFrames = Rate * 20 / 1000;
        public const int SlackFrames = Rate * 6 / 1000;
        public const int HardFrames = Rate * 300 / 1000;

        /// <summary>Sum the sources into frames of silence, then keep the result inside [-1, 1].</summary>
        public static void Mix(float[] mix, int frames, MixSource[] sources)
        {
            Array.Clear(mix, 0, frames * 2);
            foreach (MixSource s in sources) if (s != null) s.MixInto(mix, frames);
            for (int i = 0; i < frames * 2; i++)
            {
                float v = mix[i];
                if (v > 1f) mix[i] = 1f;
                else if (v < -1f) mix[i] = -1f;
            }
        }
    }
}
