using System;
using System.IO;
using System.Text;

namespace ShRePlay
{
    internal static class Log
    {
        static readonly object Sync = new object();
        static string appLog;

        public static string Dir { get; private set; }
        public static string FfmpegLog { get; private set; }

        public static void Init()
        {
            try
            {
                Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShRePlay", "logs");
                Directory.CreateDirectory(Dir);
                appLog = Path.Combine(Dir, "app.log");
                FfmpegLog = Path.Combine(Dir, "ffmpeg.log");
                Rotate(appLog);
                Rotate(FfmpegLog);
            }
            catch { }
        }

        public static void Rotate(string path)
        {
            try
            {
                if (path != null && File.Exists(path) && new FileInfo(path).Length > 2000000)
                {
                    string old = path + ".old";
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(path, old);
                }
            }
            catch { }
        }

        public static void Info(string msg) { Write(appLog, msg); }

        public static void Error(string msg, Exception ex = null)
        {
            Write(appLog, "ERROR " + msg + (ex != null ? " :: " + ex : ""));
        }

        public static void Write(string path, string msg)
        {
            if (path == null) return;
            lock (Sync)
            {
                try
                {
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff ") + msg + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }
    }
}
