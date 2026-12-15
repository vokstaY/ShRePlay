using System;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("ShRePlay")]
[assembly: AssemblyProduct("ShRePlay")]
[assembly: AssemblyDescription("Instant replay recorder")]
[assembly: AssemblyVersion("1.6.5.0")]
[assembly: AssemblyFileVersion("1.6.5.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace ShRePlay
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool startInTray = args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
            bool created;
            using (var mutex = new Mutex(true, @"Local\ShRePlay.SingleInstance", out created))
            {
                if (!created)
                {
                    // Already running: ask the running copy to open its settings.
                    try { using (var ev = EventWaitHandle.OpenExisting(@"Local\ShRePlay.ShowSettings")) ev.Set(); } catch { }
                    return;
                }

                Log.Init();
                Log.Info("ShRePlay started" + (startInTray ? " (tray)" : ""));
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += (s, e) => Log.Error("UI exception", e.Exception);
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.Error("fatal", e.ExceptionObject as Exception);

                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ShRePlay.ShowSettings"))
                {
                    var app = new TrayApp(startInTray);
                    RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(
                        showEvent, (state, timedOut) => app.PostShowSettings(), null, Timeout.Infinite, false);
                    Application.Run(app);
                    wait.Unregister(null);
                }
                Log.Info("ShRePlay exited");
                GC.KeepAlive(mutex);
            }
        }
    }
}
