using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ShRePlay
{
    internal enum ToastKind { Progress, Success, Error, Recording, Paused }

    /// <summary>
    /// Keeps the last N minutes on disk as 2-second MPEG-TS pieces written by ffmpeg
    /// (desktop duplication capture + NVENC), and turns them into an MP4 clip on demand.
    /// Every clip starts where the previous one ended, so repeated saves never overlap.
    /// </summary>
    internal sealed class Recorder : IDisposable
    {
        public const int SegmentSeconds = 2;

        /// <summary>
        /// Pieces in a clip of this length. A clip can only start at a piece (each begins with a key frame), so an odd
        /// length such as 2 min 15 s gets one second more, never less: 68 pieces = 2 min 16 s.
        /// </summary>
        internal static int ClipPieces(int seconds) { return (seconds + SegmentSeconds - 1) / SegmentSeconds; }
        const long MaxOriginAgeMicros = 20L * 3600 * 1000000;   // keep MPEG-TS timestamps far from their 26.5 h wrap

        string ffmpegPath;
        // <temporary files folder>\buffer. That folder also holds "saving" (clips being put together) and "failed".
        // Default %LOCALAPPDATA%\ShRePlay; the user can choose another drive (Settings.TempFolder).
        volatile string bufferDir;
        string tempFallbackFor;         // chosen temporary files folder that did not work: the default one is used meanwhile
        string tempProblem;             // why, in words for the user
        bool tidiedStaging;
        readonly object sync = new object();
        readonly SemaphoreSlim saveLock = new SemaphoreSlim(1, 1);

        Settings cfg;
        MonitorInfo mon;
        bool scaling;
        bool useDda;                    // fallback capture method
        int outWidth, outHeight;        // size of the recorded picture, fixed from Start() to the next Start()
        System.Drawing.Size startedSize;   // size of the recorded monitor at Start()
        int lastSeenSegment = -1;
        DateTime lastSegmentChangeUtc;
        long originMicros;
        Process ff;
        AudioPipeWriter audio;
        DateTime ffStartUtc;
        string lastFfLine = "";
        readonly List<string> ffRecent = new List<string>();     // this session's ffmpeg messages, for a readable error
        volatile string lastProgress = "";
        int ffLines;
        string sessionFirstSegment;

        // manual recording (start/stop hotkey): finished pieces are hard-linked into a rec_* folder as they appear,
        // so the rolling buffer can keep deleting its copies; a crash leaves the folder behind for recovery.
        readonly SemaphoreSlim recLock = new SemaphoreSlim(1, 1);
        bool recActive;
        int recStartIndex, recLinkedUpTo;
        string recDir, recFolderName;
        DateTime recStartedLocal, recStartedUtc;
        // pause: the recording is cut exactly at the moment pause was pressed (recPauseTicks, inside piece
        // recPausePiece or the next one, which are kept up to recIncludeUpTo) and continues from the keyframe
        // 1–3 s before resume was pressed. Each pause is written to info.txt, so a crash keeps the cuts too.
        bool recPaused;
        int recIncludeUpTo, recPausePiece;
        long recPauseTicks;
        DateTime recPausedAtUtc;
        TimeSpan recPausedTotal;
        /// <summary>Current moment as MPEG-TS PTS of the buffer pieces (replaceable in tests).</summary>
        internal Func<long> NowTicks;
        // health: sessions in a row that stopped without finishing a single piece
        int stalledSessions;
        bool warnedDead, healthError;
        int pipeCounter;
        int lastSavedIndex = -1;
        int generation;                 // bumps whenever the buffer is cleared (new numbering)
        bool running;
        int fastFailures;
        DateTime nextRestartUtc;
        Timer maintenance;
        // "Keep the buffer in RAM": the pieces live here instead of in bufferDir (which still holds the rec_* folders)
        volatile MemoryBuffer memory;
        Thread pump;                    // reads ffmpeg's output into memory
        string ramProblem;              // RAM was chosen but the buffer is on the disk for now: why, in words for the user
        // "Pause when idle": no input, gamepad or sound for the chosen time and no recording going: ffmpeg is stopped and
        // the buffer emptied (what it held was an unused screen) until anything happens again
        volatile bool idlePaused;
        DateTime idlePausedUtc, idleResumedUtc = DateTime.MinValue;
        /// <summary>How long nobody has used the computer (IdleWatch); null = never idle.</summary>
        internal Func<long> IdleMilliseconds;

        public event Action<ToastKind, string, string> Notify;   // kind, title, details
        public event Action StateChanged;

        public string LastError { get; private set; }

        public const string CaptureExe = "ShRePlayCapture.exe";
        /// <summary>A plain ffmpeg.exe next to the app, tried if the capture exe cannot be started.</summary>
        internal string FallbackPath;
        internal bool PickNvidia;        // two graphics cards: capture on the NVIDIA one, whatever Windows would choose (BuildArgs)

        public Recorder(string ffmpegPath)
        {
            this.ffmpegPath = ffmpegPath;
            bufferDir = Path.Combine(DefaultTempRoot, "buffer");
            try
            {
                if (Directory.Exists(StagingDir))
                    foreach (string f in Directory.GetFiles(StagingDir)) try { File.Delete(f); } catch { }   // interrupted saves
            }
            catch { }
            NowTicks = () => { lock (sync) return TsCut.TicksAt(Native.NowMicros(), originMicros); };
        }

        public MonitorInfo Monitor { get { lock (sync) return mon; } }

        internal enum DisplayChange { Same, Follow, Restart }

        /// <summary>
        /// What a change of the display settings means for the capture. Follow: the same screen only got another
        /// resolution or position and Windows Graphics Capture goes on (its picture keeps the size it started with,
        /// a different source size is stretched to it), so the buffer and a recording stay. That covers a game
        /// switching the monitor to its own resolution (CS2 "Fullscreen" 4:3) and back, and another monitor moving
        /// this one. Restart: another screen, turned, unplugged, desktop duplication (it cannot follow a new size),
        /// or a new desktop resolution with no fullscreen program in front (the user changed it: record the new size).
        /// </summary>
        internal static DisplayChange Classify(MonitorInfo was, MonitorInfo now, System.Drawing.Size startedSize, bool dda,
                                               bool fullscreenInFront)
        {
            if (was == null || now == null || now.DeviceName != was.DeviceName || now.DxgiIndex != was.DxgiIndex)
                return DisplayChange.Restart;
            if (now.Bounds == was.Bounds) return DisplayChange.Same;
            if (dda || now.Handle != was.Handle || now.Rotation != was.Rotation
                || !string.Equals(now.DevicePath, was.DevicePath, StringComparison.OrdinalIgnoreCase))
                return DisplayChange.Restart;
            if (now.Bounds.Size == was.Bounds.Size || now.Bounds.Size == startedSize) return DisplayChange.Follow;   // moved, or back
            return fullscreenInFront ? DisplayChange.Follow : DisplayChange.Restart;
        }

        /// <summary>
        /// The display settings changed (called once they settle). True: capture goes on (nothing changed for it, or
        /// it follows the new resolution of the same screen, see <see cref="Classify"/>). False: call Start().
        /// </summary>
        public bool FollowDisplayChange(MonitorInfo now, bool fullscreenInFront)
        {
            lock (sync)
            {
                DisplayChange change = Classify(mon, now, startedSize, useDda, fullscreenInFront);
                if (change == DisplayChange.Restart) return false;
                if (change == DisplayChange.Follow)
                {
                    Log.Info("recorded monitor is now " + now.Width + "×" + now.Height + " at " + now.Bounds.X + "," + now.Bounds.Y
                             + (fullscreenInFront ? " (a fullscreen program in front)" : "")
                             + ": capture goes on at " + outWidth + "×" + outHeight + ", buffer kept");
                    mon = now;
                }
                return true;
            }
        }

        /// <summary>ffmpeg runs and captures through Windows Graphics Capture (not the desktop duplication fallback).</summary>
        public bool CapturesWithWgc { get { lock (sync) return ff != null && !HasExited(ff) && !useDda; } }

        /// <summary>ffmpeg is running and keeps writing video (a new 2-second piece appeared within the last seconds).</summary>
        public bool IsRecording
        {
            get
            {
                lock (sync) return Healthy();
            }
        }

        bool Healthy()
        {
            return ff != null && !HasExited(ff) && SessionHasVideo()
                   && (DateTime.UtcNow - lastSegmentChangeUtc).TotalSeconds < 6.5;
        }

        /// <summary>ffmpeg was started (or is being restarted) but video is not coming yet.</summary>
        public bool IsStarting
        {
            get
            {
                lock (sync)
                    return running && !idlePaused && fastFailures < 3 && stalledSessions < 2 && !Healthy();
            }
        }

        // Old pieces get deleted as the buffer rolls over, so look at the newest one, not the session's first.
        bool SessionHasVideo()
        {
            return sessionFirstSegment != null && NewestSegmentIndex() >= SessionStart();
        }

        public string Describe()
        {
            lock (sync)
            {
                if (mon == null || cfg == null) return "";
                return L.F("describe", mon.Number, outHeight, cfg.IsHevc ? "HEVC" : "H.264") + (memory != null ? " · " + L.T("ram.short") : "");
            }
        }

        // ---------- lifecycle ----------

        public void Start(Settings settings)
        {
            lock (sync)
            {
                StopProcess();
                string justClosed = null;
                if (recActive)
                {
                    // capture settings change while recording: close the recording with what we have
                    LinkRecording(true);
                    recActive = false;
                    recPaused = false;
                    justClosed = recDir;
                    RaiseState();
                }
                cfg = settings.Clone();
                List<MonitorInfo> monitors = Monitors.Enumerate();
                mon = Monitors.Pick(monitors, cfg.MonitorDevice);
                if (mon != null)
                {
                    useDda = cfg.Capture == "dda";
                    scaling = !useDda && mon.Height > cfg.Resolution;
                    outHeight = scaling ? cfg.Resolution : mon.Height;
                    outWidth = scaling ? ScaledWidth(mon.Width, mon.Height, outHeight) : mon.Width;
                    startedSize = mon.Bounds.Size;
                }
                idlePaused = false;
                string oldRoot = TempRoot;
                bool inMemory = UseMemory(mon != null ? outHeight : cfg.Resolution);
                bufferDir = Path.Combine(PickTempRoot(cfg, mon != null ? outHeight : cfg.Resolution, inMemory), "buffer");
                TidyTempFolders(oldRoot, settings, justClosed);
                if (mon == null)
                {
                    LastError = L.T("err.nomonitor");
                    running = false;
                    RaiseState();
                    return;
                }
                try { Directory.CreateDirectory(bufferDir); }
                catch (Exception ex)
                {
                    if (SamePath(TempRoot, DefaultTempRoot)) throw;
                    UseDefaultTemp(cfg.TempFolder, L.F("temp.err.write", cfg.TempFolder, Shorten(ex.Message)));   // gone in between
                    bufferDir = Path.Combine(DefaultTempRoot, "buffer");
                    Directory.CreateDirectory(bufferDir);
                }
                ClearBuffer();
                if (inMemory && memory == null) memory = new MemoryBuffer();
                else if (!inMemory && memory != null) { memory.ReleaseMemory(); memory = null; }
                originMicros = Native.NowMicros();
                lastSavedIndex = -1;
                generation++;
                fastFailures = 0;
                LastError = null;
                running = true;
                Log.Info("recording " + mon.Label + " (output " + mon.DxgiIndex + ", hmonitor " + mon.Handle + ", rotation " + mon.Rotation
                         + ") at " + outHeight + "p " + cfg.Codec + (useDda ? " via ddagrab" : " via gfxcapture")
                         + (memory != null ? ", buffer in memory" : ""));
                LaunchProcess();
                if (maintenance == null) maintenance = new Timer(Maintain, null, 2000, 2000);
            }
            RaiseState();
        }

        /// <summary>Apply new settings; restarts capture only when capture parameters changed.</summary>
        public void Update(Settings settings)
        {
            bool restart;
            lock (sync)
            {
                restart = cfg == null || !running
                          || cfg.Codec != settings.Codec
                          || cfg.Capture != settings.Capture
                          || cfg.Resolution != settings.Resolution
                          || !string.Equals(cfg.MonitorDevice, settings.MonitorDevice, StringComparison.OrdinalIgnoreCase)
                          || !SamePath(TempRootFor(cfg.TempFolder), TempRootFor(settings.TempFolder))
                          || cfg.RamBuffer != settings.RamBuffer
                          || tempFallbackFor != null          // "Save" tries the chosen temporary files folder again
                          || (ramProblem != null && settings.RamBuffer);     // ... and the buffer in memory
                if (restart) { tempFallbackFor = null; ramProblem = null; }
                if (!restart)
                {
                    cfg = settings.Clone();
                    if (audio != null) audio.SetMic(cfg.Mic);     // microphone switches without a restart
                }
            }
            if (restart) Start(settings);
            else
            {
                if (settings.IdlePauseMinutes == 0) ActivitySeen("pause when idle turned off");
                RaiseState();
            }
        }

        public void Dispose() { Dispose(true); }

        /// <param name="finishRecording">Save an active recording now (normal exit). On Windows shutdown there is no
        /// time for that: the pieces stay on disk and are turned into a file on the next start.</param>
        public void Dispose(bool finishRecording)
        {
            string dir = null, folderName = null, saveRoot = null;
            DateTime started = DateTime.Now;
            bool hevc = false;
            lock (sync)
            {
                running = false;
                if (maintenance != null) { maintenance.Dispose(); maintenance = null; }
                StopProcess();
                if (recActive)
                {
                    LinkRecording(true);
                    recActive = false;
                    recPaused = false;
                    if (finishRecording && cfg != null)
                    {
                        dir = recDir; folderName = recFolderName; started = recStartedLocal;
                        saveRoot = cfg.EffectiveSaveFolder; hevc = cfg.IsHevc;
                    }
                }
            }
            if (dir != null) FinalizeRecording(dir, folderName, started, saveRoot, hevc, false);
            saveLock.Wait(5000);
            ClearBuffer();
        }

        void LaunchProcess()
        {
            int startNumber = NextSegmentNumber();
            sessionFirstSegment = Path.Combine(bufferDir, "seg_" + startNumber.ToString("D8", CultureInfo.InvariantCulture) + ".ts");
            long launch = Native.NowMicros();
            string pipeName = "ShRePlay_" + Process.GetCurrentProcess().Id + "_" + (++pipeCounter);

            audio = new AudioPipeWriter(pipeName, launch, cfg.Mic, MicProblem);
            audio.Start();

            MemoryBuffer mem = memory;
            string args = BuildArgs(useDda, mon.DxgiIndex, mon.Handle, outWidth, outHeight,
                                    cfg.IsHevc, originMicros, launch, pipeName, startNumber, Path.Combine(bufferDir, "seg_%08d.ts"), mem != null, PickNvidia);
            Log.Write(Log.FfmpegLog, "START ffmpeg " + args);

            var psi = new ProcessStartInfo(ffmpegPath, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                RedirectStandardOutput = mem != null,      // the buffer in memory: one MPEG-TS stream, cut into pieces here
                WorkingDirectory = bufferDir,
                StandardErrorEncoding = Encoding.UTF8,
            };
            var p = new Process { StartInfo = psi };
            ffLines = 0;
            lastProgress = "";
            lock (ffRecent) ffRecent.Clear();
            p.ErrorDataReceived += (s, e) =>
            {
                if (string.IsNullOrEmpty(e.Data)) return;
                // "-stats" progress (frame=… fps=… time=… dup=… drop=…) every 2 s: kept for diagnostics, not logged
                if (e.Data.StartsWith("frame=", StringComparison.Ordinal) || e.Data.StartsWith("size=", StringComparison.Ordinal))
                {
                    lastProgress = e.Data.Trim();
                    return;
                }
                lastFfLine = e.Data;
                lock (ffRecent)
                {
                    ffRecent.Add(e.Data);
                    if (ffRecent.Count > 40) ffRecent.RemoveAt(0);
                }
                int n = Interlocked.Increment(ref ffLines);
                if (n < 500) Log.Write(Log.FfmpegLog, e.Data);
                else if (n == 500) Log.Write(Log.FfmpegLog, "(further ffmpeg output not logged)");
            };
            try
            {
                p.Start();
            }
            catch (Exception ex)
            {
                Log.Error("ffmpeg start", ex);
                if (FallbackPath != null && File.Exists(FallbackPath) && !string.Equals(FallbackPath, ffmpegPath, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Info("using " + FallbackPath + " instead");
                    ffmpegPath = FallbackPath;
                    FallbackPath = null;
                }
                LastError = L.F("err.ffstart", ex.Message);
                audio.Dispose(); audio = null;
                p.Dispose();
                nextRestartUtc = DateTime.UtcNow.AddSeconds(15);
                return;
            }
            Native.KillWithApp(p);
            try { p.PriorityClass = ProcessPriorityClass.AboveNormal; } catch { }
            p.BeginErrorReadLine();
            if (mem != null)
            {
                Stream output = p.StandardOutput.BaseStream;
                pump = new Thread(() => mem.Pump(output, startNumber)) { IsBackground = true, Name = "ShRePlay memory buffer", Priority = ThreadPriority.AboveNormal };
                pump.Start();
            }
            ff = p;
            ffStartUtc = DateTime.UtcNow;
            lastSeenSegment = startNumber - 1;
            lastSegmentChangeUtc = ffStartUtc;
        }

        void StopProcess()
        {
            if (ff != null)
            {
                try
                {
                    if (!HasExited(ff))
                    {
                        ff.StandardInput.Write("q");
                        ff.StandardInput.Flush();
                        if (!ff.WaitForExit(4000)) { ff.Kill(); ff.WaitForExit(2000); }
                    }
                }
                catch (Exception ex) { Log.Error("ffmpeg stop", ex); try { ff.Kill(); } catch { } }
                // the buffer in memory: ffmpeg has ended, so its output ends too; take in the rest before going on
                if (pump != null && !pump.Join(3000)) Log.Info("memory buffer: ffmpeg's output did not end in time");
                pump = null;
                try { ff.Dispose(); } catch { }
                ff = null;
            }
            if (audio != null) { audio.Dispose(); audio = null; }
        }

        /// <summary>What went wrong, in words a player understands where we know the cause.</summary>
        string ExplainFailure()
        {
            string[] lines;
            lock (ffRecent) lines = ffRecent.ToArray();
            string known = ExplainFfmpeg(lines);
            return known ?? L.F("err.failing", Shorten(lastFfLine));
        }

        internal static string ExplainFfmpeg(IEnumerable<string> lines)
        {
            foreach (string l in lines)
            {
                if (l.Contains("required nvenc API version") || l.Contains("minimum required Nvidia driver")) return L.T("ff.driver");
                if (l.Contains("no encode device") || l.Contains("OpenEncodeSessionEx failed")) return L.T("ff.otherGpu");
                if (l.Contains("Cannot load nvcuda") || l.Contains("Cannot load nvEncodeAPI") || l.Contains("No capable devices found")
                    || l.Contains("No NVENC capable devices")
                    || l.Contains("Failed to find d3d11va adapter")) return L.T("ff.noNvidia");   // PickNvidia: the card is gone
            }
            return null;
        }

        /// <summary>This ffmpeg session finished at least one piece (real video came through).</summary>
        bool SessionProducedVideo()
        {
            return sessionFirstSegment != null && NewestSegmentIndex() > SessionStart();
        }

        /// <summary>
        /// Called (under lock, ffmpeg stopped) when a session stalled or exited. A session that never finished a
        /// piece after a plain restart gets a full restart instead, like when settings change: new timeline, new buffer
        /// (an active recording is saved first). If that does not help either, the user is told. Returns true if a full
        /// restart was done.
        /// </summary>
        bool StalledSession(bool produced)
        {
            if (produced) { stalledSessions = 0; return false; }
            stalledSessions++;
            if (stalledSessions >= 2)
            {
                LastError = L.T("err.ffdead");
                healthError = true;
                if (!warnedDead)
                {
                    warnedDead = true;
                    RaiseNotify(ToastKind.Error, L.T("toast.ffdead"), L.T("toast.ffdead.d"));
                }
            }
            if (stalledSessions >= 3)
            {
                // full restarts did not help either: keep trying, but calmly
                Log.Info("capture still produces no video (" + stalledSessions + "x), next try in 30 s");
                nextRestartUtc = DateTime.UtcNow.AddSeconds(30);
                return true;
            }
            Log.Info("capture produced no video after a restart (" + stalledSessions + "x): full restart");
            Settings c = cfg;
            int stalled = stalledSessions;
            bool warned = warnedDead, health = healthError;
            string err = LastError;
            Start(c);                     // re-entrant: we hold the lock on this thread
            stalledSessions = stalled;
            warnedDead = warned;
            healthError = health;
            if (health) LastError = err;
            return true;
        }

        static bool HasExited(Process p)
        {
            try { return p.HasExited; } catch { return true; }
        }

        void Maintain(object state)
        {
            bool changed = false;
            lock (sync)
            {
                if (!running || idlePaused) return;
                // nobody at the computer: ffmpeg is stopped (ff == null), nothing below applies until it runs again
                if (PauseIfIdle()) changed = true;
                else if (MemoryFailed()) return;      // went on with the buffer on the disk (a full restart)
                else if (ff != null && HasExited(ff))
                {
                    double up = (DateTime.UtcNow - ffStartUtc).TotalSeconds;
                    int code = -1;
                    try { code = ff.ExitCode; } catch { }
                    bool produced = SessionProducedVideo();
                    Log.Info(string.Format("ffmpeg exited (code {0}) after {1:F1} s: {2} [{3}]", code, up, lastFfLine, lastProgress));
                    StopProcess();
                    if (TempFolderFailed()) return;
                    fastFailures = up < 6 ? fastFailures + 1 : 0;
                    if (up >= 6)
                    {
                        if (produced)
                        {
                            // ran fine, then closed (crash, or someone ended ffmpeg.exe): say so and start it again
                            LastError = L.T("err.ffclosed");
                            healthError = true;
                            RaiseNotify(ToastKind.Error, L.T("toast.ffclosed"), L.T("toast.ffclosed.d"));
                        }
                        if (StalledSession(produced)) return;
                    }
                    string[] recent;
                    lock (ffRecent) recent = ffRecent.ToArray();
                    // desktop duplication only helps when screen capture is what fails, not the encoder or driver
                    if (fastFailures == 2 && !useDda && cfg.Capture == "auto" && ExplainFfmpeg(recent) == null)
                    {
                        // Windows Graphics Capture does not start here: use desktop duplication at native size instead.
                        Log.Info("gfxcapture failed, falling back to ddagrab at native " + mon.Height + "p");
                        bool wasScaling = scaling;
                        useDda = true;
                        scaling = false;
                        outHeight = mon.Height;
                        outWidth = mon.Width;
                        startedSize = mon.Bounds.Size;
                        ClearBuffer();
                        lastSavedIndex = -1;
                        generation++;
                        fastFailures = 0;
                        if (wasScaling) RaiseNotify(ToastKind.Error, L.F("toast.scale", cfg.Resolution), L.F("toast.scale.d", mon.Height));
                    }
                    if (fastFailures >= 3)
                    {
                        LastError = ExplainFailure();
                        if (fastFailures == 3)
                            RaiseNotify(ToastKind.Error, L.T("toast.stopped"), L.T("toast.stopped.d"));
                    }
                    nextRestartUtc = DateTime.UtcNow.AddSeconds(fastFailures >= 3 ? 15 : 1);
                    changed = true;
                }
                if (!idlePaused && ff == null && DateTime.UtcNow >= nextRestartUtc)
                {
                    if (TempFolderFailed()) return;
                    if (!recActive && Native.NowMicros() - originMicros > MaxOriginAgeMicros && saveLock.Wait(0))
                    {
                        try { ClearBuffer(); originMicros = Native.NowMicros(); lastSavedIndex = -1; generation++; }
                        finally { saveLock.Release(); }
                    }
                    LaunchProcess();
                    if (ff != null && fastFailures == 0 && !healthError) LastError = null;
                    changed = true;
                }
                else if (ff != null && !recActive && Native.NowMicros() - originMicros > MaxOriginAgeMicros && saveLock.Wait(0))
                {
                    // Running for 20+ hours: start a fresh timeline (loses the current buffer once).
                    try
                    {
                        StopProcess();
                        ClearBuffer();
                        originMicros = Native.NowMicros();
                        lastSavedIndex = -1;
                        generation++;
                        LaunchProcess();
                    }
                    finally { saveLock.Release(); }
                    changed = true;
                }
                if (ff != null && !HasExited(ff) && (DateTime.UtcNow - ffStartUtc).TotalSeconds > 10 && fastFailures > 0)
                {
                    fastFailures = 0;
                    LastError = null;
                    changed = true;
                }

                if (recActive) LinkRecording(false);

                if (ff != null && (stalledSessions > 0 || healthError) && SessionProducedVideo())
                {
                    // video is flowing again
                    if (stalledSessions > 0) Log.Info("capture works again");
                    stalledSessions = 0;
                    warnedDead = false;
                    if (healthError) LastError = null;
                    healthError = false;
                    changed = true;
                }

                // Watchdog: video must keep producing a new 2-second piece. If the capture died but ffmpeg keeps
                // running (e.g. a fullscreen game switched modes), restart it and keep the buffer.
                if (ff != null && !HasExited(ff))
                {
                    int newest = NewestSegmentIndex();
                    if (newest != lastSeenSegment) { lastSeenSegment = newest; lastSegmentChangeUtc = DateTime.UtcNow; }
                    else if ((DateTime.UtcNow - lastSegmentChangeUtc).TotalSeconds > (newest < 0 || newest < SessionStart() ? 15 : 8))
                    {
                        bool produced = SessionProducedVideo();
                        Log.Info("no new video for a while (last line: " + lastFfLine + " [" + lastProgress + "]), restarting capture");
                        StopProcess();
                        if (TempFolderFailed()) return;
                        if (StalledSession(produced)) return;
                        nextRestartUtc = DateTime.UtcNow;
                        LaunchProcess();
                        changed = true;
                    }
                }
            }

            if (!idlePaused && saveLock.Wait(0))
            {
                try { DeleteOldSegments(); }
                finally { saveLock.Release(); }
            }
            if (changed) RaiseState();
        }

        // ---------- pause when idle ----------

        /// <summary>The buffer is paused because nobody is at the computer.</summary>
        public bool IdlePaused { get { return idlePaused; } }

        /// <summary>
        /// Under lock: nobody has been at the computer for the chosen time and no recording is going: stop ffmpeg and
        /// empty the buffer (in memory, its memory goes back to Windows). Not in the first 15 s after it ran again: the
        /// key or click that woke it may not have reached IdleWatch yet.
        /// </summary>
        bool PauseIfIdle()
        {
            if (cfg == null || cfg.IdlePauseMinutes <= 0 || recActive || IdleMilliseconds == null) return false;
            if ((DateTime.UtcNow - idleResumedUtc).TotalSeconds < 15) return false;
            long idle = IdleMilliseconds();
            if (idle < cfg.IdlePauseMinutes * 60000L) return false;
            long held = memory != null ? memory.Bytes : 0;
            StopProcess();
            ClearBuffer();
            if (memory != null) memory.ReleaseMemory();
            idlePaused = true;
            idlePausedUtc = DateTime.UtcNow;
            lastSavedIndex = -1;
            generation++;
            fastFailures = 0;
            stalledSessions = 0;
            warnedDead = false;
            healthError = false;
            LastError = null;
            Log.Info(string.Format(CultureInfo.InvariantCulture, "nothing happened for {0} min (no input, gamepad or sound): buffer paused{1}",
                                   idle / 60000, held > 0 ? ", " + held / 1000000 + " MB of memory given back" : ""));
            return true;
        }

        /// <summary>
        /// Something happened at the computer (IdleWatch, or a ShRePlay action): if the buffer is paused for being idle,
        /// it starts again (a full start: the monitor and folders are looked at again, the buffer starts empty).
        /// </summary>
        public void ActivitySeen(string what)
        {
            if (!idlePaused) return;
            lock (sync)
            {
                if (!idlePaused) return;
                idlePaused = false;
                idleResumedUtc = DateTime.UtcNow;
                Log.Info("activity (" + what + ") after " + FormatDuration((int)(DateTime.UtcNow - idlePausedUtc).TotalSeconds) + " of pause: buffer runs again");
                if (running && cfg != null) Start(cfg);     // re-entrant: we hold the lock on this thread
            }
            RaiseState();
        }

        /// <summary>Paused for being idle, or started again from that within the last seconds (the buffer is still short).</summary>
        bool JustWokeOrIdle(int seconds)
        {
            return idlePaused || (DateTime.UtcNow - idleResumedUtc).TotalSeconds < seconds;
        }

        // ---------- buffer in memory ----------

        /// <summary>The buffer is in memory now.</summary>
        public bool InMemory { get { return memory != null; } }

        /// <summary>Memory the buffer takes now (0 on the disk).</summary>
        public long MemoryBytes { get { MemoryBuffer m = memory; return m != null ? m.Bytes : 0; } }

        /// <summary>RAM was chosen but the buffer is on the disk for now (not enough memory): why, or null.</summary>
        public string RamProblem { get { lock (sync) return ramProblem; } }

        /// <summary>Under lock, at a start: whether this start keeps the buffer in memory.</summary>
        bool UseMemory(int height)
        {
            if (!cfg.RamBuffer) { ramProblem = null; return false; }
            if (ramProblem != null) return false;       // tried again on "Save" or the next start
            MemoryBuffer.MemoryStatus? m = MemoryBuffer.Probe();
            long need = BufferBytes(cfg.IsHevc, height, cfg.BufferSeconds);
            long have = m.HasValue ? m.Value.Available + (memory != null ? memory.Bytes : 0) : long.MaxValue;
            if (have - need >= MemoryBuffer.LowMemoryBytes) return true;
            UseDisk(L.F("ram.err.need", L.MemoryGigabytes(need), L.MemoryGigabytes(have)));
            return false;
        }

        void UseDisk(string why)
        {
            ramProblem = why;
            Log.Info("buffer goes to the disk instead of memory: " + why);
            RaiseNotify(ToastKind.Error, L.T("ram.fallback"), why);
        }

        /// <summary>
        /// Under lock: the buffer is in memory and memory ran out (or Windows is short of it): go on with the buffer on the
        /// disk, a full restart; an active recording is saved with what it has. Returns true if it did that.
        /// </summary>
        bool MemoryFailed()
        {
            MemoryBuffer m = memory;
            if (m == null || cfg == null) return false;
            string why = null;
            if (m.Failure != null) why = L.T("ram.err.alloc");
            else
            {
                MemoryBuffer.MemoryStatus? st = MemoryBuffer.Probe();
                if (st.HasValue && (st.Value.Available < MemoryBuffer.LowMemoryBytes || st.Value.CommitLeft < MemoryBuffer.LowMemoryBytes))
                {
                    Log.Info(string.Format(CultureInfo.InvariantCulture, "memory is short: {0} MB available, {1} MB left to commit, buffer {2} MB",
                                           st.Value.Available / 1000000, st.Value.CommitLeft / 1000000, m.Bytes / 1000000));
                    why = L.F("ram.err.low", L.MemoryGigabytes(Math.Min(st.Value.Available, st.Value.CommitLeft)));
                }
            }
            if (why == null) return false;
            UseDisk(why);
            Start(cfg);                   // re-entrant: we hold the lock on this thread
            return true;
        }

        // ---------- clips ----------

        public Task SaveClipAsync()
        {
            return Task.Run(() => SaveClip());
        }

        void SaveClip()
        {
            DateTime pressed = DateTime.Now;
            Settings c;
            MonitorInfo m;
            int startGen;
            lock (sync)
            {
                if (!running || cfg == null || mon == null)
                {
                    RaiseNotify(ToastKind.Error, L.T("toast.notrec"), LastError ?? L.T("toast.notrec.d"));
                    return;
                }
                c = cfg;
                m = mon;
                startGen = generation;
            }

            if (idlePaused)
            {
                // nobody was at the computer, so the buffer was empty anyway: it starts again now
                ActivitySeen("clip hotkey");
                RaiseNotify(ToastKind.Progress, L.T("toast.idle"), L.T("toast.idle.d"));
                return;
            }
            if (!IsRecording && ListSegments().Count == 0)
            {
                if (JustWokeOrIdle(20)) RaiseNotify(ToastKind.Progress, L.T("toast.idle"), L.T("toast.idle.d"));
                else RaiseNotify(ToastKind.Error, L.T("toast.notrec"), LastError ?? L.T("status.starting").TrimStart('●', ' '));
                return;
            }

            string folderName = GameDetector.FolderFor(m.Bounds);
            RaiseNotify(ToastKind.Progress, L.T("toast.saving"), folderName);

            saveLock.Wait();
            try
            {
                List<Segment> segs = ListSegments();
                if (segs.Count == 0)
                {
                    if (JustWokeOrIdle(20)) RaiseNotify(ToastKind.Progress, L.T("toast.idle"), L.T("toast.idle.d"));
                    else RaiseNotify(ToastKind.Error, L.T("toast.early"), L.T("toast.early.d"));
                    return;
                }
                int last = segs[segs.Count - 1].Index;

                // The newest piece is still being written: wait until ffmpeg starts the next one (≤ 2 s).
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 6000)
                {
                    if (!IsRecording) break;
                    List<Segment> now = ListSegments();
                    if (now.Count > 0 && now[now.Count - 1].Index > last) break;
                    Thread.Sleep(100);
                }

                int gen, saved;
                lock (sync) { gen = generation; saved = lastSavedIndex; }
                if (gen != startGen)
                {
                    RaiseNotify(ToastKind.Error, L.T("toast.restarted"), L.T("toast.restarted.d"));
                    return;
                }
                segs = ListSegments();
                List<Segment> pick = PickSegments(segs, last, ClipPieces(c.BufferSeconds), saved);
                if (pick.Count == 0)
                {
                    RaiseNotify(ToastKind.Error, L.T("toast.nothing"), L.T("toast.nothing.d"));
                    return;
                }

                bool backup;
                string file = SaveVideo(pick, c.EffectiveSaveFolder, folderName,
                                        pressed.ToString("dd.MM.yyyy - HH.mm.ss", CultureInfo.InvariantCulture), c.IsHevc, false, null, out backup);
                int newest = pick[pick.Count - 1].Index;
                lock (sync) { if (generation == gen) lastSavedIndex = newest; }

                int seconds = pick.Count * SegmentSeconds;
                Log.Info(string.Format("saved {0} ({1} s, pieces {2}..{3})", file, seconds, pick[0].Index, newest));
                // the plaque says the length that was chosen (2:15), not the extra second of the last piece (2:16);
                // a shorter clip (right after start, or right after the previous clip) still shows its real length
                int shown = Math.Min(seconds, c.BufferSeconds);
                if (backup) RaiseNotify(ToastKind.Error, L.T("save.blocked"), L.T("save.blocked.d"));
                else RaiseNotify(ToastKind.Success, L.T("toast.saved"), FormatDuration(shown) + " · " + folderName);
            }
            catch (Exception ex)
            {
                Log.Error("save clip", ex);
                RaiseNotify(ToastKind.Error, L.T("toast.failed"), Shorten(ex.Message));
            }
            finally { saveLock.Release(); }
        }

        /// <summary>
        /// Pieces for a clip: the newest <paramref name="count"/> pieces up to <paramref name="last"/>,
        /// but never anything that already went into the previous clip.
        /// </summary>
        internal static List<Segment> PickSegments(List<Segment> segs, int last, int count, int lastSaved)
        {
            int from = Math.Max(last - count + 1, lastSaved + 1);
            return segs.Where(s => s.Index >= from && s.Index <= last).OrderBy(s => s.Index).ToList();
        }

        /// <summary>Pieces are numbered without holes unless some were skipped (pause).</summary>
        internal static bool HasGaps(List<Segment> sortedPieces)
        {
            for (int i = 1; i < sortedPieces.Count; i++)
                if (sortedPieces[i].Index != sortedPieces[i - 1].Index + 1) return true;
            return false;
        }

        /// <summary>The save folder Windows does not let us write to (controlled folder access), or null.</summary>
        public string BlockedFolder { get; private set; }

        /// <summary>Where videos go while the chosen folder is blocked: not a folder Windows guards.</summary>
        public static string BackupRoot
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "ShRePlay"); }
        }

        string StagingDir { get { return Path.Combine(Path.GetDirectoryName(bufferDir), "saving"); } }

        /// <summary>
        /// ffmpeg writes the MP4 into ShRePlay's own folder, then ShRePlay.exe moves it into place. Windows "Controlled
        /// folder access" guards Videos, Documents and Desktop against unknown programs: this way only ShRePlay.exe needs
        /// to be allowed, and while it is blocked the video goes to <see cref="BackupRoot"/> instead of being lost.
        /// </summary>
        string SaveVideo(List<Segment> pieces, string saveRoot, string folderName, string name, bool hevc, bool closeGaps,
                         List<Cut> cuts, out bool backup)
        {
            Directory.CreateDirectory(StagingDir);
            string staged = Path.Combine(StagingDir, Guid.NewGuid().ToString("N") + ".mp4");
            Remux(pieces, staged, hevc, closeGaps, cuts);
            try
            {
                try
                {
                    string file = MoveInto(staged, Path.Combine(saveRoot, folderName), name);
                    backup = false;
                    if (BlockedFolder != null)
                    {
                        Log.Info("saving to " + saveRoot + " works again");
                        BlockedFolder = null;
                        RaiseState();
                    }
                    return file;
                }
                catch (Exception ex) when (IsAccessDenied(ex))
                {
                    Log.Info("Windows blocked saving to " + saveRoot + " (controlled folder access?): " + ex.Message + "; saving to " + BackupRoot);
                    string file = MoveInto(staged, Path.Combine(BackupRoot, folderName), name);
                    backup = true;
                    BlockedFolder = saveRoot;
                    RaiseState();
                    return file;
                }
            }
            finally
            {
                try { if (File.Exists(staged)) File.Delete(staged); } catch { }
            }
        }

        static string MoveInto(string staged, string folder, string name)
        {
            Directory.CreateDirectory(folder);
            string file = UniquePath(folder, name, ".mp4");
            File.Move(staged, file);
            return file;
        }

        internal static bool IsAccessDenied(Exception ex)
        {
            if (ex is UnauthorizedAccessException) return true;
            return ex is IOException && (ex.HResult & 0xFFFF) == 5;   // ERROR_ACCESS_DENIED
        }

        void Remux(List<Segment> pieces, string outPath, bool hevc)
        {
            Remux(pieces, outPath, hevc, false, null);
        }

        void Remux(List<Segment> pieces, string outPath, bool hevc, bool closeGaps, List<Cut> cuts)
        {
            long total = 0;
            foreach (Segment s in pieces) try { total += new FileInfo(s.Path).Length; } catch { }
            string part = outPath + ".part";
            // "faststart" rewrites the whole file once more; only worth it for clips, not for hour-long recordings
            string args = RemuxArgs(hevc, total < 1500L * 1024 * 1024, closeGaps, part);
            int timeoutMs = (int)Math.Min(int.MaxValue, 180000 + total / (20L * 1024 * 1024) * 1000);   // ≥ 20 MB/s
            var psi = new ProcessStartInfo(ffmpegPath, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = Encoding.UTF8,
            };
            var errors = new StringBuilder();
            using (var p = new Process { StartInfo = psi })
            {
                p.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) lock (errors) errors.AppendLine(e.Data); };
                p.Start();
                Native.KillWithApp(p);
                p.BeginErrorReadLine();
                try
                {
                    Stream stdin = p.StandardInput.BaseStream;
                    foreach (Segment s in pieces)
                    {
                        try
                        {
                            using (Stream fs = OpenPiece(s))
                            {
                                long cutoff = cuts == null ? -1 : CutoffFor(cuts, s.Index);
                                if (cutoff >= 0) TsCut.CopyUntil(fs, stdin, cutoff);
                                else fs.CopyTo(stdin, 1 << 20);
                            }
                        }
                        catch (FileNotFoundException) { }
                    }
                    stdin.Flush();
                    p.StandardInput.Close();
                }
                catch (IOException ex) { Log.Error("remux input", ex); }

                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } throw new Exception(L.T("err.fftimeout")); }
                p.WaitForExit();
                if (p.ExitCode != 0 || !File.Exists(part))
                {
                    try { File.Delete(part); } catch { }
                    string err;
                    lock (errors) err = errors.ToString().Trim();
                    Log.Write(Log.FfmpegLog, "REMUX failed: " + err);
                    throw new Exception(string.IsNullOrEmpty(err) ? L.T("err.ffexit") : err);
                }
            }
            File.Move(part, outPath);
        }

        // ---------- manual recording ----------

        public bool ManualRecording { get { lock (sync) return recActive; } }

        public bool ManualPaused { get { lock (sync) return recActive && recPaused; } }

        /// <summary>Recorded time so far, without pauses.</summary>
        public TimeSpan ManualElapsed
        {
            get
            {
                lock (sync)
                {
                    if (!recActive) return TimeSpan.Zero;
                    DateTime now = DateTime.UtcNow;
                    TimeSpan t = now - recStartedUtc - recPausedTotal - (recPaused ? now - recPausedAtUtc : TimeSpan.Zero);
                    return t < TimeSpan.Zero ? TimeSpan.Zero : t;
                }
            }
        }

        public Task ToggleRecordingAsync()
        {
            return RunRecordingAction(() => { if (ManualRecording) StopRecording(); else StartRecording(); });
        }

        public Task StartRecordingAsync()
        {
            return RunRecordingAction(() => { if (!ManualRecording) StartRecording(); });
        }

        public Task StopRecordingAsync()
        {
            return RunRecordingAction(() => { if (ManualRecording) StopRecording(); });
        }

        /// <summary>Pause or resume the manual recording; tells the user when there is none.</summary>
        public Task TogglePauseAsync()
        {
            return RunRecordingAction(() =>
            {
                bool active, paused;
                lock (sync) { active = recActive; paused = recPaused; }
                if (!active) RaiseNotify(ToastKind.Progress, L.T("rec.none"), L.T("rec.none.d"));
                else if (paused) ResumeRecording();
                else PauseRecording();
            });
        }

        Task RunRecordingAction(Action action)
        {
            return Task.Run(() =>
            {
                recLock.Wait();
                try { action(); }
                catch (Exception ex) { Log.Error("recording action", ex); RaiseNotify(ToastKind.Error, L.T("rec.failed"), Shorten(ex.Message)); }
                finally { recLock.Release(); }
            });
        }

        void PauseRecording()
        {
            Settings c;
            lock (sync)
            {
                if (!recActive || recPaused) return;
                LinkRecording(false);
                recPauseTicks = NowTicks();
                // the moment of the press is in the piece being written now, or (the encoder is a few frames behind)
                // in the next one; both are kept and cut at that moment when the file is made
                recPausePiece = Math.Max(NewestSegmentIndex(), recStartIndex);
                recIncludeUpTo = Math.Max(recPausePiece + 1, recLinkedUpTo);
                recPaused = true;
                recPausedAtUtc = DateTime.UtcNow;
                AppendInfo("pause=" + recPauseTicks.ToString(CultureInfo.InvariantCulture) + "," + recPausePiece.ToString(CultureInfo.InvariantCulture));
                c = cfg;
            }
            Log.Info("manual recording paused (cut at " + recPauseTicks + " in piece " + recPausePiece + ")");
            string details = L.F("rec.paused.d", FormatDuration((int)ManualElapsed.TotalSeconds));
            if (c != null && c.PauseKey != 0) details += " · " + L.F("rec.paused.key", c.PauseText);
            RaiseNotify(ToastKind.Paused, L.T("rec.paused"), details);
            RaiseState();
        }

        void ResumeRecording()
        {
            lock (sync)
            {
                if (!recActive || !recPaused) return;
                long now = NowTicks();
                int newest = NewestSegmentIndex();
                // Without re-encoding the recording can only continue at a keyframe = the start of a piece.
                // Take the latest piece that started at least 1 s before the press: 1–3 s of lead-in.
                int from = -1;
                long fromTicks = -1;
                for (int i = newest; i >= newest - 2 && i >= 0; i--)
                {
                    long t = FirstVideoPts(i);
                    if (t >= 0 && t <= now - TsCut.TicksPerSecond) { from = i; fromTicks = t; break; }
                }
                if (from < 0 || fromTicks <= recPauseTicks)
                {
                    // the lead-in reaches back to the pause itself: nothing to leave out
                    AppendInfo("resume=none");
                    Log.Info("manual recording resumed, pause too short to cut anything");
                }
                else
                {
                    LinkRecording(true, Math.Min(recIncludeUpTo, from - 1));   // all finished by now
                    if (from > recLinkedUpTo + 1)
                    {
                        recStartIndex = from;
                        recLinkedUpTo = from - 1;
                    }
                    AppendInfo("resume=" + from.ToString(CultureInfo.InvariantCulture));
                    Log.Info(string.Format(CultureInfo.InvariantCulture, "manual recording resumed from piece {0} ({1:F1} s before the press)",
                                           from, (now - fromTicks) / (double)TsCut.TicksPerSecond));
                }
                recPausedTotal += DateTime.UtcNow - recPausedAtUtc;
                recPaused = false;
            }
            RaiseNotify(ToastKind.Recording, L.T("rec.resumed"), L.F("rec.resumed.d", FormatDuration((int)ManualElapsed.TotalSeconds)));
            RaiseState();
        }

        void StartRecording()
        {
            Settings c;
            MonitorInfo m;
            if (JustWokeOrIdle(15))
            {
                // the hotkey that starts the recording is also what woke the buffer: give the capture a moment to start
                ActivitySeen("record hotkey");
                var wait = Stopwatch.StartNew();
                while (wait.ElapsedMilliseconds < 10000 && !IsRecording && (IsStarting || idlePaused)) Thread.Sleep(100);
            }
            lock (sync)
            {
                if (!running || cfg == null || mon == null || !Healthy())
                {
                    RaiseNotify(ToastKind.Error, L.T("toast.notrec"), LastError ?? L.T("status.starting").TrimStart('●', ' '));
                    return;
                }
                c = cfg;
                m = mon;
            }
            string folderName = GameDetector.FolderFor(m.Bounds);
            lock (sync)
            {
                recStartIndex = Math.Max(NewestSegmentIndex(), SessionStart());   // includes the piece being written now
                recLinkedUpTo = recStartIndex - 1;
                recStartedLocal = DateTime.Now;
                recStartedUtc = DateTime.UtcNow;
                recPaused = false;
                recPausedTotal = TimeSpan.Zero;
                recFolderName = folderName;
                recDir = Path.Combine(bufferDir, "rec_" + recStartedLocal.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture));
                Directory.CreateDirectory(recDir);
                File.WriteAllLines(Path.Combine(recDir, "info.txt"), new[]
                {
                    folderName,
                    recStartedLocal.ToString("o", CultureInfo.InvariantCulture),
                    c.IsHevc ? "hevc" : "h264",
                    c.EffectiveSaveFolder,
                }, Encoding.UTF8);
                recActive = true;
            }
            Log.Info("manual recording started (" + folderName + ", from piece " + recStartIndex + ")");
            RaiseNotify(ToastKind.Recording, L.T("rec.started"), c.RecordKey != 0 ? L.F("rec.started.d", c.RecordText) : folderName);
            RaiseState();
        }

        void StopRecording()
        {
            Settings c;
            lock (sync) { if (!recActive) return; c = cfg; }
            RaiseNotify(ToastKind.Progress, L.T("rec.saving"), FormatDuration((int)ManualElapsed.TotalSeconds));

            // let the last piece that belongs to the recording finish (≤ 2 s), like for clips
            int last;
            lock (sync) last = recPaused ? recIncludeUpTo : NewestSegmentIndex();
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 6000 && IsRecording && NewestSegmentIndex() <= last)
                Thread.Sleep(100);

            string dir, folderName;
            DateTime started;
            lock (sync)
            {
                LinkRecording(ff == null || HasExited(ff));
                recActive = false;
                recPaused = false;
                dir = recDir;
                folderName = recFolderName;
                started = recStartedLocal;
            }
            RaiseState();
            FinalizeRecording(dir, folderName, started, c.EffectiveSaveFolder, c.IsHevc, false);
        }

        string PiecePath(int index)
        {
            return Path.Combine(bufferDir, "seg_" + index.ToString("D8", CultureInfo.InvariantCulture) + ".ts");
        }

        /// <summary>PTS of a buffer piece's first video frame, or -1.</summary>
        long FirstVideoPts(int index)
        {
            MemoryBuffer m = memory;
            if (m == null) return TsCut.FirstVideoPts(PiecePath(index));
            MemoryPiece p = m.List().FirstOrDefault(x => x.Index == index);
            if (p == null) return -1;
            try { using (Stream s = p.OpenRead()) return TsCut.FirstVideoPts(s); }
            catch (FileNotFoundException) { return -1; }
        }

        /// <summary>Add a line to the recording's info.txt (pauses, so a recovered recording keeps its cuts).</summary>
        void AppendInfo(string line)
        {
            try { File.AppendAllText(Path.Combine(recDir, "info.txt"), line + Environment.NewLine, new UTF8Encoding(false)); }
            catch (Exception ex) { Log.Error("recording info", ex); }
        }

        /// <summary>Move a recording that cannot be turned into a video out of the buffer, into "failed" next to it
        /// (…\ShRePlay\failed, or on the chosen drive: a folder cannot be moved to another drive).</summary>
        string MoveAside(string dir)
        {
            try
            {
                string root = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(dir)), "failed");
                Directory.CreateDirectory(root);
                string target = Path.Combine(root, Path.GetFileName(dir));
                for (int i = 2; Directory.Exists(target); i++) target = Path.Combine(root, Path.GetFileName(dir) + "_" + i);
                Directory.Move(dir, target);
                return target;
            }
            catch (Exception ex)
            {
                Log.Error("move recording aside", ex);
                try { Directory.Delete(dir, true); } catch { }
                return "(deleted)";
            }
        }

        /// <summary>A part of the recording left out by a pause: pieces From..Until-1 are cut at Ticks.</summary>
        internal struct Cut
        {
            public long Ticks;
            public int From, Until;    // Until = int.MaxValue while still paused
        }

        /// <summary>Pauses from info.txt lines "pause=ticks,piece" and "resume=piece|none".</summary>
        internal static List<Cut> ParseCuts(IEnumerable<string> lines)
        {
            var cuts = new List<Cut>();
            Cut? open = null;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("pause=", StringComparison.Ordinal))
                {
                    string[] parts = line.Substring(6).Split(',');
                    long ticks;
                    int piece;
                    if (parts.Length == 2 && long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks)
                        && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out piece))
                        open = new Cut { Ticks = ticks, From = piece, Until = int.MaxValue };
                }
                else if (line.StartsWith("resume=", StringComparison.Ordinal) && open.HasValue)
                {
                    int piece;
                    if (int.TryParse(line.Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out piece))
                    {
                        Cut c = open.Value;
                        c.Until = piece;
                        cuts.Add(c);
                    }
                    open = null;          // "resume=none": nothing was left out
                }
            }
            if (open.HasValue) cuts.Add(open.Value);   // stopped (or crashed) while paused
            return cuts;
        }

        /// <summary>Where a piece has to be cut, or -1.</summary>
        internal static long CutoffFor(List<Cut> cuts, int index)
        {
            foreach (Cut c in cuts)
                if (index >= c.From && index < c.Until) return c.Ticks;
            return -1;
        }

        /// <summary>Hard-link finished pieces into the recording folder (call under lock).</summary>
        void LinkRecording(bool includeNewest)
        {
            LinkRecording(includeNewest, recPaused ? recIncludeUpTo : int.MaxValue);
        }

        void LinkRecording(bool includeNewest, int upTo)
        {
            if (!recActive || recDir == null) return;
            List<Segment> segs = ListSegments();
            if (segs.Count == 0) return;
            int newest = segs[segs.Count - 1].Index;
            bool live = ff != null && !HasExited(ff);
            foreach (Segment s in segs)
            {
                if (s.Index < recStartIndex || s.Index <= recLinkedUpTo) continue;
                if (s.Index > upTo) break;                                   // paused
                if (s.Index == newest && live && !includeNewest) break;     // still being written
                string target = Path.Combine(recDir, Path.GetFileName(s.Path));
                try
                {
                    if (!File.Exists(target))
                    {
                        if (s.Ram != null)
                        {
                            // the buffer is in memory: a recording is written to the disk piece by piece as it goes
                            s.Ram.WaitComplete(2000);
                            using (Stream src = s.Ram.OpenRead())
                            using (var dst = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1 << 20))
                                src.CopyTo(dst, 1 << 20);
                        }
                        else
                        {
                            bool linked = false;
                            try { linked = Native.CreateHardLink(target, s.Path, IntPtr.Zero); }
                            catch (EntryPointNotFoundException) { }
                            catch (DllNotFoundException) { }
                            if (!linked) File.Copy(s.Path, target);
                        }
                    }
                    recLinkedUpTo = s.Index;
                }
                catch (Exception ex) { Log.Error("link piece " + s.Index, ex); }
            }
        }

        readonly HashSet<string> finalizing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void QueueFinalize(string dir, Settings fallback, bool recovered)
        {
            lock (finalizing) { if (!finalizing.Add(dir)) return; }
            string folderName = GameDetector.DesktopFolder, saveRoot = fallback.EffectiveSaveFolder;
            DateTime started = Directory.GetCreationTime(dir);
            bool hevc = fallback.IsHevc;
            try
            {
                string[] info = File.ReadAllLines(Path.Combine(dir, "info.txt"), Encoding.UTF8);
                if (info.Length > 0 && info[0].Length > 0) folderName = info[0];
                DateTime t;
                if (info.Length > 1 && DateTime.TryParse(info[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out t)) started = t;
                if (info.Length > 2) hevc = info[2] == "hevc";
                if (info.Length > 3 && info[3].Length > 0) saveRoot = info[3];
            }
            catch { }
            Task.Run(() =>
            {
                try { FinalizeRecording(dir, folderName, started, saveRoot, hevc, recovered); }
                finally { lock (finalizing) finalizing.Remove(dir); }
            });
        }

        /// <summary>Turn a recording folder into one MP4 next to the clips, then delete the folder.</summary>
        void FinalizeRecording(string dir, string folderName, DateTime started, string saveRoot, bool hevc, bool recovered)
        {
            try
            {
                var pieces = new List<Segment>();
                foreach (string f in Directory.GetFiles(dir, "seg_*.ts"))
                {
                    int idx;
                    if (TryParseIndex(f, out idx)) pieces.Add(new Segment { Index = idx, Path = f });
                }
                pieces.Sort((a, b) => a.Index.CompareTo(b.Index));
                List<Cut> cuts;
                try { cuts = ParseCuts(File.ReadAllLines(Path.Combine(dir, "info.txt"), Encoding.UTF8)); }
                catch { cuts = new List<Cut>(); }
                // pieces from a capture that never got going have no picture; at the start they break the file
                while (pieces.Count > 0 && !TsCut.StartsWithHeaders(pieces[0].Path)) pieces.RemoveAt(0);
                // a piece cut entirely away by a pause adds nothing
                pieces.RemoveAll(pc =>
                {
                    long cut = CutoffFor(cuts, pc.Index);
                    if (cut < 0) return false;
                    long first = TsCut.FirstVideoPts(pc.Path);
                    return first >= 0 && first > cut;
                });
                if (pieces.Count == 0)
                {
                    Log.Info("recording " + dir + " has no video, nothing to save");
                    try { Directory.Delete(dir, true); } catch { }
                    LeftRecordingFolder(dir);
                    RaiseNotify(ToastKind.Error, L.T("rec.failed"), L.T("rec.novideo"));
                    return;
                }

                string name = started.ToString("dd.MM.yyyy - HH.mm.ss", CultureInfo.InvariantCulture) + (recovered ? L.T("rec.suffix") : "");
                // pauses leave a jump in the timestamps: close it instead of a frozen picture
                bool backup;
                string file = SaveVideo(pieces, saveRoot, folderName, name, hevc, HasGaps(pieces) || cuts.Count > 0, cuts, out backup);
                try { Directory.Delete(dir, true); } catch (Exception ex) { Log.Error("delete recording pieces", ex); }
                LeftRecordingFolder(dir);

                int seconds = pieces.Count * SegmentSeconds;
                Log.Info(string.Format("recording saved {0} ({1} s{2})", file, seconds, recovered ? ", recovered" : ""));
                if (backup) RaiseNotify(ToastKind.Error, L.T("save.blocked"), L.T("save.blocked.d"));
                else RaiseNotify(ToastKind.Success, L.T(recovered ? "rec.recovered" : "rec.saved"), FormatDuration(seconds) + " · " + folderName);
            }
            catch (Exception ex)
            {
                // keep the pieces: next start tries again; after 3 failed tries they are put aside (no toast every start)
                Log.Error("finalize recording " + dir, ex);
                int tries = 1;
                try
                {
                    string info = Path.Combine(dir, "info.txt");
                    foreach (string line in File.ReadAllLines(info)) if (line.Trim() == "failed") tries++;
                    File.AppendAllText(info, "failed" + Environment.NewLine);
                }
                catch { }
                if (tries >= 3)
                {
                    string aside = MoveAside(dir);
                    Log.Info("recording " + dir + " could not be saved " + tries + " times, moved to " + aside);
                    string asideRoot = Path.GetDirectoryName(aside) ?? "";
                    RaiseNotify(ToastKind.Error, L.T("rec.failed"),
                                SamePath(asideRoot, Path.Combine(DefaultTempRoot, "failed")) || aside == "(deleted)" ? L.T("rec.aside") : L.F("rec.aside.at", asideRoot));
                }
                else if (!recovered || tries == 1)
                    RaiseNotify(ToastKind.Error, L.T("rec.failed"), Shorten(ex.Message));
            }
        }

        /// <summary>
        /// ffmpeg arguments that turn byte-joined MPEG-TS pieces into an MP4. With <paramref name="closeGaps"/> a jump of
        /// more than 1 s in the timestamps (a pause) is removed; smaller differences, like audio starting a moment before
        /// video after a restart, stay as they were recorded.
        /// </summary>
        internal static string RemuxArgs(bool hevc, bool faststart, bool closeGaps, string outPath)
        {
            return "-hide_banner -nostdin -loglevel error -y"
                   + (closeGaps ? " -dts_delta_threshold 1" : "")
                   + " -f mpegts -i pipe:0 -map 0:v:0 -map 0:a:0? -c copy"
                   + (hevc ? " -tag:v hvc1" : "")
                   + (faststart ? " -movflags +faststart" : "")
                   + " -f mp4 \"" + outPath + "\"";
        }

        // ---------- temporary files folder ----------

        /// <summary>ShRePlay's own folder in AppData: the default place for the buffer (also logs and reports live here).</summary>
        public static string DefaultTempRoot
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShRePlay"); }
        }

        /// <summary>
        /// ShRePlay's folder inside the one the user chose. Never the chosen folder itself: the buffer deletes every
        /// file in its folder, and a chosen D:\ or D:\Games must not lose anything.
        /// </summary>
        public const string TempSubfolder = "ShRePlay temp";

        public static string TempRootFor(string chosen)
        {
            return string.IsNullOrWhiteSpace(chosen) ? DefaultTempRoot : Path.Combine(chosen.Trim(), TempSubfolder);
        }

        /// <summary>Where the buffer and clips being put together are right now.</summary>
        public string TempRoot { get { return Path.GetDirectoryName(bufferDir); } }

        /// <summary>The chosen temporary files folder when it does not work and the default one is used instead, or null.</summary>
        public string TempFallbackFor { get { lock (sync) return tempFallbackFor; } }

        /// <summary>Why <see cref="TempFallbackFor"/> does not work.</summary>
        public string TempProblem { get { lock (sync) return tempProblem; } }

        internal static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b);
            try
            {
                a = Path.GetFullPath(a);
                b = Path.GetFullPath(b);
            }
            catch { }
            return string.Equals(a.TrimEnd('\\', '/'), b.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Size of the buffer pieces for a clip length (plus the few pieces kept on top).</summary>
        public static long BufferBytes(bool hevc, int height, int seconds)
        {
            return MegabytesPerMinute(hevc, height) * 1000000L * (seconds + 3 * SegmentSeconds) / 60;
        }

        /// <summary>Free space the temporary files folder needs: the buffer, one full clip being put together, some room.</summary>
        public static long TempBytesNeeded(bool hevc, int height, int seconds)
        {
            return 2 * BufferBytes(hevc, height, seconds) + 256L * 1000 * 1000;
        }

        const long MinFreeWhileRunning = 256L * 1000 * 1000;

        /// <summary>
        /// Why the buffer cannot go to the chosen folder, in words for the user, or null when it can. Creates ShRePlay's
        /// folder there and writes a test file, so a folder Windows protects or a read-only drive shows up right away.
        /// <paramref name="keep"/> = false removes that folder again if it was not there before (the settings window
        /// checks a choice that may still be cancelled).
        /// </summary>
        internal static string CheckTempFolder(string chosen, long needBytes, bool keep)
        {
            chosen = (chosen ?? "").Trim();
            try
            {
                if (chosen.Length == 0 || !Path.IsPathRooted(chosen) || chosen.StartsWith(@"\\", StringComparison.Ordinal))
                {
                    Log.Info("temporary files folder " + chosen + ": not on a local drive");
                    return L.T("temp.err.local");
                }
                var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(chosen)));
                string name = drive.Name.TrimEnd('\\');
                if (drive.DriveType == DriveType.Network || drive.DriveType == DriveType.CDRom)
                {
                    Log.Info("temporary files folder " + chosen + ": " + drive.DriveType + " drive");
                    return L.T("temp.err.local");
                }
                if (!drive.IsReady)
                {
                    Log.Info("temporary files folder " + chosen + ": drive " + name + " not ready");
                    return L.F("temp.err.drive", name);
                }
                string format = drive.DriveFormat ?? "";
                if (format.StartsWith("FAT", StringComparison.OrdinalIgnoreCase))
                {
                    // the buffer itself would work, but a clip or recording over 4 GB cannot be put together there
                    Log.Info("temporary files folder " + chosen + ": " + format);
                    return L.F("temp.err.fat", name);
                }
                long free = drive.AvailableFreeSpace;
                if (free < needBytes)
                {
                    Log.Info(string.Format(CultureInfo.InvariantCulture, "temporary files folder {0}: {1} MB free, {2} MB needed",
                                           chosen, free / 1000000, needBytes / 1000000));
                    return L.F("temp.err.space", name, L.Gigabytes(free), L.Gigabytes(needBytes));
                }
                string root = TempRootFor(chosen);
                bool existed = Directory.Exists(root);
                Directory.CreateDirectory(root);
                string test = Path.Combine(root, "write-test.tmp");
                File.WriteAllText(test, "ShRePlay");
                File.Delete(test);
                if (!existed && !keep) try { Directory.Delete(root); } catch { }
                return null;
            }
            catch (Exception ex) when (IsAccessDenied(ex))
            {
                Log.Info("temporary files folder " + chosen + ": " + ex.Message);
                return L.F("temp.err.denied", chosen);
            }
            catch (Exception ex)
            {
                Log.Info("temporary files folder " + chosen + ": " + ex.Message);
                return L.F("temp.err.write", chosen, Shorten(ex.Message));
            }
        }

        /// <summary>The folder for this start (under lock): the chosen one if it works, else the default one and a toast.
        /// With the buffer in memory it only has to hold a clip being put together and the pieces of a recording.</summary>
        string PickTempRoot(Settings c, int height, bool bufferInMemory)
        {
            string chosen = c.TempFolder ?? "";
            if (chosen.Trim().Length == 0)
            {
                tempFallbackFor = null;
                tempProblem = null;
                return DefaultTempRoot;
            }
            // did not work this session: tried again on "Save" or the next start, not on every capture restart
            if (tempFallbackFor != null && SamePath(chosen, tempFallbackFor)) return DefaultTempRoot;
            long need = bufferInMemory ? BufferBytes(c.IsHevc, height, c.BufferSeconds) + 256L * 1000 * 1000
                                       : TempBytesNeeded(c.IsHevc, height, c.BufferSeconds);
            string why = CheckTempFolder(chosen, need, true);
            if (why == null)
            {
                tempFallbackFor = null;
                tempProblem = null;
                return TempRootFor(chosen);
            }
            UseDefaultTemp(chosen, why);
            return DefaultTempRoot;
        }

        void UseDefaultTemp(string chosen, string why)
        {
            tempFallbackFor = chosen;
            tempProblem = why;
            Log.Info("temporary files folder " + chosen + " does not work, using " + DefaultTempRoot);
            RaiseNotify(ToastKind.Error, L.T("temp.fallback"), why);
        }

        /// <summary>
        /// Called (under lock, ffmpeg stopped) when capture exited or stalled. If the buffer is in a chosen folder and that
        /// folder is the reason (drive removed, disk full, Windows does not let ShRePlay Capture write there), go on in the
        /// default folder: a full restart, an active recording is saved with what it has. Returns true if it did that.
        /// </summary>
        bool TempFolderFailed()
        {
            string why = TempFolderProblem();
            if (why == null) return false;
            UseDefaultTemp(cfg.TempFolder, why);
            stalledSessions = 0;
            warnedDead = false;
            healthError = false;
            Start(cfg);                   // re-entrant: we hold the lock on this thread
            return true;
        }

        /// <summary>Why the chosen folder the buffer is in stopped working, or null (also when the default folder is used).</summary>
        string TempFolderProblem()
        {
            if (cfg == null || string.IsNullOrWhiteSpace(cfg.TempFolder) || SamePath(TempRoot, DefaultTempRoot)) return null;
            string why = CheckTempFolder(cfg.TempFolder, MinFreeWhileRunning, true);
            if (why != null) return why;
            string[] lines;
            lock (ffRecent) lines = ffRecent.ToArray();
            return CaptureCannotWrite(lines) ? L.F("temp.err.capture", cfg.TempFolder) : null;
        }

        /// <summary>ffmpeg says it cannot write its pieces (disk full, access denied, drive gone).</summary>
        internal static bool CaptureCannotWrite(IEnumerable<string> lines)
        {
            foreach (string l in lines)
                if (l.Contains("Failed to open segment") || l.Contains("No space left on device") || l.Contains("Error writing trailer"))
                    return true;
            return false;
        }

        /// <summary>
        /// Pieces can be left in the default folder, in the chosen one and in the one used until now (the folder was
        /// changed, a drive came back after a crash). Recordings found there are saved, stray buffer pieces deleted,
        /// folders that are not used any more removed when empty. Under lock.
        /// </summary>
        void TidyTempFolders(string oldRoot, Settings settings, string justClosed)
        {
            var roots = new List<string> { DefaultTempRoot, oldRoot };
            if (!string.IsNullOrWhiteSpace(settings.TempFolder)) roots.Add(TempRootFor(settings.TempFolder));
            string current = TempRoot;
            var done = new List<string>();
            foreach (string r in roots)
            {
                if (r == null || done.Any(d => SamePath(d, r))) continue;
                done.Add(r);
                try
                {
                    // clips cut short by a crash or exit (the default folder is cleaned when the app starts)
                    if (!tidiedStaging && !SamePath(r, DefaultTempRoot)) DeleteFiles(Path.Combine(r, "saving"));
                    string buf = Path.Combine(r, "buffer");
                    if (!Directory.Exists(buf)) continue;
                    foreach (string dir in Directory.GetDirectories(buf, "rec_*"))
                        QueueFinalize(dir, settings, dir != justClosed);
                    if (!SamePath(r, current))
                    {
                        DeleteFiles(buf);
                        RemoveEmptyTempRoot(r);
                    }
                }
                catch (Exception ex) { Log.Error("tidy temporary files in " + r, ex); }
            }
            tidiedStaging = true;
        }

        static void DeleteFiles(string folder)
        {
            if (!Directory.Exists(folder)) return;
            foreach (string f in Directory.GetFiles(folder)) try { File.Delete(f); } catch { }
        }

        /// <summary>A chosen temporary files folder that is no longer used: remove ShRePlay's empty folders there.</summary>
        static void RemoveEmptyTempRoot(string root)
        {
            if (SamePath(root, DefaultTempRoot)) return;
            // only empty folders: Directory.Delete without "recursive" refuses anything else ("failed" stays if it has something)
            foreach (string sub in new[] { "buffer", "saving", "failed" })
                try { if (Directory.Exists(Path.Combine(root, sub))) Directory.Delete(Path.Combine(root, sub)); } catch { }
            try { if (Directory.Exists(root)) Directory.Delete(root); } catch { }
        }

        /// <summary>A recording folder was saved or deleted: if it was in a folder that is not used any more, tidy that.</summary>
        void LeftRecordingFolder(string dir)
        {
            try
            {
                string root = Path.GetDirectoryName(Path.GetDirectoryName(dir));
                if (!SamePath(root, TempRoot)) RemoveEmptyTempRoot(root);
            }
            catch { }
        }

        // ---------- buffer files ----------

        internal struct Segment
        {
            public int Index;
            public string Path;         // with the buffer in memory: the name it gets in a recording folder
            public MemoryPiece Ram;     // null: a file
        }

        /// <summary>A piece to read, from the disk or from memory. FileNotFoundException if it is gone.</summary>
        static Stream OpenPiece(Segment s)
        {
            if (s.Ram != null) return s.Ram.OpenRead();
            return new FileStream(s.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        }

        void DeletePiece(Segment s)
        {
            if (s.Ram != null) s.Ram.Remove();
            else try { File.Delete(s.Path); } catch { }
        }

        List<Segment> ListSegments()
        {
            var list = new List<Segment>();
            MemoryBuffer m = memory;
            if (m != null)
            {
                foreach (MemoryPiece p in m.List()) list.Add(new Segment { Index = p.Index, Path = PiecePath(p.Index), Ram = p });
                return list;
            }
            try
            {
                foreach (string f in Directory.GetFiles(bufferDir, "seg_*.ts"))
                {
                    int idx;
                    if (TryParseIndex(f, out idx)) list.Add(new Segment { Index = idx, Path = f });
                }
            }
            catch (IOException) { }                    // folder gone, or its drive removed / not ready
            catch (UnauthorizedAccessException) { }
            list.Sort((a, b) => a.Index.CompareTo(b.Index));
            return list;
        }

        internal static bool TryParseIndex(string path, out int index)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            index = -1;
            return name.StartsWith("seg_", StringComparison.Ordinal)
                   && int.TryParse(name.Substring(4), NumberStyles.None, CultureInfo.InvariantCulture, out index);
        }

        int NewestSegmentIndex()
        {
            List<Segment> segs = ListSegments();
            return segs.Count == 0 ? -1 : segs[segs.Count - 1].Index;
        }

        int SessionStart()
        {
            int idx;
            return sessionFirstSegment != null && TryParseIndex(Path.GetFileName(sessionFirstSegment), out idx) ? idx : 0;
        }

        int NextSegmentNumber()
        {
            List<Segment> segs = ListSegments();
            return segs.Count == 0 ? 0 : segs[segs.Count - 1].Index + 1;
        }

        void DeleteOldSegments()
        {
            int keep;
            int protectFrom = int.MaxValue;
            lock (sync)
            {
                if (cfg == null) return;
                keep = ClipPieces(cfg.BufferSeconds) + 3;
                // keep pieces the recording still needs; while paused only those up to the pause
                if (recActive && !(recPaused && recLinkedUpTo >= recIncludeUpTo)) protectFrom = recLinkedUpTo + 1;
            }
            List<Segment> segs = ListSegments();
            for (int i = 0; i < segs.Count - keep; i++)
            {
                if (segs[i].Index >= protectFrom) break;
                DeletePiece(segs[i]);
            }
        }

        void ClearBuffer()
        {
            MemoryBuffer m = memory;
            if (m != null) m.Clear();
            try
            {
                if (!Directory.Exists(bufferDir)) return;
                foreach (string f in Directory.GetFiles(bufferDir))
                    try { File.Delete(f); } catch { }
            }
            catch { }
        }

        // ---------- ffmpeg command line ----------

        internal static void Bitrates(bool hevc, int height, out int target, out int max)
        {
            if (height <= 1080) { target = hevc ? 14 : 20; }
            else if (height <= 1440) { target = hevc ? 22 : 32; }
            else { target = hevc ? 42 : 60; }
            max = target * 3 / 2;
        }

        /// <summary>Approximate size of one minute of video in MB.</summary>
        public static int MegabytesPerMinute(bool hevc, int height)
        {
            int t, m;
            Bitrates(hevc, height, out t, out m);
            return (int)Math.Round((t + 0.192) * 60 / 8.0);
        }

        static string Seconds(long micros)
        {
            // exact decimal seconds, e.g. 1765758000.123456
            long whole = micros / 1000000, frac = Math.Abs(micros % 1000000);
            return whole.ToString(CultureInfo.InvariantCulture) + "." + frac.ToString("D6", CultureInfo.InvariantCulture);
        }

        /// <summary>Output width for a downscaled recording: same aspect ratio, even number.</summary>
        internal static int ScaledWidth(int monWidth, int monHeight, int height)
        {
            int w = (int)Math.Round(monWidth * (double)height / monHeight);
            return w - (w % 2);
        }

        /// <param name="toMemory">The buffer in memory: one MPEG-TS stream on standard output instead of piece files
        /// (<see cref="MemoryBuffer"/> cuts it the same way).</param>
        /// <param name="pickNvidia">Two graphics cards (<see cref="GpuInfo.IsHybrid"/>): run Windows Graphics Capture on the
        /// NVIDIA card by naming it, because NVENC only takes pictures that are on it.</param>
        internal static string BuildArgs(bool dda, int outputIdx, long hmonitor, int width, int height, bool hevc,
                                         long originMicros, long launchMicros, string pipeName, int startNumber, string segmentPattern,
                                         bool toMemory = false, bool pickNvidia = false)
        {
            // Video: wall-clock timestamps relative to the buffer origin, converted to constant 60 fps, so a GOP of
            // 120 frames is exactly 2 s and every piece in the buffer is exactly 2 s long.
            // Audio: sample-accurate stream whose sample 0 is the launch moment (see AudioPipeWriter).
            // Capture: Windows Graphics Capture (gfxcapture) — survives fullscreen mode switches, respects monitor
            // rotation and scales on the GPU when a smaller size is wanted. Desktop duplication (ddagrab) is the fallback.
            // The picture always has the size given here: when a game switches the monitor to another resolution
            // (CS2 "Fullscreen" 1280×1024), gfxcapture stretches it to this size, so the buffer keeps one size and
            // capture does not restart (see FollowDisplayChange). Source and picture of the same size are copied 1:1:
            // the scaling shader samples directly when the sizes match.
            string grab;
            if (dda)
                grab = "ddagrab=output_idx=" + outputIdx + ":framerate=60:draw_mouse=1";
            else
                grab = "gfxcapture=hmonitor=" + hmonitor + ":max_framerate=60:capture_cursor=1:width=" + width + ":height=" + height
                       + ":resize_mode=scale:scale_mode=bicubic";
            // Two graphics cards: by default ffmpeg captures on the card Windows prefers, on laptops the built-in one, and
            // NVENC then fails with "no encode device". So the capture gets a device on the NVIDIA card (vendor 0x10de);
            // Windows copies the picture over. "-f lavfi" inputs cannot be given a device, filter graphs can; there
            // setpts stamps the frames with the same wall clock as -use_wallclock_as_timestamps and -itsoffset do.
            // Desktop duplication only works on the card the monitor hangs on: it stays with the default device.
            bool onNvidia = pickNvidia && !dda;
            string audioIn = "-itsoffset " + Seconds(launchMicros - originMicros) + " -f f32le -ar 48000 -ch_layout stereo -i \"\\\\.\\pipe\\" + pipeName + "\"";
            string inputs = onNvidia
                ? "-init_hw_device d3d11va=nv,vendor_id=0x" + GpuInfo.Nvidia.ToString("x4", CultureInfo.InvariantCulture) + " -filter_hw_device nv "
                  + audioIn
                  + " -filter_complex \"" + grab + ",setpts=(RTCTIME-" + originMicros.ToString(CultureInfo.InvariantCulture) + ")/1000000/TB[v]\""
                  + " -map \"[v]\" -map 0:a:0"
                : "-use_wallclock_as_timestamps 1 -itsoffset -" + Seconds(originMicros) + " -f lavfi -i \"" + grab + "\" "
                  + audioIn
                  + " -map 0:v:0 -map 1:a:0";
            int target, max;
            Bitrates(hevc, height, out target, out max);
            string video = (hevc ? "-c:v hevc_nvenc -profile:v main" : "-c:v h264_nvenc -profile:v high")
                           + " -preset p4 -tune hq -rc vbr -b:v " + target + "M -maxrate " + max + "M -bufsize " + (max * 2) + "M"
                           + " -multipass disabled -spatial-aq 1"
                           + " -bf 2 -g 120 -no-scenecut 1"
                           + " -colorspace bt470bg -color_primaries bt709 -color_trc bt709 -color_range tv";
            return string.Join(" ", new[]
            {
                "-hide_banner -stats -stats_period 2 -loglevel warning -xerror",
                inputs,
                "-copyts",
                "-r 60",   // constant 60 fps; with -copyts ffmpeg picks "vscfr" (no filler frames before the first one)
                video,
                "-c:a aac -b:a 192k",
                toMemory
                    ? "-max_muxing_queue_size 4096 -f mpegts pipe:1"
                    : "-f segment -segment_format mpegts -segment_time " + SegmentSeconds + " -segment_time_delta 0.05"
                      + " -segment_start_number " + startNumber + " -reset_timestamps 0 -max_muxing_queue_size 4096"
                      + " \"" + segmentPattern + "\"",
            });
        }

        // ---------- helpers ----------

        static string UniquePath(string folder, string name, string ext)
        {
            string p = Path.Combine(folder, name + ext);
            for (int i = 2; File.Exists(p) || File.Exists(p + ".part"); i++)
                p = Path.Combine(folder, name + " (" + i + ")" + ext);
            return p;
        }

        internal static string FormatDuration(int seconds)
        {
            if (seconds >= 3600)
                return (seconds / 3600) + ":" + (seconds / 60 % 60).ToString("D2", CultureInfo.InvariantCulture)
                       + ":" + (seconds % 60).ToString("D2", CultureInfo.InvariantCulture);
            return (seconds / 60) + ":" + (seconds % 60).ToString("D2", CultureInfo.InvariantCulture);
        }

        static string Shorten(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return s.Length > 160 ? s.Substring(0, 157) + "…" : s;
        }

        bool micWarned;

        void MicProblem(string what)
        {
            if (micWarned) return;
            micWarned = true;
            RaiseNotify(ToastKind.Error, L.T("mic.denied"), L.T("mic.denied.d"));
        }

        void RaiseNotify(ToastKind kind, string title, string details)
        {
            var h = Notify;
            if (h != null) try { h(kind, title, details); } catch (Exception ex) { Log.Error("notify", ex); }
        }

        void RaiseState()
        {
            var h = StateChanged;
            if (h != null) try { h(); } catch (Exception ex) { Log.Error("state", ex); }
        }
    }
}
