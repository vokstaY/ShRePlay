using System.Collections.Generic;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace ShRePlay
{
    internal static class Ui
    {
        /// <summary>DPI scale of a control (1.0 at 100 %).</summary>
        public static float Scale(Control c)
        {
            try { return DeviceDpi(c) / 96f; }
            catch (MissingMethodException)
            {
                try { using (Graphics g = c.CreateGraphics()) return g.DpiX / 96f; } catch { return 1f; }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static int DeviceDpi(Control c) { return c.DeviceDpi; }
    }

    /// <summary>
    /// Small flag pictures. Windows' emoji font has no flag glyphs (🇷🇺 shows up as the letters "RU"),
    /// so the flags are drawn here instead.
    /// </summary>
    internal static class Flags
    {
        public static Bitmap Make(string lang, int width, int height)
        {
            var bmp = new Bitmap(width, height);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                var r = new RectangleF(0, 0, width, height);
                using (var path = Rounded(new RectangleF(0.5f, 0.5f, width - 1, height - 1), Math.Max(1.5f, height / 8f)))
                {
                    g.SetClip(path);
                    Draw(g, lang, r);
                    g.ResetClip();
                    using (var pen = new Pen(Color.FromArgb(90, 0, 0, 0), 1f))
                        g.DrawPath(pen, path);
                }
            }
            return bmp;
        }

        static void Draw(Graphics g, string lang, RectangleF r)
        {
            float w = r.Width, h = r.Height;
            switch (lang)
            {
                case "ru":
                    Fill(g, Color.White, 0, 0, w, h / 3f);
                    Fill(g, Color.FromArgb(0, 57, 166), 0, h / 3f, w, h / 3f);
                    Fill(g, Color.FromArgb(213, 43, 30), 0, 2 * h / 3f, w, h / 3f + 1);
                    break;
                case "es":
                    Fill(g, Color.FromArgb(170, 21, 27), 0, 0, w, h);
                    Fill(g, Color.FromArgb(241, 191, 0), 0, h / 4f, w, h / 2f);
                    break;
                case "de":
                    Fill(g, Color.Black, 0, 0, w, h / 3f);
                    Fill(g, Color.FromArgb(221, 0, 0), 0, h / 3f, w, h / 3f);
                    Fill(g, Color.FromArgb(255, 206, 0), 0, 2 * h / 3f, w, h / 3f + 1);
                    break;
                case "fr":
                    Fill(g, Color.FromArgb(0, 35, 149), 0, 0, w / 3f, h);
                    Fill(g, Color.White, w / 3f, 0, w / 3f, h);
                    Fill(g, Color.FromArgb(237, 41, 57), 2 * w / 3f, 0, w / 3f + 1, h);
                    break;
                case "it":
                    Fill(g, Color.FromArgb(0, 146, 70), 0, 0, w / 3f, h);
                    Fill(g, Color.White, w / 3f, 0, w / 3f, h);
                    Fill(g, Color.FromArgb(206, 43, 55), 2 * w / 3f, 0, w / 3f + 1, h);
                    break;
                case "pt": // Brazil
                    Fill(g, Color.FromArgb(0, 156, 59), 0, 0, w, h);
                    using (var b = new SolidBrush(Color.FromArgb(255, 223, 0)))
                        g.FillPolygon(b, new[] { new PointF(w * 0.08f, h / 2f), new PointF(w / 2f, h * 0.1f), new PointF(w * 0.92f, h / 2f), new PointF(w / 2f, h * 0.9f) });
                    using (var b = new SolidBrush(Color.FromArgb(0, 39, 118)))
                        g.FillEllipse(b, w / 2f - h * 0.23f, h / 2f - h * 0.23f, h * 0.46f, h * 0.46f);
                    break;
                case "uk":
                    Fill(g, Color.FromArgb(0, 87, 183), 0, 0, w, h / 2f);
                    Fill(g, Color.FromArgb(255, 215, 0), 0, h / 2f, w, h / 2f + 1);
                    break;
                case "nb": // Norway, 22 x 16 grid
                    Fill(g, Color.FromArgb(186, 12, 47), 0, 0, w, h);
                    Fill(g, Color.White, w * 6 / 22f, 0, w * 4 / 22f, h);
                    Fill(g, Color.White, 0, h * 6 / 16f, w, h * 4 / 16f);
                    Fill(g, Color.FromArgb(0, 32, 91), w * 7 / 22f, 0, w * 2 / 22f, h);
                    Fill(g, Color.FromArgb(0, 32, 91), 0, h * 7 / 16f, w, h * 2 / 16f);
                    break;
                case "hi": // India
                    Fill(g, Color.FromArgb(255, 153, 51), 0, 0, w, h / 3f);
                    Fill(g, Color.White, 0, h / 3f, w, h / 3f);
                    Fill(g, Color.FromArgb(19, 136, 8), 0, 2 * h / 3f, w, h / 3f + 1);
                    using (var pen = new Pen(Color.FromArgb(0, 0, 128), Math.Max(1f, h / 18f)))
                        g.DrawEllipse(pen, w / 2f - h * 0.14f, h / 2f - h * 0.14f, h * 0.28f, h * 0.28f);
                    break;
                default: // en: Union Jack
                    Fill(g, Color.FromArgb(1, 33, 105), 0, 0, w, h);
                    using (var white = new Pen(Color.White, h / 5f))
                    using (var red = new Pen(Color.FromArgb(200, 16, 46), h / 12f))
                    {
                        g.DrawLine(white, 0, 0, w, h);
                        g.DrawLine(white, w, 0, 0, h);
                        g.DrawLine(red, 0, 0, w, h);
                        g.DrawLine(red, w, 0, 0, h);
                    }
                    Fill(g, Color.White, w / 2f - h / 6f, 0, h / 3f, h);
                    Fill(g, Color.White, 0, h / 2f - h / 6f, w, h / 3f);
                    Fill(g, Color.FromArgb(200, 16, 46), w / 2f - h / 10f, 0, h / 5f, h);
                    Fill(g, Color.FromArgb(200, 16, 46), 0, h / 2f - h / 10f, w, h / 5f);
                    break;
            }
        }

        static void Fill(Graphics g, Color c, float x, float y, float w, float h)
        {
            using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h);
        }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>Slider for the clip length: 30 s steps from 30 s to 10 min.</summary>
    internal sealed class LengthSlider : Control
    {
        public const int Step = 30, Min = 30, Max = 600;
        int value = 120;
        bool dragging;

        public event EventHandler ValueChanged;

        public LengthSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
                     | ControlStyles.UserPaint | ControlStyles.Selectable | ControlStyles.StandardClick, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Height = 40;
        }

        public int Seconds
        {
            get { return value; }
            set
            {
                int v = Math.Max(Min, Math.Min(Max, (int)Math.Round(value / (double)Step) * Step));
                if (v == this.value) return;
                this.value = v;
                Invalidate();
                var h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            }
        }

        float Dpi { get { return Ui.Scale(this); } }
        float Pad { get { return 9 * Dpi; } }
        float TrackY { get { return 12 * Dpi; } }

        float XFor(int seconds)
        {
            return Pad + (Width - 2 * Pad) * (seconds - Min) / (float)(Max - Min);
        }

        int SecondsAt(int x)
        {
            float t = (x - Pad) / Math.Max(1f, Width - 2 * Pad);
            return (int)Math.Round(Min + t * (Max - Min));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(BackColor);
            float s = Dpi, y = TrackY, th = 4 * s;
            float x0 = XFor(Min), x1 = XFor(Max), xv = XFor(value);

            using (var track = Flags.Rounded(new RectangleF(x0, y - th / 2, x1 - x0, th), th / 2))
            using (var b = new SolidBrush(Theme.Input))
                g.FillPath(b, track);
            if (xv > x0 + 1)
                using (var fill = Flags.Rounded(new RectangleF(x0, y - th / 2, xv - x0, th), th / 2))
                using (var b = new SolidBrush(Theme.Accent))
                    g.FillPath(b, fill);

            // a tick for every 30 s, a longer one for every full minute
            for (int t = Min; t <= Max; t += Step)
            {
                float x = XFor(t);
                float len = t % 60 == 0 ? 5 * s : 2.5f * s;
                using (var p = new Pen(t <= value ? Color.FromArgb(150, Theme.Accent) : Color.FromArgb(90, 90, 100), 1f))
                    g.DrawLine(p, x, y + 6 * s, x, y + 6 * s + len);
            }

            float r = (Focused ? 8f : 7f) * s;
            using (var b = new SolidBrush(Color.FromArgb(245, 245, 245)))
                g.FillEllipse(b, xv - r, y - r, 2 * r, 2 * r);
            using (var p = new Pen(Theme.Accent, 2f * s))
                g.DrawEllipse(p, xv - r, y - r, 2 * r, 2 * r);

            using (var f = new Font(Font.FontFamily, Font.Size * 0.85f))
            using (var b = new SolidBrush(Theme.Muted))
            {
                float ty = y + 12 * s;
                string a = L.Duration(Min), z = L.Duration(Max), mid = L.Duration(300);
                g.DrawString(a, f, b, Math.Max(0, x0 - 6 * s), ty);
                SizeF zs = g.MeasureString(z, f);
                g.DrawString(z, f, b, Math.Min(Width - zs.Width, x1 - zs.Width + 6 * s), ty);
                SizeF ms = g.MeasureString(mid, f);
                g.DrawString(mid, f, b, XFor(300) - ms.Width / 2, ty);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            dragging = true;
            Capture = true;
            Seconds = SecondsAt(e.X);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging) Seconds = SecondsAt(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
            Capture = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Seconds = value + (e.Delta > 0 ? Step : -Step);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: case Keys.Home: case Keys.End:
                    return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            switch (e.KeyCode)
            {
                case Keys.Left: case Keys.Down: Seconds = value - Step; break;
                case Keys.Right: case Keys.Up: Seconds = value + Step; break;
                case Keys.PageDown: Seconds = value - 60; break;
                case Keys.PageUp: Seconds = value + 60; break;
                case Keys.Home: Seconds = Min; break;
                case Keys.End: Seconds = Max; break;
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    }

    /// <summary>Dark look for context menus (tray menu, language menu).</summary>
    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            // checked items are shown by the accent bar below, keep the image (flag) visible
            if (e.Image != null) e.Graphics.DrawImage(e.Image, e.ImageRectangle);
            using (var b = new SolidBrush(Theme.Accent))
                e.Graphics.FillRectangle(b, 2, e.Item.ContentRectangle.Top + 3, 3, e.Item.ContentRectangle.Height - 6);
        }

        sealed class DarkColors : ProfessionalColorTable
        {
            static readonly Color Bg = Color.FromArgb(40, 40, 46);
            static readonly Color Hover = Color.FromArgb(58, 58, 68);
            public override Color ToolStripDropDownBackground { get { return Bg; } }
            public override Color ImageMarginGradientBegin { get { return Bg; } }
            public override Color ImageMarginGradientMiddle { get { return Bg; } }
            public override Color ImageMarginGradientEnd { get { return Bg; } }
            public override Color MenuBorder { get { return Color.FromArgb(70, 70, 80); } }
            public override Color MenuItemBorder { get { return Hover; } }
            public override Color MenuItemSelected { get { return Hover; } }
            public override Color MenuItemSelectedGradientBegin { get { return Hover; } }
            public override Color MenuItemSelectedGradientEnd { get { return Hover; } }
            public override Color MenuItemPressedGradientBegin { get { return Hover; } }
            public override Color MenuItemPressedGradientEnd { get { return Hover; } }
            public override Color SeparatorDark { get { return Color.FromArgb(70, 70, 80); } }
            public override Color SeparatorLight { get { return Bg; } }
            public override Color CheckBackground { get { return Bg; } }
            public override Color CheckSelectedBackground { get { return Hover; } }
            public override Color CheckPressedBackground { get { return Hover; } }
        }
    }

    /// <summary>Shown on the very first start: pick the interface language.</summary>
    internal sealed class LanguageForm : Form
    {
        public string Chosen { get; private set; }
        Button preselected;

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (preselected != null) preselected.Focus();
        }

        public LanguageForm(string preselect)
        {
            Chosen = preselect;
            Text = "ShRePlay";
            Icon = TrayApp.AppIcon;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 10f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(24, 18, 24, 20);

            var panel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            var title = new Label { Text = "ShRePlay", AutoSize = true, Font = new Font("Segoe UI Semibold", 15f), Margin = new Padding(0, 0, 0, 2) };
            // "choose your language" in the language Windows suggests, plus English
            string pick = L.Raw(L.IsKnown(preselect) ? preselect : "en", "pick.title") ?? "Choose your language";
            string pickEn = L.Raw("en", "pick.title");
            var sub = new Label
            {
                Text = pick == pickEn ? pick : pick + " · " + pickEn,
                AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(2, 0, 0, 14),
            };
            panel.Controls.Add(title);
            panel.Controls.Add(sub);

            // two columns: ten languages in one column would not fit a 150 % laptop screen
            var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(0) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            for (int i = 0; i < L.Codes.Length; i++)
            {
                string code = L.Codes[i];
                var b = new Button
                {
                    Text = "   " + L.Names[i],
                    Image = Flags.Make(code, 30, 20),
                    ImageAlign = ContentAlignment.MiddleLeft,
                    TextAlign = ContentAlignment.MiddleLeft,
                    TextImageRelation = TextImageRelation.ImageBeforeText,
                    FlatStyle = FlatStyle.Flat,
                    BackColor = code == preselect ? Color.FromArgb(52, 64, 40) : Theme.Input,
                    ForeColor = Theme.Text,
                    Size = new Size(210, 44),
                    Padding = new Padding(12, 0, 0, 0),
                    Margin = new Padding(0, 0, i % 2 == 0 ? 8 : 0, 8),
                    Cursor = Cursors.Hand,
                };
                b.FlatAppearance.BorderSize = code == preselect ? 1 : 0;
                b.FlatAppearance.BorderColor = Theme.Accent;
                b.Click += (s, e) => { Chosen = code; DialogResult = DialogResult.OK; Close(); };
                grid.Controls.Add(b, i % 2, i / 2);
                if (code == preselect) preselected = b;
            }
            panel.Controls.Add(grid);
            panel.Location = new Point(Padding.Left, Padding.Top);   // a plain Form does not move its children by Padding
            Controls.Add(panel);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.UseDarkTitleBar(Handle);
        }
    }

    /// <summary>Shown after the language on first start, then on every start until "don't show again" is ticked.</summary>
    internal sealed class GpuNoticeForm : Form
    {
        public const int MinDriver = 61000;     // the bundled ffmpeg is built with NVENC SDK 13.1 → driver 610.00+
        readonly CheckBox dontShow = new CheckBox();
        readonly Button accept = new Button();

        public bool DontShowAgain { get { return dontShow.Checked; } }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            accept.Focus();
            Activate();
        }

        public GpuNoticeForm(List<GpuInfo> gpus)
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
            TopMost = true;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(24, 18, 24, 18);

            var panel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            var title = new Label { Text = L.T("gpu.title"), AutoSize = true, Font = new Font("Segoe UI Semibold", 14f), Margin = new Padding(0, 0, 0, 10) };
            var text = new Label
            {
                Text = L.F("gpu.text", MinDriver / 100),
                AutoSize = true,
                MaximumSize = new Size(440, 0),
                Margin = new Padding(0, 0, 0, 10),
            };
            panel.Controls.Add(title);
            panel.Controls.Add(text);
            panel.Controls.Add(new Label
            {
                Text = L.T("gpu.process"),
                AutoSize = true,
                MaximumSize = new Size(440, 0),
                ForeColor = Theme.Muted,
                Margin = new Padding(0, 0, 0, 10),
            });

            Color color;
            string found = Describe(gpus, out color);
            if (found != null)
            {
                var detected = new Label
                {
                    Text = found,
                    AutoSize = true,
                    MaximumSize = new Size(440, 0),
                    ForeColor = color,
                    Margin = new Padding(0, 0, 0, 12),
                };
                panel.Controls.Add(detected);
            }

            dontShow.Text = L.T("gpu.dontshow");
            dontShow.AutoSize = true;
            dontShow.ForeColor = Theme.Text;
            dontShow.Margin = new Padding(0, 4, 0, 0);

            accept.Text = L.T("gpu.accept");
            accept.AutoSize = true;
            accept.FlatStyle = FlatStyle.Flat;
            accept.FlatAppearance.BorderSize = 0;
            accept.BackColor = Theme.Accent;
            accept.ForeColor = Color.Black;
            accept.Padding = new Padding(16, 3, 16, 3);
            accept.Margin = new Padding(0);
            accept.Cursor = Cursors.Hand;
            accept.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };

            var bottom = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 6, 0, 0), Width = 440 };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.Controls.Add(dontShow, 0, 0);
            bottom.Controls.Add(accept, 1, 0);
            bottom.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            panel.Controls.Add(bottom);
            bottom.MinimumSize = new Size(440, 0);
            panel.Location = new Point(Padding.Left, Padding.Top);   // a plain Form does not move its children by Padding
            Controls.Add(panel);
            AcceptButton = accept;
            CancelButton = accept;
        }

        /// <summary>A line about the graphics card found in this PC, or null if nothing could be read.</summary>
        internal static string Describe(List<GpuInfo> gpus, out Color color)
        {
            color = Theme.Muted;
            if (gpus == null || gpus.Count == 0) return null;
            GpuInfo nv = null;
            foreach (GpuInfo g in gpus)
                if (g.IsNvidia && (nv == null || g.NvidiaDriver > nv.NvidiaDriver)) nv = g;
            if (nv == null)
            {
                color = Theme.Error;
                return L.F("gpu.none", gpus[0].Name);
            }
            if (nv.NvidiaDriver == 0) return L.F("gpu.found", nv.Name);
            if (nv.NvidiaDriver >= MinDriver)
            {
                color = Theme.Accent;
                return L.F("gpu.ok", nv.Name, nv.NvidiaDriverText);
            }
            color = Theme.Starting;
            return L.F("gpu.old", nv.Name, nv.NvidiaDriverText, MinDriver / 100);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.UseDarkTitleBar(Handle);
        }
    }
}
