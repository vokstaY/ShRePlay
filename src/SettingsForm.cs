using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ShRePlay
{
    internal static class Theme
    {
        public static readonly Color Back = Color.FromArgb(32, 32, 36);
        public static readonly Color Input = Color.FromArgb(50, 50, 58);
        public static readonly Color Text = Color.FromArgb(240, 240, 242);
        public static readonly Color Muted = Color.FromArgb(160, 160, 170);
        public static readonly Color Accent = Color.FromArgb(118, 185, 0);
        public static readonly Color Error = Color.FromArgb(239, 83, 80);
        public static readonly Color Starting = Color.FromArgb(230, 180, 60);
        public static readonly Color RecordRed = Color.FromArgb(229, 57, 53);
        public static readonly Color PauseYellow = Color.FromArgb(240, 190, 50);
    }

    internal sealed class SettingsForm : Form
    {
        readonly TrayApp app;
        readonly LengthSlider length = new LengthSlider();
        readonly Label lengthValue = MakeLabel("", false);
        readonly HotkeyBox hotkey = new HotkeyBox();
        readonly HotkeyBox recordHotkey = new HotkeyBox();
        readonly HotkeyBox pauseHotkey = new HotkeyBox();
        readonly HotkeyBox showHotkey = new HotkeyBox();
        readonly Label recordLabel = MakeLabel("", false);
        readonly Label pauseLabel = MakeLabel("", false), showLabel = MakeLabel("", false);
        readonly Button quickClip = MakeColorButton(Theme.Accent, Color.Black);
        readonly Button recordButton = MakeColorButton(Theme.Accent, Color.Black);    // Запись / Пауза / Продолжить
        readonly Button stopButton = MakeColorButton(Theme.RecordRed, Color.White);
        readonly Button autostartStore = MakeButton(false);
        readonly ComboBox monitor = MakeCombo();
        readonly ComboBox resolution = MakeCombo();
        readonly ComboBox codec = MakeCombo();
        readonly ComboBox mic = MakeCombo();
        readonly Label micLabel = MakeLabel("", false), micHint = MakeLabel("", true);
        readonly TextBox folder = new TextBox();
        readonly TextBox tempFolder = new TextBox();
        readonly CheckBox autostart = new CheckBox();
        readonly CheckBox sound = new CheckBox();
        readonly Label soundHint = MakeLabel("", true);
        readonly Label header = MakeLabel("ShRePlay", false);
        readonly Label subtitle = MakeLabel("", true);
        readonly Label lengthLabel = MakeLabel("", false), lengthHint = MakeLabel("", true);
        readonly Label hotkeyLabel = MakeLabel("", false), hotkeyHint = MakeLabel("", true);
        readonly Label monitorLabel = MakeLabel("", false);
        readonly Label resolutionLabel = MakeLabel("", false), resolutionHint = MakeLabel("", true);
        readonly Label codecLabel = MakeLabel("", false), sizeHint = MakeLabel("", true);
        readonly Label folderLabel = MakeLabel("", false), folderHint = MakeLabel("", true);
        readonly Label tempLabel = MakeLabel("", false), tempHint = MakeLabel("", true);
        readonly Label status = MakeLabel("", false);
        readonly Label error = MakeLabel("", false);
        readonly Label notice = MakeLabel("", false);
        readonly Button noticeButton = MakeButton(false);
        string noticeUri;
        readonly Button change = MakeButton(false), open = MakeButton(false), reset = MakeButton(false);
        readonly Button tempChange = MakeButton(false), tempOpen = MakeButton(false), tempReset = MakeButton(false);
        readonly Button save = MakeButton(true), close = MakeButton(false), logs = MakeButton(false);
        readonly Button report = MakeButton(false);     // bug icon: "Report a problem"
        readonly Button about = MakeButton(false);      // "i" icon: About ShRePlay
        readonly ToolTip tips = new ToolTip();
        readonly Button language = MakeButton(false);
        readonly ContextMenuStrip languageMenu = new ContextMenuStrip();
        readonly TableLayoutPanel root, footer;
        readonly Panel scroller;
        readonly Timer statusTimer = new Timer { Interval = 1000 };
        List<MonitorInfo> monitors = new List<MonitorInfo>();
        string chosenFolder;
        string chosenTemp;
        string tempError;       // why the folder just picked for temporary files does not work
        string saveError;

        public SettingsForm(TrayApp app)
        {
            this.app = app;
            Icon = TrayApp.AppIcon;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            Padding = new Padding(20, 16, 6, 16);

            // Settings scroll when the screen is too small (e.g. 1920×1200 at 150 %); status and buttons stay at the bottom.
            root = new ScalingTable { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(0, 0), Margin = new Padding(0) };
            footer = new ScalingTable { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Bottom, Margin = new Padding(0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 380));
            scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0), Padding = new Padding(0, 0, 14, 0) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 380));

            header.Font = new Font("Segoe UI Semibold", 15f);
            subtitle.MaximumSize = new Size(550, 0);
            AddFull(root, header, new Padding(0));
            AddFull(root, subtitle, new Padding(2, 0, 0, 14));

            // clip length: slider + value
            length.Width = 250;
            length.BackColor = Theme.Back;
            length.Font = Font;
            length.Margin = new Padding(0, 4, 0, 0);
            length.ValueChanged += (s, e) => { lengthValue.Text = L.Duration(length.Seconds); UpdateHints(); };
            lengthValue.Font = new Font("Segoe UI Semibold", 10f);
            lengthValue.Margin = new Padding(8, 6, 0, 0);
            var lengthRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            lengthRow.Controls.Add(length);
            lengthRow.Controls.Add(lengthValue);
            AddRow(root, lengthLabel, lengthRow);
            AddRow(root, null, lengthHint);

            foreach (HotkeyBox hb in new[] { hotkey, recordHotkey, pauseHotkey, showHotkey })
            {
                hb.BackColor = Theme.Input;
                hb.ForeColor = Theme.Text;
                hb.BorderStyle = BorderStyle.FixedSingle;
                hb.Width = 150;
                hb.Margin = new Padding(0, 4, 0, 2);
                hb.Enter += (s, e) => app.SuspendHotkey();
                hb.Leave += (s, e) => app.ResumeHotkey();
            }
            // the buttons act right away, like the hotkeys (no need to press "Save")
            quickClip.Click += (s, e) => app.QuickClip();
            recordButton.Click += (s, e) =>
            {
                if (app.Recorder.ManualRecording) app.PauseOrResume();
                else app.StartRecording();
            };
            stopButton.Click += (s, e) => app.StopRecording();
            stopButton.Visible = false;
            AddRow(root, hotkeyLabel, HotkeyRow(hotkey, quickClip));
            AddRow(root, recordLabel, HotkeyRow(recordHotkey, recordButton, stopButton));
            AddRow(root, pauseLabel, pauseHotkey);
            AddRow(root, showLabel, showHotkey);
            AddRow(root, null, hotkeyHint);

            monitor.Width = 380;
            monitor.SelectedIndexChanged += (s, e) => UpdateHints();
            AddRow(root, monitorLabel, monitor);

            foreach (int r in Settings.ResolutionChoices) resolution.Items.Add(r + "p");
            resolution.SelectedIndexChanged += (s, e) => UpdateHints();
            AddRow(root, resolutionLabel, resolution);
            AddRow(root, null, resolutionHint);

            codec.Items.Add("");
            codec.Items.Add("");
            codec.Width = 260;
            codec.SelectedIndexChanged += (s, e) => UpdateHints();
            AddRow(root, codecLabel, codec);
            AddRow(root, null, sizeHint);

            mic.Width = 380;
            mic.SelectedIndexChanged += (s, e) => UpdateHints();
            AddRow(root, micLabel, mic);
            AddRow(root, null, micHint);

            AddRow(root, folderLabel, folder);
            var folderButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 6), WrapContents = false };
            change.Click += (s, e) => ChooseFolder();
            open.Click += (s, e) => OpenFolder(folder.Text);
            reset.Click += (s, e) => { chosenFolder = ""; ShowFolder(); };
            folderButtons.Controls.AddRange(new Control[] { change, open, reset });
            AddRow(root, null, folderButtons);
            AddRow(root, null, folderHint);

            // temporary files: the buffer pieces and clips being put together (like ShadowPlay's "Temporary files")
            foreach (TextBox box in new[] { folder, tempFolder })
            {
                box.ReadOnly = true;
                box.BackColor = Theme.Input;
                box.ForeColor = Theme.Text;
                box.BorderStyle = BorderStyle.FixedSingle;
                box.Width = 380;
            }
            AddRow(root, tempLabel, tempFolder);
            var tempButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 6), WrapContents = false };
            tempChange.Click += (s, e) => ChooseTempFolder();
            tempOpen.Click += (s, e) => OpenFolder(tempFolder.Text);
            tempReset.Click += (s, e) => { chosenTemp = ""; tempError = null; ShowTempFolder(); UpdateHints(); };
            tempButtons.Controls.AddRange(new Control[] { tempChange, tempOpen, tempReset });
            AddRow(root, null, tempButtons);
            AddRow(root, null, tempHint);

            sound.ForeColor = Theme.Text;
            sound.AutoSize = true;
            sound.Margin = new Padding(0, 10, 0, 0);
            AddRow(root, null, sound);
            soundHint.Margin = new Padding(18, 0, 0, 2);
            soundHint.MaximumSize = new Size(362, 0);
            AddRow(root, null, soundHint);
            autostart.ForeColor = Theme.Text;
            autostart.AutoSize = true;
            autostart.Margin = new Padding(0, 4, 0, 6);
            if (Native.IsPackaged)
            {
                // Store version: Windows manages the startup task (Settings > Apps > Startup)
                autostartStore.Margin = new Padding(0, 8, 0, 6);
                autostartStore.Click += (s, e) =>
                {
                    try { Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true }); }
                    catch (Exception ex) { Log.Error("startup settings", ex); }
                };
                AddRow(root, null, autostartStore);
            }
            else AddRow(root, null, autostart);

            var line = new Panel { Height = 1, BackColor = Color.FromArgb(60, 60, 68), Dock = DockStyle.Fill };
            AddFull(footer, line, new Padding(0, 10, 0, 10));
            status.MaximumSize = new Size(550, 0);
            AddFull(footer, status, new Padding(0, 0, 0, 2));
            error.ForeColor = Theme.Error;
            error.MaximumSize = new Size(550, 0);
            AddFull(footer, error, new Padding(0, 0, 0, 6));
            // a problem Windows causes and the user can fix: blocked save folder, capture border not allowed
            notice.ForeColor = Theme.PauseYellow;
            notice.MaximumSize = new Size(550, 0);
            AddFull(footer, notice, new Padding(0, 2, 0, 6));
            noticeButton.Click += (s, e) =>
            {
                if (noticeUri == null) return;
                try { Process.Start(new ProcessStartInfo(noticeUri) { UseShellExecute = true }); }
                catch (Exception ex) { Log.Error("open " + noticeUri, ex); }
            };
            AddFull(footer, noticeButton, new Padding(0, 0, 0, 10));
            notice.Visible = noticeButton.Visible = false;

            // bottom row: language on the left, actions on the right
            var bottom = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            language.TextImageRelation = TextImageRelation.ImageBeforeText;
            language.ImageAlign = ContentAlignment.MiddleLeft;
            language.TextAlign = ContentAlignment.MiddleLeft;
            language.Click += (s, e) => languageMenu.Show(language, new Point(0, language.Height));
            languageMenu.Renderer = new DarkMenuRenderer();
            languageMenu.ShowImageMargin = true;
            for (int i = 0; i < L.Codes.Length; i++)
            {
                string code = L.Codes[i];
                var item = new ToolStripMenuItem(L.Names[i], Flags.Make(code, 22, 15), (s, e) => ChangeLanguage(code));
                item.ImageScaling = ToolStripItemImageScaling.None;
                item.Tag = code;
                languageMenu.Items.Add(item);
            }
            bottom.Controls.Add(language, 0, 0);
            var actions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            save.Click += (s, e) => SaveSettings();
            close.Click += (s, e) => Close();
            logs.Click += (s, e) => OpenFolder(Native.VisibleLocalPath(Path.Combine("ShRePlay", "logs")));
            report.Click += (s, e) => app.ShowReport(null);
            about.Click += (s, e) => app.ShowAbout();
            foreach (Button icon in new[] { report, about })
            {
                // a fixed size just around the icon (set in UpdateBugIcon): an auto-sized Button stays at least 75 px wide,
                // and with two of them the bottom row ran into the language button in German and French
                icon.AutoSize = false;
                icon.Padding = Padding.Empty;
                icon.ImageAlign = ContentAlignment.MiddleCenter;
            }
            save.Margin = new Padding(0);
            actions.Controls.AddRange(new Control[] { save, close, logs, report, about });
            bottom.Controls.Add(actions, 1, 0);
            AddFull(footer, bottom, new Padding(0, 8, 0, 0));

            scroller.Controls.Add(root);
            Controls.Add(scroller);
            Controls.Add(footer);
            AcceptButton = save;
            CancelButton = close;

            LoadValues(app.CurrentSettings);
            ApplyTexts();
            statusTimer.Tick += (s, e) => RefreshStatus();
            statusTimer.Start();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.UseDarkTitleBar(Handle);
            Native.UseDarkScrollBars(scroller.Handle);
            UpdateBugIcon();
        }

        /// <summary>
        /// Bug and "i" icons, drawn for the screen's scaling, so they are not tiny at 150 %. The buttons are as tall as
        /// "Logs" (auto-sized, so always in real pixels) and a bit wider. Called again after auto-scaling and on DPI changes.
        /// </summary>
        void UpdateBugIcon()
        {
            Image old = report.Image, oldInfo = about.Image;
            float k = Ui.Scale(this);
            int size = (int)Math.Round(18 * k);
            report.Image = BugIcon.Make(size, Theme.Text);
            about.Image = InfoIcon.Make(size, Theme.Text);
            report.Size = about.Size = new Size(logs.Height + (int)Math.Round(4 * k), logs.Height);
            if (old != null) old.Dispose();
            if (oldInfo != null) oldInfo.Dispose();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            UpdateBugIcon();
            FitToScreen(true);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x02E0 /* WM_DPICHANGED: moved to a screen with other scaling */ && IsHandleCreated)
                BeginInvoke((Action)(() => { UpdateBugIcon(); FitToScreen(false); }));
        }

        /// <summary>As big as the settings need, but never taller than the screen: then the settings scroll.</summary>
        void FitToScreen(bool center)
        {
            if (!IsHandleCreated) return;
            Rectangle area = Screen.FromControl(this).WorkingArea;
            Size content = root.GetPreferredSize(Size.Empty);
            int chromeW = Width - ClientSize.Width, chromeH = Height - ClientSize.Height;
            int w = content.Width + Padding.Horizontal + scroller.Padding.Horizontal;
            footer.Width = content.Width;
            int footerH = footer.GetPreferredSize(new Size(content.Width, 0)).Height;
            int h = content.Height + footerH + Padding.Vertical;
            int maxH = area.Height - chromeH - 8;
            if (h > maxH)
            {
                h = maxH;
                w += SystemInformation.VerticalScrollBarWidth;   // room for the scroll bar, so no sideways one appears
            }
            w = Math.Min(w, area.Width - chromeW);
            ClientSize = new Size(w, h);
            if (center) Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + Math.Max(0, (area.Height - Height) / 2));
            else if (Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
        }

        /// <summary>
        /// TableLayoutPanel does not scale fixed column widths with the screen's DPI (fonts and controls do),
        /// so at 150 % the labels wrapped and the boxes got cut off.
        /// </summary>
        sealed class ScalingTable : TableLayoutPanel
        {
            protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
            {
                base.ScaleControl(factor, specified);
                foreach (ColumnStyle cs in ColumnStyles)
                    if (cs.SizeType == SizeType.Absolute) cs.Width *= factor.Width;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            statusTimer.Stop();
            tips.Dispose();
            base.OnFormClosed(e);
        }

        /// <summary>All visible text, so the language can change on the fly.</summary>
        void ApplyTexts()
        {
            SuspendLayout();
            Text = L.T("settings.title");
            subtitle.Text = L.T("settings.subtitle");
            lengthLabel.Text = L.T("length");
            lengthHint.Text = L.T("length.hint");
            lengthValue.Text = L.Duration(length.Seconds);
            length.Invalidate();
            hotkeyLabel.Text = L.T("hotkey");
            recordLabel.Text = L.T("hotkey.record");
            pauseLabel.Text = L.T("hotkey.pause");
            showLabel.Text = L.T("hotkey.show");
            quickClip.Text = L.T("btn.quick");
            stopButton.Text = L.T("btn.stop");
            foreach (HotkeyBox hb in new[] { hotkey, recordHotkey, pauseHotkey, showHotkey })
                if (!hb.Focused) hb.SetHotkey(hb.Mods, hb.Key);     // "Нет" / "None" in the new language
            autostartStore.Text = L.T("autostart.store");
            hotkeyHint.Text = L.T("hotkey.hint");
            monitorLabel.Text = L.T("monitor");
            resolutionLabel.Text = L.T("resolution");
            codecLabel.Text = L.T("codec");
            micLabel.Text = L.T("mic");
            micHint.Text = L.T("mic.hint");
            FillMics(SelectedMic());
            int ci = codec.SelectedIndex;
            codec.Items[0] = L.T("codec.h264");
            codec.Items[1] = L.T("codec.hevc");
            codec.SelectedIndex = ci;
            folderLabel.Text = L.T("folder");
            change.Text = L.T("folder.change");
            open.Text = L.T("folder.open");
            reset.Text = L.T("folder.default");
            folderHint.Text = L.T("folder.hint");
            tempLabel.Text = L.T("temp");
            tempChange.Text = L.T("folder.change");
            tempOpen.Text = L.T("folder.open");
            tempReset.Text = L.T("folder.default");
            autostart.Text = L.T("autostart");
            sound.Text = L.T("sound");
            soundHint.Text = L.T("sound.hint");
            save.Text = L.T("btn.save");
            close.Text = L.T("btn.close");
            logs.Text = L.T("btn.logs");
            tips.SetToolTip(report, L.T("report.button"));
            report.AccessibleName = L.T("report.button");
            tips.SetToolTip(about, L.T("about"));
            about.AccessibleName = L.T("about");
            language.Text = " " + L.Names[L.Index];
            Image old = language.Image;
            language.Image = Flags.Make(L.Code, 22, 15);
            if (old != null) old.Dispose();
            foreach (ToolStripMenuItem item in languageMenu.Items) item.Checked = (string)item.Tag == L.Code;

            // monitor names contain "Monitor"/"(main)" too
            int mi = monitor.SelectedIndex;
            monitor.Items.Clear();
            foreach (var m in monitors) monitor.Items.Add(m);
            if (mi >= 0 && mi < monitor.Items.Count) monitor.SelectedIndex = mi;

            UpdateHints();
            RefreshStatus();
            ResumeLayout(true);
        }

        void ChangeLanguage(string code)
        {
            if (code == L.Code) return;
            app.SetLanguage(code);
            ApplyTexts();
            FitToScreen(false);
        }

        void LoadValues(Settings s)
        {
            length.Seconds = s.BufferSeconds;
            hotkey.SetHotkey(s.HotkeyMods, s.HotkeyKey);
            recordHotkey.SetHotkey(s.RecordMods, s.RecordKey);
            pauseHotkey.SetHotkey(s.PauseMods, s.PauseKey);
            showHotkey.SetHotkey(s.ShowMods, s.ShowKey);

            monitors = Monitors.Enumerate();
            monitor.Items.Clear();
            foreach (var m in monitors) monitor.Items.Add(m);
            MonitorInfo picked = Monitors.Pick(monitors, s.MonitorDevice);
            if (picked != null) monitor.SelectedItem = picked;

            resolution.SelectedIndex = Math.Max(0, Array.IndexOf(Settings.ResolutionChoices, s.Resolution));
            codec.SelectedIndex = s.IsHevc ? 1 : 0;
            FillMics(s.Mic);
            chosenFolder = s.SaveFolder;
            ShowFolder();
            chosenTemp = s.TempFolder;
            ShowTempFolder();
            autostart.Checked = s.AutoStart;
            sound.Checked = s.Sound;
        }

        void ShowFolder()
        {
            folder.Text = new Settings { SaveFolder = chosenFolder }.EffectiveSaveFolder;
        }

        /// <summary>Where the temporary files really go: ShRePlay's own folder inside the chosen one.</summary>
        void ShowTempFolder()
        {
            tempFolder.Text = string.IsNullOrWhiteSpace(chosenTemp) ? Native.VisibleLocalPath("ShRePlay") : Recorder.TempRootFor(chosenTemp);
        }

        /// <summary>Output height for the size estimates: never above the monitor's own.</summary>
        int SelectedHeight()
        {
            var m = monitor.SelectedItem as MonitorInfo;
            int res = resolution.SelectedIndex >= 0 ? Settings.ResolutionChoices[resolution.SelectedIndex] : 1440;
            return m != null && m.Height < res ? m.Height : res;
        }

        void UpdateHints()
        {
            var m = monitor.SelectedItem as MonitorInfo;
            int res = resolution.SelectedIndex >= 0 ? Settings.ResolutionChoices[resolution.SelectedIndex] : 1440;
            int actual = res;
            if (m != null && m.Height < res)
            {
                actual = m.Height;
                resolutionHint.Text = L.F("res.lower", m.Width, m.Height);
            }
            else if (m != null && m.Height > res)
                resolutionHint.Text = L.F("res.scale", m.Width, m.Height, res);
            else
                resolutionHint.Text = L.T("res.native");
            bool hevc = codec.SelectedIndex == 1;
            sizeHint.Text = L.F(SelectedMic() == AudioPipeWriter.MicNone ? "size.hint" : "size.hint.mic",
                                Recorder.MegabytesPerMinute(hevc, actual));
            // honest numbers: the buffer is small, but it is written all the time
            tempHint.ForeColor = tempError != null ? Theme.Error : Theme.Muted;
            tempHint.Text = tempError ?? L.F("temp.hint", L.Gigabytes(Recorder.BufferBytes(hevc, actual, length.Seconds)),
                                               L.Gigabytes(Recorder.MegabytesPerMinute(hevc, actual) * 60L * 1000000));
        }

        sealed class MicItem
        {
            public string Id, Text;
            public override string ToString() { return Text; }
        }

        /// <summary>Windows default (with its name), every microphone, "no microphone".</summary>
        void FillMics(string selected)
        {
            if (selected == null) selected = "";
            string defaultId;
            List<AudioDevices.Device> devices = AudioDevices.Microphones(out defaultId);
            string defaultName = null;
            foreach (var d in devices) if (d.Id == defaultId) defaultName = d.Name;
            mic.BeginUpdate();
            mic.Items.Clear();
            mic.Items.Add(new MicItem { Id = "", Text = defaultName != null ? L.F("mic.default", defaultName) : L.T("mic.default.none") });
            MicItem pick = selected == "" ? (MicItem)mic.Items[0] : null;
            foreach (var d in devices)
            {
                var item = new MicItem { Id = d.Id, Text = d.Name };
                mic.Items.Add(item);
                if (d.Id == selected) pick = item;
            }
            var none = new MicItem { Id = AudioPipeWriter.MicNone, Text = L.T("mic.none") };
            mic.Items.Add(none);
            if (selected == AudioPipeWriter.MicNone) pick = none;
            if (pick == null)
            {
                pick = new MicItem { Id = selected, Text = L.T("mic.missing") };    // chosen one is unplugged
                mic.Items.Insert(1, pick);
            }
            mic.SelectedItem = pick;
            mic.EndUpdate();
        }

        string SelectedMic()
        {
            var item = mic.SelectedItem as MicItem;
            return item != null ? item.Id : "";
        }

        void ChooseFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = L.T("folder.dialog");
                dlg.ShowNewFolderButton = true;
                dlg.SelectedPath = folder.Text;
                if (dlg.ShowDialog(this) == DialogResult.OK) { chosenFolder = dlg.SelectedPath; ShowFolder(); }
            }
        }

        void ChooseTempFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = L.T("temp.dialog");
                dlg.ShowNewFolderButton = true;
                if (!string.IsNullOrWhiteSpace(chosenTemp)) dlg.SelectedPath = chosenTemp;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                string picked = dlg.SelectedPath;
                // a folder in ShRePlay's own temporary files means the default place (e.g. "D:\X\ShRePlay temp" picked again)
                if (string.Equals(Path.GetFileName(picked.TrimEnd('\\')), Recorder.TempSubfolder, StringComparison.OrdinalIgnoreCase))
                    picked = Path.GetDirectoryName(picked.TrimEnd('\\')) ?? picked;
                Cursor = Cursors.WaitCursor;
                try { tempError = Recorder.CheckTempFolder(picked, Recorder.TempBytesNeeded(codec.SelectedIndex == 1, SelectedHeight(), length.Seconds), false); }
                finally { Cursor = Cursors.Default; }
                if (tempError == null)
                {
                    chosenTemp = picked;
                    ShowTempFolder();
                }
                UpdateHints();
                FitToScreen(false);
            }
        }

        static void OpenFolder(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) path = new Settings().EffectiveSaveFolder;
                Directory.CreateDirectory(path);
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception ex) { Log.Error("open folder", ex); }
        }

        void SaveSettings()
        {
            Settings s = app.CurrentSettings.Clone();
            s.BufferSeconds = length.Seconds;
            s.HotkeyMods = hotkey.Mods;
            s.HotkeyKey = hotkey.Key;
            s.RecordMods = recordHotkey.Mods;
            s.RecordKey = recordHotkey.Key;
            s.PauseMods = pauseHotkey.Mods;
            s.PauseKey = pauseHotkey.Key;
            s.ShowMods = showHotkey.Mods;
            s.ShowKey = showHotkey.Key;
            var m = monitor.SelectedItem as MonitorInfo;
            if (m != null) s.MonitorDevice = m.Primary ? "" : (m.DevicePath.Length > 0 ? m.DevicePath : m.DeviceName);
            s.Resolution = Settings.ResolutionChoices[Math.Max(0, resolution.SelectedIndex)];
            s.Codec = codec.SelectedIndex == 1 ? "hevc" : "h264";
            s.Mic = SelectedMic();
            s.SaveFolder = chosenFolder ?? "";
            s.TempFolder = chosenTemp ?? "";
            s.AutoStart = autostart.Checked;
            s.Sound = sound.Checked;

            saveError = app.ApplySettings(s);
            if (saveError == null) Close();
            else RefreshStatus();
        }

        public void RefreshStatus()
        {
            if (IsDisposed) return;
            Recorder r = app.Recorder;
            string err = saveError;
            UpdateRecordButtons(r);
            if (r.ManualRecording && err == null && !r.IsRecording) err = r.LastError;   // e.g. ffmpeg.exe was closed
            if (r.ManualRecording && r.ManualPaused)
            {
                status.ForeColor = Theme.PauseYellow;
                status.Text = L.F("status.paused", Recorder.FormatDuration((int)r.ManualElapsed.TotalSeconds), r.Describe());
            }
            else if (r.ManualRecording)
            {
                status.ForeColor = Theme.RecordRed;
                status.Text = L.F("status.rec", Recorder.FormatDuration((int)r.ManualElapsed.TotalSeconds), r.Describe());
            }
            else if (r.IsRecording)
            {
                status.ForeColor = Theme.Accent;
                status.Text = L.F("status.on", r.Describe());
            }
            else if (r.IsStarting)
            {
                status.ForeColor = Theme.Starting;
                status.Text = L.T("status.starting");
                if (err == null) err = r.LastError;
            }
            else
            {
                status.ForeColor = Theme.Error;
                status.Text = L.T("status.off");
                if (err == null) err = r.LastError;
            }
            error.Text = err ?? "";
            error.Visible = !string.IsNullOrEmpty(err);

            string text = null, button = null, uri = null;
            if (r.BlockedFolder != null)
            {
                text = L.F("notice.cfa", r.BlockedFolder, Recorder.BackupRoot);
                button = L.T("notice.cfa.btn");
                uri = "windowsdefender://allowappthroughfolder/";
            }
            else if (r.TempFallbackFor != null)
            {
                text = L.F("temp.notice", r.TempFallbackFor, r.TempProblem);
            }
            else if (app.BorderDenied)
            {
                text = L.T("notice.border");
                button = L.T("notice.border.btn");
                uri = CaptureAccess.BorderSettingsUri;
            }
            bool changed = (text != null) != notice.Visible || (text != null && text != notice.Text);
            notice.Text = text ?? "";
            noticeButton.Text = button ?? "";
            noticeUri = uri;
            notice.Visible = text != null;
            noticeButton.Visible = text != null && button != null;
            if (changed && IsHandleCreated && Visible) FitToScreen(false);
        }

        /// <summary>Record → Pause (yellow) ↔ Resume (green), plus a red Stop while a recording is on.</summary>
        void UpdateRecordButtons(Recorder r)
        {
            bool rec = r.ManualRecording, paused = rec && r.ManualPaused;
            string text = L.T(paused ? "btn.resume" : rec ? "btn.pause" : "btn.rec");
            Color back = rec && !paused ? Theme.PauseYellow : Theme.Accent;
            if (recordButton.Text != text) recordButton.Text = text;
            if (recordButton.BackColor != back)
            {
                recordButton.BackColor = back;
                recordButton.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.25f);
                recordButton.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(back, 0.05f);
            }
            if (stopButton.Visible != rec) stopButton.Visible = rec;
        }

        static FlowLayoutPanel HotkeyRow(HotkeyBox box, params Button[] buttons)
        {
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            row.Controls.Add(box);
            foreach (Button b in buttons)
            {
                b.Margin = new Padding(6, 3, 0, 0);
                row.Controls.Add(b);
            }
            return row;
        }

        // ---------- small control factories ----------

        static Button MakeColorButton(Color back, Color fore)
        {
            var b = new Button
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                BackColor = back,
                ForeColor = fore,
                Padding = new Padding(8, 0, 8, 0),
                MinimumSize = new Size(0, 26),
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI Semibold", 9f),
                UseMnemonic = false,
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = ControlPaint.Light(back, 0.25f);
            b.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(back, 0.05f);
            return b;
        }

        static ComboBox MakeCombo()
        {
            return new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Input,
                ForeColor = Theme.Text,
                Width = 220,
                Margin = new Padding(0, 4, 0, 4),
            };
        }

        static Label MakeLabel(string text, bool muted)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = muted ? Theme.Muted : Theme.Text,
                Margin = new Padding(0, muted ? 0 : 8, 0, muted ? 6 : 0),
                MaximumSize = muted ? new Size(380, 0) : Size.Empty,
            };
        }

        static Button MakeButton(bool primary)
        {
            var b = new Button
            {
                AutoSize = true,
                FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Theme.Accent : Theme.Input,
                ForeColor = primary ? Color.Black : Theme.Text,
                Padding = new Padding(10, 3, 10, 3),
                Margin = new Padding(0, 0, 8, 0),
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        static void AddRow(TableLayoutPanel t, Label label, Control c)
        {
            int row = t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            if (label != null)
            {
                label.Margin = new Padding(0, 8, 10, 0);
                t.Controls.Add(label, 0, row);
            }
            t.Controls.Add(c, 1, row);
        }

        static void AddFull(TableLayoutPanel t, Control c, Padding margin)
        {
            int row = t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            c.Margin = margin;
            t.Controls.Add(c, 0, row);
            t.SetColumnSpan(c, 2);
        }
    }
}
