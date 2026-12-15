using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ShRePlay
{
    internal sealed class MonitorInfo
    {
        public int DxgiIndex;            // index for ffmpeg ddagrab output_idx
        public string DeviceName = "";   // \\.\DISPLAY1 (Windows may renumber these, e.g. after a driver restart)
        public string DevicePath = "";   // the monitor itself (stays the same), from DisplayConfig
        public int Number;               // 1, 2, ...: main monitor first, then left to right
        public Rectangle Bounds;         // physical pixels, virtual-desktop coordinates
        public bool Primary;
        public string FriendlyName = "";
        public long Handle;              // HMONITOR, for Windows Graphics Capture
        public int Rotation;             // DXGI_MODE_ROTATION: 1 = normal, 2 = 90°, 3 = 180°, 4 = 270°

        public int Width { get { return Bounds.Width; } }
        public int Height { get { return Bounds.Height; } }

        public string Label
        {
            get
            {
                string s = L.F("monitor.n", Number);
                string details = Width + "×" + Height;
                if (!string.IsNullOrEmpty(FriendlyName)) details = FriendlyName + ", " + details;
                s += " — " + details;
                if (Primary) s += " " + L.T("monitor.main");
                return s;
            }
        }

        public override string ToString() { return Label; }
    }

    internal sealed class GpuInfo
    {
        public const uint Nvidia = 0x10DE;
        public string Name = "";
        public uint VendorId;
        public string DriverVersion = "";   // Windows form, 32.0.16.1012
        public int NvidiaDriver;            // 61012 = NVIDIA's 610.12; 0 = unknown

        public bool IsNvidia { get { return VendorId == Nvidia; } }

        public string NvidiaDriverText
        {
            get { return NvidiaDriver > 0 ? (NvidiaDriver / 100) + "." + (NvidiaDriver % 100).ToString("D2") : ""; }
        }

        internal void SetDriver(long umd)
        {
            int a = (int)((umd >> 48) & 0xFFFF), b = (int)((umd >> 32) & 0xFFFF), c = (int)((umd >> 16) & 0xFFFF), d = (int)(umd & 0xFFFF);
            DriverVersion = a + "." + b + "." + c + "." + d;
            if (IsNvidia) NvidiaDriver = NvidiaVersion(c, d);
        }

        /// <summary>NVIDIA's version is the last five digits of the Windows one: 32.0.16.1012 → 610.12.</summary>
        internal static int NvidiaVersion(int third, int fourth)
        {
            return (third % 10) * 10000 + fourth % 10000;
        }
    }

    /// <summary>
    /// Laptops with two graphics cards: the screen hangs on the built-in (Intel/AMD) GPU, but NVENC needs the capture
    /// to run on the NVIDIA one. Windows' per-app graphics preference ("High performance") makes the capture program
    /// create its Direct3D device on the NVIDIA card; Windows Graphics Capture copies the picture over.
    /// </summary>
    internal static class GpuPreference
    {
        const string Key = @"Software\Microsoft\DirectX\UserGpuPreferences";

        /// <summary>True when there is an NVIDIA card and another (non-software) graphics card next to it.</summary>
        public static bool IsHybrid(List<GpuInfo> gpus)
        {
            bool nvidia = false, other = false;
            foreach (GpuInfo g in gpus)
            {
                if (g.IsNvidia) nvidia = true;
                else other = true;
            }
            return nvidia && other;
        }

        /// <summary>Set "High performance" for this exe (keeps any other per-app settings Windows stores there).</summary>
        public static void EnsureHighPerformance(string exePath)
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key))
                {
                    if (k == null) return;
                    string old = k.GetValue(exePath) as string ?? "";
                    string updated = Merge(old);
                    if (updated == old) return;
                    k.SetValue(exePath, updated, Microsoft.Win32.RegistryValueKind.String);
                    Log.Info("two graphics cards: capture set to the high-performance GPU (" + exePath + ": " + updated + ")");
                }
            }
            catch (Exception ex) { Log.Error("graphics preference", ex); }
        }

        /// <summary>
        /// Store version: the package folder carries the version number, so every update leaves the previous
        /// version's entry behind. Remove entries of our own older package folders whose exe no longer exists.
        /// </summary>
        public static void RemoveStale(string exePath)
        {
            try
            {
                string dir = System.IO.Path.GetDirectoryName(exePath);
                string parent = System.IO.Path.GetDirectoryName(dir);
                string folder = System.IO.Path.GetFileName(dir);
                int cut = folder.IndexOf('_');
                if (parent == null || cut <= 0) return;
                string prefix = folder.Substring(0, cut + 1);
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key, true))
                {
                    if (k == null) return;
                    foreach (string name in k.GetValueNames())
                    {
                        if (string.Equals(name, exePath, StringComparison.OrdinalIgnoreCase) || !IsOld(name, parent, prefix)) continue;
                        k.DeleteValue(name, false);
                        Log.Info("graphics preference of an older version removed: " + name);
                    }
                }
            }
            catch (Exception ex) { Log.Error("graphics preference cleanup", ex); }
        }

        internal static bool IsOld(string name, string parent, string prefix)
        {
            try
            {
                string d = System.IO.Path.GetDirectoryName(name);
                if (d == null || !string.Equals(System.IO.Path.GetDirectoryName(d), parent, StringComparison.OrdinalIgnoreCase)) return false;
                if (!System.IO.Path.GetFileName(d).StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
                return !System.IO.File.Exists(name);
            }
            catch { return false; }   // not a path (e.g. a Store app id)
        }

        /// <summary>"SwapEffectUpgradeEnable=1;" → "SwapEffectUpgradeEnable=1;GpuPreference=2;"</summary>
        internal static string Merge(string old)
        {
            var parts = new List<string>();
            foreach (string p in (old ?? "").Split(';'))
                if (p.Trim().Length > 0 && !p.Trim().StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase)) parts.Add(p.Trim());
            parts.Add("GpuPreference=2");
            return string.Join(";", parts) + ";";
        }
    }

    internal static class Monitors
    {
        public static List<MonitorInfo> Enumerate()
        {
            var list = new List<MonitorInfo>();
            Dictionary<string, string[]> names = FriendlyNames();
            string primary = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.DeviceName : "";

            try
            {
                Guid iid = typeof(IDXGIFactory1).GUID;
                IDXGIFactory1 factory;
                int hr = CreateDXGIFactory1(ref iid, out factory);
                if (hr < 0 || factory == null) throw new COMException("CreateDXGIFactory1 failed", hr);
                try
                {
                    // ffmpeg's ddagrab captures through the default (first) adapter, so its output indices are what we need.
                    IDXGIAdapter1 adapter;
                    if (factory.EnumAdapters1(0, out adapter) >= 0 && adapter != null)
                    {
                        try
                        {
                            for (uint i = 0; i < 16; i++)
                            {
                                IDXGIOutput output;
                                if (adapter.EnumOutputs(i, out output) < 0 || output == null) break;
                                try
                                {
                                    DXGI_OUTPUT_DESC d;
                                    if (output.GetDesc(out d) >= 0 && d.AttachedToDesktop != 0)
                                    {
                                        var m = new MonitorInfo
                                        {
                                            DxgiIndex = (int)i,
                                            DeviceName = d.DeviceName ?? "",
                                            Bounds = Rectangle.FromLTRB(d.DesktopCoordinates.Left, d.DesktopCoordinates.Top,
                                                                        d.DesktopCoordinates.Right, d.DesktopCoordinates.Bottom),
                                            Handle = d.Monitor.ToInt64(),
                                            Rotation = d.Rotation,
                                        };
                                        Finish(m, primary, names, list.Count + 1);
                                        list.Add(m);
                                    }
                                }
                                finally { Marshal.ReleaseComObject(output); }
                            }
                        }
                        finally { Marshal.ReleaseComObject(adapter); }
                    }
                }
                finally { Marshal.ReleaseComObject(factory); }
            }
            catch (Exception ex) { Log.Error("DXGI monitor enumeration", ex); }

            if (list.Count == 0)
            {
                // Fallback: Windows screens in order (index may not match DXGI on unusual setups).
                Screen[] screens = Screen.AllScreens;
                for (int i = 0; i < screens.Length; i++)
                {
                    var m = new MonitorInfo { DxgiIndex = i, DeviceName = screens[i].DeviceName, Bounds = screens[i].Bounds };
                    Finish(m, primary, names, i + 1);
                    list.Add(m);
                }
            }

            // Numbers for people: main monitor = 1, the others from left to right
            // (the \\.\DISPLAYn numbers jump to 6, 7... after a driver restart).
            list.Sort((a, b) =>
            {
                if (a.Primary != b.Primary) return a.Primary ? -1 : 1;
                int c = a.Bounds.X.CompareTo(b.Bounds.X);
                return c != 0 ? c : a.Bounds.Y.CompareTo(b.Bounds.Y);
            });
            for (int i = 0; i < list.Count; i++) list[i].Number = i + 1;
            return list;
        }

        public static MonitorInfo Pick(List<MonitorInfo> list, string deviceName)
        {
            if (list == null || list.Count == 0) return null;
            if (!string.IsNullOrEmpty(deviceName))
            {
                foreach (var m in list)
                    if (m.DevicePath.Length > 0 && string.Equals(m.DevicePath, deviceName, StringComparison.OrdinalIgnoreCase)) return m;
                foreach (var m in list)
                    if (string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase)) return m;
            }
            foreach (var m in list) if (m.Primary) return m;
            return list[0];
        }

        static void Finish(MonitorInfo m, string primary, Dictionary<string, string[]> names, int fallbackNumber)
        {
            m.Primary = string.Equals(m.DeviceName, primary, StringComparison.OrdinalIgnoreCase);
            if (m.Handle == 0)
            {
                try
                {
                    var center = new Native.POINT { X = m.Bounds.Left + m.Bounds.Width / 2, Y = m.Bounds.Top + m.Bounds.Height / 2 };
                    m.Handle = Native.MonitorFromPoint(center, 2 /* MONITOR_DEFAULTTONEAREST */).ToInt64();
                }
                catch { }
            }
            m.Number = TrailingNumber(m.DeviceName, fallbackNumber);
            string[] fn;
            if (names.TryGetValue(m.DeviceName.ToUpperInvariant(), out fn))
            {
                m.FriendlyName = fn[0];
                m.DevicePath = fn[1];
            }
        }

        internal static int TrailingNumber(string s, int fallback)
        {
            if (string.IsNullOrEmpty(s)) return fallback;
            int end = s.Length, start = end;
            while (start > 0 && char.IsDigit(s[start - 1])) start--;
            int n;
            return start < end && int.TryParse(s.Substring(start, end - start), out n) ? n : fallback;
        }

        // ---------- monitor model names (e.g. "Odyssey G50SF") via DisplayConfig ----------

        /// <summary>\\.\DISPLAYn → { model name, monitor device path }.</summary>
        static Dictionary<string, string[]> FriendlyNames()
        {
            var map = new Dictionary<string, string[]>();
            try
            {
                uint numPaths, numModes;
                if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out numPaths, out numModes) != 0) return map;
                var paths = new DISPLAYCONFIG_PATH_INFO[numPaths];
                var modes = new DISPLAYCONFIG_MODE_INFO[numModes];
                if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref numPaths, paths, ref numModes, modes, IntPtr.Zero) != 0) return map;
                for (int i = 0; i < numPaths; i++)
                {
                    var src = new DISPLAYCONFIG_SOURCE_DEVICE_NAME();
                    src.header.type = 1; // DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME
                    src.header.size = Marshal.SizeOf(typeof(DISPLAYCONFIG_SOURCE_DEVICE_NAME));
                    src.header.adapterId = paths[i].sourceInfo.adapterId;
                    src.header.id = paths[i].sourceInfo.id;
                    if (GetSourceName(ref src) != 0) continue;

                    var tgt = new DISPLAYCONFIG_TARGET_DEVICE_NAME();
                    tgt.header.type = 2; // DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME
                    tgt.header.size = Marshal.SizeOf(typeof(DISPLAYCONFIG_TARGET_DEVICE_NAME));
                    tgt.header.adapterId = paths[i].targetInfo.adapterId;
                    tgt.header.id = paths[i].targetInfo.id;
                    if (GetTargetName(ref tgt) != 0) continue;

                    if (!string.IsNullOrEmpty(src.viewGdiDeviceName))
                        map[src.viewGdiDeviceName.ToUpperInvariant()] = new[]
                        {
                            (tgt.monitorFriendlyDeviceName ?? "").Trim(),
                            (tgt.monitorDevicePath ?? "").Trim(),
                        };
                }
            }
            catch (Exception ex) { Log.Error("monitor names", ex); }
            return map;
        }

        // ---------- interop ----------

        [DllImport("dxgi.dll")]
        static extern int CreateDXGIFactory1(ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IDXGIFactory1 factory);

        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXGIFactory1
        {
            void _SetPrivateData(); void _SetPrivateDataInterface(); void _GetPrivateData(); void _GetParent();
            void _EnumAdapters(); void _MakeWindowAssociation(); void _GetWindowAssociation(); void _CreateSwapChain(); void _CreateSoftwareAdapter();
            [PreserveSig] int EnumAdapters1(uint index, out IDXGIAdapter1 adapter);
            [PreserveSig] int IsCurrent();
        }

        [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXGIAdapter1
        {
            void _SetPrivateData(); void _SetPrivateDataInterface(); void _GetPrivateData(); void _GetParent();
            [PreserveSig] int EnumOutputs(uint index, out IDXGIOutput output);
            void _GetDesc();
            [PreserveSig] int CheckInterfaceSupport(ref Guid iid, out long umdVersion);
            [PreserveSig] int GetDesc1(out DXGI_ADAPTER_DESC1 desc);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public uint VendorId, DeviceId, SubSysId, Revision;
            public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
            public LUID AdapterLuid;
            public uint Flags;
        }

        static readonly Guid IID_IDXGIDevice = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");

        /// <summary>Graphics cards in the system (software adapters skipped), with their driver versions.</summary>
        public static List<GpuInfo> Gpus()
        {
            var list = new List<GpuInfo>();
            try
            {
                Guid iid = typeof(IDXGIFactory1).GUID;
                IDXGIFactory1 factory;
                if (CreateDXGIFactory1(ref iid, out factory) < 0 || factory == null) return list;
                try
                {
                    for (uint i = 0; i < 8; i++)
                    {
                        IDXGIAdapter1 adapter;
                        if (factory.EnumAdapters1(i, out adapter) < 0 || adapter == null) break;
                        try
                        {
                            DXGI_ADAPTER_DESC1 d;
                            if (adapter.GetDesc1(out d) < 0) continue;
                            if ((d.Flags & 2) != 0 || d.VendorId == 0x1414) continue;   // software / Microsoft Basic Render
                            var g = new GpuInfo { Name = (d.Description ?? "").Trim(), VendorId = d.VendorId };
                            Guid dev = IID_IDXGIDevice;
                            long umd;
                            if (adapter.CheckInterfaceSupport(ref dev, out umd) >= 0) g.SetDriver(umd);
                            list.Add(g);
                        }
                        finally { Marshal.ReleaseComObject(adapter); }
                    }
                }
                finally { Marshal.ReleaseComObject(factory); }
            }
            catch (Exception ex) { Log.Error("DXGI adapters", ex); }
            return list;
        }

        [ComImport, Guid("ae02eedb-c735-4690-8d52-5a8dc20213aa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDXGIOutput
        {
            void _SetPrivateData(); void _SetPrivateDataInterface(); void _GetPrivateData(); void _GetParent();
            [PreserveSig] int GetDesc(out DXGI_OUTPUT_DESC desc);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DXGI_OUTPUT_DESC
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
            public Native.RECT DesktopCoordinates;
            public int AttachedToDesktop;
            public int Rotation;
            public IntPtr Monitor;
        }

        const uint QDC_ONLY_ACTIVE_PATHS = 2;

        [StructLayout(LayoutKind.Sequential)] struct LUID { public uint LowPart; public int HighPart; }
        [StructLayout(LayoutKind.Sequential)] struct DISPLAYCONFIG_RATIONAL { public uint Numerator, Denominator; }

        [StructLayout(LayoutKind.Sequential)]
        struct DISPLAYCONFIG_PATH_SOURCE_INFO { public LUID adapterId; public uint id; public uint modeInfoIdx; public uint statusFlags; }

        [StructLayout(LayoutKind.Sequential)]
        struct DISPLAYCONFIG_PATH_TARGET_INFO
        {
            public LUID adapterId; public uint id; public uint modeInfoIdx; public int outputTechnology; public int rotation;
            public int scaling; public DISPLAYCONFIG_RATIONAL refreshRate; public int scanLineOrdering; public int targetAvailable; public uint statusFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DISPLAYCONFIG_PATH_INFO { public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo; public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo; public uint flags; }

        [StructLayout(LayoutKind.Sequential, Size = 64)]
        struct DISPLAYCONFIG_MODE_INFO { public int infoType; public uint id; public LUID adapterId; }

        [StructLayout(LayoutKind.Sequential)]
        struct DISPLAYCONFIG_DEVICE_INFO_HEADER { public int type; public int size; public LUID adapterId; public uint id; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAYCONFIG_SOURCE_DEVICE_NAME
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string viewGdiDeviceName;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct DISPLAYCONFIG_TARGET_DEVICE_NAME
        {
            public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
            public uint flags;
            public int outputTechnology;
            public ushort edidManufactureId;
            public ushort edidProductCodeId;
            public uint connectorInstance;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string monitorFriendlyDeviceName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string monitorDevicePath;
        }

        [DllImport("user32.dll")]
        static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPaths, out uint numModes);

        [DllImport("user32.dll")]
        static extern int QueryDisplayConfig(uint flags, ref uint numPaths, [Out] DISPLAYCONFIG_PATH_INFO[] paths,
                                             ref uint numModes, [Out] DISPLAYCONFIG_MODE_INFO[] modes, IntPtr topology);

        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
        static extern int GetSourceName(ref DISPLAYCONFIG_SOURCE_DEVICE_NAME request);

        [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
        static extern int GetTargetName(ref DISPLAYCONFIG_TARGET_DEVICE_NAME request);
    }
}
