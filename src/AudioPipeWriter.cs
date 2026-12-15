using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;

namespace ShRePlay
{
    /// <summary>
    /// Captures what is playing on the default output device (WASAPI loopback) plus, if chosen, a microphone, mixes
    /// them into one 48 kHz stereo float track and streams it to ffmpeg through a named pipe, locked to the wall clock
    /// (sample N = session start + N / 48000 s). Follows changes of the default devices without restarting ffmpeg;
    /// the microphone can be switched while running.
    /// </summary>
    internal sealed class AudioPipeWriter : IDisposable
    {
        public const string MicNone = "none";

        readonly string pipeName;
        readonly long startMicros;
        NamedPipeServerStream pipe;
        Thread thread;
        volatile bool stop;
        volatile string micSetting;      // "" = Windows default, "none" = off, else device id
        readonly Action<string> micProblem;

        public AudioPipeWriter(string pipeName, long startMicros, string mic, Action<string> micProblem)
        {
            this.pipeName = pipeName;
            this.startMicros = startMicros;
            micSetting = mic ?? "";
            this.micProblem = micProblem;
        }

        /// <summary>Switch the microphone without interrupting the recording.</summary>
        public void SetMic(string mic) { micSetting = mic ?? ""; }

        public void Start()
        {
            // The pipe must exist before ffmpeg starts, ffmpeg opens it as an input file.
            pipe = new NamedPipeServerStream(pipeName, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
                                             PipeOptions.Asynchronous, 0, 1 << 20);
            thread = new Thread(Run) { IsBackground = true, Name = "ShRePlay audio", Priority = ThreadPriority.AboveNormal };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        public void Dispose()
        {
            stop = true;
            try { if (thread != null && !thread.Join(3000)) Log.Info("audio thread did not stop in time"); } catch { }
            try { if (pipe != null) pipe.Dispose(); } catch { }
        }

        void Run()
        {
            WasapiSource system = null, mic = null;
            try
            {
                IAsyncResult ar = pipe.BeginWaitForConnection(null, null);
                while (!ar.AsyncWaitHandle.WaitOne(100))
                    if (stop) return;
                pipe.EndWaitForConnection(ar);
                system = new WasapiSource(true);
                mic = new WasapiSource(false);
                Loop(system, mic);
            }
            catch (IOException) { }                 // ffmpeg closed the pipe (stopping / restarting)
            catch (ObjectDisposedException) { }
            catch (Exception ex) { Log.Error("audio thread", ex); }
            finally
            {
                if (system != null) system.Dispose();
                if (mic != null) mic.Dispose();
            }
        }

        void Loop(WasapiSource system, WasapiSource mic)
        {
            var sources = new[] { system.Mix, mic.Mix };
            var mix = new float[AudioMixer.Rate / 10 * 2];          // up to 100 ms per write
            var bytes = new byte[mix.Length * 4];
            long written = 0;
            string currentMic = null;
            bool reportedMic = false;
            while (!stop)
            {
                string wantMic = micSetting;
                if (wantMic != currentMic)
                {
                    currentMic = wantMic;
                    mic.Select(wantMic == MicNone ? null : wantMic, wantMic != MicNone);
                    reportedMic = false;
                }
                system.Maintain();
                mic.Maintain();
                if (mic.AccessDenied && !reportedMic && micProblem != null)
                {
                    reportedMic = true;
                    micProblem("denied");
                }
                system.Drain();
                mic.Drain();

                long target = (Native.NowMicros() - startMicros) * AudioMixer.Rate / 1000000 - AudioMixer.LagFrames;
                long due = target - written;
                if (due > AudioMixer.Rate * 2L)
                {
                    // the thread was held up for seconds: fill the hole with silence and start over
                    int skip = (int)(due - AudioMixer.LagFrames);
                    WriteSilence(skip, bytes);
                    written += skip;
                    system.Mix.Reset();
                    mic.Mix.Reset();
                    due = target - written;
                }
                while (due > 0)
                {
                    int n = (int)Math.Min(due, mix.Length / 2);
                    AudioMixer.Mix(mix, n, sources);
                    Buffer.BlockCopy(mix, 0, bytes, 0, n * 8);
                    pipe.Write(bytes, 0, n * 8);
                    written += n;
                    due -= n;
                }
                Thread.Sleep(5);
            }
        }

        void WriteSilence(int frames, byte[] bytes)
        {
            Array.Clear(bytes, 0, bytes.Length);
            while (frames > 0)
            {
                int n = Math.Min(frames, bytes.Length / 8);
                pipe.Write(bytes, 0, n * 8);
                frames -= n;
            }
        }
    }

    /// <summary>
    /// One WASAPI shared-mode capture stream: the default output device in loopback mode, or a microphone
    /// (the default one, or a chosen device id). Converts everything to 48 kHz stereo float into its MixSource.
    /// Only used on the audio thread.
    /// </summary>
    internal sealed class WasapiSource : IDisposable
    {
        public readonly MixSource Mix = new MixSource();
        public bool AccessDenied { get; private set; }

        readonly bool loopback;
        bool enabled;
        string deviceId;                 // microphone: null = Windows default
        IMMDeviceEnumerator enumerator;
        IMMDevice device;
        IAudioClient client;
        IAudioCaptureClient capture;
        string currentId;
        int devRate, devChannels, devBits, devBlockAlign;
        bool devFloat;
        LinearResampler resampler;
        float[] convert = new float[0];
        readonly FloatBuf chunk = new FloatBuf();
        int nextDeviceCheck, nextInitAttempt;
        string lastError;

        public WasapiSource(bool loopback)
        {
            this.loopback = loopback;
            enabled = loopback;
            nextInitAttempt = Environment.TickCount;
        }

        /// <summary>Microphone only: which device (null = Windows default) and whether to record one at all.</summary>
        public void Select(string id, bool on)
        {
            ReleaseDevice();
            deviceId = string.IsNullOrEmpty(id) ? null : id;
            enabled = on;
            AccessDenied = false;
            Mix.Reset();
            nextInitAttempt = Environment.TickCount;
        }

        public void Maintain()
        {
            if (!enabled) return;
            int now = Environment.TickCount;
            if (capture == null)
            {
                if (now - nextInitAttempt >= 0) { TryInit(); nextInitAttempt = now + 2000; nextDeviceCheck = now + 1000; }
            }
            else if (now - nextDeviceCheck >= 0)
            {
                nextDeviceCheck = now + 1000;
                if (DeviceChanged())
                {
                    Log.Info(loopback ? "audio: default output device changed" : "audio: microphone changed");
                    TryInit();
                }
            }
        }

        public void Drain()
        {
            if (capture == null) return;
            chunk.Clear();
            ulong lastQpc = 0;
            uint lastFrames = 0;
            for (int guard = 0; guard < 200; guard++)
            {
                uint packet;
                int hr = capture.GetNextPacketSize(out packet);
                if (hr < 0) { DeviceLost(hr); break; }
                if (packet == 0) break;

                IntPtr data; uint frames, flags; ulong devPos, qpcPos;
                hr = capture.GetBuffer(out data, out frames, out flags, out devPos, out qpcPos);
                if (hr < 0) { DeviceLost(hr); break; }
                if (hr == WasapiInterop.AUDCLNT_S_BUFFER_EMPTY) break;
                lastQpc = qpcPos;
                lastFrames = frames;
                try { ConvertPacket(data, (int)frames, (flags & WasapiInterop.AUDCLNT_BUFFERFLAGS_SILENT) != 0); }
                finally { capture.ReleaseBuffer(frames); }
            }
            if (chunk.Count > 0) Mix.Fifo.Write(chunk.Data, chunk.Count);
            if (lastQpc != 0 && devRate > 0)
            {
                // WASAPI stamps each packet with the moment its first frame was captured (100 ns units)
                long newest = (long)lastQpc + (long)lastFrames * 10000000L / devRate;
                long age = Native.Qpc100ns() - newest;
                Mix.ObserveAge((int)(age * AudioMixer.Rate / 10000000L));
            }
        }

        void ConvertPacket(IntPtr data, int frames, bool silent)
        {
            if (frames <= 0) return;
            if (convert.Length < frames * 2) convert = new float[frames * 2];
            if (silent) Array.Clear(convert, 0, frames * 2);
            else
            {
                int ch = devChannels;
                int samples = frames * ch;
                var raw = new float[samples];
                if (devFloat && devBits == 32) Marshal.Copy(data, raw, 0, samples);
                else if (!devFloat && devBits == 16)
                {
                    var s = new short[samples];
                    Marshal.Copy(data, s, 0, samples);
                    for (int i = 0; i < samples; i++) raw[i] = s[i] / 32768f;
                }
                else if (!devFloat && devBits == 32)
                {
                    var s = new int[samples];
                    Marshal.Copy(data, s, 0, samples);
                    for (int i = 0; i < samples; i++) raw[i] = s[i] / 2147483648f;
                }
                else if (!devFloat && devBits == 24)
                {
                    var b = new byte[frames * devBlockAlign];
                    Marshal.Copy(data, b, 0, b.Length);
                    for (int f = 0; f < frames; f++)
                        for (int c = 0; c < ch; c++)
                        {
                            int o = f * devBlockAlign + c * 3;
                            raw[f * ch + c] = ((b[o] << 8) | (b[o + 1] << 16) | (b[o + 2] << 24)) / 2147483648f;
                        }
                }
                // else: unknown format, raw stays silent

                if (loopback || ch == 1) Stereo(raw, frames, ch);
                else MicMono(raw, frames, ch);
            }
            if (resampler != null) resampler.Process(convert, frames, chunk);
            else for (int f = 0; f < frames; f++) chunk.Add(convert[2 * f], convert[2 * f + 1]);
        }

        /// <summary>System sound: first two channels as they are (mono duplicated).</summary>
        void Stereo(float[] raw, int frames, int ch)
        {
            for (int f = 0; f < frames; f++)
            {
                convert[2 * f] = raw[f * ch];
                convert[2 * f + 1] = ch > 1 ? raw[f * ch + 1] : raw[f * ch];
            }
        }

        /// <summary>
        /// Microphone: one voice in the middle. Many microphones report two identical channels (average them); audio
        /// interfaces often put the mic on one channel only (take that one, at full level).
        /// </summary>
        void MicMono(float[] raw, int frames, int ch)
        {
            double eL = 0, eR = 0;
            for (int f = 0; f < frames; f++)
            {
                float l = raw[f * ch], r = raw[f * ch + 1];
                eL += l * l;
                eR += r * r;
            }
            int mode = eL > 100 * eR ? 1 : eR > 100 * eL ? 2 : 0;     // 1 = left only, 2 = right only
            for (int f = 0; f < frames; f++)
            {
                float l = raw[f * ch], r = raw[f * ch + 1];
                float v = mode == 1 ? l : mode == 2 ? r : (l + r) * 0.5f;
                convert[2 * f] = v;
                convert[2 * f + 1] = v;
            }
        }

        // ---------- device management ----------

        void TryInit()
        {
            ReleaseDevice();
            Mix.Reset();
            try
            {
                if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                IMMDevice dev;
                int hr = loopback || deviceId == null
                    ? enumerator.GetDefaultAudioEndpoint(loopback ? 0 /* eRender */ : 1 /* eCapture */, 0 /* eConsole */, out dev)
                    : enumerator.GetDevice(deviceId, out dev);
                if (hr < 0 || dev == null) { currentId = null; return; }   // no such device right now: try again later
                device = dev;
                string id;
                device.GetId(out id);
                currentId = id;

                Guid iidClient = WasapiInterop.IID_IAudioClient;
                object o;
                hr = device.Activate(ref iidClient, WasapiInterop.CLSCTX_ALL, IntPtr.Zero, out o);
                if (hr < 0) throw new COMException("Activate IAudioClient", hr);
                client = (IAudioClient)o;

                IntPtr fmt;
                hr = client.GetMixFormat(out fmt);
                if (hr < 0) throw new COMException("GetMixFormat", hr);
                try
                {
                    ParseFormat(fmt);
                    hr = client.Initialize(0 /* shared */, loopback ? WasapiInterop.AUDCLNT_STREAMFLAGS_LOOPBACK : 0,
                                           10000000 /* 1 s */, 0, fmt, IntPtr.Zero);
                    if (hr < 0) throw new COMException("IAudioClient.Initialize", hr);
                }
                finally { Marshal.FreeCoTaskMem(fmt); }

                Guid iidCapture = WasapiInterop.IID_IAudioCaptureClient;
                object c;
                hr = client.GetService(ref iidCapture, out c);
                if (hr < 0) throw new COMException("GetService IAudioCaptureClient", hr);
                capture = (IAudioCaptureClient)c;

                resampler = devRate != AudioMixer.Rate ? new LinearResampler(devRate, AudioMixer.Rate) : null;
                hr = client.Start();
                if (hr < 0) throw new COMException("IAudioClient.Start", hr);
                AccessDenied = false;
                Log.Info(string.Format("audio: {0} {1} Hz, {2} ch, {3} bit{4}", loopback ? "loopback" : "microphone \"" + AudioDevices.NameOf(device) + "\"",
                                       devRate, devChannels, devBits, devFloat ? " float" : ""));
            }
            catch (Exception ex)
            {
                var com = ex as COMException;
                if (com != null && com.ErrorCode == unchecked((int)0x80070005))
                {
                    if (!AccessDenied) Log.Info("audio: access to the microphone is turned off in Windows privacy settings");
                    AccessDenied = true;
                }
                else if (ex.Message != lastError) Log.Error(loopback ? "audio device init" : "microphone init", ex);
                lastError = ex.Message;
                ReleaseDevice();
            }
        }

        void ParseFormat(IntPtr p)
        {
            ushort tag = (ushort)Marshal.ReadInt16(p, 0);
            devChannels = Marshal.ReadInt16(p, 2);
            devRate = Marshal.ReadInt32(p, 4);
            devBlockAlign = Marshal.ReadInt16(p, 12);
            devBits = Marshal.ReadInt16(p, 14);
            devFloat = tag == 3;
            if (tag == 0xFFFE)
            {
                var b = new byte[16];
                Marshal.Copy(p + 24, b, 0, 16);
                devFloat = new Guid(b) == WasapiInterop.KSDATAFORMAT_SUBTYPE_IEEE_FLOAT;
            }
            if (devChannels < 1) devChannels = 2;
        }

        /// <summary>The default device moved elsewhere (or a chosen microphone was unplugged).</summary>
        bool DeviceChanged()
        {
            try
            {
                if (!loopback && deviceId != null)
                {
                    int state;
                    return device == null || device.GetState(out state) < 0 || state != 1 /* DEVICE_STATE_ACTIVE */;
                }
                IMMDevice dev;
                if (enumerator.GetDefaultAudioEndpoint(loopback ? 0 : 1, 0, out dev) < 0 || dev == null) return currentId != null;
                try
                {
                    string id;
                    dev.GetId(out id);
                    return !string.Equals(id, currentId, StringComparison.Ordinal);
                }
                finally { Marshal.ReleaseComObject(dev); }
            }
            catch { return false; }
        }

        void DeviceLost(int hr)
        {
            Log.Info("audio: " + (loopback ? "output device" : "microphone") + " lost (0x" + hr.ToString("X8") + "), reinitializing");
            ReleaseDevice();
            nextInitAttempt = Environment.TickCount + 500;
        }

        void ReleaseDevice()
        {
            try { if (client != null) client.Stop(); } catch { }
            WasapiInterop.Release(ref capture);
            WasapiInterop.Release(ref client);
            WasapiInterop.Release(ref device);
            resampler = null;
        }

        public void Dispose()
        {
            ReleaseDevice();
            WasapiInterop.Release(ref enumerator);
        }
    }

    /// <summary>Microphones for the settings window.</summary>
    internal static class AudioDevices
    {
        public sealed class Device
        {
            public string Id, Name;
        }

        /// <summary>Active recording devices, and the id of the Windows default one (or null).</summary>
        public static List<Device> Microphones(out string defaultId)
        {
            defaultId = null;
            var list = new List<Device>();
            IMMDeviceEnumerator en = null;
            IMMDeviceCollection col = null;
            try
            {
                en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                IMMDevice def;
                if (en.GetDefaultAudioEndpoint(1, 0, out def) >= 0 && def != null)
                {
                    def.GetId(out defaultId);
                    Marshal.ReleaseComObject(def);
                }
                if (en.EnumAudioEndpoints(1 /* eCapture */, 1 /* DEVICE_STATE_ACTIVE */, out col) < 0 || col == null) return list;
                uint count;
                col.GetCount(out count);
                for (uint i = 0; i < count; i++)
                {
                    IMMDevice d;
                    if (col.Item(i, out d) < 0 || d == null) continue;
                    try
                    {
                        string id;
                        d.GetId(out id);
                        list.Add(new Device { Id = id, Name = NameOf(d) });
                    }
                    finally { Marshal.ReleaseComObject(d); }
                }
            }
            catch (Exception ex) { Log.Error("microphone list", ex); }
            finally
            {
                if (col != null) Marshal.ReleaseComObject(col);
                if (en != null) Marshal.ReleaseComObject(en);
            }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        /// <summary>"Microphone (Razer BlackShark V3 X)" etc.</summary>
        internal static string NameOf(IMMDevice d)
        {
            IPropertyStore store = null;
            try
            {
                if (d.OpenPropertyStore(0 /* STGM_READ */, out store) < 0 || store == null) return "?";
                var key = WasapiInterop.PKEY_Device_FriendlyName;
                PROPVARIANT v;
                if (store.GetValue(ref key, out v) < 0) return "?";
                try { return v.vt == 31 /* VT_LPWSTR */ ? Marshal.PtrToStringUni(v.p) : "?"; }
                finally { WasapiInterop.PropVariantClear(ref v); }
            }
            catch { return "?"; }
            finally { if (store != null) Marshal.ReleaseComObject(store); }
        }
    }

    // ---------- WASAPI interop ----------

    internal static class WasapiInterop
    {
        public const int CLSCTX_ALL = 0x17;
        public const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
        public const int AUDCLNT_S_BUFFER_EMPTY = 0x08890001;
        public const uint AUDCLNT_BUFFERFLAGS_SILENT = 0x2;
        public static readonly Guid IID_IAudioClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
        public static readonly Guid IID_IAudioCaptureClient = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
        public static readonly Guid KSDATAFORMAT_SUBTYPE_IEEE_FLOAT = new Guid("00000003-0000-0010-8000-00aa00389b71");
        public static readonly PROPERTYKEY PKEY_Device_FriendlyName =
            new PROPERTYKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };

        [DllImport("ole32.dll")]
        public static extern int PropVariantClear(ref PROPVARIANT pvar);

        public static void Release<T>(ref T com) where T : class
        {
            if (com != null) { try { Marshal.ReleaseComObject(com); } catch { } com = null; }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct PROPVARIANT
    {
        public ushort vt;
        public ushort r1, r2, r3;
        public IntPtr p;
        public IntPtr p2;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [ComImport, Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }
}
