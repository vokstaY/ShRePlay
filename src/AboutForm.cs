using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace ShRePlay
{
    /// <summary>
    /// What the About window shows. The app never opens these addresses by itself (no update check, no network):
    /// a link goes to the browser only when the user clicks it.
    /// </summary>
    internal static class AppInfo
    {
        public const string Copyright = "© 2026 vokstaY";
        public const string Repo = "https://github.com/vokstaY/ShRePlay";
        public const string Releases = Repo + "/releases";
        public const string Store = "https://apps.microsoft.com/detail/9MX3RL2NH4ZT";
        public const string Privacy = "https://gist.github.com/vokstaY/767cc23cd8d999c9d22a6d4073555a45";
        public const string FFmpeg = "https://ffmpeg.org/legal.html";
    }

    /// <summary>"About ShRePlay": icon, version, copyright on the left; links on the right.</summary>
    internal sealed class AboutForm : Form
    {
        static readonly Color SideBack = Color.FromArgb(24, 24, 27);
        readonly SidePanel side = new SidePanel();
        readonly TableLayoutPanel content = new TableLayoutPanel();
        readonly Label status = new Label();
        readonly Button close = new Button();
        readonly ToolTip tips = new ToolTip();

        public AboutForm()
        {
            Text = L.T("about.title");
            Icon = TrayApp.AppIcon;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 9.5f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual;     // centred in OnLoad, once the size is known
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(700, 360);

            side.Dock = DockStyle.Left;
            side.Width = 220;
            side.BackColor = SideBack;
            side.Version = L.F("about.version", BugReport.Version);
            side.AccessibleName = "ShRePlay " + side.Version + " " + AppInfo.Copyright;

            content.ColumnCount = 2;
            content.AutoSize = true;
            content.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            content.Margin = new Padding(0);
            content.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            content.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            Section(L.T("about.links"), false);
            Row(L.T("about.project"), "github.com/vokstaY/ShRePlay", AppInfo.Repo);
            Row(L.T("about.news"), "github.com/vokstaY/ShRePlay/releases", AppInfo.Releases);
            Row("Microsoft Store", "apps.microsoft.com/detail/9MX3RL2NH4ZT", AppInfo.Store);
            Row(L.T("about.privacy"), "gist.github.com/vokstaY/767cc23c…", AppInfo.Privacy);
            Row(L.T("about.support"), BugReport.Email, "mailto:" + BugReport.Email);
            Section(L.T("about.components"), true);
            Row("FFmpeg (LGPL)", "ffmpeg.org", AppInfo.FFmpeg);

            var offline = new Label { Text = L.T("about.offline"), AutoSize = true, ForeColor = Theme.Muted, MaximumSize = new Size(420, 0) };
            Full(offline, new Padding(0, 16, 0, 0));
            status.AutoSize = true;
            status.MaximumSize = new Size(420, 0);
            status.Visible = false;
            Full(status, new Padding(0, 8, 0, 0));

            ReportForm.Plain(close);
            close.Text = L.T("btn.close");
            close.Margin = new Padding(0);
            close.Click += (s, e) => Close();

            Controls.Add(content);
            Controls.Add(close);
            Controls.Add(side);
            CancelButton = close;
            AcceptButton = close;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.UseDarkTitleBar(Handle);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Fit(true);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            close.Focus();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x02E0 /* WM_DPICHANGED */ && IsHandleCreated)
                BeginInvoke((Action)(() => { side.Invalidate(); Fit(false); }));
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            tips.Dispose();
            side.Dispose();
            base.OnFormClosed(e);
        }

        /// <summary>Links next to the picture, Close at the bottom right; the window is as big as both need.</summary>
        void Fit(bool center)
        {
            float k = Ui.Scale(this);
            int pad = (int)Math.Round(28 * k), gap = (int)Math.Round(16 * k);
            Size links = content.GetPreferredSize(Size.Empty);
            content.Location = new Point(side.Width + pad, pad);
            int w = side.Width + pad + links.Width + pad;
            int h = Math.Max(pad + links.Height + gap + close.Height + gap, side.MinimumHeight(k));
            ClientSize = new Size(w, h);
            close.Location = new Point(w - pad - close.Width, h - gap - close.Height);
            if (!center) return;
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(area.Left + Math.Max(0, (area.Width - Width) / 2), area.Top + Math.Max(0, (area.Height - Height) / 2));
        }

        // ---------- rows ----------

        void Section(string title, bool spaced)
        {
            var l = new Label { Text = title, AutoSize = true, Font = new Font("Segoe UI Semibold", 11.5f) };
            Full(l, new Padding(0, spaced ? 14 : 0, 0, 4));
        }

        void Row(string label, string shown, string target)
        {
            int row = content.RowCount++;
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var name = new Label { Text = label, AutoSize = true, ForeColor = Theme.Text, MaximumSize = new Size(190, 0), Margin = new Padding(0, 3, 18, 3) };
            var link = new LinkLabel
            {
                Text = shown,
                AutoSize = true,
                Margin = new Padding(0, 3, 0, 3),
                LinkColor = Theme.Accent,
                ActiveLinkColor = ControlPaint.Light(Theme.Accent, 0.4f),
                VisitedLinkColor = Theme.Accent,
                LinkBehavior = LinkBehavior.HoverUnderline,
                UseMnemonic = false,
                AccessibleName = label + ": " + shown,
            };
            link.LinkClicked += (s, e) => Open(target);
            tips.SetToolTip(link, target.StartsWith("mailto:", StringComparison.Ordinal) ? target.Substring(7) : target);
            content.Controls.Add(name, 0, row);
            content.Controls.Add(link, 1, row);
        }

        void Full(Control c, Padding margin)
        {
            int row = content.RowCount++;
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            c.Margin = margin;
            content.Controls.Add(c, 0, row);
            content.SetColumnSpan(c, 2);
        }

        /// <summary>
        /// Hands the address to Windows, which opens the browser or the mail program. The e-mail address is also
        /// copied: many people have no mail program and write from Gmail in the browser.
        /// </summary>
        void Open(string target)
        {
            bool mail = target.StartsWith("mailto:", StringComparison.Ordinal);
            if (mail) Copy(BugReport.Email);
            bool opened = false;
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
                opened = true;
            }
            catch (Exception ex) { Log.Error("open " + target, ex); }
            if (mail) ShowStatus(L.T("about.mailcopied"), Theme.Accent);
            else if (!opened) ShowStatus(Copy(target) ? L.T("about.linkcopied") : target, Theme.PauseYellow);
        }

        static bool Copy(string text)
        {
            try { Clipboard.SetDataObject(text, true, 5, 100); return true; }
            catch (Exception ex) { Log.Error("copy", ex); return false; }
        }

        void ShowStatus(string text, Color color)
        {
            status.Text = text;
            status.ForeColor = color;
            if (!status.Visible)
            {
                status.Visible = true;
                Fit(false);
            }
        }

        /// <summary>The darker left side: big icon, name, version, and the copyright at the bottom. Drawn for the screen's scaling.</summary>
        sealed class SidePanel : Control
        {
            Image icon;
            readonly Font nameFont = new Font("Segoe UI Semibold", 20f);
            readonly Font versionFont = new Font("Segoe UI", 10.5f);
            readonly Font smallFont = new Font("Segoe UI", 9f);
            public string Version = "";

            public SidePanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                AccessibleRole = AccessibleRole.StaticText;
            }

            int IconSize(float k) { return (int)Math.Round(128 * k); }

            /// <summary>Icon, name and version, with room above and below.</summary>
            public int MinimumHeight(float k)
            {
                return (int)Math.Round(36 * k) + IconSize(k) + (int)Math.Round(150 * k);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(BackColor);
                float k = Ui.Scale(this);
                int size = IconSize(k);
                if (icon == null) icon = LoadIcon();
                int y = (int)Math.Round(36 * k);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(icon, new Rectangle((Width - size) / 2, y, size, size));
                y += size + (int)Math.Round(14 * k);

                const TextFormatFlags center = TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak;
                int line = TextRenderer.MeasureText(g, "ShRePlay", nameFont, new Size(Width, 0), center).Height;
                TextRenderer.DrawText(g, "ShRePlay", nameFont, new Rectangle(0, y, Width, line), Theme.Text, center);
                y += line + (int)Math.Round(4 * k);
                int side = (int)Math.Round(12 * k);
                Rectangle version = new Rectangle(side, y, Width - 2 * side, Height);
                TextRenderer.DrawText(g, Version, versionFont, version, Theme.Muted, center);

                int bottom = TextRenderer.MeasureText(g, AppInfo.Copyright, smallFont, new Size(Width, 0), center).Height;
                TextRenderer.DrawText(g, AppInfo.Copyright, smallFont,
                                      new Rectangle(0, Height - bottom - (int)Math.Round(18 * k), Width, bottom), Theme.Muted, center);
            }

            /// <summary>The 256-pixel picture from the app's icon (a PNG inside the .ico), so it stays sharp when scaled.</summary>
            static Image LoadIcon()
            {
                try
                {
                    byte[] d;
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ShRePlay.app.ico"))
                    {
                        if (s == null) return TrayApp.AppIcon.ToBitmap();
                        var ms = new MemoryStream();
                        s.CopyTo(ms);
                        d = ms.ToArray();
                    }
                    int count = BitConverter.ToUInt16(d, 4), best = -1, bestSize = 0;
                    for (int i = 0; i < count; i++)
                    {
                        int entry = 6 + 16 * i;
                        int w = d[entry] == 0 ? 256 : d[entry];
                        if (w > bestSize) { bestSize = w; best = entry; }
                    }
                    int length = BitConverter.ToInt32(d, best + 8), offset = BitConverter.ToInt32(d, best + 12);
                    bool png = d[offset] == 0x89 && d[offset + 1] == (byte)'P' && d[offset + 2] == (byte)'N' && d[offset + 3] == (byte)'G';
                    if (png)
                        using (var stream = new MemoryStream(d, offset, length))
                        using (var img = Image.FromStream(stream))
                            return new Bitmap(img);
                    using (var stream = new MemoryStream(d))
                    using (var ico = new Icon(stream, bestSize, bestSize))
                        return ico.ToBitmap();
                }
                catch (Exception ex)
                {
                    Log.Error("about icon", ex);
                    return TrayApp.AppIcon.ToBitmap();
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    if (icon != null) icon.Dispose();
                    nameFont.Dispose();
                    versionFont.Dispose();
                    smallFont.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }

    /// <summary>A small "i" in a circle for the About button, drawn so it looks the same everywhere (like <see cref="BugIcon"/>).</summary>
    internal static class InfoIcon
    {
        public static Bitmap Make(int size, Color color)
        {
            var bmp = new Bitmap(size, size);
            float s = size / 20f;
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var ring = new Pen(color, Math.Max(1.2f, 1.5f * s)))
                using (var stem = new Pen(color, Math.Max(1.4f, 2f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                using (var brush = new SolidBrush(color))
                {
                    g.DrawEllipse(ring, 2f * s, 2f * s, 16f * s, 16f * s);
                    g.FillEllipse(brush, 8.7f * s, 5.2f * s, 2.6f * s, 2.6f * s);
                    g.DrawLine(stem, 10f * s, 9.6f * s, 10f * s, 14.4f * s);
                }
            }
            return bmp;
        }
    }
}
