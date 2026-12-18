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

    internal sealed class SettingsForm : Form, IMessageFilter
    {
        // column widths at 100 % (scaled with the screen): labels | boxes and hints
        const int LabelW = 160, FieldW = 450, FullW = LabelW + FieldW;
        const float BaseFontSize = 9.5f;
        readonly int systemDpi;

        readonly TrayApp app;
        readonly LengthSlider length = new LengthSlider();
        readonly Label lengthValue = MakeLabel("", false);
        readonly HotkeyBox hotkey = new HotkeyBox();
        readonly HotkeyBox recordHotkey = new HotkeyBox();
        readonly HotkeyBox pauseHotkey = new HotkeyBox();
        readonly HotkeyBox showHotkey = new HotkeyBox();
        readonly Label recordLabel = MakeLabel("", false);
        readonly Label pauseLabel = MakeLabel("", false), showLabel = MakeLabel("", false);
        readonly BigButton clipBig = new BigButton(), recordBig = new BigButton();
        readonly BigButton pauseBig = new BigButton(), stopBig = new BigButton();     // instead of Record while recording
        Control recordPair;
        readonly Button openClips = MakeButton(false);
        readonly Button back = MakeIconButton(), gear = MakeIconButton();
        bool onSettings;
        readonly Button autostartStore = MakeButton(false);
        readonly ComboBox monitor = MakeCombo();
        readonly ComboBox resolution = MakeCombo();
        readonly ComboBox codec = MakeCombo();
        readonly ComboBox mic = MakeCombo();
        readonly Label micLabel = MakeLabel("", false), micHint = MakeLabel("", true);
        // the same two choices on the settings page too, where people look for them: each pair always shows one choice
        readonly ComboBox monitorSet = MakeCombo(), micSet = MakeCombo();
        readonly Label monitorSetLabel = MakeLabel("", false), micSetLabel = MakeLabel("", false), micSetHint = MakeLabel("", true);
        bool fillingPairs;      // both lists of a pair are being filled: do not copy the choice across halfway
        readonly TextBox folder = new TextBox();
        readonly TextBox tempFolder = new TextBox();
        readonly CheckBox autostart = new CheckBox();
        readonly CheckBox sound = new CheckBox();
        readonly CheckBox ramBuffer = new CheckBox();       // the buffer in memory instead of the temporary files folder
        readonly ComboBox idlePause = MakeCombo();          // pause the buffer when nobody is at the computer
        readonly Label idleLabel = MakeLabel("", false), idleHint = MakeLabel("", true);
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
        string noticeSelect;    // or a file the notice's button shows in Explorer
        readonly Button change = MakeButton(false), open = MakeButton(false), reset = MakeButton(false);
        readonly Button tempChange = MakeButton(false), tempOpen = MakeButton(false), tempReset = MakeButton(false);
        readonly SteadyButton save = StyleButton(new SteadyButton(), true);     // "Save" / "Saved ✓", one width
        readonly Button close = MakeButton(false), logs = MakeButton(false);
        readonly Button report = MakeButton(false);     // bug icon: "Report a problem"
        readonly Button about = MakeButton(false);      // "i" icon: About ShRePlay
        readonly ToolTip tips = new ToolTip();
        readonly Button language = MakeButton(false);
        readonly ContextMenuStrip languageMenu = new ContextMenuStrip();
        readonly TableLayoutPanel mainPage, settingsPage, footer, top;
        readonly Panel scroller;
        readonly Timer statusTimer = new Timer { Interval = 1000 };
        List<MonitorInfo> monitors = new List<MonitorInfo>();
        string chosenFolder;
        string chosenTemp;
        string tempError;       // why the folder just picked for temporary files does not work
        string saveError;
        string savedState;      // what the window's values were when loaded or last saved (StateOf)
        bool savedHere;         // something was saved in this window: "Saved ✓" while nothing has changed since

        /// <summary>
        /// One window, two pages. The main page is for using ShRePlay: status, big buttons to save a clip and record,
        /// what is recorded (monitor, microphone). The settings page (gear, top right) has what is set once, and the monitor
        /// and microphone again (two lists each, always showing the same choice); the arrow top left comes back.
        /// Switching pages keeps unsaved changes; "Save" below applies both pages and leaves the window open ("Saved ✓");
        /// closing it with changes not saved asks first.
        /// </summary>
        public SettingsForm(TrayApp app, bool openSettings = false)
        {
            this.app = app;
            Icon = TrayApp.AppIcon;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", BaseFontSize);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            // Placed on the screen with the mouse pointer (as CenterScreen would) before the window exists, so Windows
            // makes it there with that screen's scaling. With CenterScreen it was made on the main screen and only then
            // moved: on the author's 100 % monitor it kept the 150 % of the main one. OnLoad centres it properly.
            StartPosition = FormStartPosition.Manual;
            Rectangle startArea = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(startArea.Left + Math.Max(0, (startArea.Width - Width) / 2), startArea.Top + Math.Max(0, (startArea.Height - Height) / 2));
            // No WinForms autoscaling: it proved unreliable under per-monitor DPI (.NET 4.8 on the author's PC: at a
            // system DPI of 144 nothing was scaled, on a move between monitors some parts were scaled twice).
            // The window scales itself from its 100 % values instead, see ApplyDpi.
            AutoScaleMode = AutoScaleMode.None;
            systemDpi = SystemDpi();
            Padding = new Padding(20, 10, 6, 14);

            // top: [← back] title [⚙ settings]; stays put while the page below scrolls
            top = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = new Padding(0), Padding = new Padding(0, 0, 0, 4) };
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            header.Font = new Font("Segoe UI Semibold", 15f);
            header.Anchor = AnchorStyles.Left;
            header.Margin = new Padding(0);
            back.Anchor = AnchorStyles.Left;
            back.Margin = new Padding(0, 0, 8, 0);
            gear.Anchor = AnchorStyles.Right;
            back.Click += (s, e) => ShowPage(false);
            gear.Click += (s, e) => ShowPage(true);
            top.Controls.Add(back, 0, 0);
            top.Controls.Add(header, 1, 0);
            top.Controls.Add(gear, 2, 0);

            // Pages scroll when the screen is too small (e.g. 1920×1200 at 150 %); the top and the buttons below stay.
            mainPage = NewPage();
            settingsPage = NewPage();
            footer = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Bottom, Margin = new Padding(0) };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelW));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, FieldW));
            scroller = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = new Padding(0), Padding = new Padding(0, 0, 14, 0) };

            // ---------- main page ----------
            subtitle.MaximumSize = new Size(FullW, 0);
            AddFull(mainPage, subtitle, new Padding(2, 0, 0, 12));
            status.MaximumSize = new Size(FullW, 0);
            AddFull(mainPage, status, new Padding(0, 0, 0, 8));

            // big buttons: they act right away, like the hotkeys (no need to press "Save").
            // Right half: Record, or Pause/Resume + Stop while a recording is on (the clip button never moves).
            var buttons = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Size = new Size(FullW, 76), Margin = new Padding(0) };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            buttons.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var recordSlot = new Panel { Dock = DockStyle.Fill, Margin = new Padding(5, 0, 0, 0) };
            var recordPair = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0) };
            recordPair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            recordPair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            recordPair.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            clipBig.Dock = recordBig.Dock = pauseBig.Dock = stopBig.Dock = DockStyle.Fill;
            clipBig.Margin = new Padding(0, 0, 5, 0);
            pauseBig.Margin = new Padding(0, 0, 4, 0);
            pauseBig.Stacked = stopBig.Stacked = true;
            stopBig.Margin = new Padding(4, 0, 0, 0);
            clipBig.Click += (s, e) => app.QuickClip();
            recordBig.Click += (s, e) => app.StartRecording();
            pauseBig.Click += (s, e) => app.PauseOrResume();
            stopBig.Click += (s, e) => app.StopRecording();
            recordPair.Controls.Add(pauseBig, 0, 0);
            recordPair.Controls.Add(stopBig, 1, 0);
            recordPair.Visible = false;
            recordSlot.Controls.Add(recordBig);
            recordSlot.Controls.Add(recordPair);
            this.recordPair = recordPair;
            buttons.Controls.Add(clipBig, 0, 0);
            buttons.Controls.Add(recordSlot, 1, 0);
            AddFull(mainPage, buttons, new Padding(0, 0, 0, 8));
            openClips.Margin = new Padding(0, 0, 0, 10);
            openClips.Click += (s, e) => OpenFolder(app.CurrentSettings.EffectiveSaveFolder);   // where clips really go now
            AddFull(mainPage, openClips, openClips.Margin);

            // what gets recorded: may change between sessions (another monitor, a headset), so it is on the main page;
            // the settings page has it too (below), because that is where people look for it
            monitor.Width = monitorSet.Width = FieldW;
            monitor.SelectedIndexChanged += (s, e) => UpdateHints();
            AddRow(mainPage, monitorLabel, monitor);
            mic.Width = micSet.Width = FieldW;
            mic.SelectedIndexChanged += (s, e) => UpdateHints();
            AddRow(mainPage, micLabel, mic);
            AddRow(mainPage, null, micHint);
            // what the window reads and saves is the main page's pair; a choice on the settings page goes there too
            Pair(monitor, monitorSet);
            Pair(mic, micSet);

            // ---------- settings page: set once ----------
            // clip length: slider + value
            length.Width = FieldW - 130;    // room for "2 min 30 sec" next to it
            length.BackColor = Theme.Back;
            length.Margin = new Padding(0, 4, 0, 0);
            length.ValueChanged += (s, e) => { lengthValue.Text = L.Duration(length.Seconds); UpdateHints(); };
            lengthValue.Font = new Font("Segoe UI Semibold", 10f);
            lengthValue.Margin = new Padding(8, 6, 0, 0);
            var lengthRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            lengthRow.Controls.Add(length);
            lengthRow.Controls.Add(lengthValue);
            AddRow(settingsPage, lengthLabel, lengthRow);
            AddRow(settingsPage, null, lengthHint);

            foreach (HotkeyBox hb in new[] { hotkey, recordHotkey, pauseHotkey, showHotkey })
            {
                hb.BackColor = Theme.Input;
                hb.ForeColor = Theme.Text;
                hb.BorderStyle = BorderStyle.FixedSingle;
                hb.Width = 130;
                hb.Margin = new Padding(0, 4, 0, 2);
                hb.Enter += (s, e) => app.SuspendHotkey();
                hb.Leave += (s, e) => app.ResumeHotkey();
            }
            // four hotkeys in two rows of two: two rows less, so the page fits a 150 % laptop screen without scrolling
            var keys = new TableLayoutPanel { ColumnCount = 4, RowCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
            keys.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelW));
            for (int c = 0; c < 3; c++) keys.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            keys.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            keys.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Label[] keyLabels = { hotkeyLabel, recordLabel, pauseLabel, showLabel };
            HotkeyBox[] keyBoxes = { hotkey, recordHotkey, pauseHotkey, showHotkey };
            for (int k = 0; k < 4; k++)
            {
                int col = (k % 2) * 2, row = k / 2;
                keyLabels[k].Margin = new Padding(col == 0 ? 0 : 20, 8, 10, 0);
                keys.Controls.Add(keyLabels[k], col, row);
                keys.Controls.Add(keyBoxes[k], col + 1, row);
            }
            AddFull(settingsPage, keys, new Padding(0));
            AddRow(settingsPage, null, hotkeyHint);

            // what is recorded and how: monitor, resolution (its hint depends on the monitor), codec with the size per
            // minute, microphone (the size hint says whether it is in)
            AddRow(settingsPage, monitorSetLabel, monitorSet);
            foreach (int r in Settings.ResolutionChoices) resolution.Items.Add(r + "p");
            resolution.SelectedIndexChanged += (s, e) => UpdateHints();
            AddRow(settingsPage, resolutionLabel, resolution);
            AddRow(settingsPage, null, resolutionHint);

            codec.Items.Add("");
            codec.Items.Add("");
            codec.Width = 270;      // es "HEVC (H.265) — archivos más pequeños" needs 244 px of text at 100 % (260 left 238)
            codec.SelectedIndexChanged += (s, e) => UpdateHints();
            AddRow(settingsPage, codecLabel, codec);
            AddRow(settingsPage, null, sizeHint);
            AddRow(settingsPage, micSetLabel, micSet);
            AddRow(settingsPage, null, micSetHint);

            AddRow(settingsPage, folderLabel, folder);
            var folderButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 4), WrapContents = false };
            change.Click += (s, e) => ChooseFolder();
            open.Click += (s, e) => OpenFolder(folder.Text);
            reset.Click += (s, e) => { chosenFolder = ""; ShowFolder(); };
            folderButtons.Controls.AddRange(new Control[] { change, open, reset });
            AddRow(settingsPage, null, folderButtons);
            AddRow(settingsPage, null, folderHint);

            // temporary files: the buffer pieces and clips being put together (like ShadowPlay's "Temporary files")
            foreach (TextBox box in new[] { folder, tempFolder })
            {
                box.ReadOnly = true;
                box.BackColor = Theme.Input;
                box.ForeColor = Theme.Text;
                box.BorderStyle = BorderStyle.FixedSingle;
                box.Width = FieldW;
            }
            AddRow(settingsPage, tempLabel, tempFolder);
            var tempButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 0, 0, 4), WrapContents = false };
            tempChange.Click += (s, e) => ChooseTempFolder();
            tempOpen.Click += (s, e) => OpenFolder(tempFolder.Text);
            tempReset.Click += (s, e) => { chosenTemp = ""; tempError = null; ShowTempFolder(); UpdateHints(); };
            tempButtons.Controls.AddRange(new Control[] { tempChange, tempOpen, tempReset });
            AddRow(settingsPage, null, tempButtons);
            // right under the folder: what goes there (the hint below says how much, on the disk or in memory)
            ramBuffer.ForeColor = Theme.Text;
            ramBuffer.AutoSize = true;
            ramBuffer.Margin = new Padding(0, 2, 0, 2);
            ramBuffer.CheckedChanged += (s, e) => { UpdateHints(); FitToScreen(false); };
            AddRow(settingsPage, null, ramBuffer);
            AddRow(settingsPage, null, tempHint);
            foreach (int m in Settings.IdleChoices) idlePause.Items.Add("");
            idlePause.Width = 220;
            AddRow(settingsPage, idleLabel, idlePause);
            AddRow(settingsPage, null, idleHint);

            sound.ForeColor = Theme.Text;
            sound.AutoSize = true;
            sound.Margin = new Padding(0, 6, 0, 0);
            AddRow(settingsPage, null, sound);
            soundHint.Margin = new Padding(18, 0, 0, 2);
            soundHint.MaximumSize = new Size(FieldW - 18, 0);
            AddRow(settingsPage, null, soundHint);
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
                AddRow(settingsPage, null, autostartStore);
            }
            else AddRow(settingsPage, null, autostart);

            // ---------- bottom, the same on both pages ----------
            var line = new Panel { Height = 1, BackColor = Color.FromArgb(60, 60, 68), Dock = DockStyle.Fill };
            AddFull(footer, line, new Padding(0, 6, 0, 6));
            error.ForeColor = Theme.Error;
            error.MaximumSize = new Size(FullW, 0);
            AddFull(footer, error, new Padding(0, 0, 0, 6));
            // a problem Windows causes and the user can fix: blocked save folder, capture border not allowed
            notice.ForeColor = Theme.PauseYellow;
            notice.MaximumSize = new Size(FullW, 0);
            AddFull(footer, notice, new Padding(0, 2, 0, 6));
            noticeButton.Click += (s, e) =>
            {
                if (noticeSelect != null)
                {
                    try { Process.Start("explorer.exe", "/select,\"" + noticeSelect + "\""); }
                    catch (Exception ex) { Log.Error("show " + noticeSelect, ex); }
                    return;
                }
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
            close.Click += (s, e) => Close();       // asks first if something was changed and not saved (OnFormClosing)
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
            AddFull(footer, bottom, new Padding(0, 4, 0, 0));

            scroller.Controls.Add(mainPage);
            scroller.Controls.Add(settingsPage);
            // fonts and sizes can still change after the window is shown (scaling): fit again whenever they do
            mainPage.SizeChanged += (s, e) => { if (!onSettings) QueueFit(); };
            settingsPage.SizeChanged += (s, e) => { if (onSettings) QueueFit(); };
            top.SizeChanged += (s, e) => QueueFit();
            footer.SizeChanged += (s, e) => QueueFit();
            Controls.Add(scroller);
            Controls.Add(footer);
            Controls.Add(top);
            AcceptButton = save;
            CancelButton = close;

            LoadValues(app.CurrentSettings);
            onSettings = openSettings;
            ApplyPage();
            ApplyTexts();
            // "Save" turns green as soon as anything differs from what is saved (and grey again if it is changed back)
            savedState = StateOf(FromForm());
            EventHandler changed = (s, e) => UpdateSaveButton();
            length.ValueChanged += changed;
            foreach (HotkeyBox hb in new[] { hotkey, recordHotkey, pauseHotkey, showHotkey }) hb.Changed += changed;
            foreach (ComboBox box in new[] { monitor, mic, resolution, codec }) box.SelectedIndexChanged += changed;
            autostart.CheckedChanged += changed;
            sound.CheckedChanged += changed;
            ramBuffer.CheckedChanged += changed;
            idlePause.SelectedIndexChanged += changed;
            UpdateSaveButton();
            statusTimer.Tick += (s, e) => RefreshStatus();
            statusTimer.Start();
        }

        TableLayoutPanel NewPage()
        {
            var page = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Location = new Point(0, 0), Margin = new Padding(0) };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelW));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, FieldW));
            return page;
        }

        /// <summary>Switches between the main page and the settings page, in the same window.</summary>
        public void ShowPage(bool settings)
        {
            if (settings == onSettings) return;
            onSettings = settings;
            ApplyPage();
            if (!IsHandleCreated) return;
            FitToScreen(false);
            // keyboard: Enter on the arrow goes straight back, Enter on the gear straight in again
            if (settings) back.Focus(); else gear.Focus();
        }

        void ApplyPage()
        {
            SuspendLayout();
            scroller.AutoScrollPosition = Point.Empty;
            mainPage.Visible = !onSettings;
            settingsPage.Visible = onSettings;
            back.Visible = onSettings;
            gear.Visible = !onSettings;
            header.Text = onSettings ? L.T("settings.page") : "ShRePlay";
            Text = onSettings ? L.T("settings.title") : "ShRePlay";
            ResumeLayout(true);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Esc or Alt+← on the settings page goes back instead of closing the window
            // (a hotkey box being set handles Esc itself before it gets here)
            if (onSettings && (keyData == Keys.Escape || keyData == (Keys.Alt | Keys.Left) || keyData == Keys.BrowserBack))
            {
                ShowPage(false);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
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
            float k = IconScale();
            UpdateIcons(k);
            report.Size = about.Size = new Size(logs.Height + (int)Math.Round(4 * k), logs.Height);
        }

        /// <summary>The scaling the window is laid out for; icons follow it, not the screen it is passing over.</summary>
        float IconScale() { return appliedDpi > 0 ? appliedDpi / 96f : Ui.Scale(this); }

        /// <summary>
        /// All pictures on buttons. Done before the layout when the scaling changes: the language button is auto-sized
        /// and only grows, so with the old, bigger flag it stayed too big after a move to a screen with less scaling.
        /// </summary>
        void UpdateIcons(float k)
        {
            Image old = report.Image, oldInfo = about.Image;
            int size = (int)Math.Round(18 * k);
            report.Image = BugIcon.Make(size, Theme.Text);
            about.Image = InfoIcon.Make(size, Theme.Text);
            if (old != null) old.Dispose();
            if (oldInfo != null) oldInfo.Dispose();
            UpdateFlag(k);
            // gear and back arrow at the top: a bit bigger, they are what you look for to move between pages
            Image oldGear = gear.Image, oldBack = back.Image;
            int nav = (int)Math.Round(20 * k);
            gear.Image = NavIcons.Gear(nav, Theme.Text);
            back.Image = NavIcons.Back(nav, Theme.Text);
            gear.Size = back.Size = new Size((int)Math.Round(34 * k), (int)Math.Round(34 * k));
            if (oldGear != null) oldGear.Dispose();
            if (oldBack != null) oldBack.Dispose();
        }


        /// <summary>The flag on the language button, drawn for the screen's scaling like the other icons.</summary>
        void UpdateFlag() { UpdateFlag(IconScale()); }

        void UpdateFlag(float k)
        {
            Image old = language.Image;
            language.Image = Flags.Make(L.Code, (int)Math.Round(22 * k), (int)Math.Round(15 * k));
            if (old != null) old.Dispose();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyDpi(WindowDpi());
            UpdateBugIcon();
            FitToScreen(true);
        }

        /// <summary>System DPI: the one GDI draws font points with (fixed for the process, set when it started).</summary>
        static int SystemDpi()
        {
            try { using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) return (int)Math.Round(g.DpiY); }
            catch { return 96; }
        }

        /// <summary>DPI of the screen the window is on, as Windows sees it now.</summary>
        int WindowDpi() { return (int)Math.Round(96 * Ui.Scale(this)); }

        // ---------- scaling ----------
        // Everything is set from its 100 % value each time (never multiplied by a factor), so moving back and forth
        // between monitors cannot add up, and whatever WinForms did on its own in between is simply overwritten.

        int appliedDpi;
        Dictionary<Control, float> designFonts;                 // controls with a font of their own -> size at 100 %
        Dictionary<Control, Padding[]> designSpacing;           // margin, padding
        Dictionary<Control, Size[]> designLimits;               // minimum size, maximum size (wrap width of hints)
        Dictionary<Control, Size> designSize;                   // sizes set in code (fixed buttons, boxes, slider)
        Dictionary<Control, bool> designWidthOnly;              // text boxes: their height follows the font
        Dictionary<TableLayoutPanel, float[]> designColumns;    // fixed column widths (0 = not fixed)
        Padding designPadding;

        void RecordDesign(List<Control> all)
        {
            designFonts = new Dictionary<Control, float>();
            designSpacing = new Dictionary<Control, Padding[]>();
            designLimits = new Dictionary<Control, Size[]>();
            designSize = new Dictionary<Control, Size>();
            designWidthOnly = new Dictionary<Control, bool>();
            designColumns = new Dictionary<TableLayoutPanel, float[]>();
            foreach (Control c in all)
            {
                if (!ReferenceEquals(c.Font, c.Parent.Font)) designFonts[c] = c.Font.Size;
                designSpacing[c] = new[] { c.Margin, c.Padding };
                if (c.MinimumSize != Size.Empty || c.MaximumSize != Size.Empty) designLimits[c] = new[] { c.MinimumSize, c.MaximumSize };
                if (c is TextBoxBase) designWidthOnly[c] = true;   // a list's height is set too: Windows keeps it to the font anyway, mono does not
                if ((!c.AutoSize || c is TextBoxBase) && c.Dock != DockStyle.Fill) designSize[c] = c.Size;
                var t = c as TableLayoutPanel;
                if (t != null)
                {
                    var cols = new float[t.ColumnStyles.Count];
                    for (int i = 0; i < cols.Length; i++)
                        cols[i] = t.ColumnStyles[i].SizeType == SizeType.Absolute ? t.ColumnStyles[i].Width : 0f;
                    designColumns[t] = cols;
                }
            }
            designPadding = Padding;
        }

        /// <summary>
        /// Scales the window's contents for a screen of <paramref name="dpi"/>: sizes, margins, columns and wrap widths
        /// by dpi / 96, fonts by dpi / system DPI (WinForms draws points at the system DPI, whatever the screen).
        /// </summary>
        void ApplyDpi(int dpi)
        {
            try
            {
                var all = AllControls();
                if (designFonts == null) RecordDesign(all);     // first call (OnLoad): everything is still at 100 %
                if (dpi <= 0) dpi = 96;
                float k = dpi / 96f, f = dpi / (float)Math.Max(1, systemDpi);
                if (dpi != appliedDpi)
                    Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "window scaling: screen dpi {0} (was {1}), system dpi {2}, WinForms says {3}: layout x{4:0.00}, fonts x{5:0.00}",
                        dpi, appliedDpi, systemDpi, DeviceDpiSafe(), k, f));
                appliedDpi = dpi;

                // every container waits until everything is set: one layout pass instead of hundreds
                // (each font, margin and size change would lay out its table again)
                var containers = all.FindAll(c => c.Controls.Count > 0);
                SuspendLayout();
                foreach (Control c in containers) c.SuspendLayout();
                try
                {
                    Font = new Font(Font.FontFamily, BaseFontSize * f, Font.Style);
                    foreach (var kv in designFonts)
                        kv.Key.Font = new Font(kv.Key.Font.FontFamily, kv.Value * f, kv.Key.Font.Style);
                    foreach (Control c in all)
                    {
                        if (designSpacing.ContainsKey(c))
                        {
                            c.Margin = ScalePadding(designSpacing[c][0], k);
                            c.Padding = ScalePadding(designSpacing[c][1], k);
                        }
                        Size[] lim;
                        if (designLimits.TryGetValue(c, out lim))
                        {
                            c.MinimumSize = ScaleSize(lim[0], k);
                            c.MaximumSize = ScaleSize(lim[1], k);
                        }
                        Size size;
                        if (designSize.TryGetValue(c, out size))
                        {
                            Size want = ScaleSize(size, k);
                            if (designWidthOnly.ContainsKey(c)) c.Width = want.Width;
                            else if (c.Dock == DockStyle.Top || c.Dock == DockStyle.Bottom) c.Height = want.Height;
                            else if (c.Dock == DockStyle.Left || c.Dock == DockStyle.Right) c.Width = want.Width;
                            else c.Size = want;
                        }
                        var t = c as TableLayoutPanel;
                        float[] cols;
                        if (t != null && designColumns.TryGetValue(t, out cols))
                            for (int i = 0; i < cols.Length && i < t.ColumnStyles.Count; i++)
                                if (cols[i] > 0) t.ColumnStyles[i].Width = cols[i] * k;
                    }
                    Padding = ScalePadding(designPadding, k);
                    UpdateIcons(k);
                    ShrinkAutoSized(all, k);
                }
                finally
                {
                    for (int i = containers.Count - 1; i >= 0; i--) containers[i].ResumeLayout(true);   // inner first
                    ResumeLayout(true);
                }
            }
            catch (Exception ex) { Log.Error("window scaling", ex); }      // never lose the window over this
        }

        static Padding ScalePadding(Padding p, float f)
        {
            return new Padding((int)Math.Round(p.Left * f), (int)Math.Round(p.Top * f), (int)Math.Round(p.Right * f), (int)Math.Round(p.Bottom * f));
        }

        static Size ScaleSize(Size s, float f)
        {
            return new Size((int)Math.Round(s.Width * f), (int)Math.Round(s.Height * f));
        }

        int DeviceDpiSafe()
        {
            try { return DeviceDpiOf(this); } catch (MissingMethodException) { return 0; }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int DeviceDpiOf(Control c) { return c.DeviceDpi; }

        /// <summary>
        /// Buttons and button rows that size themselves only ever grow (AutoSizeMode.GrowOnly). When WinForms shrinks
        /// the layout on a move to a screen with less scaling while the fonts are still big, they keep the big size.
        /// Set them back to where they start (a button's default 75 × 23, scaled) and let them grow to their text again.
        /// </summary>
        static void ShrinkAutoSized(List<Control> all, float k)
        {
            for (int i = all.Count - 1; i >= 0; i--)    // children before their parents
            {
                Control c = all[i];
                if (!c.AutoSize || c.Dock != DockStyle.None) continue;
                if (c is Button) c.Size = new Size((int)Math.Round(75 * k), (int)Math.Round(23 * k));
                else if (c is Panel p && p.AutoSizeMode == AutoSizeMode.GrowOnly) c.Size = new Size(1, 1);
            }
        }

        List<Control> AllControls()
        {
            var all = new List<Control>();
            var stack = new Stack<Control>();
            stack.Push(this);
            while (stack.Count > 0)
                foreach (Control child in stack.Pop().Controls)
                {
                    all.Add(child);
                    stack.Push(child);
                }
            return all;
        }

        /// <summary>
        /// The window got onto a screen with other scaling (WM_DPICHANGED, or let go there after a drag). Scaled here,
        /// not by WinForms, and placed wholly on one screen: a window left across two could flip between their scalings.
        /// </summary>
        void ScreenDpiChanged(int dpi, Rectangle? suggested, Rectangle? keepOn = null, Point? grip = null)
        {
            if (rescaling) return;
            var watch = Stopwatch.StartNew();
            // nothing is painted until the window is done: otherwise every half-scaled step shows up
            Control[] parts = { top, scroller, footer };
            foreach (Control c in parts) SetRedraw(c, false);
            rescaling = true;
            int passes = 0;
            try
            {
                // Moving and resizing the window below can put it mostly on the other screen; Windows then changes its
                // scaling again (WM_DPICHANGED is ignored while this runs). Then once more, for the screen it is on now.
                // Build 8's log: three rescales in 300 ms for one crossing of the edge, before this.
                while (passes < 2)
                {
                    passes++;
                    Rescale(dpi, suggested, keepOn, grip);
                    int now = WindowDpi();
                    if (now <= 0 || now == appliedDpi) break;
                    dpi = now;
                    suggested = null;
                    keepOn = null;
                    grip = null;
                }
            }
            finally
            {
                rescaling = false;
                foreach (Control c in parts) SetRedraw(c, true);
                try { Native.RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0080 | 0x0100 | 0x0400); }  // INVALIDATE|ERASE|ALLCHILDREN|UPDATENOW|FRAME
                catch (EntryPointNotFoundException) { Refresh(); }
                catch (DllNotFoundException) { Refresh(); }
            }
            Log.Info("window rescaled for dpi " + dpi + " in " + watch.ElapsedMilliseconds + " ms" + (passes > 1 ? " (2 passes)" : "") +
                     ", window dpi now " + WindowDpi() + ", bars " + (scroller.VerticalScroll.Visible ? "V" : "-") + "/" + (scroller.HorizontalScroll.Visible ? "H" : "-"));
        }

        void Rescale(int dpi, Rectangle? suggested, Rectangle? keepOn, Point? grip)
        {
            // let go after a drag: the window is scaled around the pointer
            Func<Size, Point> place = grip.HasValue && keepOn.HasValue ? AroundGrip(grip.Value, Bounds, keepOn.Value) : null;
            // a window that grows first gets about its new size, then the contents are scaled into it: scaled into the
            // old, smaller window, the page got scroll bars, and WinForms took them away only a moment after the repaint.
            // One that shrinks is made smaller by FitToScreen, after its contents.
            if (appliedDpi > 0 && dpi > appliedDpi)
            {
                float r = dpi / (float)appliedDpi;
                var about = new Size((int)Math.Round(Width * r), (int)Math.Round(Height * r));
                if (place != null) Bounds = new Rectangle(place(about), about);
                else if (suggested.HasValue && suggested.Value.Width >= Width) Bounds = suggested.Value;
                else Size = about;
            }
            else if (suggested.HasValue) Location = suggested.Value.Location;
            ApplyDpi(dpi);
            Rectangle area = keepOn ?? Screen.FromControl(this).WorkingArea;
            // on the new screen before it is measured: Windows draws its title bar for that screen. A window let go
            // there with the new scaling already is not moved now, only once, by FitToScreen: moved inside the screen
            // at its old, bigger size first, it went up and then down again.
            if (place == null || WindowDpi() != dpi) KeepInside(area);
            UpdateBugIcon();
            FitToScreen(false, place);
            KeepInside(area);
        }

        /// <summary>
        /// Where a window let go after a drag goes, for a given size: the pointer keeps its place in it, as when Windows
        /// scales a window under the pointer, and the window lies wholly on the screen. Scaled from its top-left corner
        /// instead, a window that shrank ended up away from the pointer (gripped in the middle of the title bar, the
        /// pointer was near its right end afterwards), and one that did not fit below was pushed up by its old size.
        /// </summary>
        static Func<Size, Point> AroundGrip(Point p, Rectangle was, Rectangle area)
        {
            return s =>
            {
                double k = s.Width / (double)Math.Max(1, was.Width);
                int x = p.X - (int)Math.Round((p.X - was.Left) * k), y = p.Y - (int)Math.Round((p.Y - was.Top) * k);
                x = Math.Max(area.Left, Math.Min(x, area.Right - s.Width));
                y = Math.Max(area.Top, Math.Min(y, area.Bottom - s.Height));
                return new Point(x, y);
            };
        }

        bool rescaling;     // ScreenDpiChanged is at work: it fits the window itself at the end

        void KeepInside(Rectangle area)
        {
            int x = Math.Max(area.Left, Math.Min(Left, area.Right - Width));
            int y = Math.Max(area.Top, Math.Min(Top, area.Bottom - Height));
            if (x != Left || y != Top) Location = new Point(x, y);
        }

        /// <summary>
        /// The window was let go after being dragged. It is scaled now, once, for the screen with the pointer, and placed
        /// wholly on that screen. Scaling while it was dragged made it jump: a window that grows around the pointer
        /// reaches back over the edge, Windows gives it the other screen's scaling again, it shrinks, and so on (worst
        /// towards a screen with more scaling). The pointer's screen, not the one with most of the window: dragged by
        /// the left end of the title bar to the left, the pointer is on the new screen before most of the window is.
        /// </summary>
        void DragEnded()
        {
            Point p = Cursor.Position;
            int dpi = Ui.ScreenDpiAt(p);
            if (dpi <= 0) dpi = WindowDpi();
            if (dpi != appliedDpi || WindowDpi() != dpi) ScreenDpiChanged(dpi, null, Screen.FromPoint(p).WorkingArea, p);
            else
            {
                PerformLayout();    // held while it was dragged (WndProc)
                FitToScreen(false);
            }
        }

        static void SetRedraw(Control c, bool on)
        {
            if (!c.IsHandleCreated) return;
            try { Native.SendMessage(c.Handle, 0x000B /* WM_SETREDRAW */, (IntPtr)(on ? 1 : 0), IntPtr.Zero); }
            catch (EntryPointNotFoundException) { }
            catch (DllNotFoundException) { }
        }

        bool inMoveLoop;    // the user is dragging the window: never move it from code then
        bool layoutHeld;    // dragged: the layout waits until it is let go (WndProc)

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        protected override void WndProc(ref Message m)
        {
            // keyboard "Browser back" key, and mice whose software sends the back button as a command
            const int WM_APPCOMMAND = 0x0319, APPCOMMAND_BROWSER_BACK = 1;
            const int WM_DPICHANGED = 0x02E0, WM_GETDPISCALEDSIZE = 0x02E4, WM_ENTERSIZEMOVE = 0x0231, WM_EXITSIZEMOVE = 0x0232;
            if (m.Msg == WM_APPCOMMAND && onSettings && ((int)((long)m.LParam >> 16) & 0x0FFF) == APPCOMMAND_BROWSER_BACK)
            {
                ShowPage(false);
                m.Result = (IntPtr)1;
                return;
            }
            // Dragged onto a screen with other scaling, Windows resizes the window on the way (by 150 % / 100 % and
            // back), but the contents are scaled only when it is let go: on the author's PC the page was cut off, or sat
            // small in a big window with scroll bars, until then. Asked for the new size, the window keeps its page area
            // as it is; only the title bar changes, which Windows draws for the screen.
            if (m.Msg == WM_GETDPISCALEDSIZE && inMoveLoop && IsHandleCreated && SameClientSize(ref m))
                return;
            if (m.Msg == WM_DPICHANGED && IsHandleCreated)
            {
                // not passed to WinForms (its own rescaling is what went wrong), only to Windows' default handling;
                // this window scales itself
                DefWndProc(ref m);
                // while it is dragged, nothing changes until it is let go (DragEnded); while it is being rescaled, that
                // checks the scaling again at the end
                if (!inMoveLoop && !rescaling)
                {
                    int dpi = (int)((long)m.WParam & 0xFFFF);
                    var r = (RECT)System.Runtime.InteropServices.Marshal.PtrToStructure(m.LParam, typeof(RECT));
                    ScreenDpiChanged(dpi, Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom));
                }
                m.Result = IntPtr.Zero;
                return;
            }
            if (m.Msg == WM_ENTERSIZEMOVE)
            {
                inMoveLoop = true;
                // Over a screen with other scaling Windows draws the title bar for that screen right away, in the same
                // window: the page area gets a few pixels smaller (or bigger), and the page would show both scroll
                // bars until the window is let go. Nothing is laid out while it is dragged: the bottom padding takes
                // the difference. (Held from the start: the frame may change before WM_DPICHANGED arrives.)
                if (!layoutHeld)
                {
                    SuspendLayout();
                    layoutHeld = true;
                }
            }
            base.WndProc(ref m);
            if (m.Msg == WM_EXITSIZEMOVE)
            {
                inMoveLoop = false;
                if (layoutHeld)
                {
                    layoutHeld = false;
                    ResumeLayout(false);    // laid out by DragEnded, for the scaling it is let go with
                }
                if (IsHandleCreated) DragEnded();
            }
        }

        /// <summary>
        /// WM_GETDPISCALEDSIZE: the window size for the new scaling that keeps the client area (the page) as it is,
        /// i.e. the size Windows proposes plus the difference between the frames at the new and the current scaling.
        /// False when it cannot be worked out (older Windows): Windows then scales the size itself.
        /// </summary>
        bool SameClientSize(ref Message m)
        {
            try
            {
                uint newDpi = (uint)((long)m.WParam & 0xFFFF), oldDpi = Native.GetDpiForWindow(Handle);
                if (newDpi == 0 || oldDpi == 0) return false;
                uint style = (uint)Native.GetWindowLongPtr(Handle, Native.GWL_STYLE).ToInt64();
                uint exStyle = (uint)Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE).ToInt64();
                var a = new Native.RECT(); var b = new Native.RECT();
                if (!Native.AdjustWindowRectExForDpi(ref a, style, false, exStyle, oldDpi)) return false;
                if (!Native.AdjustWindowRectExForDpi(ref b, style, false, exStyle, newDpi)) return false;
                // SIZE { cx, cy }: in, the size Windows has in mind (the current one for a move); out, the one wanted
                int cx = System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, 0);
                int cy = System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, 4);
                cx += (b.Right - b.Left) - (a.Right - a.Left);
                cy += (b.Bottom - b.Top) - (a.Bottom - a.Top);
                System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam, 0, cx);
                System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam, 4, cy);
                Log.Info("window keeps its page while dragged: dpi " + oldDpi + " -> " + newDpi + ", window " + cx + "x" + cy);
                m.Result = (IntPtr)1;
                return true;
            }
            catch (EntryPointNotFoundException) { return false; }
            catch (DllNotFoundException) { return false; }
        }

        /// <summary>
        /// The mouse's back button (mouse 4, XBUTTON1) goes back from the settings page, like in a browser, wherever the
        /// pointer is in this window. Caught before any control gets it: a box or list under the pointer would keep it.
        /// </summary>
        public bool PreFilterMessage(ref Message m)
        {
            const int WM_XBUTTONDOWN = 0x020B, WM_XBUTTONUP = 0x020C, XBUTTON1 = 1;
            if ((m.Msg != WM_XBUTTONDOWN && m.Msg != WM_XBUTTONUP) || !onSettings || IsDisposed) return false;
            if ((((long)m.WParam >> 16) & 0xFFFF) != XBUTTON1) return false;
            Control target = Control.FromHandle(m.HWnd);
            if (target == null || target.FindForm() != this) return false;
            if (m.Msg == WM_XBUTTONUP) ShowPage(false);   // on release, like a browser; the press is eaten too
            return true;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Application.AddMessageFilter(this);
            // nothing focused at first: otherwise the big clip button would be, and Enter or Space would save a clip
            ActiveControl = null;
            // the screen may have changed between OnLoad and now (shown on another monitor)
            if (WindowDpi() != appliedDpi) { ApplyDpi(WindowDpi()); UpdateBugIcon(); }
            FitToScreen(false);     // once more with everything really laid out
            QueueFit();             // and after anything still waiting in the queue (late scaling)
        }

        bool fitting, fitQueued;
        string lastFitLog;

        /// <summary>Fits the window again once the layout has settled: sizes can still change after it is shown.</summary>
        void QueueFit()
        {
            if (fitting || fitQueued || rescaling || !IsHandleCreated || IsDisposed) return;
            fitQueued = true;
            BeginInvoke((Action)(() => { fitQueued = false; if (!IsDisposed) FitToScreen(false); }));
        }

        /// <summary>The bigger of what a control asks for and what it really takes now.</summary>
        static Size Needs(Control c, Size proposed)
        {
            Size pref = c.GetPreferredSize(proposed);
            return c.Visible ? new Size(Math.Max(pref.Width, c.Width), Math.Max(pref.Height, c.Height)) : pref;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int BarForDpi(int dpi) { return SystemInformation.GetVerticalScrollBarWidthForDpi(dpi); }

        /// <summary>Scroll bar width on this window's screen (SystemInformation alone gives the width at the scaling Windows started with).</summary>
        int ScrollBarWidth()
        {
            try { return BarForDpi((int)Math.Round(96 * Ui.Scale(this))); }
            catch (MissingMethodException) { return SystemInformation.VerticalScrollBarWidth; }
        }

        /// <summary>
        /// As tall as the page shown needs, but never taller than the screen: then the page scrolls. Both pages get the
        /// same width, and the window is placed so the taller page fits below the same top edge: switching pages
        /// only moves the bottom edge.
        /// </summary>
        void FitToScreen(bool center) { FitToScreen(center, null); }

        /// <param name="place">where the window goes for a size (let go after a drag): set together with the size, one move</param>
        void FitToScreen(bool center, Func<Size, Point> place)
        {
            // layout held while dragged: measured against a page area that is not laid out, it would grow each pass
            // minimized: no client area to measure (app.log had a fit with client=0x0)
            if (!IsHandleCreated || fitting || layoutHeld || WindowState == FormWindowState.Minimized) return;
            fitting = true;
            try
            {
                Rectangle area = Screen.FromControl(this).WorkingArea;
                Control page = onSettings ? settingsPage : mainPage;
                scroller.PerformLayout();
                Size mainSize = Needs(mainPage, Size.Empty), moreSize = Needs(settingsPage, Size.Empty);
                int contentW = Math.Max(mainSize.Width, moreSize.Width);
                // the frame as it really is: after the scaling changes, Windows draws a taller title bar than WinForms
                // reckons with when it sets ClientSize, and the page ended up short, with both scroll bars
                int chromeW = Width - ClientSize.Width, chromeH = Height - ClientSize.Height;
                int bar = ScrollBarWidth();
                int w = contentW + Padding.Horizontal + scroller.Padding.Horizontal;
                int topH = Needs(top, new Size(w - Padding.Horizontal, 0)).Height;
                int footerH = Needs(footer, new Size(contentW, 0)).Height;
                int fixedH = topH + footerH + Padding.Vertical;
                int maxH = area.Height - chromeH - 8;
                int tallest = Math.Min(maxH, fixedH + Math.Max(mainSize.Height, moreSize.Height));
                int h = Math.Min(maxH, fixedH + (onSettings ? moreSize.Height : mainSize.Height));
                bool scrolls = fixedH + Math.Max(mainSize.Height, moreSize.Height) > maxH;
                if (scrolls) w += bar;   // room for the scroll bar, so no sideways one appears
                w = Math.Min(w, area.Width - chromeW);
                SetWindowSize(new Size(w + chromeW, h + chromeH), place);

                // check against the real layout: whatever the sums above missed makes the window bigger,
                // so a page that fits on the screen never gets scroll bars
                for (int pass = 0; pass < 3; pass++)
                {
                    PerformLayout();
                    scroller.PerformLayout();
                    int needW = page.Width + scroller.Padding.Horizontal + (scrolls ? bar : 0);
                    int needH = page.Height + scroller.Padding.Vertical;
                    int addW = Math.Max(0, Math.Min(needW - scroller.Width, area.Width - Width));
                    int addH = Math.Max(0, Math.Min(needH - scroller.Height, maxH - ClientSize.Height));
                    if (addW == 0 && addH == 0) break;
                    SetWindowSize(new Size(Width + addW, Height + addH), place);
                }

                // WinForms (.NET Framework) allows for the scroll bar width of the system DPI (17 px), not of this
                // screen (26 px at 150 %): once both bars were shown on a page that then fits exactly, it kept them
                // (app.log on the author's PC: bars=V/H with the page and its box the same size). Off and on again
                // works it out afresh; only when the page does not scroll anyway, so no scroll position is lost.
                bool pageFits = fixedH + (onSettings ? moreSize.Height : mainSize.Height) <= maxH;
                if (pageFits && (scroller.VerticalScroll.Visible || scroller.HorizontalScroll.Visible))
                {
                    scroller.AutoScroll = false;
                    scroller.AutoScroll = true;
                }

                if (inMoveLoop) { }     // being dragged: the size may change, the place is the user's
                else if (place != null) { }     // placed with the size
                else if (center) Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + Math.Max(0, (area.Height - tallest - chromeH) / 2));
                else
                {
                    if (Bottom > area.Bottom) Top = Math.Max(area.Top, area.Bottom - Height);
                    if (Right > area.Right) Left = Math.Max(area.Left, area.Right - Width);
                }

                // one line in app.log when the numbers change: the window is only ever seen on the user's screens.
                // dpi = what Windows gives the window / what WinForms thinks / what GDI draws fonts with (system DPI)
                int gdiDpi = 0;
                try { using (Graphics g = CreateGraphics()) gdiDpi = (int)g.DpiY; } catch { }
                string fit = string.Format("window fit: page={0} dpi={1}/" + DeviceDpiSafe() + "/" + gdiDpi + " font={2} main={3} settings={4} top={5} footer={6} chrome={7}x{8} " +
                                           "bar={9} client={10} scroller={11} pageNow={12} bars={13}/{14} area={15}",
                    onSettings ? "settings" : "main", (int)Math.Round(96 * Ui.Scale(this)), Font.Height, Sz(mainSize), Sz(moreSize), topH, footerH,
                    chromeW, chromeH, bar, Sz(ClientSize), Sz(scroller.Size), Sz(page.Size),
                    scroller.VerticalScroll.Visible ? "V" : "-", scroller.HorizontalScroll.Visible ? "H" : "-", Sz(area.Size));
                if (fit != lastFitLog) { lastFitLog = fit; Log.Info(fit); }
            }
            finally { fitting = false; }
        }

        static string Sz(Size s) { return s.Width + "x" + s.Height; }

        void SetWindowSize(Size s, Func<Size, Point> place)
        {
            if (place == null) Size = s;
            else Bounds = new Rectangle(place(s), s);
        }

        /// <summary>
        /// TableLayoutPanel does not scale fixed column widths with the screen's DPI (fonts and controls do),
        /// so at 150 % the labels wrapped and the boxes got cut off.
        /// </summary>
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            Application.RemoveMessageFilter(this);
            statusTimer.Stop();
            tips.Dispose();
            base.OnFormClosed(e);
        }

        /// <summary>All visible text, so the language can change on the fly.</summary>
        void ApplyTexts()
        {
            SuspendLayout();
            header.Text = onSettings ? L.T("settings.page") : "ShRePlay";
            Text = onSettings ? L.T("settings.title") : "ShRePlay";
            tips.SetToolTip(gear, L.T("settings.page"));
            gear.AccessibleName = L.T("settings.page");
            tips.SetToolTip(back, L.T("back"));
            back.AccessibleName = L.T("back");
            subtitle.Text = L.T("settings.subtitle");
            openClips.Text = L.T("tray.open");
            lengthLabel.Text = L.T("length");
            lengthHint.Text = L.T("length.hint");
            lengthValue.Text = L.Duration(length.Seconds);
            length.Invalidate();
            hotkeyLabel.Text = L.T("hotkey");
            recordLabel.Text = L.T("hotkey.record");
            pauseLabel.Text = L.T("hotkey.pause");
            showLabel.Text = L.T("hotkey.show");
            foreach (HotkeyBox hb in new[] { hotkey, recordHotkey, pauseHotkey, showHotkey })
                if (!hb.Focused) hb.SetHotkey(hb.Mods, hb.Key);     // "Нет" / "None" in the new language
            autostartStore.Text = L.T("autostart.store");
            hotkeyHint.Text = L.T("hotkey.hint");
            monitorLabel.Text = monitorSetLabel.Text = L.T("monitor");
            resolutionLabel.Text = L.T("resolution");
            codecLabel.Text = L.T("codec");
            micLabel.Text = micSetLabel.Text = L.T("mic");
            micHint.Text = micSetHint.Text = L.T("mic.hint");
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
            ramBuffer.Text = L.T("ram");
            idleLabel.Text = L.T("idle");
            idleHint.Text = L.T("idle.hint");
            int ii = idlePause.SelectedIndex;
            for (int i = 0; i < Settings.IdleChoices.Length; i++)
                idlePause.Items[i] = Settings.IdleChoices[i] == 0 ? L.T("idle.off") : L.F("idle.after", Settings.IdleChoices[i]);
            idlePause.SelectedIndex = ii;
            autostart.Text = L.T("autostart");
            sound.Text = L.T("sound");
            soundHint.Text = L.T("sound.hint");
            UpdateSaveButton();
            close.Text = L.T("btn.close");
            logs.Text = L.T("btn.logs");
            tips.SetToolTip(report, L.T("report.button"));
            report.AccessibleName = L.T("report.button");
            tips.SetToolTip(about, L.T("about"));
            about.AccessibleName = L.T("about");
            language.Text = " " + L.Names[L.Index];
            UpdateFlag();
            foreach (ToolStripMenuItem item in languageMenu.Items) item.Checked = (string)item.Tag == L.Code;

            // monitor names contain "Monitor"/"(main)" too
            FillMonitors(monitor.SelectedIndex);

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
            MonitorInfo picked = Monitors.Pick(monitors, s.MonitorDevice);
            FillMonitors(picked != null ? monitors.IndexOf(picked) : -1);

            resolution.SelectedIndex = Math.Max(0, Array.IndexOf(Settings.ResolutionChoices, s.Resolution));
            codec.SelectedIndex = s.IsHevc ? 1 : 0;
            FillMics(s.Mic);
            chosenFolder = s.SaveFolder;
            ShowFolder();
            chosenTemp = s.TempFolder;
            ShowTempFolder();
            autostart.Checked = s.AutoStart;
            sound.Checked = s.Sound;
            ramBuffer.Checked = s.RamBuffer;
            idlePause.SelectedIndex = Math.Max(0, Array.IndexOf(Settings.IdleChoices, s.IdlePauseMinutes));
        }

        void ShowFolder()
        {
            folder.Text = new Settings { SaveFolder = chosenFolder }.EffectiveSaveFolder;
            UpdateSaveButton();
        }

        /// <summary>Where the temporary files really go: ShRePlay's own folder inside the chosen one.</summary>
        void ShowTempFolder()
        {
            tempFolder.Text = string.IsNullOrWhiteSpace(chosenTemp) ? Native.VisibleLocalPath("ShRePlay") : Recorder.TempRootFor(chosenTemp);
            UpdateSaveButton();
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
            // honest numbers: the buffer is small, but it is written all the time (or, in memory, takes that much RAM)
            long buffer = Recorder.BufferBytes(hevc, actual, length.Seconds);
            long total = MemoryBuffer.TotalMemory;
            bool much = ramBuffer.Checked && total > 0 && buffer > total / 4;
            tempHint.ForeColor = tempError != null ? Theme.Error : much ? Theme.PauseYellow : Theme.Muted;
            if (tempError != null) tempHint.Text = tempError;
            else if (ramBuffer.Checked)
                tempHint.Text = L.F("ram.hint", L.MemoryGigabytes(buffer), total > 0 ? L.MemoryGigabytes(total) : "?")
                                + (much ? " " + L.T("ram.much") : "");
            else
                tempHint.Text = L.F("temp.hint", L.Gigabytes(buffer), L.Gigabytes(Recorder.MegabytesPerMinute(hevc, actual) * 60L * 1000000));
        }

        sealed class MicItem
        {
            public string Id, Text;
            public override string ToString() { return Text; }
        }

        /// <summary>Windows default (with its name), every microphone, "no microphone"; in both microphone lists.</summary>
        void FillMics(string selected)
        {
            if (selected == null) selected = "";
            string defaultId;
            List<AudioDevices.Device> devices = AudioDevices.Microphones(out defaultId);
            string defaultName = null;
            foreach (var d in devices) if (d.Id == defaultId) defaultName = d.Name;
            var items = new List<object>();
            items.Add(new MicItem { Id = "", Text = defaultName != null ? L.F("mic.default", defaultName) : L.T("mic.default.none") });
            int pick = selected == "" ? 0 : -1;
            foreach (var d in devices)
            {
                if (d.Id == selected) pick = items.Count;
                items.Add(new MicItem { Id = d.Id, Text = d.Name });
            }
            if (selected == AudioPipeWriter.MicNone) pick = items.Count;
            items.Add(new MicItem { Id = AudioPipeWriter.MicNone, Text = L.T("mic.none") });
            if (pick < 0)
            {
                items.Insert(1, new MicItem { Id = selected, Text = L.T("mic.missing") });    // chosen one is unplugged
                pick = 1;
            }
            FillPair(mic, micSet, items, pick);
        }

        /// <summary>The monitors in both monitor lists (again on a language change: names say "Monitor", "(main)").</summary>
        void FillMonitors(int pick)
        {
            FillPair(monitor, monitorSet, monitors.ConvertAll(m => (object)m), pick);
        }

        /// <summary>
        /// The same items in both lists of a pair, the same one chosen in each. Same objects in the same order, so
        /// a choice can go across by its position.
        /// </summary>
        void FillPair(ComboBox main, ComboBox twin, List<object> items, int pick)
        {
            fillingPairs = true;
            try
            {
                foreach (ComboBox box in new[] { main, twin })
                {
                    box.BeginUpdate();
                    box.Items.Clear();
                    box.Items.AddRange(items.ToArray());
                    box.SelectedIndex = pick >= 0 && pick < items.Count ? pick : -1;
                    box.EndUpdate();
                }
            }
            finally { fillingPairs = false; }
        }

        /// <summary>A choice in either list of a pair shows in the other (the main page's list is the one that is read).</summary>
        void Pair(ComboBox main, ComboBox twin)
        {
            main.SelectedIndexChanged += (s, e) => CopyChoice(main, twin);
            twin.SelectedIndexChanged += (s, e) => CopyChoice(twin, main);
        }

        void CopyChoice(ComboBox from, ComboBox to)
        {
            if (fillingPairs || to.SelectedIndex == from.SelectedIndex) return;
            to.SelectedIndex = from.SelectedIndex < to.Items.Count ? from.SelectedIndex : -1;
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

        /// <summary>The settings as the window shows them now (what "Save" would apply).</summary>
        Settings FromForm()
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
            s.RamBuffer = ramBuffer.Checked;
            s.IdlePauseMinutes = Settings.IdleChoices[Math.Max(0, idlePause.SelectedIndex)];
            return s;
        }

        /// <summary>Everything this window sets, in one string: two states are the same if their strings are.</summary>
        static string StateOf(Settings s)
        {
            return string.Join("|", new object[] { s.BufferSeconds, s.HotkeyMods, s.HotkeyKey, s.RecordMods, s.RecordKey,
                s.PauseMods, s.PauseKey, s.ShowMods, s.ShowKey, s.MonitorDevice, s.Resolution, s.Codec, s.Mic,
                s.SaveFolder, s.TempFolder, s.AutoStart, s.Sound, s.RamBuffer, s.IdlePauseMinutes });
        }

        /// <summary>Something in the window differs from what is saved.</summary>
        bool HasChanges()
        {
            return savedState != null && StateOf(FromForm()) != savedState;
        }

        /// <summary>
        /// Saves and stays open: the window is also for using ShRePlay, and "Close" is right next to it.
        /// On success the button says "Saved ✓"; a problem (e.g. a hotkey another program has) shows in red below.
        /// </summary>
        void SaveSettings()
        {
            // grey button (nothing changed): a click or Enter does nothing, it does not turn into "Saved ✓"
            if (!SomethingToSave()) return;
            Settings s = FromForm();
            saveError = app.ApplySettings(s);
            if (saveError == null)
            {
                savedState = StateOf(s);
                savedHere = true;
            }
            RefreshStatus();    // the error line, the hotkeys and clip length on the big buttons, the Save button
        }

        /// <summary>"Save" is green: something was changed, or the temporary files folder is to be tried again.</summary>
        bool SomethingToSave()
        {
            // the temporary files notice says "Save" tries the chosen folder again (and the buffer in memory), so then
            // there is something to do
            return HasChanges() || (app.Recorder != null && (app.Recorder.TempFallbackFor != null
                                                              || (app.Recorder.RamProblem != null && ramBuffer.Checked)));
        }

        /// <summary>
        /// "Save" shows whether there is anything to save: green when something was changed, grey when not, and
        /// "Saved ✓" (grey with green text) once this window has saved what it shows.
        /// </summary>
        void UpdateSaveButton()
        {
            if (savedState == null) return;     // still being filled in
            bool pending = SomethingToSave();
            bool showSaved = !pending && savedHere;
            string plain = L.T("btn.save"), saved = L.T("btn.saved");
            string text = showSaved ? saved : plain;
            Color back = pending ? Theme.Accent : Theme.Input;
            Color fore = pending ? Color.Black : showSaved ? Theme.Accent : Theme.Muted;
            Cursor cursor = pending ? Cursors.Hand : Cursors.Default;
            // called every second with the status: change only what differs, no repaint for nothing
            save.OtherText = showSaved ? plain : saved;
            if (save.Text != text) save.Text = text;
            if (save.BackColor != back) save.BackColor = back;
            if (save.ForeColor != fore) save.ForeColor = fore;
            if (save.Cursor != cursor) save.Cursor = cursor;
        }

        bool closeWithoutAsking;

        /// <summary>ShRePlay is exiting: close without asking about unsaved changes.</summary>
        public void CloseWithoutAsking()
        {
            closeWithoutAsking = true;
            Close();
        }

        /// <summary>Closed by the user (Close, X, Esc, Alt+F4) with changes not saved: Save / Don't save / Cancel.</summary>
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (e.Cancel || closeWithoutAsking || e.CloseReason != CloseReason.UserClosing || !HasChanges()) return;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;     // closed from the taskbar
            DialogResult answer;
            using (var ask = new SaveChangesForm()) answer = ask.ShowDialog(this);
            if (answer == DialogResult.Yes)
            {
                SaveSettings();
                if (saveError != null) e.Cancel = true;     // stays open and shows what went wrong
            }
            else if (answer != DialogResult.No) e.Cancel = true;
        }

        public void RefreshStatus()
        {
            if (IsDisposed) return;
            Recorder r = app.Recorder;
            string err = saveError;
            UpdateRecordButtons(r);
            UpdateSaveButton();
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
            else if (r.IdlePaused)
            {
                status.ForeColor = Theme.Muted;
                status.Text = L.T("status.idle");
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

            string text = null, button = null, uri = null, select = null;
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
            else if (r.RamProblem != null && app.CurrentSettings.RamBuffer)
            {
                text = L.F("ram.notice", r.RamProblem);
            }
            else if (app.BorderDenied)
            {
                text = L.T("notice.border");
                button = L.T("notice.border.btn");
                uri = CaptureAccess.BorderSettingsUri;
            }
            else if (app.Fullscreen != null && app.Fullscreen.Game != null)
            {
                // Windows hides the mouse pointer over a game in exclusive fullscreen while it captures the screen
                FullscreenWatch fs = app.Fullscreen;
                if (fs.OptimizationsOff && fs.GamePath != null)
                {
                    text = L.F("notice.cursor.fso", fs.Game);
                    button = L.T("report.show");
                    select = fs.GamePath;
                }
                else text = L.F("notice.cursor", fs.Game);
            }
            bool changed = (text != null) != notice.Visible || (text != null && text != notice.Text);
            notice.Text = text ?? "";
            noticeButton.Text = button ?? "";
            noticeUri = uri;
            noticeSelect = select;
            notice.Visible = text != null;
            noticeButton.Visible = text != null && button != null;
            if (changed && IsHandleCreated && Visible) FitToScreen(false);
        }

        /// <summary>
        /// Save clip | Record, and while recording: Save clip | Pause (yellow) or Resume (green) | Stop (red).
        /// The second line shows the hotkeys and the clip length that work now, i.e. the saved ones.
        /// </summary>
        void UpdateRecordButtons(Recorder r)
        {
            Settings s = app.CurrentSettings;
            bool rec = r.ManualRecording, paused = rec && r.ManualPaused;
            string clipKey = s.HotkeyKey != 0 ? s.HotkeyText : null, recKey = s.RecordKey != 0 ? s.RecordText : null;
            string pauseKey = s.PauseKey != 0 ? s.PauseText : null;
            string clipSub = L.F("clip.last", L.Duration(s.BufferSeconds)) + (clipKey != null ? "  ·  " + clipKey : "");
            clipBig.Set(L.T("tray.save"), clipSub, BigButton.Glyph.Clip, Theme.Accent, Color.Black);
            recordBig.Set(L.T("tray.rec.start"), recKey, BigButton.Glyph.Record, Theme.Input, Theme.Text);
            pauseBig.Set(L.T(paused ? "btn.resume" : "btn.pause"), pauseKey, paused ? BigButton.Glyph.Resume : BigButton.Glyph.Pause,
                         paused ? Theme.Accent : Theme.PauseYellow, Color.Black);
            stopBig.Set(L.T("btn.stop"), recKey, BigButton.Glyph.Stop, Theme.RecordRed, Color.White);
            if (recordPair.Visible != rec)
            {
                recordPair.Visible = rec;
                recordBig.Visible = !rec;
            }
        }

        // ---------- small control factories ----------

        /// <summary>Gear / back arrow at the top: just the icon, a background only when the mouse is over it.</summary>
        static Button MakeIconButton()
        {
            var b = new Button
            {
                AutoSize = false,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Back,
                Padding = Padding.Empty,
                ImageAlign = ContentAlignment.MiddleCenter,
                Cursor = Cursors.Hand,
                Size = new Size(34, 34),
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Theme.Input;
            b.FlatAppearance.MouseDownBackColor = Color.FromArgb(62, 62, 72);
            return b;
        }

        static ComboBox MakeCombo()
        {
            return new PageComboBox     // the mouse wheel scrolls the page, it does not change the choice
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
                Margin = new Padding(0, muted ? 0 : 8, 0, muted ? 4 : 0),
                MaximumSize = muted ? new Size(FieldW, 0) : Size.Empty,
                Font = muted ? new Font("Segoe UI", 9f) : null,     // hints a little smaller than the settings they explain
            };
        }

        static Button MakeButton(bool primary)
        {
            return StyleButton(new Button(), primary);
        }

        static T StyleButton<T>(T b, bool primary) where T : Button
        {
            b.AutoSize = true;
            b.FlatStyle = FlatStyle.Flat;
            b.BackColor = primary ? Theme.Accent : Theme.Input;
            b.ForeColor = primary ? Color.Black : Theme.Text;
            b.Padding = new Padding(10, 3, 10, 3);
            b.Margin = new Padding(0, 0, 8, 0);
            b.Cursor = Cursors.Hand;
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
