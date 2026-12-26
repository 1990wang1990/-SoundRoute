using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace SoundRoute
{
    internal static class Palette
    {
        public static readonly Color BgTop = Color.FromArgb(10, 17, 33);
        public static readonly Color BgBottom = Color.FromArgb(7, 11, 22);
        public static readonly Color TextPrimary = Color.FromArgb(242, 247, 255);
        public static readonly Color TextSecondary = Color.FromArgb(156, 172, 198);
        public static readonly Color TextMuted = Color.FromArgb(104, 121, 150);
        public static readonly Color TextDim = Color.FromArgb(72, 88, 116);
        public static readonly Color Cyan = Color.FromArgb(77, 219, 238);
        public static readonly Color CyanDeep = Color.FromArgb(51, 177, 220);
        public static readonly Color Orange = Color.FromArgb(255, 163, 108);
        public static readonly Color OrangeDeep = Color.FromArgb(242, 118, 92);
        public static readonly Color Blue = Color.FromArgb(104, 158, 255);
        public static readonly Color Green = Color.FromArgb(82, 222, 166);
        public static readonly Color Purple = Color.FromArgb(172, 148, 255);
        public static readonly Color Pink = Color.FromArgb(244, 132, 164);
        public static readonly Color Danger = Color.FromArgb(255, 116, 132);
        public static readonly Color CardFillTop = Color.FromArgb(22, 36, 62);
        public static readonly Color CardFillBottom = Color.FromArgb(15, 25, 45);
        public static readonly Color PanelFill = Color.FromArgb(18, 30, 52);
        public static readonly Color PanelBorder = Color.FromArgb(31, 255, 255, 255);
        public static readonly Color NavyText = Color.FromArgb(8, 20, 38);

        public static Color Alpha(Color c, int a)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B);
        }

        public static Color Mix(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }
    }

    internal sealed class FontCache : IDisposable
    {
        private readonly Dictionary<string, Font> _fonts = new Dictionary<string, Font>();
        private readonly string _uiFamily;
        private readonly string _numberFamily;

        public FontCache()
        {
            _uiFamily = Resolve("Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Microsoft Sans Serif");
            _numberFamily = Resolve("Segoe UI", "Microsoft YaHei UI", "Arial", "Microsoft Sans Serif");
        }

        private static string Resolve(params string[] names)
        {
            foreach (string n in names)
            {
                try
                {
                    using (FontFamily ff = new FontFamily(n)) { return n; }
                }
                catch { }
            }
            return "Microsoft Sans Serif";
        }

        public Font UI(float pt, FontStyle style)
        {
            return Get(_uiFamily, pt, style);
        }

        public Font Num(float pt, FontStyle style)
        {
            return Get(_numberFamily, pt, style);
        }

        private Font Get(string family, float pt, FontStyle style)
        {
            string key = family + "|" + pt.ToString("0.###") + "|" + (int)style;
            Font f;
            if (!_fonts.TryGetValue(key, out f))
            {
                f = new Font(family, pt * 96f / 72f, style, GraphicsUnit.Pixel);
                _fonts[key] = f;
            }
            return f;
        }

        public void Dispose()
        {
            foreach (Font f in _fonts.Values) { try { f.Dispose(); } catch { } }
            _fonts.Clear();
        }
    }

    internal static class SF
    {
        public static readonly StringFormat LeftTop = Make(StringAlignment.Near, StringAlignment.Near, false);
        public static readonly StringFormat LeftCenter = Make(StringAlignment.Near, StringAlignment.Center, false);
        public static readonly StringFormat CenterTop = Make(StringAlignment.Center, StringAlignment.Near, false);
        public static readonly StringFormat Center = Make(StringAlignment.Center, StringAlignment.Center, false);
        public static readonly StringFormat RightCenter = Make(StringAlignment.Far, StringAlignment.Center, false);
        public static readonly StringFormat LeftCenterEllipsis = Make(StringAlignment.Near, StringAlignment.Center, true);

        private static StringFormat Make(StringAlignment align, StringAlignment lineAlign, bool ellipsis)
        {
            StringFormat f = new StringFormat(StringFormat.GenericTypographic);
            f.Alignment = align;
            f.LineAlignment = lineAlign;
            f.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.NoClip;
            f.Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None;
            return f;
        }
    }

    internal static class Draw
    {
        public static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            if (w <= 0 || h <= 0) return p;
            float max = Math.Min(w, h) / 2f;
            if (r > max) r = max;
            if (r <= 0.01f) { p.AddRectangle(new RectangleF(x, y, w, h)); return p; }
            float d = r * 2f;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            return RoundRect(r.X, r.Y, r.Width, r.Height, radius);
        }

        public static void Fill(Graphics g, Color color, RectangleF rect, float radius)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath p = RoundRect(rect, radius))
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillPath(b, p);
            }
        }

        public static void Fill(Graphics g, Color color, float x, float y, float w, float h, float radius)
        {
            Fill(g, color, new RectangleF(x, y, w, h), radius);
        }

        public static void FillEllipse(Graphics g, Color color, float cx, float cy, float radius)
        {
            using (SolidBrush b = new SolidBrush(color))
            {
                g.FillEllipse(b, cx - radius, cy - radius, radius * 2f, radius * 2f);
            }
        }

        public static void Gradient(Graphics g, RectangleF rect, float radius, Color c1, Color c2, float angle)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath p = RoundRect(rect, radius))
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2), c1, c2, angle))
            {
                b.WrapMode = WrapMode.TileFlipXY;
                g.FillPath(b, p);
            }
        }

        public static void Gradient3(Graphics g, RectangleF rect, float radius, Color[] colors, float[] positions, float angle)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath p = RoundRect(rect, radius))
            using (LinearGradientBrush b = new LinearGradientBrush(new RectangleF(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2), colors[0], colors[colors.Length - 1], angle))
            {
                b.WrapMode = WrapMode.TileFlipXY;
                ColorBlend cb = new ColorBlend();
                cb.Colors = colors;
                cb.Positions = positions;
                b.InterpolationColors = cb;
                g.FillPath(b, p);
            }
        }

        public static void Outline(Graphics g, Color color, RectangleF rect, float radius, float width)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath p = RoundRect(rect, radius))
            using (Pen pen = new Pen(color, width))
            {
                pen.Alignment = PenAlignment.Center;
                g.DrawPath(pen, p);
            }
        }

        public static void OutlineGradient(Graphics g, RectangleF rect, float radius, Color c1, Color c2, float angle, float width)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            using (GraphicsPath p = RoundRect(rect, radius))
            using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(rect.X - 1, rect.Y - 1, rect.Width + 2, rect.Height + 2), c1, c2, angle))
            using (Pen pen = new Pen(lb, width))
            {
                lb.WrapMode = WrapMode.TileFlipXY;
                g.DrawPath(pen, p);
            }
        }

        public static void Line(Graphics g, Color color, float x1, float y1, float x2, float y2, float width)
        {
            using (Pen pen = new Pen(color, width))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                g.DrawLine(pen, x1, y1, x2, y2);
            }
        }

        public static void Text(Graphics g, string text, Font font, Color color, RectangleF rect, StringFormat format)
        {
            if (string.IsNullOrEmpty(text) || rect.Width <= 0 || rect.Height <= 0) return;
            using (SolidBrush b = new SolidBrush(color))
            {
                g.DrawString(text, font, b, rect, format);
            }
        }

        public static SizeF Measure(Graphics g, string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return SizeF.Empty;
            using (StringFormat f = new StringFormat(StringFormat.GenericTypographic))
            {
                f.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
                return g.MeasureString(text, font, new PointF(0, 0), f);
            }
        }

        public static GraphicsPath EllipsePath(float cx, float cy, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddEllipse(cx - radius, cy - radius, radius * 2f, radius * 2f);
            return p;
        }
    }

    internal static class Icons
    {
        private static Pen MakePen(Color c, float width)
        {
            Pen p = new Pen(c, width);
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            return p;
        }

        private static void Enter(Graphics g, float cx, float cy, float size, out GraphicsState state, out float s)
        {
            state = g.Save();
            g.TranslateTransform(cx, cy);
            s = size / 32f;
            g.ScaleTransform(s, s);
        }

        /// <summary>Filled speaker glyph for the large card icon.</summary>
        public static void SpeakerBig(Graphics g, float cx, float cy, float size, Color c)
        {
            GraphicsState st; float s;
            Enter(g, cx, cy, size, out st, out s);
            using (SolidBrush b = new SolidBrush(c))
            using (GraphicsPath body = Draw.RoundRect(-14f, -5.2f, 8.2f, 10.4f, 2.4f))
            {
                g.FillPath(b, body);
                g.FillPolygon(b, new PointF[] { new PointF(-8f, -5.2f), new PointF(0.6f, -12.6f), new PointF(0.6f, 12.6f), new PointF(-8f, 5.2f) });
            }
            using (Pen p = MakePen(c, 2.7f))
            {
                g.DrawArc(p, 0.5f - 8.2f, -8.2f, 16.4f, 16.4f, -43f, 86f);
                g.DrawArc(p, 0.5f - 14.4f, -14.4f, 28.8f, 28.8f, -43f, 86f);
            }
            g.Restore(st);
        }

        /// <summary>Filled headphones glyph for the large card icon.</summary>
        public static void HeadphoneBig(Graphics g, float cx, float cy, float size, Color c)
        {
            GraphicsState st; float s;
            Enter(g, cx, cy, size, out st, out s);
            using (Pen p = MakePen(c, 3.6f))
            {
                g.DrawArc(p, -14f, -15f, 28f, 30f, 184f, 172f);
            }
            using (SolidBrush b = new SolidBrush(c))
            using (GraphicsPath l = Draw.RoundRect(-18.5f, -1.8f, 10.2f, 18.4f, 4.6f))
            using (GraphicsPath r = Draw.RoundRect(8.3f, -1.8f, 10.2f, 18.4f, 4.6f))
            {
                g.FillPath(b, l);
                g.FillPath(b, r);
            }
            g.Restore(st);
        }

        public static void SpeakerLine(Graphics g, float cx, float cy, float size, Color c, float stroke)
        {
            GraphicsState st; float s;
            Enter(g, cx, cy, size, out st, out s);
            float w = stroke / s;
            using (Pen p = MakePen(c, w))
            using (GraphicsPath body = Draw.RoundRect(-14f, -5.4f, 7.4f, 10.8f, 2.2f))
            {
                g.DrawPath(p, body);
                g.DrawLines(p, new PointF[] { new PointF(-7.6f, -5.0f), new PointF(0.5f, -12.0f), new PointF(0.5f, 12.0f), new PointF(-7.6f, 5.0f) });
                g.DrawArc(p, 0.0f - 8.0f, -8.0f, 16f, 16f, -44f, 88f);
                g.DrawArc(p, 0.0f - 14.0f, -14.0f, 28f, 28f, -44f, 88f);
            }
            g.Restore(st);
        }

        public static void HeadphoneLine(Graphics g, float cx, float cy, float size, Color c, float stroke)
        {
            GraphicsState st; float s;
            Enter(g, cx, cy, size, out st, out s);
            float w = stroke / s;
            using (Pen p = MakePen(c, w))
            using (GraphicsPath l = Draw.RoundRect(-18.2f, -1.2f, 9.2f, 17.4f, 4.0f))
            using (GraphicsPath r = Draw.RoundRect(9.0f, -1.2f, 9.2f, 17.4f, 4.0f))
            {
                g.DrawArc(p, -14f, -15f, 28f, 30f, 184f, 172f);
                g.DrawPath(p, l);
                g.DrawPath(p, r);
            }
            g.Restore(st);
        }

        public static void MonitorLine(Graphics g, float cx, float cy, float size, Color c, float stroke)
        {
            GraphicsState st; float s;
            Enter(g, cx, cy, size, out st, out s);
            float w = stroke / s;
            using (Pen p = MakePen(c, w))
            using (GraphicsPath body = Draw.RoundRect(-14f, -12f, 28f, 19f, 3.6f))
            {
                g.DrawPath(p, body);
                g.DrawLine(p, 0f, 7.3f, 0f, 13f);
                g.DrawLine(p, -7.5f, 13f, 7.5f, 13f);
            }
            g.Restore(st);
        }

        public static void VirtualLine(Graphics g, float cx, float cy, float size, Color c, float stroke)
        {
            GraphicsState st; float s;
            Enter(g, cx, cy, size, out st, out s);
            float w = stroke / s;
            using (Pen p = MakePen(c, w))
            using (GraphicsPath body = Draw.RoundRect(-11f, -11f, 22f, 22f, 5.5f))
            {
                g.DrawPath(p, body);
                g.DrawLine(p, -5.2f, -2.6f, -5.2f, 2.6f);
                g.DrawLine(p, -1.7f, -6f, -1.7f, 6f);
                g.DrawLine(p, 1.8f, -3.8f, 1.8f, 3.8f);
                g.DrawLine(p, 5.3f, -1.8f, 5.3f, 1.8f);
            }
            g.Restore(st);
        }

        /// <summary>Small filled speaker used on the volume strip (with waves or a mute cross).</summary>
        public static void SpeakerMini(Graphics g, float cx, float cy, float size, Color c, bool muted)
        {
            GraphicsState st; float s;
            Enter(g, cx, cy, size, out st, out s);
            using (SolidBrush b = new SolidBrush(c))
            using (GraphicsPath body = Draw.RoundRect(-16f, -5.4f, 8f, 10.8f, 2.4f))
            {
                g.FillPath(b, body);
                g.FillPolygon(b, new PointF[] { new PointF(-10f, -5.4f), new PointF(-2.2f, -12.4f), new PointF(-2.2f, 12.4f), new PointF(-10f, 5.4f) });
            }
            if (muted)
            {
                using (Pen p = MakePen(c, 2.8f))
                {
                    g.DrawLine(p, 4f, -4.2f, 12.5f, 4.2f);
                    g.DrawLine(p, 12.5f, -4.2f, 4f, 4.2f);
                }
            }
            else
            {
                using (Pen p = MakePen(c, 2.6f))
                {
                    g.DrawArc(p, -2.0f - 7.8f, -7.8f, 15.6f, 15.6f, -42f, 84f);
                    g.DrawArc(p, -2.0f - 14.0f, -14.0f, 28f, 28f, -42f, 84f);
                }
            }
            g.Restore(st);
        }

        public static void Swap(Graphics g, float cx, float cy, float size, Color c, float stroke)
        {
            GraphicsState st; float s;
            Enter(g, cx, cy, size, out st, out s);
            float w = stroke / s;
            using (Pen p = MakePen(c, w))
            {
                g.DrawLines(p, new PointF[] { new PointF(4.4f, -8.0f), new PointF(9.1f, -3.4f), new PointF(4.4f, 1.2f) });
                g.DrawLine(p, -10.6f, -3.4f, 8.5f, -3.4f);
                g.DrawLines(p, new PointF[] { new PointF(-4.4f, 8.0f), new PointF(-9.1f, 3.4f), new PointF(-4.4f, -1.2f) });
                g.DrawLine(p, 10.6f, 3.4f, -8.5f, 3.4f);
            }
            g.Restore(st);
        }

        public static void Gear(Graphics g, float cx, float cy, float size, Color c, float stroke)
        {
            GraphicsState st; float s;
            Enter(g, cx, cy, size, out st, out s);
            float w = stroke / s;
            using (Pen p = MakePen(c, w))
            {
                g.DrawEllipse(p, -5.4f, -5.4f, 10.8f, 10.8f);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    float x1 = (float)Math.Cos(a) * 8.0f;
                    float y1 = (float)Math.Sin(a) * 8.0f;
                    float x2 = (float)Math.Cos(a) * 11.4f;
                    float y2 = (float)Math.Sin(a) * 11.4f;
                    g.DrawLine(p, x1, y1, x2, y2);
                }
            }
            g.Restore(st);
        }

        public static void CloseCross(Graphics g, float cx, float cy, float size, Color c, float stroke)
        {
            float d = size / 2f;
            Draw.Line(g, c, cx - d, cy - d, cx + d, cy + d, stroke);
            Draw.Line(g, c, cx + d, cy - d, cx - d, cy + d, stroke);
        }

        public static void Minus(Graphics g, float cx, float cy, float half, Color c, float stroke)
        {
            Draw.Line(g, c, cx - half, cy, cx + half, cy, stroke);
        }

        public static void Check(Graphics g, float cx, float cy, float size, Color c, float stroke)
        {
            using (Pen p = MakePen(c, stroke))
            {
                float s = size / 16f;
                g.DrawLines(p, new PointF[] { new PointF(cx - 4.3f * s, cy + 0.2f * s), new PointF(cx - 1.2f * s, cy + 3.4f * s), new PointF(cx + 4.6f * s, cy - 3.4f * s) });
            }
        }

        public static void Play(Graphics g, float cx, float cy, float size, Color c)
        {
            using (SolidBrush b = new SolidBrush(c))
            {
                float s = size;
                g.FillPolygon(b, new PointF[] { new PointF(cx - 0.38f * s, cy - 0.52f * s), new PointF(cx + 0.55f * s, cy), new PointF(cx - 0.38f * s, cy + 0.52f * s) });
            }
        }

        public static void ChevronDown(Graphics g, float cx, float cy, float size, Color c, float stroke)
        {
            using (Pen p = MakePen(c, stroke))
            {
                float s = size / 2f;
                g.DrawLines(p, new PointF[] { new PointF(cx - s, cy - s * 0.45f), new PointF(cx, cy + s * 0.55f), new PointF(cx + s, cy - s * 0.45f) });
            }
        }

        public static void Device(Graphics g, AudioChannel kind, float cx, float cy, float size, Color c, float stroke)
        {
            if (kind == AudioChannel.Speaker) SpeakerLine(g, cx, cy, size, c, stroke);
            else if (kind == AudioChannel.Headphone) HeadphoneLine(g, cx, cy, size, c, stroke);
            else if (kind == AudioChannel.Virtual) VirtualLine(g, cx, cy, size, c, stroke);
            else MonitorLine(g, cx, cy, size, c, stroke);
        }
    }

    internal static class NativeMethods
    {
        public const int WM_HOTKEY = 0x0312;
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int WM_DEVICECHANGE = 0x0219;
        public const int WM_AUDIO_NOTIFY = 0x8000 + 101;
        public const uint MOD_SHIFT = 0x0004;
        public const int HTCAPTION = 2;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_NOREPEAT = 0x4000;
        public const uint VK_S = 0x53;
        public const int CS_DROPSHADOW = 0x00020000;
        public const int WS_MINIMIZEBOX = 0x00020000;
        public const int WS_SYSMENU = 0x00080000;

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    }
}
