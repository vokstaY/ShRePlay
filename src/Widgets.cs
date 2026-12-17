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
        /// <summary>For tests/UiShot.cs only: pretend the window is on a screen with this scale (mono has one DPI).</summary>
        internal static float TestScale = 0f;

        /// <summary>DPI scale of a control (1.0 at 100 %).</summary>
        public static float Scale(Control c)
        {
            if (TestScale > 0) return TestScale;
            int real = WindowDpi(c);
            if (real > 0) return real / 96f;
            try { return DeviceDpi(c) / 96f; }
            catch (MissingMethodException)
            {
                try { using (Graphics g = c.CreateGraphics()) return g.DpiX / 96f; } catch { return 1f; }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static int DeviceDpi(Control c) { return c.DeviceDpi; }

        static bool noWindowDpi;

        /// <summary>
        /// The DPI Windows gives the window right now (Windows 10 1607+), 0 if unknown. WinForms' DeviceDpi can lag:
        /// a window made on one monitor and placed on another before it was shown kept the first one's DPI.
        /// </summary>
        public static int WindowDpi(Control c)
        {
            if (noWindowDpi || !c.IsHandleCreated) return 0;
            try { return (int)Native.GetDpiForWindow(c.Handle); }
            catch (EntryPointNotFoundException) { noWindowDpi = true; }     // older Windows, mono
            catch (DllNotFoundException) { noWindowDpi = true; }
            return 0;
        }

        static bool noMonitorDpi;

        /// <summary>The DPI of the screen under a point (its scaling in Windows' settings), 0 if unknown.</summary>
        public static int ScreenDpiAt(Point p)
        {
            if (TestScale > 0) return (int)Math.Round(96 * TestScale);
            if (noMonitorDpi) return 0;
            try
            {
                IntPtr mon = Native.MonitorFromPoint(new Native.POINT { X = p.X, Y = p.Y }, 2 /* MONITOR_DEFAULTTONEAREST */);
                uint x, y;
                if (mon != IntPtr.Zero && Native.GetDpiForMonitor(mon, 0 /* MDT_EFFECTIVE_DPI */, out x, out y) == 0) return (int)y;
            }
            catch (EntryPointNotFoundException) { noMonitorDpi = true; }    // older Windows, mono
            catch (DllNotFoundException) { noMonitorDpi = true; }
            return 0;
        }

        /// <summary>
        /// The mouse wheel over a value (a drop-down list, the clip length slider) scrolls the page instead of changing
        /// the value: scrolling a long page, the pointer passes over them, and a monitor or codec changed unnoticed.
        /// Scrolls the nearest scrolling container the way WinForms scrolls it over the rest of the page (Delta pixels);
        /// nothing happens when the page fits. Marks the wheel as handled, so Windows' own list does not see it.
        /// </summary>
        public static void WheelToPage(Control c, MouseEventArgs e)
        {
            var handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
            for (Control p = c.Parent; p != null; p = p.Parent)
            {
                var sc = p as ScrollableControl;
                if (sc == null || !sc.AutoScroll || !sc.VerticalScroll.Visible) continue;
                Point at = sc.AutoScrollPosition;       // negative while scrolled
                sc.AutoScrollPosition = new Point(-at.X, Math.Max(0, -at.Y - e.Delta));
                return;
            }
        }
    }

    /// <summary>
    /// A drop-down list the mouse wheel does not change: over a closed list the wheel scrolls the page (see
    /// <see cref="Ui.WheelToPage"/>). A click, or the keyboard once it has the focus, picks as usual; an open list
    /// scrolls with the wheel as usual.
    /// </summary>
    internal sealed class PageComboBox : ComboBox
    {
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (DroppedDown) { base.OnMouseWheel(e); return; }
            Ui.WheelToPage(this, e);
        }
    }

    /// <summary>
    /// A button whose text changes ("Save" / "Saved ✓") without changing its size: it is always as wide as the wider
    /// of its two texts, so the buttons next to it do not jump.
    /// </summary>
    internal sealed class SteadyButton : Button
    {
        string other = "";

        /// <summary>
        /// Exactly as wide as it needs: a button that only grows (the default) would keep a wider width it once had,
        /// and mono's preferred size of such a button already includes it. The wider text is never under 75 px anyway.
        /// </summary>
        public SteadyButton() { AutoSizeMode = AutoSizeMode.GrowAndShrink; }

        /// <summary>The text it shows at other times.</summary>
        public string OtherText
        {
            get { return other; }
            set
            {
                value = value ?? "";
                if (value == other) return;
                other = value;
                if (AutoSize && Parent != null) Parent.PerformLayout(this, "Text");
            }
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            Size s = base.GetPreferredSize(proposedSize);
            if (other.Length == 0) return s;
            int extra = TextRenderer.MeasureText(other, Font).Width - TextRenderer.MeasureText(Text, Font).Width;
            if (extra > 0) s.Width += extra;
            return s;
        }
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

    /// <summary>Slider for the clip length: 15 s steps from 30 s to 10 min.</summary>
    internal sealed class LengthSlider : Control
    {
        public const int Step = Settings.BufferStep, Min = Settings.BufferMin, Max = Settings.BufferMax;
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

            // a tick for every 30 s, a longer one for every full minute; a tick for each 15 s step would be 8 px apart
            // at 100 % and read as a grey comb, so the knob also stops halfway between two ticks
            for (int t = Min; t <= Max; t += 30)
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

        /// <summary>The wheel scrolls the page, it does not change the length (the arrow keys and the mouse do).</summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Ui.WheelToPage(this, e);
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

    /// <summary>
    /// The big buttons of the main page (save a clip, record, pause, stop): an icon, a label and a smaller second line
    /// (the hotkey, how long a clip is). Drawn here because a plain Button has one font and no room for a second line.
    /// Everything is sized from the font, so it follows the screen's scaling like the text does.
    /// </summary>
    internal sealed class BigButton : Button
    {
        public enum Glyph { None, Clip, Record, Pause, Resume, Stop }

        string sub = "";
        Glyph glyph;
        bool hover, pressed;

        public BigButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                     | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            UseMnemonic = false;
            Font = new Font("Segoe UI Semibold", 12f);
        }

        /// <summary>Changes label, second line, icon and colours; repaints only when something changed (called every second).</summary>
        public void Set(string text, string subText, Glyph icon, Color back, Color fore)
        {
            subText = subText ?? "";
            if (Text == text && sub == subText && glyph == icon && BackColor == back && ForeColor == fore) return;
            Text = text;
            sub = subText;
            glyph = icon;
            BackColor = back;
            ForeColor = fore;
            AccessibleDescription = subText;
            Invalidate();
        }

        public string SubText { get { return sub; } }

        /// <summary>Icon above the text, for the narrow Pause and Stop: both look the same whatever fits.</summary>
        public bool Stacked { get; set; }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color parentBack = Parent != null ? Parent.BackColor : Theme.Back;
            g.Clear(parentBack);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            Color back = pressed ? Mix(BackColor, Color.Black, 0.12f) : hover ? Mix(BackColor, Color.White, 0.14f) : BackColor;
            float unit = Font.Height;                       // everything below is sized from the font
            float radius = unit * 0.3f;
            var r = new RectangleF(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = Flags.Rounded(r, radius))
            using (var b = new SolidBrush(back))
                g.FillPath(b, path);
            if (Focused && ShowFocusCues)
            {
                float w = Math.Max(1.5f, unit / 10f);
                var fr = RectangleF.Inflate(r, -w * 1.5f, -w * 1.5f);
                using (GraphicsPath path = Flags.Rounded(fr, Math.Max(1f, radius - w)))
                using (var p = new Pen(Color.FromArgb(200, ForeColor), w))
                    g.DrawPath(p, path);
            }

            // Wide: the icon left of two lines of text, the whole block centred. Narrow (Pause and Stop side by side):
            // the icon above the text. Still too narrow: smaller text; no room left for the icon: no icon.
            float pad = unit * 0.55f, gap = unit * 0.45f;
            float icon = glyph == Glyph.None ? 0 : unit * 1.15f;
            bool stacked = Stacked && icon > 0;
            if (stacked) icon = unit * 0.9f;
            Font main = Font;
            Font small = new Font("Segoe UI", Font.SizeInPoints * 0.75f);
            bool ownMain = false;
            try
            {
                TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
                Size mainSize = TextRenderer.MeasureText(g, Text, main, Size.Empty, flags);
                Size subSize = sub.Length > 0 ? TextRenderer.MeasureText(g, sub, small, Size.Empty, flags) : Size.Empty;
                float avail = Width - 2 * pad;
                if (icon > 0 && !stacked && icon + gap + Math.Max(mainSize.Width, subSize.Width) > avail)
                {
                    stacked = true;
                    icon = unit * 0.9f;
                }
                for (float pt = main.SizeInPoints - 0.5f; Math.Max(mainSize.Width, subSize.Width) > avail && pt >= 8f; pt -= 0.5f)
                {
                    if (ownMain) main.Dispose();
                    main = new Font(Font.FontFamily, pt, Font.Style);
                    ownMain = true;
                    small.Dispose();
                    small = new Font("Segoe UI", pt * 0.75f);
                    mainSize = TextRenderer.MeasureText(g, Text, main, Size.Empty, flags);
                    subSize = sub.Length > 0 ? TextRenderer.MeasureText(g, sub, small, Size.Empty, flags) : Size.Empty;
                }
                float textH = mainSize.Height + (sub.Length > 0 ? subSize.Height : 0);
                float stackGap = unit * 0.2f;
                if (stacked && icon + stackGap + textH > Height - unit * 0.3f) icon = 0;

                float x, y, textW;
                TextFormatFlags align;
                if (stacked || icon == 0)
                {
                    // everything centred in a column
                    textW = avail;
                    x = pad;
                    float blockH = (icon > 0 ? icon + stackGap : 0) + textH;
                    y = (Height - blockH) / 2f;
                    if (icon > 0)
                    {
                        DrawGlyph(g, glyph, new RectangleF((Width - icon) / 2f, y, icon, icon), ForeColor);
                        y += icon + stackGap;
                    }
                    align = TextFormatFlags.HorizontalCenter;
                }
                else
                {
                    textW = Math.Min(avail - icon - gap, Math.Max(mainSize.Width, subSize.Width));
                    x = (Width - (icon + gap + textW)) / 2f;
                    y = (Height - textH) / 2f;
                    DrawGlyph(g, glyph, new RectangleF(x, (Height - icon) / 2f, icon, icon), ForeColor);
                    x += icon + gap;
                    align = TextFormatFlags.Left;
                }
                flags |= TextFormatFlags.EndEllipsis | align;
                var mainRect = new Rectangle((int)Math.Round(x), (int)Math.Round(y), (int)Math.Ceiling(textW), mainSize.Height);
                TextRenderer.DrawText(g, Text, main, mainRect, ForeColor, back, flags);
                if (sub.Length > 0)
                {
                    var subRect = new Rectangle(mainRect.X, mainRect.Bottom, mainRect.Width, subSize.Height);
                    TextRenderer.DrawText(g, sub, small, subRect, Mix(ForeColor, back, 0.28f), back, flags);
                }
            }
            finally
            {
                if (ownMain) main.Dispose();
                small.Dispose();
            }
        }

        /// <summary>Replay arrow, red dot, pause bars, play triangle, stop square.</summary>
        static void DrawGlyph(Graphics g, Glyph kind, RectangleF r, Color color)
        {
            float s = r.Width / 20f;
            using (var b = new SolidBrush(color))
            {
                switch (kind)
                {
                    case Glyph.Clip:
                        {
                            // a clock face with an arrow going back round it: "the last minutes"
                            float cx = r.X + 10.5f * s, cy = r.Y + 10f * s, rad = 7.5f * s;
                            const float start = 205f;   // the arrow end, left of the centre; the arc runs clockwise from it
                            using (var p = new Pen(color, 2f * s) { EndCap = LineCap.Round })
                            {
                                g.DrawArc(p, cx - rad, cy - rad, 2 * rad, 2 * rad, start + 8, 292);
                                g.DrawLine(p, cx, cy, cx, cy - 4.6f * s);
                                g.DrawLine(p, cx, cy, cx + 3.2f * s, cy + 2f * s);
                            }
                            // arrowhead at the start of the arc, pointing the other way round (back in time)
                            double a = start * Math.PI / 180;
                            float px = cx + rad * (float)Math.Cos(a), py = cy + rad * (float)Math.Sin(a);
                            float dx = (float)Math.Sin(a), dy = -(float)Math.Cos(a);        // tangent, anticlockwise
                            float nx = (float)Math.Cos(a), ny = (float)Math.Sin(a);         // outwards
                            float len = 4.2f * s, half = 3.2f * s;
                            g.FillPolygon(b, new[]
                            {
                                new PointF(px + dx * len, py + dy * len),
                                new PointF(px + nx * half - dx * 1.2f * s, py + ny * half - dy * 1.2f * s),
                                new PointF(px - nx * half - dx * 1.2f * s, py - ny * half - dy * 1.2f * s),
                            });
                        }
                        break;
                    case Glyph.Record:
                        using (var red = new SolidBrush(Theme.RecordRed))
                            g.FillEllipse(red, r.X + 3f * s, r.Y + 3f * s, 14f * s, 14f * s);
                        using (var p = new Pen(Color.FromArgb(120, 255, 255, 255), 1.2f * s))
                            g.DrawEllipse(p, r.X + 3f * s, r.Y + 3f * s, 14f * s, 14f * s);
                        break;
                    case Glyph.Pause:
                        using (GraphicsPath a = Flags.Rounded(new RectangleF(r.X + 4.5f * s, r.Y + 3.5f * s, 4f * s, 13f * s), 1f * s))
                        using (GraphicsPath c = Flags.Rounded(new RectangleF(r.X + 11.5f * s, r.Y + 3.5f * s, 4f * s, 13f * s), 1f * s))
                        {
                            g.FillPath(b, a);
                            g.FillPath(b, c);
                        }
                        break;
                    case Glyph.Resume:
                        g.FillPolygon(b, new[] { new PointF(r.X + 5.5f * s, r.Y + 3f * s), new PointF(r.X + 17f * s, r.Y + 10f * s), new PointF(r.X + 5.5f * s, r.Y + 17f * s) });
                        break;
                    case Glyph.Stop:
                        using (GraphicsPath sq = Flags.Rounded(new RectangleF(r.X + 4f * s, r.Y + 4f * s, 12f * s, 12f * s), 1.5f * s))
                            g.FillPath(b, sq);
                        break;
                }
            }
        }
    }

    /// <summary>Gear (settings) and arrow (back) for the top of the window, drawn for the screen's scaling.</summary>
    internal static class NavIcons
    {
        public static Bitmap Gear(int size, Color color)
        {
            var bmp = new Bitmap(size, size);
            float s = size / 20f, c = size / 2f;
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                // eight teeth around a ring
                var pts = new List<PointF>();
                float outer = 9.2f * s, inner = 6.9f * s;
                for (int k = 0; k < 8; k++)
                {
                    double a = k * Math.PI / 4;
                    foreach (var p in new[] { Tuple.Create(inner, -0.36), Tuple.Create(outer, -0.2), Tuple.Create(outer, 0.2), Tuple.Create(inner, 0.36) })
                        pts.Add(new PointF(c + (float)(p.Item1 * Math.Cos(a + p.Item2)), c + (float)(p.Item1 * Math.Sin(a + p.Item2))));
                }
                using (var b = new SolidBrush(color))
                    g.FillPolygon(b, pts.ToArray());
                // the hole shows the button's colour, also when hovered
                g.CompositingMode = CompositingMode.SourceCopy;
                using (var cut = new SolidBrush(Color.Transparent))
                    g.FillEllipse(cut, c - 3.1f * s, c - 3.1f * s, 6.2f * s, 6.2f * s);
            }
            return bmp;
        }

        public static Bitmap Back(int size, Color color)
        {
            var bmp = new Bitmap(size, size);
            float s = size / 20f;
            using (Graphics g = Graphics.FromImage(bmp))
            using (var p = new Pen(color, Math.Max(1.5f, 2f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawLine(p, 3.5f * s, 10f * s, 16.5f * s, 10f * s);
                g.DrawLines(p, new[] { new PointF(9.5f * s, 4f * s), new PointF(3.5f * s, 10f * s), new PointF(9.5f * s, 16f * s) });
            }
            return bmp;
        }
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

    /// <summary>
    /// Closing the ShRePlay window with changes that were not saved: Save / Don't save / Cancel.
    /// "Save" no longer closes the window, so "Close" must not drop a change without a word.
    /// </summary>
    internal sealed class SaveChangesForm : Form
    {
        readonly Button save;

        public SaveChangesForm()
        {
            Text = "ShRePlay";
            Icon = TrayApp.AppIcon;
            BackColor = Theme.Back;
            ForeColor = Theme.Text;
            Font = new Font("Segoe UI", 10f);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(24, 18, 24, 20);

            var panel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
            panel.Controls.Add(new Label
            {
                Text = L.T("unsaved.text"),
                AutoSize = true,
                MaximumSize = new Size(400, 0),
                Font = new Font("Segoe UI Semibold", 11.5f),
                Margin = new Padding(0, 0, 0, 16),
            });
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            save = Make(L.T("btn.save"), true, DialogResult.Yes);
            Button dontSave = Make(L.T("btn.dontsave"), false, DialogResult.No);
            Button cancel = Make(L.T("btn.cancel"), false, DialogResult.Cancel);
            cancel.Margin = new Padding(0);
            buttons.Controls.AddRange(new Control[] { save, dontSave, cancel });
            panel.Controls.Add(buttons);
            panel.Location = new Point(Padding.Left, Padding.Top);   // a plain Form does not move its children by Padding
            Controls.Add(panel);
            AcceptButton = save;
            CancelButton = cancel;
        }

        static Button Make(string text, bool primary, DialogResult result)
        {
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Theme.Accent : Theme.Input,
                ForeColor = primary ? Color.Black : Theme.Text,
                Padding = new Padding(12, 3, 12, 3),
                Margin = new Padding(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                DialogResult = result,
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            save.Focus();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.UseDarkTitleBar(Handle);
        }
    }
}
