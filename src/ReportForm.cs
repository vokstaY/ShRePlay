using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace ShRePlay
{
    /// <summary>
    /// "Report a problem": shows the whole report, lets the user add what happened and cut what he doesn't want to
    /// share, then saves it, copies it and opens an e-mail to the developer. Sending is up to the user.
    /// </summary>
    internal sealed class ReportForm : Form
    {
        readonly Label banner = new Label(), intro = new Label(), whatLabel = new Label(), whatHint = new Label(),
                       reportLabel = new Label(), status = new Label();
        readonly TextBox description = new TextBox(), report = new TextBox(), address = new TextBox();
        readonly Button send = new Button(), showFile = new Button(), copy = new Button(), close = new Button();
        readonly TableLayoutPanel table = new TableLayoutPanel();
        string savedText, savedPath;

        public ReportForm(TrayApp app, string crash)
        {
            Text = L.T("report.title");
            Icon = TrayApp.AppIcon;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5f);
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(700, 680);
            MinimumSize = new Size(560, 520);
            Padding = new Padding(18, 14, 18, 12);
            ShowInTaskbar = true;

            table.Dock = DockStyle.Fill;
            table.ColumnCount = 1;
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            table.Margin = new Padding(0);

            banner.Text = L.T("report.crash");
            banner.ForeColor = Theme.PauseYellow;
            banner.Font = new Font("Segoe UI Semibold", 10f);
            Add(banner, new Padding(0, 0, 0, 8));
            banner.Visible = crash != null;

            intro.Text = L.F("report.intro", BugReport.Email);
            intro.ForeColor = Theme.Muted;
            Add(intro, new Padding(0, 0, 0, 10));

            whatLabel.Text = L.T("report.what");
            whatLabel.Font = new Font("Segoe UI Semibold", 10f);
            Add(whatLabel, new Padding(0, 0, 0, 4));
            Style(description);
            description.Multiline = true;
            description.AcceptsReturn = true;
            description.ScrollBars = ScrollBars.Vertical;
            description.Height = 66;
            AddBox(description, new SizeType?(), new Padding(0, 0, 0, 2));
            whatHint.Text = L.T("report.what.hint");
            whatHint.ForeColor = Theme.Muted;
            Add(whatHint, new Padding(0, 0, 0, 10));

            reportLabel.Text = L.T("report.body");
            reportLabel.Font = new Font("Segoe UI Semibold", 10f);
            Add(reportLabel, new Padding(0, 0, 0, 4));
            Style(report);
            report.Multiline = true;
            report.ScrollBars = ScrollBars.Both;
            report.WordWrap = false;
            report.MaxLength = 0;
            report.Font = new Font("Consolas", 9f);
            report.Text = BugReport.Build(app.CurrentSettings, app.Recorder, app.BorderDenied, crash, null).Replace("\r\n", "\n").Replace("\n", "\r\n");
            AddBox(report, SizeType.Percent, new Padding(0, 0, 0, 8));

            Add(status, new Padding(0, 0, 0, 6));
            status.Visible = false;

            Primary(send);
            send.Text = L.T("report.send");
            send.Click += (s, e) => Send();
            Plain(showFile);
            showFile.Text = L.T("report.show");
            showFile.Click += (s, e) => ShowFile();
            Plain(copy);
            copy.Text = L.T("report.copy");
            copy.Click += (s, e) =>
            {
                if (Copy(Final())) ShowStatus(L.T("report.copied"), Theme.Accent);
                else ShowStatus(L.T("report.copyfail"), Theme.PauseYellow);
            };
            Plain(close);
            close.Text = L.T("btn.close");
            close.Margin = new Padding(0);
            close.Click += (s, e) => Close();
            var left = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            left.Controls.AddRange(new Control[] { send, showFile, copy });
            var buttons = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 6) };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            buttons.Controls.Add(left, 0, 0);
            buttons.Controls.Add(close, 1, 0);
            AddBox(buttons, new SizeType?(), new Padding(0, 0, 0, 6));

            // selectable, so the address can be copied when no mail program opens
            address.ReadOnly = true;
            address.BorderStyle = BorderStyle.None;
            address.BackColor = Theme.Back;
            address.ForeColor = Theme.Muted;
            address.TabStop = false;
            address.Text = L.F("report.address", BugReport.Email);
            AddBox(address, new SizeType?(), new Padding(0));

            Controls.Add(table);
            CancelButton = close;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.UseDarkTitleBar(Handle);
            Native.UseDarkScrollBars(description.Handle);
            Native.UseDarkScrollBars(report.Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            description.Focus();
            report.Select(0, 0);
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            // labels wrap at the window's width
            int w = Math.Max(100, ClientSize.Width - Padding.Horizontal - 2);
            foreach (Label l in new[] { banner, intro, whatHint, status })
                if (l.MaximumSize.Width != w) l.MaximumSize = new Size(w, 0);
            base.OnLayout(e);
        }

        /// <summary>The text that is saved, copied and sent.</summary>
        string Final() { return BugReport.Compose(description.Text, report.Text).Replace("\r\n", "\n").Replace("\n", "\r\n"); }

        void Send()
        {
            string text = Final();
            string file = SaveIfChanged(text);
            bool copied = Copy(text);
            string what = description.Text.Trim();
            string body = L.F("report.mail.paste", file != null ? Path.GetFileName(file) : "ShRePlay-report.txt") + "\r\n\r\n"
                          + (what.Length > 0 ? what + "\r\n\r\n" : "") + BugReport.Summary(report.Text);
            string uri = BugReport.Mailto(L.F("report.mail.subject", BugReport.Version), body);
            bool opened = false;
            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
                opened = true;
            }
            catch (Exception ex) { Log.Error("open e-mail", ex); }
            string msg = L.F(opened ? "report.sent" : "report.nomail", BugReport.Email);
            if (!copied) msg += " " + L.T("report.copyfail");
            ShowStatus(msg, opened && copied ? Theme.Accent : Theme.PauseYellow);
        }

        void ShowFile()
        {
            string file = SaveIfChanged(Final());
            if (file == null) return;
            try
            {
                // the Store version's AppData is redirected; Explorer only sees the real folder
                string visible = Path.Combine(Native.VisibleLocalPath(Path.Combine("ShRePlay", "reports")), Path.GetFileName(file));
                Process.Start("explorer.exe", "/select,\"" + (File.Exists(visible) ? visible : file) + "\"");
            }
            catch (Exception ex) { Log.Error("show report file", ex); }
        }

        /// <summary>Saves again only if the text changed since the last save. Null if saving failed (shown to the user).</summary>
        string SaveIfChanged(string text)
        {
            if (text == savedText && savedPath != null && File.Exists(savedPath)) return savedPath;
            try
            {
                savedPath = BugReport.Save(text);
                savedText = text;
                Log.Info("problem report saved: " + Path.GetFileName(savedPath));
                return savedPath;
            }
            catch (Exception ex)
            {
                Log.Error("save report", ex);
                ShowStatus(L.F("report.savefail", ex.Message), Theme.Error);
                return null;
            }
        }

        static bool Copy(string text)
        {
            try
            {
                Clipboard.SetDataObject(text, true, 5, 100);    // another program may hold the clipboard for a moment
                return true;
            }
            catch (Exception ex) { Log.Error("copy report", ex); return false; }
        }

        void ShowStatus(string text, Color color)
        {
            status.Text = text;
            status.ForeColor = color;
            status.Visible = true;
        }

        // ---------- layout helpers ----------

        void Add(Label l, Padding margin)
        {
            l.AutoSize = true;
            AddBox(l, new SizeType?(), margin);
        }

        void AddBox(Control c, SizeType? size, Padding margin)
        {
            int row = table.RowCount++;
            table.RowStyles.Add(size == SizeType.Percent ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            c.Margin = margin;
            if (size == SizeType.Percent) c.Dock = DockStyle.Fill;
            else if (!(c is Label)) c.Anchor = AnchorStyles.Left | AnchorStyles.Right;   // full width, own height
            table.Controls.Add(c, 0, row);
        }

        static void Style(TextBox t)
        {
            t.BackColor = Theme.Input;
            t.ForeColor = Theme.Text;
            t.BorderStyle = BorderStyle.FixedSingle;
        }

        internal static void Primary(Button b)
        {
            Plain(b);
            b.BackColor = Theme.Accent;
            b.ForeColor = Color.Black;
        }

        internal static void Plain(Button b)
        {
            b.AutoSize = true;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Theme.Input;
            b.ForeColor = Theme.Text;
            b.Padding = new Padding(10, 3, 10, 3);
            b.Margin = new Padding(0, 0, 8, 0);
            b.Cursor = Cursors.Hand;
            b.UseMnemonic = false;
        }
    }

    /// <summary>On the start after a crash: offers to look at the report. Not modal, recording starts anyway.</summary>
    internal sealed class CrashOfferForm : Form
    {
        readonly Button view = new Button(), later = new Button();

        public event Action ViewReport;

        public CrashOfferForm()
        {
            Text = "ShRePlay";
            Icon = TrayApp.AppIcon;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 10f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(24, 18, 24, 18);

            var panel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            var title = new Label { Text = L.T("crash.title"), AutoSize = true, Font = new Font("Segoe UI Semibold", 14f), Margin = new Padding(0, 0, 0, 10) };
            var text = new Label { Text = L.T("crash.text"), AutoSize = true, MaximumSize = new Size(440, 0), Margin = new Padding(0, 0, 0, 16) };
            panel.Controls.Add(title);
            panel.Controls.Add(text);

            ReportForm.Primary(view);
            view.Text = L.T("crash.view");
            view.Click += (s, e) =>
            {
                Close();
                var h = ViewReport;
                if (h != null) h();
            };
            ReportForm.Plain(later);
            later.Text = L.T("crash.later");
            later.Margin = new Padding(0);
            later.Click += (s, e) => Close();
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            buttons.Controls.Add(view);
            buttons.Controls.Add(later);
            panel.Controls.Add(buttons);
            panel.Location = new Point(Padding.Left, Padding.Top);   // a plain Form does not move its children by Padding
            Controls.Add(panel);
            AcceptButton = view;
            CancelButton = later;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.UseDarkTitleBar(Handle);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            view.Focus();
        }
    }

    /// <summary>A small bug for the "Report a problem" button, drawn so it looks the same everywhere.</summary>
    internal static class BugIcon
    {
        public static Bitmap Make(int size, Color color)
        {
            var bmp = new Bitmap(size, size);
            float s = size / 20f;
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var pen = new Pen(color, Math.Max(1.2f, 1.6f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var brush = new SolidBrush(color))
                {
                    // three legs on each side, two feelers
                    g.DrawLine(pen, 6f * s, 9.5f * s, 2.5f * s, 7.5f * s);
                    g.DrawLine(pen, 14f * s, 9.5f * s, 17.5f * s, 7.5f * s);
                    g.DrawLine(pen, 5.5f * s, 13f * s, 1.8f * s, 13f * s);
                    g.DrawLine(pen, 14.5f * s, 13f * s, 18.2f * s, 13f * s);
                    g.DrawLine(pen, 6f * s, 16f * s, 3f * s, 18.5f * s);
                    g.DrawLine(pen, 14f * s, 16f * s, 17f * s, 18.5f * s);
                    g.DrawLine(pen, 8.6f * s, 4.6f * s, 6.6f * s, 1.8f * s);
                    g.DrawLine(pen, 11.4f * s, 4.6f * s, 13.4f * s, 1.8f * s);
                    g.FillEllipse(brush, 7f * s, 3.4f * s, 6f * s, 5f * s);       // head
                    g.FillEllipse(brush, 5.4f * s, 6.8f * s, 9.2f * s, 12f * s);  // body
                }
                // the line between the wings is cut out, so it shows the button's colour (also when hovered)
                g.CompositingMode = CompositingMode.SourceCopy;
                g.SmoothingMode = SmoothingMode.None;
                using (var cut = new SolidBrush(Color.Transparent))
                {
                    float w = Math.Max(1f, (float)Math.Round(1.2f * s));
                    g.FillRectangle(cut, (float)Math.Round(10f * s - w / 2), 9.6f * s, w, 9.4f * s);
                    g.FillRectangle(cut, 5f * s, (float)Math.Round(8.6f * s), 10f * s, Math.Max(1f, (float)Math.Round(1f * s)));
                }
            }
            return bmp;
        }
    }
}
