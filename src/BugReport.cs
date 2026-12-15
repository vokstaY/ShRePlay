using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ShRePlay
{
    /// <summary>
    /// A problem report the user sends by e-mail himself. The app itself never goes online: it only builds the text,
    /// saves it to a file, copies it and opens a mailto: link.
    /// </summary>
    internal static class BugReport
    {
        public const string Email = "shreplay.support@gmail.com";
        public const int LogLines = 200;
        /// <summary>Longer mailto: links get cut or refused by some mail programs (and by Gmail in the browser).</summary>
        public const int MaxMailto = 1900;
        const int KeepReports = 10;

        public static string Version
        {
            get
            {
                Version v = Assembly.GetExecutingAssembly().GetName().Version;
                return v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        /// <summary>
        /// Everything except the user's own words: system, settings, state, crash and the end of both logs, with
        /// personal names removed. The report is in English (like the logs), whatever the interface language.
        /// </summary>
        public static string Build(Settings s, Recorder r, bool borderDenied, string crash, Scrubber scrub)
        {
            var sb = new StringBuilder();
            sb.AppendLine("== System ==");
            Line(sb, "ShRePlay", () => Version + (Native.IsPackaged ? " (Microsoft Store)" : " (zip)"));
            Line(sb, "Windows", WindowsVersion);
            Line(sb, ".NET Framework", NetVersion);
            Line(sb, "CPU", () => RegString(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString"));
            Section(sb, () =>
            {
                List<GpuInfo> gpus = Monitors.Gpus();
                if (gpus.Count == 0) sb.AppendLine("Graphics card: not detected");
                for (int i = 0; i < gpus.Count; i++)
                {
                    GpuInfo g = gpus[i];
                    sb.Append("Graphics card ").Append(i + 1).Append(": ").Append(g.Name);
                    if (g.DriverVersion.Length > 0) sb.Append(", driver ").Append(g.DriverVersion);
                    if (g.NvidiaDriver > 0) sb.Append(" (").Append(g.NvidiaDriverText).Append(')');
                    sb.AppendLine();
                }
                if (GpuPreference.IsHybrid(gpus)) sb.AppendLine("Two graphics cards (laptop): yes");
            });
            Section(sb, () =>
            {
                foreach (MonitorInfo m in Monitors.Enumerate())
                {
                    sb.Append("Monitor ").Append(m.Number).Append(": ");
                    if (!string.IsNullOrEmpty(m.FriendlyName)) sb.Append(m.FriendlyName).Append(", ");
                    sb.Append(m.Width).Append('x').Append(m.Height);
                    if (m.Primary) sb.Append(", main");
                    if (m.Rotation > 1) sb.Append(", rotated ").Append((m.Rotation - 1) * 90);
                    sb.AppendLine();
                }
            });
            sb.AppendLine();

            if (s != null)
            {
                sb.AppendLine("== Settings ==");
                sb.AppendLine("Language: " + L.Code);
                sb.AppendLine("Clip length: " + s.BufferSeconds + " s");
                sb.AppendLine("Hotkeys: clip " + Key(s.HotkeyMods, s.HotkeyKey) + ", record " + Key(s.RecordMods, s.RecordKey)
                              + ", pause " + Key(s.PauseMods, s.PauseKey) + ", window " + Key(s.ShowMods, s.ShowKey));
                sb.AppendLine("Monitor: " + (string.IsNullOrEmpty(s.MonitorDevice) ? "main" : "chosen one"));
                sb.AppendLine("Resolution: " + s.Resolution + "p, codec " + (s.IsHevc ? "HEVC" : "H.264") + ", capture " + s.Capture);
                // the device id is not shown: it identifies the device and says nothing useful
                sb.AppendLine("Microphone: " + (s.Mic == "" ? "Windows default" : s.Mic == AudioPipeWriter.MicNone ? "none" : "a chosen one"));
                sb.AppendLine("Folder: " + s.EffectiveSaveFolder + (string.IsNullOrWhiteSpace(s.SaveFolder) ? " (default)" : ""));
                sb.AppendLine("Temporary files: " + Recorder.TempRootFor(s.TempFolder) + (string.IsNullOrWhiteSpace(s.TempFolder) ? " (default)" : ""));
                sb.AppendLine("Autostart: " + OnOff(s.AutoStart) + ", sound: " + OnOff(s.Sound));
                sb.AppendLine();
            }

            if (r != null)
            {
                sb.AppendLine("== State ==");
                Section(sb, () =>
                {
                    sb.AppendLine("Capture: " + (r.IsRecording ? "working" : r.IsStarting ? "starting" : "not working"));
                    MonitorInfo m = r.Monitor;
                    if (m != null) sb.AppendLine("Recorded monitor: " + m.Number + " (" + m.Width + "x" + m.Height + ")");
                    sb.AppendLine("Recording (Alt+F9): " + (r.ManualRecording ? (r.ManualPaused ? "paused" : "on") + ", " + Recorder.FormatDuration((int)r.ManualElapsed.TotalSeconds) : "off"));
                    if (!string.IsNullOrEmpty(r.LastError)) sb.AppendLine("Error shown: " + r.LastError);
                    if (r.BlockedFolder != null) sb.AppendLine("Windows blocks the clips folder: " + r.BlockedFolder);
                    if (r.TempFallbackFor != null) sb.AppendLine("Temporary files folder not working, using " + r.TempRoot + ": " + r.TempProblem);
                    if (borderDenied) sb.AppendLine("Capture border: Windows did not allow removing it");
                });
                sb.AppendLine();
            }

            if (!string.IsNullOrEmpty(crash))
            {
                sb.AppendLine("== Last crash ==");
                sb.AppendLine(crash.Trim());
                sb.AppendLine();
            }

            AppendLog(sb, "app.log", Log.Dir != null ? Path.Combine(Log.Dir, "app.log") : null);
            AppendLog(sb, "ffmpeg.log", Log.FfmpegLog);
            return (scrub ?? Scrubber.ForThisPc()).Apply(sb.ToString());
        }

        /// <summary>The text that is saved, copied and sent: the user's words first (not scrubbed: he wrote them), then the report.</summary>
        public static string Compose(string description, string report)
        {
            var sb = new StringBuilder();
            sb.AppendLine("ShRePlay problem report, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture));
            sb.AppendLine();
            sb.AppendLine("== What happened ==");
            sb.AppendLine(string.IsNullOrWhiteSpace(description) ? "(not filled in)" : description.Trim());
            sb.AppendLine();
            sb.Append(report);
            return sb.ToString();
        }

        /// <summary>One short line about the PC for the e-mail itself, in case the full report is not pasted.</summary>
        public static string Summary(string report)
        {
            var parts = new List<string>();
            foreach (string line in report.Split('\n'))
            {
                string l = line.TrimEnd('\r');
                if (l.StartsWith("ShRePlay: ", StringComparison.Ordinal) || l.StartsWith("Windows: ", StringComparison.Ordinal)
                    || l.StartsWith("Graphics card", StringComparison.Ordinal) || l.StartsWith("Error shown: ", StringComparison.Ordinal))
                    parts.Add(l);
                if (l.StartsWith("== app.log", StringComparison.Ordinal)) break;
            }
            return string.Join("\r\n", parts.ToArray());
        }

        // ---------- e-mail ----------

        /// <summary>
        /// mailto: link with subject and body. A mailto: link cannot carry an attachment and long ones break, so the
        /// body is cut to fit MaxMailto; the full report goes through the clipboard or the saved file.
        /// </summary>
        public static string Mailto(string subject, string body)
        {
            string head = "mailto:" + Email + "?subject=" + Uri.EscapeDataString(subject) + "&body=";
            string text = (body ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n");
            string enc = Uri.EscapeDataString(text);
            if (head.Length + enc.Length <= MaxMailto) return head + enc;
            // the longest start of the text that fits (percent-encoded Cyrillic takes 6 characters per letter)
            string best = "";
            int lo = 0, hi = text.Length;
            while (lo <= hi)
            {
                int keep = (lo + hi) / 2;
                int cut = keep > 0 && char.IsHighSurrogate(text[keep - 1]) ? keep - 1 : keep;
                string e = Uri.EscapeDataString(text.Substring(0, cut).TrimEnd() + "…");
                if (head.Length + e.Length <= MaxMailto) { best = e; lo = keep + 1; }
                else hi = keep - 1;
            }
            return head + best;
        }

        // ---------- files ----------

        public static string ReportsDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShRePlay", "reports"); }
        }

        /// <summary>Saves the report and returns its path. Only the newest reports are kept.</summary>
        public static string Save(string text)
        {
            string dir = ReportsDir;
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "ShRePlay-report-" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture) + ".txt");
            File.WriteAllText(path, text, new UTF8Encoding(false));
            try
            {
                var old = new List<string>(Directory.GetFiles(dir, "ShRePlay-report-*.txt"));
                old.Sort(StringComparer.Ordinal);
                for (int i = 0; i < old.Count - KeepReports; i++) File.Delete(old[i]);
            }
            catch { }
            return path;
        }

        /// <summary>The last n lines of a log; the rotated .old file fills up a log that was just started.</summary>
        public static List<string> TailLines(string path, int n)
        {
            var result = new List<string>();
            if (path == null || n <= 0) return result;
            List<string> now = ReadLines(path);
            if (now.Count < n) result.AddRange(Last(ReadLines(path + ".old"), n - now.Count));
            result.AddRange(Last(now, n));
            return result;
        }

        static List<string> ReadLines(string path)
        {
            var lines = new List<string>();
            try
            {
                if (!File.Exists(path)) return lines;
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(fs, Encoding.UTF8))
                {
                    string l;
                    while ((l = reader.ReadLine()) != null) lines.Add(l);
                }
            }
            catch (Exception ex) { lines.Add("(could not read " + Path.GetFileName(path) + ": " + ex.Message + ")"); }
            return lines;
        }

        static IEnumerable<string> Last(List<string> lines, int n)
        {
            return lines.GetRange(Math.Max(0, lines.Count - n), Math.Min(n, lines.Count));
        }

        static void AppendLog(StringBuilder sb, string name, string path)
        {
            List<string> lines = TailLines(path, LogLines);
            sb.AppendLine("== " + name + " (last " + LogLines + " lines) ==");
            if (lines.Count == 0) sb.AppendLine("(empty)");
            foreach (string l in lines) sb.AppendLine(l);
            sb.AppendLine();
        }

        // ---------- system ----------

        static void Line(StringBuilder sb, string name, Func<string> value)
        {
            string v;
            try { v = value(); } catch (Exception ex) { v = "(" + ex.GetType().Name + ")"; }
            sb.AppendLine(name + ": " + (string.IsNullOrEmpty(v) ? "unknown" : v));
        }

        static void Section(StringBuilder sb, Action fill)
        {
            try { fill(); } catch (Exception ex) { sb.AppendLine("(" + ex.GetType().Name + ": " + ex.Message + ")"); }
        }

        static string Key(uint mods, uint key) { return key == 0 ? "none" : Settings.HotkeyFormat(mods, key); }
        static string OnOff(bool b) { return b ? "on" : "off"; }

        static string RegString(string key, string name)
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(key))
            {
                object v = k != null ? k.GetValue(name) : null;
                return v != null ? Convert.ToString(v, CultureInfo.InvariantCulture).Trim() : null;
            }
        }

        /// <summary>Windows 11 Professional 24H2, build 26100.2605. ProductName still says "Windows 10" on Windows 11.</summary>
        static string WindowsVersion()
        {
            const string nt = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            string build = RegString(nt, "CurrentBuild") ?? RegString(nt, "CurrentBuildNumber");
            int b;
            if (build == null || !int.TryParse(build, NumberStyles.Integer, CultureInfo.InvariantCulture, out b))
                return Environment.OSVersion.VersionString;
            string ubr = RegString(nt, "UBR");
            string edition = RegString(nt, "EditionID");
            string display = RegString(nt, "DisplayVersion") ?? RegString(nt, "ReleaseId");
            string s = (b >= 22000 ? "Windows 11" : "Windows 10") + (edition != null ? " " + edition : "") + (display != null ? " " + display : "");
            return s + ", build " + build + (ubr != null ? "." + ubr : "") + (Environment.Is64BitOperatingSystem ? ", 64-bit" : ", 32-bit");
        }

        static string NetVersion()
        {
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
            {
                object v = k != null ? k.GetValue("Release") : null;
                if (!(v is int)) return Environment.Version.ToString();
                int release = (int)v;
                string name = release >= 533320 ? "4.8.1" : release >= 528040 ? "4.8" : "older than 4.8";
                return name + " (release " + release + ")";
            }
        }
    }

    /// <summary>
    /// Removes what points to the person from the report: user folder paths, user name, computer name, microphone names.
    /// </summary>
    internal sealed class Scrubber
    {
        public const string ProfileMark = "%USERPROFILE%", UserMark = "<user>", ComputerMark = "<computer>", MicMark = "<microphone>";

        readonly List<string> profiles = new List<string>();
        readonly List<string> computers = new List<string>();
        readonly List<string> mics = new List<string>();
        readonly string user;

        // any user's folder, also short (8.3) names and forward slashes: C:\Users\MYKOLA~1, C:/Users/Mykola
        static readonly Regex AnyProfile = new Regex(@"[A-Za-z]:[\\/]+Users[\\/]+(?!Public\b|Default\b|All Users\b)[^\\/\r\n""<>|:*?]+?(?=[\\/""\r\],;=+]|$)",
                                                    RegexOptions.IgnoreCase | RegexOptions.Multiline);
        // audio: microphone "Headset (Mykola's AirPods)" 48000 Hz ... (the microphone may be unplugged by now)
        static readonly Regex MicInLog = new Regex(@"microphone ""[^""\r\n]*""", RegexOptions.IgnoreCase);

        public Scrubber(IEnumerable<string> profilePaths, string userName, IEnumerable<string> computerNames, IEnumerable<string> micNames)
        {
            foreach (string p in profilePaths ?? new string[0])
            {
                if (string.IsNullOrEmpty(p) || p.Length < 4) continue;
                string t = p.TrimEnd('\\', '/');
                Add(profiles, t);
                Add(profiles, t.Replace('\\', '/'));
            }
            profiles.Sort((a, b) => b.Length.CompareTo(a.Length));
            user = userName != null && userName.Trim().Length >= 3 ? userName.Trim() : null;
            foreach (string c in computerNames ?? new string[0])
                if (c != null && c.Trim().Length >= 3) Add(computers, c.Trim());
            computers.Sort((a, b) => b.Length.CompareTo(a.Length));
            foreach (string m in micNames ?? new string[0])
                if (m != null && m.Trim().Length >= 3) Add(mics, m.Trim());
            mics.Sort((a, b) => b.Length.CompareTo(a.Length));
        }

        static void Add(List<string> list, string s)
        {
            foreach (string x in list) if (string.Equals(x, s, StringComparison.OrdinalIgnoreCase)) return;
            list.Add(s);
        }

        public static Scrubber ForThisPc()
        {
            var profiles = new List<string>();
            var computers = new List<string>();
            var mics = new List<string>();
            try
            {
                profiles.Add(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
                profiles.Add(Environment.GetEnvironmentVariable("USERPROFILE"));
                computers.Add(Environment.MachineName);
                computers.Add(Environment.GetEnvironmentVariable("COMPUTERNAME"));
            }
            catch { }
            try
            {
                string defaultId;
                foreach (AudioDevices.Device d in AudioDevices.Microphones(out defaultId)) mics.Add(d.Name);
            }
            catch { }
            string user = null;
            try { user = Environment.UserName; } catch { }
            return new Scrubber(profiles, user, computers, mics);
        }

        public string Apply(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            // the known folder only where its name ends: C:\Users\Mykola2 is someone else (the next line catches it)
            foreach (string p in profiles)
                text = Regex.Replace(text, Regex.Escape(p) + @"(?=[\\/""'\r\n,;)\]]|$)", ProfileMark, RegexOptions.IgnoreCase | RegexOptions.Multiline);
            text = AnyProfile.Replace(text, ProfileMark);
            foreach (string m in mics) text = ReplaceText(text, m, MicMark);
            text = MicInLog.Replace(text, "microphone \"" + MicMark + "\"");
            foreach (string c in computers) text = ReplaceWord(text, c, ComputerMark);
            if (user != null) text = ReplaceWord(text, user, UserMark);
            return text;
        }

        static string ReplaceText(string text, string what, string with)
        {
            return Regex.Replace(text, Regex.Escape(what), with.Replace("$", "$$"), RegexOptions.IgnoreCase);
        }

        /// <summary>Whole words only, so a user called "Max" does not turn "MaxFps" into nonsense.</summary>
        static string ReplaceWord(string text, string what, string with)
        {
            return Regex.Replace(text, @"(?<![\p{L}\p{N}_])" + Regex.Escape(what) + @"(?![\p{L}\p{N}_])", with.Replace("$", "$$"), RegexOptions.IgnoreCase);
        }
    }

    /// <summary>
    /// Notices that the previous run ended in a crash, so the next start can offer a report. A crash of .NET code is
    /// written to crash.txt; any other end without a clean exit (native crash, hang) is looked up in the Windows
    /// event log, so a power cut or "End task" does not bother anyone.
    /// </summary>
    internal static class CrashGuard
    {
        static string pendingCrash;
        static DateTime? uncleanSinceUtc;

        static string Running { get { return Log.Dir != null ? Path.Combine(Log.Dir, "running.txt") : null; } }
        static string CrashFile { get { return Log.Dir != null ? Path.Combine(Log.Dir, "crash.txt") : null; } }

        /// <summary>Call once at start, after Log.Init.</summary>
        public static void Begin()
        {
            try
            {
                if (Log.Dir == null) return;
                if (File.Exists(CrashFile))
                {
                    pendingCrash = File.ReadAllText(CrashFile, Encoding.UTF8);
                    File.Delete(CrashFile);
                }
                else if (File.Exists(Running))
                {
                    long ticks;
                    string first = File.ReadAllText(Running).Split('\n')[0].Trim();
                    uncleanSinceUtc = long.TryParse(first, NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks)
                        ? new DateTime(ticks, DateTimeKind.Utc) : File.GetLastWriteTimeUtc(Running);
                    Log.Info("the previous run did not exit cleanly (started " + uncleanSinceUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + ")");
                }
                File.WriteAllText(Running, DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + "\n" + BugReport.Version + "\n");
            }
            catch (Exception ex) { Log.Error("crash guard", ex); }
        }

        /// <summary>Clean exit (also when Windows shuts down).</summary>
        public static void End()
        {
            try { if (Running != null && File.Exists(Running)) File.Delete(Running); } catch { }
        }

        /// <summary>From the unhandled exception handler: the process dies right after this.</summary>
        public static void RecordCrash(Exception ex)
        {
            try
            {
                if (CrashFile == null) return;
                File.WriteAllText(CrashFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                                  + " ShRePlay " + BugReport.Version + " crashed:\r\n" + (ex != null ? ex.ToString() : "unknown error") + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>What crashed last time, or null. May read the event log: call it off the UI thread.</summary>
        public static string FindPreviousCrash()
        {
            if (pendingCrash != null) return pendingCrash;
            if (uncleanSinceUtc == null) return null;
            try { return FromEventLog(uncleanSinceUtc.Value.ToLocalTime(), 3000); }
            catch (Exception ex) { Log.Error("event log", ex); return null; }
        }

        /// <summary>Application Error / .NET Runtime / Application Hang entries about ShRePlay.exe since the given time.</summary>
        static string FromEventLog(DateTime sinceLocal, int budgetMs)
        {
            var found = new List<string>();
            var clock = Stopwatch.StartNew();
            using (var log = new EventLog("Application"))
            {
                EventLogEntryCollection entries = log.Entries;
                int n = entries.Count;
                for (int i = n - 1; i >= 0 && n - i <= 5000 && clock.ElapsedMilliseconds < budgetMs; i--)
                {
                    EventLogEntry e;
                    try { e = entries[i]; } catch { continue; }
                    if (e.TimeGenerated < sinceLocal) break;
                    string src = e.Source;
                    if (src != "Application Error" && src != ".NET Runtime" && src != "Application Hang") continue;
                    string msg = e.Message;
                    if (msg == null || msg.IndexOf("ShRePlay.exe", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    found.Add(e.TimeGenerated.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " Windows event log, " + src
                              + " " + (e.InstanceId & 0xFFFF) + ":\r\n" + msg.Trim());
                    if (found.Count >= 3) break;
                }
            }
            if (found.Count == 0) return null;
            found.Reverse();
            return string.Join("\r\n\r\n", found.ToArray());
        }
    }
}
