using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ShRePlay
{
    internal sealed class Settings
    {
        public static readonly int[] ResolutionChoices = { 1080, 1440, 2160 };

        /// <summary>Clip length: 30 s to 10 min in 15 s steps (30 s steps up to 1.6.5, those values stay valid).</summary>
        public const int BufferMin = 30, BufferMax = 600, BufferStep = 15;

        /// <summary>Pause the buffer after this many minutes without anyone at the computer; 0 = never.</summary>
        public static readonly int[] IdleChoices = { 0, 5, 10, 20, 30 };

        public int BufferSeconds = 120;
        public uint HotkeyMods = Native.MOD_ALT;
        public uint HotkeyKey = 0x79;            // F10
        public uint RecordMods = Native.MOD_ALT;
        public uint RecordKey = 0x78;            // F9
        public uint PauseMods = Native.MOD_ALT;
        public uint PauseKey = 0x50;             // P
        public uint ShowMods = Native.MOD_ALT;
        public uint ShowKey = 0x5A;              // Z
        public bool GpuNoticeHidden = false;     // "don't show again" in the graphics card notice
        public string Mic = "";                  // "" = Windows default microphone, "none" = no microphone, else device id
        public string MonitorDevice = "";        // e.g. \\.\DISPLAY1, empty = primary monitor
        public int Resolution = 1440;
        public string Codec = "h264";            // "h264" or "hevc"
        public string SaveFolder = "";           // empty = Videos library folder
        public string TempFolder = "";           // buffer and clips being put together: empty = %LOCALAPPDATA%\ShRePlay, else <folder>\ShRePlay temp
        public bool AutoStart = true;
        public string Language = "";            // ru / en / es, empty = not chosen yet
        public bool Sound = false;               // short click when a clip is saved
        public string Capture = "auto";          // auto (Windows Graphics Capture, falls back to desktop duplication), wgc, dda
        public bool RamBuffer = false;           // keep the buffer pieces in memory instead of the temporary files folder
        public int IdlePauseMinutes = 0;         // no input, gamepad or sound for this long: the buffer pauses (0 = never)

        public bool LoadedFromFile { get; private set; }

        public static string FilePath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ShRePlay", "settings.ini");
            }
        }

        public string EffectiveSaveFolder
        {
            get
            {
                return string.IsNullOrWhiteSpace(SaveFolder)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "ShRePlay")
                    : SaveFolder;
            }
        }

        public bool IsHevc { get { return Codec == "hevc"; } }

        public Settings Clone() { return (Settings)MemberwiseClone(); }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                // The app used to be called ReClip: take over its settings once.
                string old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ReClip", "settings.ini");
                if (!File.Exists(FilePath) && File.Exists(old))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    File.Copy(old, FilePath);
                    Log.Info("settings taken over from ReClip");
                }
                if (File.Exists(FilePath))
                {
                    s.Parse(File.ReadAllLines(FilePath, Encoding.UTF8));
                    s.LoadedFromFile = true;
                }
            }
            catch (Exception ex) { Log.Error("settings load", ex); }
            s.Validate();
            return s;
        }

        internal void Parse(IEnumerable<string> lines)
        {
            foreach (string raw in lines)
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string k = raw.Substring(0, eq).Trim().ToLowerInvariant();
                string v = raw.Substring(eq + 1).Trim();
                int i; uint u;
                switch (k)
                {
                    case "buffer": if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) BufferSeconds = i; break;
                    case "hotkeymods": if (uint.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out u)) HotkeyMods = u; break;
                    case "hotkeykey": if (uint.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out u)) HotkeyKey = u; break;
                    case "recordmods": if (uint.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out u)) RecordMods = u; break;
                    case "recordkey": if (uint.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out u)) RecordKey = u; break;
                    case "pausemods": if (uint.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out u)) PauseMods = u; break;
                    case "pausekey": if (uint.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out u)) PauseKey = u; break;
                    case "showmods": if (uint.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out u)) ShowMods = u; break;
                    case "showkey": if (uint.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out u)) ShowKey = u; break;
                    case "gpunoticehidden": GpuNoticeHidden = v == "1"; break;
                    case "mic": Mic = v.Trim(); break;
                    case "monitor": MonitorDevice = v; break;
                    case "resolution": if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) Resolution = i; break;
                    case "codec": Codec = v.ToLowerInvariant(); break;
                    case "folder": SaveFolder = v; break;
                    case "tempfolder": TempFolder = v; break;
                    case "autostart": AutoStart = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "language": Language = v.ToLowerInvariant(); break;
                    case "sound": Sound = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "capture": Capture = v.ToLowerInvariant(); break;
                    case "rambuffer": RamBuffer = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase); break;
                    case "idlepause": if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out i)) IdlePauseMinutes = i; break;
                }
            }
        }

        internal void Validate()
        {
            if (BufferSeconds < BufferMin || BufferSeconds > BufferMax || BufferSeconds % BufferStep != 0) BufferSeconds = 120;
            if (Array.IndexOf(ResolutionChoices, Resolution) < 0) Resolution = 1440;
            if (Codec != "h264" && Codec != "hevc") Codec = "h264";
            // key 0 = no hotkey (removed with Backspace)
            FixKey(ref HotkeyMods, ref HotkeyKey, Native.MOD_ALT, 0x79);
            FixKey(ref RecordMods, ref RecordKey, Native.MOD_ALT, 0x78);
            FixKey(ref PauseMods, ref PauseKey, Native.MOD_ALT, 0x50);
            FixKey(ref ShowMods, ref ShowKey, Native.MOD_ALT, 0x5A);
            if (MonitorDevice == null) MonitorDevice = "";
            if (SaveFolder == null) SaveFolder = "";
            TempFolder = (TempFolder ?? "").Trim();
            if (!L.IsKnown(Language)) Language = "";
            if (Capture != "auto" && Capture != "wgc" && Capture != "dda") Capture = "auto";
            if (Array.IndexOf(IdleChoices, IdlePauseMinutes) < 0) IdlePauseMinutes = 0;
        }

        static void FixKey(ref uint mods, ref uint key, uint defMods, uint defKey)
        {
            if (key > 0xFE) { key = defKey; mods = defMods; }
            mods &= Native.MOD_ALT | Native.MOD_CONTROL | Native.MOD_SHIFT;
            if (key == 0) mods = 0;
        }

        internal string Serialize()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# ShRePlay settings");
            sb.AppendLine("buffer=" + BufferSeconds.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("hotkeymods=" + HotkeyMods.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("hotkeykey=" + HotkeyKey.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("recordmods=" + RecordMods.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("recordkey=" + RecordKey.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("pausemods=" + PauseMods.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("pausekey=" + PauseKey.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("showmods=" + ShowMods.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("showkey=" + ShowKey.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("gpunoticehidden=" + (GpuNoticeHidden ? "1" : "0"));
            sb.AppendLine("mic=" + (Mic ?? ""));
            sb.AppendLine("monitor=" + MonitorDevice);
            sb.AppendLine("resolution=" + Resolution.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("codec=" + Codec);
            sb.AppendLine("folder=" + SaveFolder);
            sb.AppendLine("tempfolder=" + TempFolder);
            sb.AppendLine("autostart=" + (AutoStart ? "1" : "0"));
            sb.AppendLine("language=" + Language);
            sb.AppendLine("sound=" + (Sound ? "1" : "0"));
            sb.AppendLine("rambuffer=" + (RamBuffer ? "1" : "0"));
            sb.AppendLine("idlepause=" + IdlePauseMinutes.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("# capture: auto | wgc (Windows Graphics Capture) | dda (desktop duplication)");
            sb.AppendLine("capture=" + Capture);
            return sb.ToString();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, Serialize(), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
                LoadedFromFile = true;
            }
            catch (Exception ex) { Log.Error("settings save", ex); }
        }

        // ---------- text helpers ----------

        public string HotkeyText { get { return HotkeyFormat(HotkeyMods, HotkeyKey); } }
        public string RecordText { get { return HotkeyFormat(RecordMods, RecordKey); } }
        public string PauseText { get { return HotkeyFormat(PauseMods, PauseKey); } }

        public static string HotkeyFormat(uint mods, uint vk)
        {
            if (vk == 0 && mods == 0) return L.T("hotkey.none");
            var parts = new List<string>();
            if ((mods & Native.MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((mods & Native.MOD_ALT) != 0) parts.Add("Alt");
            if ((mods & Native.MOD_SHIFT) != 0) parts.Add("Shift");
            parts.Add(KeyName(vk));
            return string.Join("+", parts.ToArray());
        }

        public static string KeyName(uint vk)
        {
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();               // 0-9
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();               // A-Z
            if (vk >= 0x60 && vk <= 0x69) return "Num" + (vk - 0x60);                 // numpad
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);                    // F1-F24
            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x0D: return "Enter";
                case 0x13: return "Pause";
                case 0x14: return "CapsLock";
                case 0x20: return "Space";
                case 0x21: return "PageUp";
                case 0x22: return "PageDown";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x6A: return "Num*";
                case 0x6B: return "Num+";
                case 0x6D: return "Num-";
                case 0x6E: return "Num.";
                case 0x6F: return "Num/";
                case 0x91: return "ScrollLock";
                case 0xBA: return ";";
                case 0xBB: return "=";
                case 0xBC: return ",";
                case 0xBD: return "-";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xDB: return "[";
                case 0xDC: return "\\";
                case 0xDD: return "]";
                case 0xDE: return "'";
            }
            return ((Keys)vk).ToString();
        }

    }
}
