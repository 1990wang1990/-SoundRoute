using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SoundRoute
{
    /// <summary>A small click-through, non-activating overlay used only for hotkey feedback.</summary>
    internal sealed class VolumeOsd : Form
    {
        private readonly Timer _hideTimer = new Timer();
        private string _title = "";
        private string _detail = "";
        private int _percent = -1;
        private bool _muted;
        private float _scale = 1f;
        private const int BaseWidth = 430;
        private const int BaseHeight = 92;

        public VolumeOsd()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.FromArgb(15, 29, 50);
            Opacity = 0.95;
            DoubleBuffered = true;
            AutoScaleMode = AutoScaleMode.None;
            _hideTimer.Tick += delegate { _hideTimer.Stop(); Hide(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000020; // NOACTIVATE | TOOLWINDOW | TRANSPARENT
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE → MA_NOACTIVATE
            base.WndProc(ref m);
        }

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        public void Present(string title, string detail, int percent, bool muted)
        {
            _title = title ?? "";
            _detail = detail ?? "";
            _percent = percent;
            _muted = muted;
            IntPtr foreground = GetForegroundWindow();
            Screen screen = foreground != IntPtr.Zero ? Screen.FromHandle(foreground) : Screen.PrimaryScreen;
            float scale = 1f;
            try { if (foreground != IntPtr.Zero) { uint dpi = GetDpiForWindow(foreground); if (dpi >= 96 && dpi <= 480) scale = dpi / 96f; } } catch { }
            if (scale == 1f) { try { using (Graphics g = CreateGraphics()) scale = g.DpiX / 96f; } catch { } }
            _scale = scale;
            int w = (int)Math.Round(BaseWidth * scale);
            int h = (int)Math.Round(BaseHeight * scale);
            Rectangle area = screen.WorkingArea;
            int x = area.Left + (area.Width - w) / 2;
            int y = area.Bottom - h - (int)Math.Round(54 * scale);
            Bounds = new Rectangle(x, y, w, h);
            using (GraphicsPath path = Rounded(new RectangleF(0, 0, w - 1, h - 1), 18f * scale))
                Region = new Region(path);
            if (!IsHandleCreated) CreateHandle();
            if (IsHandleCreated) ShowWindow(Handle, 4); // SW_SHOWNOACTIVATE
            Invalidate();
            Update();
            _hideTimer.Stop();
            _hideTimer.Interval = 1700;
            _hideTimer.Start();
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hwnd, int command);

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = radius * 2f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            float s = _scale;
            Color accent = _muted ? Color.FromArgb(255, 158, 115) : Color.FromArgb(84, 208, 240);
            using (GraphicsPath border = Rounded(new RectangleF(1.5f * s, 1.5f * s, Width - 3f * s - 1, Height - 3f * s - 1), 17f * s))
            using (Pen pen = new Pen(Color.FromArgb(130, accent), 1.5f * s)) g.DrawPath(pen, border);
            using (SolidBrush titleBrush = new SolidBrush(Color.FromArgb(241, 247, 255)))
            using (SolidBrush detailBrush = new SolidBrush(Color.FromArgb(168, 190, 214)))
            using (SolidBrush accentBrush = new SolidBrush(accent))
            {
                using (Font titleFont = new Font("Microsoft YaHei UI", 15f * s, FontStyle.Bold, GraphicsUnit.Pixel))
                using (Font detailFont = new Font("Microsoft YaHei UI", 12.5f * s, FontStyle.Regular, GraphicsUnit.Pixel))
                {
                    g.DrawString(_title, titleFont, titleBrush, 22f * s, 15f * s);
                    g.DrawString(_detail, detailFont, detailBrush, new RectangleF(22f * s, 46f * s, Width - 44f * s, 20f * s));
                }
                if (_percent >= 0)
                {
                    float bx = 22f * s, by = 74f * s, bw = Width - 44f * s, bh = 5f * s;
                    using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(44, 65, 94)))
                    using (GraphicsPath track = Rounded(new RectangleF(bx, by, bw, bh), bh / 2f)) g.FillPath(trackBrush, track);
                    float fill = Math.Max(0f, Math.Min(1f, _percent / 100f));
                    if (fill > 0.006f)
                        using (GraphicsPath amount = Rounded(new RectangleF(bx, by, Math.Max(bh, bw * fill), bh), bh / 2f)) g.FillPath(accentBrush, amount);
                }
                else
                {
                    // Draw a muted speaker glyph for non-volume status messages.
                    float cx = Width - 42f * s, cy = 38f * s;
                    PointF[] horn = new PointF[] { new PointF(cx - 10f * s, cy - 4f * s), new PointF(cx - 4f * s, cy - 4f * s), new PointF(cx + 3f * s, cy - 11f * s), new PointF(cx + 3f * s, cy + 11f * s), new PointF(cx - 4f * s, cy + 4f * s), new PointF(cx - 10f * s, cy + 4f * s) };
                    g.FillPolygon(accentBrush, horn);
                    using (Pen pen = new Pen(accent, 2f * s)) { g.DrawLine(pen, cx + 9f * s, cy - 5f * s, cx + 18f * s, cy + 5f * s); g.DrawLine(pen, cx + 18f * s, cy - 5f * s, cx + 9f * s, cy + 5f * s); }
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _hideTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
