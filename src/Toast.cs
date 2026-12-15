using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ShRePlay
{
    /// <summary>
    /// Silent, click-through notification in the corner of the recorded monitor.
    /// It never takes focus and is excluded from screen capture, so it does not end up in clips.
    /// </summary>
    internal sealed class Toast : Form
    {
        readonly Timer timer = new Timer { Interval = 30 };
        string title = "", details = "";
        ToastKind kind;
        int visibleUntil;
        bool fading;
        int ticks;
        readonly Font titleFont, detailFont;

        public Toast()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(28, 28, 32);
            Opacity = 0.97;
            titleFont = new Font("Segoe UI Semibold", 10.5f);
            detailFont = new Font("Segoe UI", 9f);
            timer.Tick += OnTick;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= (int)(Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE
                                    | Native.WS_EX_TRANSPARENT | Native.WS_EX_LAYERED);
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.SetWindowDisplayAffinity(Handle, Native.WDA_EXCLUDEFROMCAPTURE);
            Native.RoundCorners(Handle);
        }

        public void ShowMessage(ToastKind k, string t, string d, Rectangle monitor)
        {
            kind = k;
            title = t ?? "";
            details = d ?? "";

            float scale = Ui.Scale(this);
            int w = (int)(340 * scale), h = (int)(64 * scale), margin = (int)(24 * scale);
            Bounds = new Rectangle(monitor.Right - w - margin, monitor.Top + margin, w, h);

            fading = false;
            Opacity = 0.97;
            visibleUntil = Environment.TickCount + (k == ToastKind.Progress ? 15000 : k == ToastKind.Error ? 5000 : 2800);
            if (!Visible) Show();
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, Left, Top, Width, Height, Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            Invalidate();
            timer.Start();
        }

        void OnTick(object sender, EventArgs e)
        {
            if (!fading)
            {
                // games in borderless mode like to put themselves on top: keep re-asserting our place
                if (++ticks % 10 == 0)
                    Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                                        Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
                if (Environment.TickCount - visibleUntil >= 0) fading = true;
                return;
            }
            double o = Opacity - 0.08;
            if (o <= 0.05)
            {
                timer.Stop();
                Hide();
                Opacity = 0.97;
                return;
            }
            Opacity = o;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            float s = Ui.Scale(this);

            Color accent = kind == ToastKind.Recording ? Color.FromArgb(229, 57, 53)
                         : kind == ToastKind.Paused ? Color.FromArgb(240, 190, 50)
                         : kind == ToastKind.Error ? Color.FromArgb(239, 83, 80)
                         : kind == ToastKind.Success ? Color.FromArgb(118, 185, 0)
                         : Color.FromArgb(120, 160, 255);
            using (var b = new SolidBrush(accent))
                g.FillRectangle(b, 0, 0, (int)(5 * s), Height);

            // status mark: a dot, or two bars for a paused recording
            float dot = 10 * s;
            using (var b = new SolidBrush(accent))
            {
                if (kind == ToastKind.Paused)
                {
                    float bw = 3.5f * s, gap = 3 * s, bh = 12 * s, top = (Height - bh) / 2f;
                    g.FillRectangle(b, 18 * s, top, bw, bh);
                    g.FillRectangle(b, 18 * s + bw + gap, top, bw, bh);
                }
                else g.FillEllipse(b, 18 * s, (Height - dot) / 2f, dot, dot);
            }

            float x = 40 * s;
            var titleRect = new RectangleF(x, 11 * s, Width - x - 12 * s, 22 * s);
            var detailRect = new RectangleF(x, 33 * s, Width - x - 12 * s, 22 * s);
            var fmt = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using (var tb = new SolidBrush(Color.FromArgb(245, 245, 245)))
                g.DrawString(title, titleFont, tb, titleRect, fmt);
            using (var db = new SolidBrush(Color.FromArgb(170, 170, 178)))
                g.DrawString(details, detailFont, db, detailRect, fmt);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); titleFont.Dispose(); detailFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
