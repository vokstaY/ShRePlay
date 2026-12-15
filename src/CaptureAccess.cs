using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace ShRePlay
{
    /// <summary>
    /// Store version only. Windows draws a yellow border around a captured screen unless the app asked the user for
    /// borderless capture (GraphicsCaptureAccess.RequestAccessAsync(Borderless)). The answer is kept per app, so it covers
    /// ShRePlayCapture.exe too, which runs inside the same package. Unpackaged desktop apps do not need to ask.
    /// Called through plain WinRT ABI calls: no WinRT projection is available to a .NET Framework app built this way.
    /// </summary>
    internal static class CaptureAccess
    {
        // AppCapabilityAccessStatus
        public const int DeniedBySystem = 0, NotDeclaredByApp = 1, DeniedByUser = 2, UserPromptRequired = 3, Allowed = 4;
        public const int Unknown = -1;

        /// <summary>Settings → Privacy &amp; security → Screenshot borders.</summary>
        public const string BorderSettingsUri = "ms-settings:privacy-graphicsCaptureWithoutBorder";

        [DllImport("combase.dll")]
        static extern int RoInitialize(int initType);

        [DllImport("combase.dll", CharSet = CharSet.Unicode)]
        static extern int WindowsCreateString(string sourceString, int length, out IntPtr hstring);

        [DllImport("combase.dll")]
        static extern int WindowsDeleteString(IntPtr hstring);

        [DllImport("combase.dll")]
        static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int RequestAccessAsyncFn(IntPtr self, int kind, out IntPtr operation);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate int GetIntFn(IntPtr self, out int value);

        const string ClassName = "Windows.Graphics.Capture.GraphicsCaptureAccess";
        static readonly Guid IidAccessStatics = new Guid("743ed370-06ec-5040-a58a-901f0f757095");   // IGraphicsCaptureAccessStatics
        static readonly Guid IidAsyncInfo = new Guid("00000036-0000-0000-C000-000000000046");       // IAsyncInfo

        // vtable slots after IInspectable's six methods
        const int SlotRequestAccessAsync = 6;   // IGraphicsCaptureAccessStatics
        const int SlotAsyncStatus = 7;          // IAsyncInfo.get_Status (after get_Id)
        const int SlotGetResults = 8;           // IAsyncOperation<T>.GetResults (after put/get_Completed)

        public static string Describe(int status)
        {
            switch (status)
            {
                case Allowed: return "allowed";
                case DeniedByUser: return "denied by the user";
                case DeniedBySystem: return "denied by the system";
                case NotDeclaredByApp: return "not declared in the package manifest";
                case UserPromptRequired: return "no answer yet";
                default: return "unknown";
            }
        }

        static T Method<T>(IntPtr obj, int slot) where T : class
        {
            IntPtr vtbl = Marshal.ReadIntPtr(obj);
            return Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vtbl, slot * IntPtr.Size), typeof(T)) as T;
        }

        /// <summary>
        /// Ask Windows to let this app capture without the yellow border. The first time the user is asked; later
        /// calls answer at once. Blocks until there is an answer or <paramref name="timeoutMs"/> passed, so call it on a
        /// background thread. Returns an AppCapabilityAccessStatus value, or <see cref="Unknown"/>.
        /// </summary>
        public static int RequestBorderless(int timeoutMs)
        {
            IntPtr name = IntPtr.Zero, factory = IntPtr.Zero, op = IntPtr.Zero, info = IntPtr.Zero;
            try
            {
                RoInitialize(1);   // multithreaded; "already initialized" answers are fine
                int hr = WindowsCreateString(ClassName, ClassName.Length, out name);
                if (hr < 0) return Fail("WindowsCreateString", hr);
                Guid iid = IidAccessStatics;
                hr = RoGetActivationFactory(name, ref iid, out factory);
                if (hr < 0) return Fail("GraphicsCaptureAccess is not available", hr);
                hr = Method<RequestAccessAsyncFn>(factory, SlotRequestAccessAsync)(factory, 0 /* Borderless */, out op);
                if (hr < 0 || op == IntPtr.Zero) return Fail("RequestAccessAsync", hr);
                Guid iidInfo = IidAsyncInfo;
                hr = Marshal.QueryInterface(op, ref iidInfo, out info);
                if (hr < 0) return Fail("IAsyncInfo", hr);

                GetIntFn getStatus = Method<GetIntFn>(info, SlotAsyncStatus);
                int status, waited = 0;
                while (true)
                {
                    hr = getStatus(info, out status);
                    if (hr < 0) return Fail("IAsyncInfo.Status", hr);
                    if (status != 0) break;   // 0 = still running (the user has not answered yet)
                    if (waited >= timeoutMs) return UserPromptRequired;
                    Thread.Sleep(100);
                    waited += 100;
                }
                if (status != 1) return Fail("RequestAccessAsync ended with status " + status, 0);   // 2 canceled, 3 error

                int result;
                hr = Method<GetIntFn>(op, SlotGetResults)(op, out result);
                return hr < 0 ? Fail("GetResults", hr) : result;
            }
            catch (Exception ex)
            {
                Log.Error("capture border", ex);
                return Unknown;
            }
            finally
            {
                if (info != IntPtr.Zero) Marshal.Release(info);
                if (op != IntPtr.Zero) Marshal.Release(op);
                if (factory != IntPtr.Zero) Marshal.Release(factory);
                if (name != IntPtr.Zero) try { WindowsDeleteString(name); } catch { }
            }
        }

        static int Fail(string what, int hr)
        {
            Log.Info("capture border: " + what + (hr != 0 ? " (0x" + hr.ToString("X8") + ")" : ""));
            return Unknown;
        }
    }
}
