using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace ShRePlay
{
    /// <summary>
    /// Tells whether anyone is at the computer, for "Pause when idle". Activity is any of: the mouse or the keyboard
    /// (Windows' last input time), an Xbox-compatible gamepad (XInput: Windows does not count gamepads as input) or sound
    /// playing on any output device (peak meter above −60 dB, so digital silence and dither do not count). Polls four times
    /// a second while the setting is on and does nothing while it is off. Whether to pause is the recorder's decision.
    /// </summary>
    internal sealed class IdleWatch : IDisposable
    {
        public const int PollMs = 250;
        /// <summary>Peak level that counts as sound: −60 dBFS.</summary>
        public const float SoundThreshold = 0.001f;

        // sources, replaceable in tests
        internal Func<long> NowMs = () => clock.ElapsedMilliseconds;
        internal Func<uint?> LastInputTick = WindowsLastInput;
        internal Func<bool> GamepadActive;
        internal Func<float> SoundPeak;

        static readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Timer timer;
        readonly object sync = new object();
        readonly Gamepads pads = new Gamepads();
        SoundMeter meter;
        volatile int minutes;
        long lastActive, lastInputOrPad, lastSound;
        uint? lastInput;
        float lastPeak;
        bool soundNoted;
        bool disposed;
        readonly bool polls;            // false in tests: they call Poll themselves

        /// <summary>Activity was seen (raised on the polling thread, on every poll that sees some): what it was.</summary>
        public event Action<string> Active;

        public IdleWatch() : this(true) { }

        internal IdleWatch(bool polls)
        {
            this.polls = polls;
            GamepadActive = pads.AnyActive;
            SoundPeak = () => (meter ?? (meter = new SoundMeter())).Peak(NowMs());
            lastActive = lastInputOrPad = lastSound = NowMs();
            timer = new Timer(Tick, null, Timeout.Infinite, Timeout.Infinite);
        }

        /// <summary>The setting (0 = off): starts or stops watching.</summary>
        public int Minutes
        {
            get { return minutes; }
            set
            {
                lock (sync)
                {
                    if (disposed || value == minutes) return;
                    bool was = minutes > 0;
                    minutes = value;
                    if (value > 0 && !was)
                    {
                        // counting starts now, not from the last input before the setting was turned on
                        lastActive = lastInputOrPad = lastSound = NowMs();
                        lastInput = null;
                        if (polls) timer.Change(PollMs, Timeout.Infinite);
                    }
                    else if (value <= 0) timer.Change(Timeout.Infinite, Timeout.Infinite);   // the meter stays: it holds no stream
                }
            }
        }

        /// <summary>How long nothing has happened (0 while the setting is off).</summary>
        public long IdleMilliseconds
        {
            get
            {
                if (minutes <= 0) return 0;
                return Math.Max(0, NowMs() - Interlocked.Read(ref lastActive));
            }
        }

        void Tick(object state)
        {
            string what = null;
            lock (sync)      // the meter is only used under this lock, on whichever pool thread polls
            {
                if (disposed || minutes <= 0) return;
                try { what = Poll(); }
                catch (Exception ex) { Log.Error("idle watch", ex); }
                timer.Change(PollMs, Timeout.Infinite);
            }
            Action<string> h = Active;
            if (what != null && h != null) h(what);
        }

        /// <summary>
        /// One look at input, gamepads and sound (the timer calls it; tests call it directly). Returns what was going on,
        /// or null if nothing.
        /// </summary>
        internal string Poll()
        {
            if (minutes <= 0) return null;
            long now = NowMs();
            string what = null;

            uint? input = LastInputTick();
            if (input.HasValue)
            {
                if (lastInput.HasValue && input.Value != lastInput.Value) what = "mouse or keyboard";
                lastInput = input;
            }
            if (what == null && GamepadActive()) what = "gamepad";
            if (what != null) lastInputOrPad = now;

            float peak = 0;
            try { peak = SoundPeak(); } catch (Exception ex) { Log.Error("sound meter", ex); }
            if (peak >= SoundThreshold)
            {
                lastSound = now;
                lastPeak = peak;
                if (what == null) what = "sound (" + Decibels(peak) + ")";
            }

            if (what == null) return null;
            Interlocked.Exchange(ref lastActive, now);
            NoteSoundOnly(now);
            return what;
        }

        /// <summary>
        /// Log once when only sound keeps the buffer going while nobody touches anything: the answer to "why does it
        /// never pause" (something keeps playing).
        /// </summary>
        void NoteSoundOnly(long now)
        {
            int m = minutes;
            if (m <= 0) return;
            bool soundOnly = now - lastInputOrPad >= m * 60000L && now - lastSound < 1000;
            if (soundOnly && !soundNoted)
            {
                soundNoted = true;
                Log.Info(string.Format(CultureInfo.InvariantCulture, "idle watch: no input for {0} min, but sound keeps the buffer going ({1})",
                                       (now - lastInputOrPad) / 60000, Decibels(lastPeak)));
            }
            else if (!soundOnly && now - lastInputOrPad < 1000) soundNoted = false;
        }

        internal static string Decibels(float peak)
        {
            return peak <= 0 ? "silence" : (20 * Math.Log10(peak)).ToString("F0", CultureInfo.InvariantCulture) + " dB";
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (disposed) return;
                disposed = true;
                minutes = 0;
                timer.Dispose();
                if (meter != null) { meter.Dispose(); meter = null; }
            }
        }

        // ---------- mouse and keyboard ----------

        [StructLayout(LayoutKind.Sequential)]
        struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        /// <summary>Tick count of the last mouse or keyboard input in this session, or null where unknown.</summary>
        static uint? WindowsLastInput()
        {
            try
            {
                var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO)) };
                return GetLastInputInfo(ref info) ? info.dwTime : (uint?)null;
            }
            catch (DllNotFoundException) { return null; }
            catch (EntryPointNotFoundException) { return null; }
        }

        // ---------- gamepads ----------

        /// <summary>
        /// XInput: Xbox controllers and anything that shows up as one (DS4Windows, many PC gamepads). A PlayStation
        /// controller on its own is not seen; games with sound still count through the sound meter.
        /// </summary>
        sealed class Gamepads
        {
            [StructLayout(LayoutKind.Sequential)]
            struct XINPUT_GAMEPAD
            {
                public ushort wButtons;
                public byte bLeftTrigger, bRightTrigger;
                public short sThumbLX, sThumbLY, sThumbRX, sThumbRY;
            }

            [StructLayout(LayoutKind.Sequential)]
            struct XINPUT_STATE
            {
                public uint dwPacketNumber;
                public XINPUT_GAMEPAD Gamepad;
            }

            [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
            static extern int GetState14(int user, out XINPUT_STATE state);

            [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
            static extern int GetState910(int user, out XINPUT_STATE state);

            const int LeftDeadZone = 7849, RightDeadZone = 8689, TriggerThreshold = 30;   // XInput's own values
            const long MissingRecheckMs = 4000;      // asking an empty slot is slow, so not every poll

            int dll;                                  // 0 = not tried, 1 = xinput1_4, 2 = xinput9_1_0, -1 = none
            readonly bool[] connected = new bool[4];
            readonly ushort[] buttons = new ushort[4];
            readonly uint[] packet = new uint[4];
            long nextMissingCheck;

            public bool AnyActive()
            {
                if (dll < 0) return false;
                long now = clock.ElapsedMilliseconds;
                bool checkMissing = now >= nextMissingCheck;
                if (checkMissing) nextMissingCheck = now + MissingRecheckMs;
                bool active = false;
                for (int i = 0; i < 4; i++)
                {
                    if (!connected[i] && !checkMissing) continue;
                    XINPUT_STATE s;
                    int r = Get(i, out s);
                    if (dll < 0) return false;
                    bool was = connected[i];
                    connected[i] = r == 0;
                    if (r != 0) continue;
                    XINPUT_GAMEPAD g = s.Gamepad;
                    // a stick resting a little off centre changes the packet number all the time: only real use counts
                    bool used = g.wButtons != 0 || (was && g.wButtons != buttons[i] && s.dwPacketNumber != packet[i])
                                || g.bLeftTrigger > TriggerThreshold || g.bRightTrigger > TriggerThreshold
                                || Math.Abs((int)g.sThumbLX) > LeftDeadZone || Math.Abs((int)g.sThumbLY) > LeftDeadZone
                                || Math.Abs((int)g.sThumbRX) > RightDeadZone || Math.Abs((int)g.sThumbRY) > RightDeadZone;
                    buttons[i] = g.wButtons;
                    packet[i] = s.dwPacketNumber;
                    if (used) active = true;
                }
                return active;
            }

            int Get(int user, out XINPUT_STATE s)
            {
                s = default(XINPUT_STATE);
                try
                {
                    if (dll == 0 || dll == 1)
                    {
                        int r = GetState14(user, out s);
                        dll = 1;
                        return r;
                    }
                }
                catch (DllNotFoundException) { dll = 2; }
                catch (EntryPointNotFoundException) { dll = 2; }
                try
                {
                    int r = GetState910(user, out s);
                    dll = 2;
                    return r;
                }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
                dll = -1;
                Log.Info("idle watch: no XInput, gamepads are not seen");
                return -1;
            }
        }
    }

    /// <summary>
    /// The level of what is playing on every active output device (Windows' own peak meters, as in the Sound settings),
    /// so a call on the headset counts while the speakers are the default. Devices are looked up again every 15 s.
    /// </summary>
    internal sealed class SoundMeter : IDisposable
    {
        static readonly Guid IID_IAudioMeterInformation = new Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064");
        const long RefreshMs = 15000;

        IMMDeviceEnumerator enumerator;
        readonly List<IAudioMeterInformation> meters = new List<IAudioMeterInformation>();
        long refreshAt = long.MinValue;
        bool unavailable;

        /// <summary>Highest peak (0..1) on any output device during its last period (10 ms).</summary>
        public float Peak(long nowMs)
        {
            if (unavailable) return 0;
            if (nowMs >= refreshAt) Refresh(nowMs);
            float max = 0;
            foreach (IAudioMeterInformation m in meters)
            {
                float p;
                int hr;
                try { hr = m.GetPeakValue(out p); }
                catch (Exception) { hr = -1; p = 0; }
                if (hr < 0) { refreshAt = long.MinValue; continue; }     // device gone: look again next time
                if (p > max) max = p;
            }
            return max;
        }

        void Refresh(long nowMs)
        {
            Release();
            refreshAt = nowMs + RefreshMs;
            IMMDeviceCollection col = null;
            try
            {
                if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                if (enumerator.EnumAudioEndpoints(0 /* eRender */, 1 /* DEVICE_STATE_ACTIVE */, out col) < 0 || col == null) return;
                uint count;
                col.GetCount(out count);
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice d;
                    if (col.Item(i, out d) < 0 || d == null) continue;
                    try
                    {
                        Guid iid = IID_IAudioMeterInformation;
                        object o;
                        if (d.Activate(ref iid, WasapiInterop.CLSCTX_ALL, IntPtr.Zero, out o) >= 0 && o is IAudioMeterInformation)
                            meters.Add((IAudioMeterInformation)o);
                    }
                    finally { Marshal.ReleaseComObject(d); }
                }
            }
            catch (Exception ex)
            {
                // no Windows audio at all (or not on Windows): no sound ever counts, input and gamepads still do
                unavailable = true;
                Log.Info("idle watch: sound meter not available: " + ex.Message);
            }
            finally { if (col != null) Marshal.ReleaseComObject(col); }
        }

        void Release()
        {
            foreach (IAudioMeterInformation m in meters) try { Marshal.ReleaseComObject(m); } catch { }
            meters.Clear();
        }

        public void Dispose()
        {
            Release();
            WasapiInterop.Release(ref enumerator);
        }
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
        [PreserveSig] int GetMeteringChannelCount(out int count);
        [PreserveSig] int GetChannelsPeakValues(int count, [Out, MarshalAs(UnmanagedType.LPArray)] float[] peaks);
        [PreserveSig] int QueryHardwareSupport(out int mask);
    }
}
