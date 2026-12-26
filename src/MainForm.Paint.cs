using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace SoundRoute
{
    public sealed partial class MainForm
    {
        private static readonly string[] SettingTitles = new string[]
        {
            "开机自动启动", "启动时最小化到托盘", "关闭窗口时驻留系统托盘", "切换时显示系统通知",
            "记录调试日志", "自定义切换快捷键", "打开运行日志"
        };

        private static readonly string[] SettingDescriptions = new string[]
        {
            "登录 Windows 后自动在后台待命", "开机启动时不弹出主窗口", "关闭后仍可用快捷键和托盘快速切换", "切换完成后在右下角显示系统气泡提示",
            "开启详细诊断日志，便于定位异常", "按下新的组合键（至少包含 Ctrl 或 Alt）", "查看切换、设备热插拔和错误记录"
        };

        protected override void OnPaint(PaintEventArgs e)
        {
            EnsurePresentedFrame();
            if (_frameCache == null) return;

            // The complete frame already exists at physical resolution. Presenting it
            // is one unscaled copy, so Windows can move the window at display refresh
            // rate without replaying any GDI+ artwork.
            Graphics g = e.Graphics;
            g.ResetTransform();
            g.ResetClip();
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImageUnscaled(_frameCache, 0, 0);
        }

        private static RectangleF Inset(RectangleF r, float d)
        {
            return new RectangleF(r.X + d, r.Y + d, r.Width - d * 2f, r.Height - d * 2f);
        }

        private static void PaintGlow(Graphics g, float x, float y, float w, float h, Color center)
        {
            if (center.A <= 0) return;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(x, y, w, h);
                using (PathGradientBrush b = new PathGradientBrush(path))
                {
                    b.CenterColor = center;
                    b.SurroundColors = new Color[] { Color.FromArgb(0, center.R, center.G, center.B) };
                    b.CenterPoint = new PointF(x + w / 2f, y + h / 2f);
                    g.FillPath(b, path);
                }
            }
        }

        private void PaintBackdrop(Graphics g)
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(new RectangleF(0f, 0f, UiW, UiH), Color.FromArgb(11, 18, 35), Color.FromArgb(7, 11, 22), 90f))
            {
                g.FillRectangle(bg, 0f, 0f, UiW, UiH);
            }

            // A quiet field of dust-like points gives the dark canvas some depth.
            using (SolidBrush bDim = new SolidBrush(Color.FromArgb(18, 170, 205, 240)))
            using (SolidBrush bSoft = new SolidBrush(Color.FromArgb(30, 190, 222, 250)))
            {
                for (int i = 0; i < _stars.Length; i++)
                {
                    PointF p = _stars[i];
                    float s = _starSizes[i];
                    g.FillEllipse((i % 3 == 0) ? bSoft : bDim, p.X - s / 2f, p.Y - s / 2f, s, s);
                }
            }

            PaintGlow(g, -200f, -260f, 800f, 560f, Color.FromArgb(48, 42, 174, 220));
            PaintGlow(g, 520f, -280f, 760f, 560f, Color.FromArgb(32, 255, 138, 92));
            PaintGlow(g, -180f, 400f, 700f, 480f, Color.FromArgb(18, 74, 112, 255));
        }

        private void PaintHeader(Graphics g)
        {
            // Brand mark: a small gradient tile carrying the swap glyph.
            RectangleF logo = new RectangleF(40f, 22f, 36f, 36f);
            Draw.Fill(g, Color.FromArgb(55, 0, 0, 0), new RectangleF(logo.X, logo.Y + 3f, logo.Width, logo.Height), 11f);
            Draw.Gradient3(g, logo, 11f,
                new Color[] { Color.FromArgb(60, 222, 212), Color.FromArgb(78, 150, 255), Color.FromArgb(255, 157, 108) },
                new float[] { 0f, 0.5f, 1f }, 42f);
            Draw.Outline(g, Color.FromArgb(70, 255, 255, 255), Inset(logo, 0.6f), 10.5f, 1f);

            float centerY = logo.Y + logo.Height / 2f;
            float[] heights = new float[] { 8f, 19f, 14f, 7f };
            for (int i = 0; i < heights.Length; i++)
            {
                float cx = 50.6f + i * 5.25f;
                Draw.Fill(g, Color.FromArgb(250, 255, 255, 255), cx - 1.45f, centerY - heights[i] / 2f, 2.9f, heights[i], 1.45f);
            }

            Draw.Text(g, "声路", _fonts.UI(18.5f, FontStyle.Bold), Palette.TextPrimary, new RectangleF(89f, 18f, 120f, 32f), SF.LeftCenter);
            Draw.Text(g, "SOUNDROUTE", _fonts.Num(7.7f, FontStyle.Bold), Color.FromArgb(135, 178, 214, 244), new RectangleF(90f, 46f, 150f, 16f), SF.LeftCenter);

            PaintHeaderButton(g, SettingsBtnRect, "settings");
            PaintHeaderButton(g, DebugBtnRect, "debug");
            PaintHeaderButton(g, MinRect, "min");
            PaintHeaderButton(g, CloseRect, "close");

            Draw.Line(g, Color.FromArgb(19, 255, 255, 255), 40f, 72f, 920f, 72f, 1f);
        }

        private void PaintHeaderButton(Graphics g, RectangleF rect, string token)
        {
            bool hover = _hover == token;
            bool activeSettings = token == "settings" && _settingsOpen;
            bool activeDebug = token == "debug" && _debugOpen;
            Color iconColor = Color.FromArgb(198, Palette.TextSecondary);
            if (hover)
            {
                if (token == "close")
                {
                    Draw.Fill(g, Color.FromArgb(222, Palette.Danger), rect, 12f);
                    iconColor = Color.White;
                }
                else
                {
                    Draw.Fill(g, Color.FromArgb(26, 255, 255, 255), rect, 12f);
                    iconColor = Palette.TextPrimary;
                }
            }
            else if (activeSettings || activeDebug)
            {
                Draw.Fill(g, Palette.Alpha(Palette.Cyan, 24), rect, 12f);
                iconColor = Palette.Cyan;
            }

            float cx = rect.X + rect.Width / 2f;
            float cy = rect.Y + rect.Height / 2f;
            if (token == "settings") Icons.Gear(g, cx, cy, 21f, iconColor, 1.85f);
            else if (token == "debug")
            {
                float x = cx - 10f;
                Draw.Line(g, iconColor, x, cy, x + 4.5f, cy, 1.8f);
                Draw.Line(g, iconColor, x + 4.5f, cy, x + 8f, cy - 5.5f, 1.8f);
                Draw.Line(g, iconColor, x + 8f, cy - 5.5f, x + 11.5f, cy + 5.5f, 1.8f);
                Draw.Line(g, iconColor, x + 11.5f, cy + 5.5f, x + 15f, cy, 1.8f);
                Draw.Line(g, iconColor, x + 15f, cy, x + 20f, cy, 1.8f);
            }
            else if (token == "min") Icons.Minus(g, cx, cy, 5.6f, iconColor, 2.0f);
            else Icons.CloseCross(g, cx, cy, 10.6f, iconColor, 1.95f);
        }

        private void PaintHeadline(Graphics g)
        {
            AudioChannel curRole = RoleResolver.ChannelOf(_current, _roles);
            string prefix;
            string suffix = "";
            Color suffixColor = Palette.TextPrimary;
            Color dotColor;

            if (_current == null)
            {
                prefix = "未检测到输出设备";
                dotColor = Palette.TextMuted;
            }
            else if (curRole == AudioChannel.Speaker)
            {
                prefix = "正在使用";
                suffix = "外放扬声器";
                suffixColor = Palette.Mix(Palette.Cyan, Color.White, 0.14f);
                dotColor = Palette.Cyan;
            }
            else if (curRole == AudioChannel.Headphone)
            {
                prefix = "正在使用";
                suffix = "耳机";
                suffixColor = Palette.Mix(Palette.Orange, Color.White, 0.08f);
                dotColor = Palette.Orange;
            }
            else
            {
                prefix = "正在使用其他输出";
                dotColor = Palette.Blue;
            }

            Font f = _fonts.UI(19f, FontStyle.Bold);
            float wp = Draw.Measure(g, prefix, f).Width;
            float ws = suffix.Length > 0 ? Draw.Measure(g, suffix, f).Width : 0f;
            float gap = suffix.Length > 0 ? 1.5f : 0f;
            float total = wp + gap + ws;
            float start = 480f - total / 2f;
            float cy = 96f;

            Draw.FillEllipse(g, Palette.Alpha(dotColor, 38), start - 17f, cy, 11f);
            Draw.FillEllipse(g, dotColor, start - 17f, cy, 4.3f);

            Draw.Text(g, prefix, f, Palette.TextPrimary, new RectangleF(start, cy - 17f, wp + 12f, 34f), SF.LeftCenter);
            if (suffix.Length > 0)
            {
                Draw.Text(g, suffix, f, suffixColor, new RectangleF(start + wp + gap, cy - 17f, ws + 12f, 34f), SF.LeftCenter);
            }

            string sub;
            Color subColor = Palette.TextSecondary;
            if (_current != null)
            {
                sub = "当前输出  ·  " + _current.Name;
            }
            else
            {
                sub = "请连接扬声器或耳机后重试";
                subColor = Palette.TextMuted;
            }
            Draw.Text(g, sub, _fonts.UI(9.7f, FontStyle.Regular), subColor, new RectangleF(80f, 112f, 800f, 21f), SF.Center);
        }

        private void PaintCards(Graphics g)
        {
            PaintCard(g, CardL, AudioChannel.Speaker, _roles.Speaker, _hover == "card:speaker");
            PaintCard(g, CardR, AudioChannel.Headphone, _roles.Headphone, _hover == "card:headphone");
        }

        private void PaintCard(Graphics g, RectangleF rect, AudioChannel channel, AudioDevice device, bool hover)
        {
            Color accent = channel == AudioChannel.Speaker ? Palette.Cyan : Palette.Orange;
            Color accentDeep = channel == AudioChannel.Speaker ? Palette.CyanDeep : Palette.OrangeDeep;
            bool available = device != null;
            bool active = available && _current != null && _current.Id == device.Id;
            float bx = rect.X, by = rect.Y, bw = rect.Width, bh = rect.Height;

            // Layered soft shadow.
            Draw.Fill(g, Color.FromArgb(active ? 38 : 24, 0, 0, 0), new RectangleF(bx - 1f, by + 4f, bw + 2f, bh + 3f), 28f);
            Draw.Fill(g, Color.FromArgb(active ? 62 : 38, 0, 0, 0), new RectangleF(bx + 3f, by + 9f, bw - 6f, bh - 2f), 25f);

            Draw.Gradient(g, rect, 26f, Color.FromArgb(24, 43, 74), Color.FromArgb(14, 24, 43), 90f);

            GraphicsState st = g.Save();
            using (GraphicsPath clip = Draw.RoundRect(rect, 26f))
            {
                g.SetClip(clip, CombineMode.Intersect);
                int wash = active ? 64 : (hover ? 32 : 22);
                using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(bx - 1f, by - 1f, bw + 2f, bh + 2f), Palette.Alpha(accent, wash), Palette.Alpha(accent, 0), 35f))
                {
                    lb.WrapMode = WrapMode.TileFlipXY;
                    ColorBlend cb = new ColorBlend();
                    cb.Colors = new Color[] { Palette.Alpha(accent, wash), Palette.Alpha(accent, (int)(wash * 0.35f)), Palette.Alpha(accent, 0) };
                    cb.Positions = new float[] { 0f, 0.45f, 1f };
                    lb.InterpolationColors = cb;
                    g.FillRectangle(lb, bx, by, bw, bh);
                }
                PaintGlow(g, bx + bw - 190f, by - 160f, 340f, 310f, Palette.Alpha(accent, active ? 56 : (hover ? 40 : 26)));
                // A faint highlight along the top edge suggests glass.
                using (Pen topPen = new Pen(Color.FromArgb(active ? 64 : 24, 255, 255, 255), 1f))
                {
                    topPen.StartCap = LineCap.Round;
                    topPen.EndCap = LineCap.Round;
                    g.DrawLine(topPen, bx + 30f, by + 2f, bx + bw - 30f, by + 2f);
                }
            }
            g.Restore(st);

            if (active || hover)
            {
                Draw.OutlineGradient(g, Inset(rect, 0.7f), 25.3f,
                    Palette.Alpha(accent, active ? 215 : 168),
                    Palette.Alpha(accent, active ? 50 : 66), 40f, active ? 1.55f : 1.25f);
            }
            else
            {
                Draw.Outline(g, Color.FromArgb(27, 255, 255, 255), Inset(rect, 0.5f), 25.5f, 1f);
            }

            // Role icon tile.
            RectangleF tile = new RectangleF(bx + 24f, by + 24f, 60f, 60f);
            int a1 = available ? (active ? 76 : (hover ? 60 : 48)) : 22;
            int a2 = available ? (active ? 28 : 19) : 10;
            Draw.Gradient(g, tile, 19f, Palette.Alpha(accent, a1), Palette.Alpha(accentDeep, a2), 45f);
            Draw.Outline(g, Palette.Alpha(accent, available ? (active ? 115 : 80) : 42), Inset(tile, 0.55f), 18.5f, 1.1f);
            float icx = tile.X + 30f, icy = tile.Y + 30f;
            Color iconCol = available ? Palette.Mix(accent, Color.White, active ? 0.24f : 0.08f) : Palette.Alpha(accent, 125);
            if (channel == AudioChannel.Speaker) Icons.SpeakerBig(g, icx, icy, 36f, iconCol);
            else Icons.HeadphoneBig(g, icx, icy + 0.4f, 38f, iconCol);

            // Role title and live caption.
            Font fRole = _fonts.UI(16f, FontStyle.Bold);
            Color roleColor = available ? Palette.TextPrimary : Color.FromArgb(178, Palette.TextSecondary);
            Draw.Text(g, channel == AudioChannel.Speaker ? "外放扬声器" : "耳机", fRole, roleColor,
                new RectangleF(tile.Right + 18f, by + 32f, rect.Right - (tile.Right + 18f) - 24f, 30f), SF.LeftCenter);

            string cap = active ? "当前正在使用" : (available ? "点击切换" : "未检测到设备");
            Color capColor = active ? Palette.Mix(accent, Color.White, 0.16f) : (available ? Palette.TextSecondary : Palette.TextMuted);
            Font fCap = _fonts.UI(9.3f, active ? FontStyle.Bold : FontStyle.Regular);
            float capY = by + 75f;
            float capX = tile.Right + 18f;
            if (active)
            {
                Draw.FillEllipse(g, Palette.Alpha(accent, 48), capX + 3.6f, capY, 6.4f);
                Draw.FillEllipse(g, accent, capX + 3.6f, capY, 3.1f);
                capX += 12f;
            }
            Draw.Text(g, cap, fCap, capColor, new RectangleF(capX, capY - 10f, rect.Right - capX - 24f, 20f), SF.LeftCenter);

            // Device name and adapter.
            string title = available ? device.Name : "未连接或未找到";
            if (string.IsNullOrEmpty(title)) title = "未命名音频设备";
            Draw.Text(g, title, _fonts.UI(13.5f, FontStyle.Bold), available ? Palette.TextPrimary : Palette.TextMuted,
                new RectangleF(bx + 24f, by + 111f, bw - 48f, 29f), SF.LeftCenterEllipsis);

            string sub;
            Color subColor;
            if (available)
            {
                sub = !string.IsNullOrEmpty(device.InterfaceName) ? device.InterfaceName : (device.IsVirtual ? "虚拟音频设备" : "音频输出设备");
                subColor = Palette.TextMuted;
            }
            else
            {
                sub = "连接后会自动出现在这里";
                subColor = Palette.TextDim;
            }
            Draw.Text(g, sub, _fonts.UI(9f, FontStyle.Regular), subColor, new RectangleF(bx + 24f, by + 140f, bw - 48f, 19f), SF.LeftCenterEllipsis);

            // Action pill.
            RectangleF pill = new RectangleF(bx + 24f, by + 166f, available ? 116f : 112f, 30f);
            Font fPill = _fonts.UI(9.2f, FontStyle.Bold);
            if (active)
            {
                Draw.Fill(g, Palette.Alpha(accent, 34), pill, 15f);
                Draw.Outline(g, Palette.Alpha(accent, 112), Inset(pill, 0.5f), 14.5f, 1.05f);
                float ccx = pill.X + 20f, ccy = pill.Y + 15f;
                Draw.FillEllipse(g, accent, ccx, ccy, 8f);
                Icons.Check(g, ccx, ccy, 10.5f, Palette.NavyText, 1.75f);
                Draw.Text(g, "正在使用", fPill, Palette.Mix(accent, Color.White, 0.18f),
                    new RectangleF(pill.X + 34f, pill.Y, pill.Width - 30f, pill.Height), SF.LeftCenter);
            }
            else if (available)
            {
                Draw.Fill(g, Palette.Alpha(accent, hover ? 28 : 15), pill, 15f);
                Draw.Outline(g, Palette.Alpha(accent, hover ? 128 : 76), Inset(pill, 0.5f), 14.5f, 1.05f);
                Icons.Swap(g, pill.X + 20f, pill.Y + 15f, 16.5f, Palette.Mix(accent, Color.White, 0.10f), 1.7f);
                Draw.Text(g, "点击切换", fPill, Palette.Mix(accent, Color.White, 0.12f),
                    new RectangleF(pill.X + 34f, pill.Y, pill.Width - 30f, pill.Height), SF.LeftCenter);
            }
            else
            {
                Draw.Fill(g, Color.FromArgb(8, 255, 255, 255), pill, 15f);
                Draw.Outline(g, Color.FromArgb(24, 255, 255, 255), Inset(pill, 0.5f), 14.5f, 1f);
                Draw.Text(g, "暂不可用", fPill, Palette.TextMuted, pill, SF.Center);
            }
        }

        private void PaintSwap(Graphics g)
        {
            // Thin gradient bridge behind the switch, echoing the cyan-to-orange roles.
            using (LinearGradientBrush bridge = new LinearGradientBrush(new RectangleF(432f, 239f, 96f, 2f), Palette.Alpha(Palette.Cyan, 0), Palette.Alpha(Palette.Orange, 0), 0f))
            {
                bridge.WrapMode = WrapMode.TileFlipXY;
                ColorBlend cb = new ColorBlend();
                cb.Colors = new Color[] { Palette.Alpha(Palette.Cyan, 0), Color.FromArgb(62, 143, 205, 243), Palette.Alpha(Palette.Orange, 0) };
                cb.Positions = new float[] { 0f, 0.5f, 1f };
                bridge.InterpolationColors = cb;
                g.FillRectangle(bridge, 432f, 239f, 96f, 2f);
            }

            PaintGlow(g, SwapCx - 94f, SwapCy - 94f, 188f, 188f, Color.FromArgb(48, 78, 164, 228));
            PaintGlow(g, SwapCx - 52f, SwapCy - 26f, 104f, 104f, Color.FromArgb(22, 255, 158, 110));

            long now = _clock.ElapsedMilliseconds;
            bool hover = _hover == "swap";
            bool spinning = now >= _spinStartMs && now < _spinUntilMs;
            float radius = SwapRadius + (hover ? 2f : 0f);
            float angle = 0f;
            if (spinning)
            {
                float t = (now - _spinStartMs) / (float)(_spinUntilMs - _spinStartMs);
                if (t < 0f) t = 0f;
                if (t > 1f) t = 1f;
                float eased = 1f - (1f - t) * (1f - t);
                angle = 360f * eased;
            }

            if (hover || spinning)
            {
                using (Pen ring = new Pen(Color.FromArgb(hover ? 74 : 42, 255, 255, 255), 1.15f))
                {
                    g.DrawEllipse(ring, SwapCx - radius - 5.5f, SwapCy - radius - 5.5f, (radius + 5.5f) * 2f, (radius + 5.5f) * 2f);
                }
            }

            Draw.FillEllipse(g, Color.FromArgb(75, 0, 0, 0), SwapCx, SwapCy + 5f, radius + 0.8f);
            RectangleF er = new RectangleF(SwapCx - radius, SwapCy - radius, radius * 2f, radius * 2f);
            using (GraphicsPath ep = new GraphicsPath())
            {
                ep.AddEllipse(er);
                using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(er.X - 1f, er.Y - 1f, er.Width + 2f, er.Height + 2f), Color.FromArgb(53, 218, 208), Color.FromArgb(255, 155, 104), 45f))
                {
                    lb.WrapMode = WrapMode.TileFlipXY;
                    ColorBlend cb = new ColorBlend();
                    cb.Colors = new Color[] { Color.FromArgb(53, 218, 208), Color.FromArgb(84, 164, 255), Color.FromArgb(255, 155, 104) };
                    cb.Positions = new float[] { 0f, 0.5f, 1f };
                    lb.InterpolationColors = cb;
                    g.FillPath(lb, ep);
                }
                using (Pen rim = new Pen(Color.FromArgb(126, 255, 255, 255), 1.2f))
                {
                    g.DrawPath(rim, ep);
                }
                using (Pen hi = new Pen(Color.FromArgb(62, 255, 255, 255), 1.4f))
                {
                    hi.StartCap = LineCap.Round;
                    hi.EndCap = LineCap.Round;
                    g.DrawArc(hi, er.X + 5f, er.Y + 5f, er.Width - 10f, er.Height - 10f, 200f, 68f);
                }
            }

            GraphicsState st = g.Save();
            g.TranslateTransform(SwapCx, SwapCy);
            g.RotateTransform(angle);
            Icons.Swap(g, 0f, 0f, 36f, Color.White, 2.75f);
            g.Restore(st);

            AudioChannel target = ToggleLogic.ChooseTarget(_current, _roles, _lastRole);
            string label;
            Color labelColor = Palette.TextSecondary;
            if (_switching)
            {
                label = "正在切换…";
                labelColor = Palette.TextPrimary;
            }
            else if (target == AudioChannel.Speaker && _roles.Speaker != null)
            {
                label = "切到外放";
                labelColor = Palette.Mix(Palette.Cyan, Color.White, 0.12f);
            }
            else if (target == AudioChannel.Headphone && _roles.Headphone != null)
            {
                label = "切到耳机";
                labelColor = Palette.Mix(Palette.Orange, Color.White, 0.06f);
            }
            else
            {
                AudioChannel curRole = RoleResolver.ChannelOf(_current, _roles);
                if (curRole == AudioChannel.Speaker) { label = "等待耳机"; labelColor = Palette.TextMuted; }
                else if (curRole == AudioChannel.Headphone) { label = "等待外放"; labelColor = Palette.TextMuted; }
                else if (_roles.Speaker == null && _roles.Headphone == null) { label = "暂无可用设备"; labelColor = Palette.TextMuted; }
                else { label = "一键切换"; labelColor = Palette.TextSecondary; }
            }
            Draw.Text(g, label, _fonts.UI(10.3f, FontStyle.Bold), labelColor, SwapLabelRect, SF.Center);

            Draw.Fill(g, Color.FromArgb(hover ? 20 : 10, 255, 255, 255), HotkeyRect, 13f);
            Draw.Outline(g, hover ? Color.FromArgb(92, Palette.Cyan) : Color.FromArgb(23, 255, 255, 255), Inset(HotkeyRect, 0.5f), 12.5f, 1f);
            if (_hotkeyOk)
            {
                Draw.Text(g, HotkeyDisplay(), _fonts.Num(8.7f, FontStyle.Bold), Color.FromArgb(214, 225, 241), HotkeyRect, SF.Center);
            }
            else
            {
                Draw.Text(g, "快捷键被占用", _fonts.UI(8.5f, FontStyle.Bold), Palette.Danger, HotkeyRect, SF.Center);
            }
        }

        private static Color BarColor(float t)
        {
            if (t < 0.5f) return Palette.Mix(Palette.Cyan, Palette.Blue, t * 2f);
            return Palette.Mix(Palette.Blue, Palette.Orange, (t - 0.5f) * 2f);
        }

        private void PaintVolumeStrip(Graphics g)
        {
            Draw.Fill(g, Color.FromArgb(26, 0, 0, 0), new RectangleF(41f, 362f, 878f, 52f), 19f);
            Draw.Gradient(g, VolumeRect, 18f, Color.FromArgb(22, 38, 65), Color.FromArgb(14, 25, 45), 90f);
            Draw.Outline(g, Color.FromArgb(24, 255, 255, 255), Inset(VolumeRect, 0.5f), 17.5f, 1f);
        }

        private void PaintVolumeStripBase(Graphics g)
        {
            PaintVolumeStrip(g);

            // The empty track and divider never move, so they live in the static base.
            RectangleF track = new RectangleF(TrackX, TrackY, TrackW, 5f);
            Draw.Fill(g, Color.FromArgb(28, 45, 73), track, 2.5f);
            Draw.Line(g, Color.FromArgb(20, 255, 255, 255), 603f, 371f, 603f, 397f, 1.2f);
        }

        private void PaintVolumeControls(Graphics g)
        {
            // Mute button.
            if (_hasVolume && _hover == "mute")
            {
                Draw.Fill(g, Color.FromArgb(20, 255, 255, 255), new RectangleF(49f, 365f, 38f, 38f), 19f);
            }
            Color muteColor = !_hasVolume ? Palette.TextDim : (_muted ? Color.FromArgb(255, 150, 164) : Color.FromArgb(232, 240, 253));
            if (_hasVolume && _hover == "mute" && !_muted) muteColor = Color.White;
            Icons.SpeakerMini(g, 68f, StripCenterY, 23f, muteColor, _muted);

            // Numeric readout.
            string pctText;
            Font pctFont;
            Color pctColor;
            if (!_hasVolume)
            {
                pctText = "--";
                pctFont = _fonts.Num(11.3f, FontStyle.Bold);
                pctColor = Palette.TextMuted;
            }
            else if (_muted)
            {
                pctText = "静音";
                pctFont = _fonts.UI(10.2f, FontStyle.Bold);
                pctColor = Color.FromArgb(255, 166, 178);
            }
            else
            {
                pctText = ((int)Math.Round(_volume * 100f)).ToString() + "%";
                pctFont = _fonts.Num(11.3f, FontStyle.Bold);
                pctColor = Palette.TextPrimary;
            }
            Draw.Text(g, pctText, pctFont, pctColor, new RectangleF(94f, 365f, 72f, 38f), SF.LeftCenter);

            // Filled part of the slider track (the empty track is in the cached base).
            float p = _draggingSlider ? _dragPercent : _volume;
            if (!_hasVolume) p = 0f;
            if (p < 0f) p = 0f;
            if (p > 1f) p = 1f;

            if (_hasVolume && p > 0.001f)
            {
                float fw = Math.Max(5f, TrackW * p);
                GraphicsState st = g.Save();
                using (GraphicsPath clipPath = Draw.RoundRect(TrackX, TrackY, fw, 5f, 2.5f))
                {
                    g.SetClip(clipPath, CombineMode.Intersect);
                    Color c1 = _muted ? Color.FromArgb(98, 118, 148) : Palette.Cyan;
                    Color c2 = _muted ? Color.FromArgb(116, 137, 168) : Palette.Blue;
                    using (LinearGradientBrush lb = new LinearGradientBrush(new RectangleF(TrackX - 1f, TrackY - 1f, TrackW + 2f, 7f), c1, c2, 0f))
                    {
                        lb.WrapMode = WrapMode.TileFlipXY;
                        g.FillRectangle(lb, TrackX, TrackY, TrackW, 5f);
                    }
                }
                g.Restore(st);
            }

            float thumbX = TrackX + TrackW * p;
            bool sliderHover = _hasVolume && (_hover == "slider" || _draggingSlider);
            Color thumbAccent = (_muted || !_hasVolume) ? Color.FromArgb(112, 133, 163) : Palette.Cyan;
            if (sliderHover) Draw.FillEllipse(g, Palette.Alpha(thumbAccent, 38), thumbX, StripCenterY, 17f);
            Draw.FillEllipse(g, Color.FromArgb(12, 22, 40), thumbX, StripCenterY, 10.2f);
            using (Pen ring = new Pen(thumbAccent, 1.85f))
            {
                g.DrawEllipse(ring, thumbX - 10.2f, StripCenterY - 10.2f, 20.4f, 20.4f);
            }
            Color inner = (_muted || !_hasVolume) ? Color.FromArgb(150, 166, 190) : Color.White;
            Draw.FillEllipse(g, inner, thumbX, StripCenterY, 5.1f);

            // Live output meter.
            for (int j = 0; j < MeterBarCount; j++)
            {
                float t = j / (float)(MeterBarCount - 1);
                Color c = BarColor(t);
                float value = (_muted || !_hasVolume) ? 0f : _bars[j];
                if (value < 0f) value = 0f;
                if (value > 1f) value = 1f;
                float hgt = 2.7f + value * 27.3f;
                int alpha;
                if (_muted || !_hasVolume)
                {
                    c = Color.FromArgb(95, 114, 144);
                    alpha = 150;
                }
                else
                {
                    alpha = 78 + (int)(Math.Min(1f, value * 2.0f) * 162f);
                }
                float x = MeterStartX + j * MeterStep;
                RectangleF bar = new RectangleF(x, StripCenterY - hgt / 2f, MeterBarW, hgt);
                Draw.Fill(g, Color.FromArgb(Math.Min(255, alpha), c.R, c.G, c.B), bar, MeterBarW / 2f);
            }
        }

        private void PaintDeviceList(Graphics g)
        {
            RectangleF lr = ListRect;
            int shown = Math.Min(MaxRows, _visible.Count);

            Draw.Text(g, "播放设备", _fonts.UI(12f, FontStyle.Bold), Palette.TextPrimary, new RectangleF(48f, 416f, 120f, 28f), SF.LeftCenter);
            float titleW = Draw.Measure(g, "播放设备", _fonts.UI(12f, FontStyle.Bold)).Width;
            string countText = _showAll ? ("全部 " + _devices.Count + " 台") : ("常用 " + _visible.Count + " 台");
            Draw.Text(g, countText, _fonts.UI(8.9f, FontStyle.Regular), Palette.TextMuted, new RectangleF(48f + titleW + 14f, 417f, 220f, 26f), SF.LeftCenter);

            // Filter pill.
            bool filterHover = _hover == "filter";
            Draw.Fill(g, Color.FromArgb(filterHover ? 22 : 10, 255, 255, 255), FilterRect, 14f);
            Draw.Outline(g, filterHover ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(24, 255, 255, 255), Inset(FilterRect, 0.5f), 13.5f, 1f);
            Color filterText = filterHover ? Palette.TextPrimary : Color.FromArgb(208, 220, 237);
            string filterLabel = _showAll ? "仅看常用设备" : ("显示全部 " + _devices.Count + " 台");
            Draw.Text(g, filterLabel, _fonts.UI(9f, FontStyle.Bold), filterText, new RectangleF(FilterRect.X + 14f, FilterRect.Y, FilterRect.Width - 40f, FilterRect.Height), SF.RightCenter);
            Icons.ChevronDown(g, FilterRect.Right - 19f, FilterRect.Y + 14f, _showAll ? -8.5f : 8.5f, filterText, 1.6f);

            // List container.
            Draw.Fill(g, Color.FromArgb(42, 0, 0, 0), new RectangleF(lr.X + 2f, lr.Y + 3f, lr.Width, lr.Height), 20f);
            Draw.Gradient(g, lr, 20f, Color.FromArgb(19, 32, 56), Color.FromArgb(12, 22, 40), 90f);
            Draw.Outline(g, Color.FromArgb(24, 255, 255, 255), Inset(lr, 0.5f), 19.5f, 1f);

            if (_visible.Count == 0)
            {
                Draw.Text(g, "没有找到可用的播放设备", _fonts.UI(10f, FontStyle.Regular), Palette.TextSecondary,
                    new RectangleF(lr.X + 20f, lr.Y, lr.Width - 40f, lr.Height), SF.Center);
                return;
            }

            for (int slot = 0; slot < shown; slot++)
            {
                int idx = _listScroll + slot;
                if (idx < 0 || idx >= _visible.Count) break;
                AudioDevice d = _visible[idx];
                RectangleF row = RowRect(slot);

                AudioChannel role = RoleResolver.ChannelOf(d, _roles);
                AudioChannel kind;
                Color accent;
                if (role == AudioChannel.Speaker) { kind = AudioChannel.Speaker; accent = Palette.Cyan; }
                else if (role == AudioChannel.Headphone) { kind = AudioChannel.Headphone; accent = Palette.Orange; }
                else if (d.IsVirtual) { kind = AudioChannel.Virtual; accent = Palette.Purple; }
                else
                {
                    AudioChannel guess = DeviceClassifier.Guess(d);
                    if (guess == AudioChannel.Speaker) { kind = AudioChannel.Speaker; accent = Palette.Cyan; }
                    else if (guess == AudioChannel.Headphone) { kind = AudioChannel.Headphone; accent = Palette.Orange; }
                    else { kind = AudioChannel.Other; accent = Palette.Blue; }
                }

                bool isCurrent = _current != null && _current.Id == d.Id;
                string rowTok = "row:" + idx;
                string sTok = "chipS:" + idx;
                string hTok = "chipH:" + idx;
                bool rowHovered = _hover == rowTok || _hover == sTok || _hover == hTok;

                if (isCurrent)
                {
                    Draw.Fill(g, Color.FromArgb(rowHovered ? 34 : 24, 108, 206, 236), row, 12f);
                    Draw.Outline(g, Color.FromArgb(rowHovered ? 84 : 52, 118, 210, 238), Inset(row, 0.5f), 11.5f, 1f);
                }
                else if (rowHovered)
                {
                    Draw.Fill(g, Color.FromArgb(17, 255, 255, 255), row, 12f);
                    Draw.Outline(g, Color.FromArgb(23, 255, 255, 255), Inset(row, 0.5f), 11.5f, 1f);
                }

                // Device glyph.
                float icx = row.X + 27f, icy = row.Y + row.Height / 2f;
                Draw.FillEllipse(g, Palette.Alpha(accent, isCurrent ? 38 : 25), icx, icy, 15f);
                using (Pen circle = new Pen(Palette.Alpha(accent, isCurrent ? 88 : 44), 1.05f))
                {
                    g.DrawEllipse(circle, icx - 15f, icy - 15f, 30f, 30f);
                }
                Color iconCol = Palette.Mix(accent, Color.White, isCurrent ? 0.16f : 0.0f);
                Icons.Device(g, kind, icx, icy, 18.5f, iconCol, 1.65f);

                // Current-output marker.
                if (isCurrent)
                {
                    Draw.FillEllipse(g, Palette.Alpha(Palette.Green, 44), row.X + 52f, icy, 7f);
                    Draw.FillEllipse(g, Palette.Green, row.X + 52f, icy, 3.4f);
                }

                float nameX = row.X + 62f;
                float nameW = (row.Right - 158f) - nameX - 14f;
                if (nameW < 40f) nameW = 40f;
                Draw.Text(g, string.IsNullOrEmpty(d.Name) ? "未命名音频设备" : d.Name, _fonts.UI(10.3f, FontStyle.Bold),
                    isCurrent ? Palette.TextPrimary : Color.FromArgb(222, 231, 244),
                    new RectangleF(nameX, row.Y, nameW, row.Height), SF.LeftCenterEllipsis);

                bool spAssigned = _roles.Speaker != null && _roles.Speaker.Id == d.Id;
                bool hpAssigned = _roles.Headphone != null && _roles.Headphone.Id == d.Id;
                PaintChip(g, ChipRect(row, AudioChannel.Speaker), "外放", spAssigned, Palette.Cyan, _hover == sTok);
                PaintChip(g, ChipRect(row, AudioChannel.Headphone), "耳机", hpAssigned, Palette.Orange, _hover == hTok);
            }

            // Slim scrollbar when more than four devices match.
            if (_visible.Count > MaxRows)
            {
                float tx = lr.Right - 8.5f;
                float ty = lr.Y + 14f;
                float th = lr.Height - 28f;
                Draw.Fill(g, Color.FromArgb(20, 255, 255, 255), new RectangleF(tx, ty, 3f, th), 1.5f);
                int maxScroll = _visible.Count - MaxRows;
                float thumbH = Math.Max(26f, th * MaxRows / _visible.Count);
                float thumbY = ty + (th - thumbH) * (_listScroll / (float)maxScroll);
                Draw.Fill(g, Color.FromArgb(100, 168, 197, 232), new RectangleF(tx, thumbY, 3f, thumbH), 1.5f);
            }
        }

        private void PaintChip(Graphics g, RectangleF r, string label, bool assigned, Color accent, bool hover)
        {
            if (assigned)
            {
                Color textColor = Palette.Mix(accent, Color.White, 0.16f);
                Draw.Fill(g, Palette.Alpha(accent, hover ? 58 : 40), r, 14f);
                Draw.Outline(g, Palette.Alpha(accent, hover ? 190 : 142), Inset(r, 0.55f), 13.45f, 1.1f);
                Font f = _fonts.UI(8.9f, FontStyle.Bold);
                float tw = Draw.Measure(g, label, f).Width;
                float total = 12f + 4f + tw;
                float startX = r.X + (r.Width - total) / 2f;
                float cy = r.Y + r.Height / 2f;
                Icons.Check(g, startX + 5.4f, cy, 10.6f, textColor, 1.7f);
                Draw.Text(g, label, f, textColor, new RectangleF(startX + 15f, r.Y, tw + 12f, r.Height), SF.LeftCenter);
            }
            else
            {
                Draw.Fill(g, Color.FromArgb(hover ? 20 : 8, 255, 255, 255), r, 14f);
                Draw.Outline(g, hover ? Palette.Alpha(accent, 112) : Color.FromArgb(24, 255, 255, 255), Inset(r, 0.55f), 13.45f, hover ? 1.1f : 1f);
                Draw.Text(g, label, _fonts.UI(8.9f, FontStyle.Bold), hover ? Palette.TextPrimary : Palette.TextSecondary, r, SF.Center);
            }
        }

        private void PaintFooter(Graphics g)
        {
            Draw.Text(g, "点击设备即可直接切换   ·   右侧标签可指定为外放或耳机", _fonts.UI(8.7f, FontStyle.Regular), Palette.TextMuted, FooterRect, SF.LeftCenter);
            Draw.Text(g, "SoundRoute " + AppVersion(), _fonts.Num(8.3f, FontStyle.Regular), Palette.TextDim, new RectangleF(780f, 656f, 140f, 18f), SF.RightCenter);
        }

        private void PaintSettings(Graphics g)
        {
            RectangleF p = SettingsPanel;
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(176, 4, 8, 17)))
            {
                g.FillRectangle(dim, 0f, 0f, UiW, UiH);
            }

            for (int i = 4; i >= 1; i--)
            {
                Draw.Fill(g, Color.FromArgb(16, 0, 0, 0), new RectangleF(p.X - i * 3f, p.Y + i * 2.5f + 5f, p.Width + i * 6f, p.Height + i * 2f), 26f + i * 2f);
            }
            Draw.Gradient(g, p, 24f, Color.FromArgb(24, 37, 63), Color.FromArgb(12, 21, 39), 90f);

            GraphicsState st = g.Save();
            using (GraphicsPath clip = Draw.RoundRect(p, 24f))
            {
                g.SetClip(clip, CombineMode.Intersect);
                PaintGlow(g, p.X - 220f, p.Y - 230f, 620f, 430f, Color.FromArgb(38, 58, 183, 224));
                PaintGlow(g, p.Right - 160f, p.Y - 180f, 360f, 320f, Color.FromArgb(21, 255, 160, 112));
                using (Pen topPen = new Pen(Color.FromArgb(50, 255, 255, 255), 1f))
                {
                    topPen.StartCap = LineCap.Round;
                    topPen.EndCap = LineCap.Round;
                    g.DrawLine(topPen, p.X + 30f, p.Y + 2f, p.Right - 30f, p.Y + 2f);
                }
            }
            g.Restore(st);
            Draw.Outline(g, Color.FromArgb(34, 255, 255, 255), Inset(p, 0.6f), 23.6f, 1.2f);

            // Header.
            Draw.Text(g, "设置", _fonts.UI(18f, FontStyle.Bold), Palette.TextPrimary, new RectangleF(p.X + 32f, p.Y + 16f, 240f, 34f), SF.LeftCenter);
            Draw.Text(g, "让声路更贴合你的使用习惯", _fonts.UI(9.2f, FontStyle.Regular), Palette.TextSecondary, new RectangleF(p.X + 32f, p.Y + 49f, 380f, 20f), SF.LeftCenter);

            bool closeHover = _hover == "settings_close";
            if (closeHover) Draw.Fill(g, Color.FromArgb(24, 255, 255, 255), SettingsCloseRect, 12f);
            Icons.CloseCross(g, SettingsCloseRect.X + 18f, SettingsCloseRect.Y + 18f, 10.5f, closeHover ? Palette.TextPrimary : Color.FromArgb(192, Palette.TextSecondary), 1.9f);

            Draw.Line(g, Color.FromArgb(22, 255, 255, 255), p.X + 28f, p.Y + 84f, p.Right - 28f, p.Y + 84f, 1f);
            Draw.Line(g, Color.FromArgb(22, 255, 255, 255), p.X + 28f, p.Y + 478f, p.Right - 28f, p.Y + 478f, 1f);

            bool[] values = new bool[] { _settings.AutoStart, _settings.StartMinimized, _settings.CloseToTray, _settings.ShowNotifications, _settings.DebugMode };
            for (int i = 0; i < SettingRows.Length; i++)
            {
                RectangleF row = SettingRows[i];
                bool hovered = _hover == ("set:" + i);
                bool capturingThis = i == 5 && _capturingHotkey;
                if (capturingThis) Draw.Fill(g, Palette.Alpha(Palette.Orange, 22), row, 14f);
                else if (hovered) Draw.Fill(g, Color.FromArgb(10, 255, 255, 255), row, 14f);

                Draw.Text(g, SettingTitles[i], _fonts.UI(11f, FontStyle.Bold), Palette.TextPrimary,
                    new RectangleF(row.X + 18f, row.Y + 5f, row.Width - 160f, 24f), SF.LeftCenterEllipsis);
                Draw.Text(g, SettingDescriptions[i], _fonts.UI(8.8f, FontStyle.Regular), Palette.TextSecondary,
                    new RectangleF(row.X + 18f, row.Y + 27f, row.Width - 160f, 20f), SF.LeftCenterEllipsis);

                if (i <= 4)
                {
                    PaintToggle(g, new RectangleF(row.Right - 60f, row.Y + 13f, 46f, 26f), values[i]);
                }
                else if (i == 5)
                {
                    RectangleF pill = new RectangleF(row.Right - 166f, row.Y + 12f, 152f, 28f);
                    Color accent = capturingThis ? Palette.Orange : Palette.Cyan;
                    Draw.Fill(g, Palette.Alpha(accent, capturingThis ? 34 : 16), pill, 14f);
                    Draw.Outline(g, Palette.Alpha(accent, capturingThis ? 120 : 55), Inset(pill, 0.6f), 13.4f, 1f);
                    string hint = capturingThis ? "请按下新组合键…" : HotkeyDisplay();
                    Draw.Text(g, hint, _fonts.Num(8.6f, FontStyle.Bold), capturingThis ? Palette.Mix(Palette.Orange, Color.White, 0.18f) : Palette.Mix(Palette.Cyan, Color.White, 0.14f), pill, SF.Center);
                }
                else if (i == 6)
                {
                    Draw.Text(g, "打开文件夹  ›", _fonts.UI(9.0f, FontStyle.Bold), Palette.Mix(Palette.Cyan, Color.White, 0.08f),
                        new RectangleF(row.Right - 158f, row.Y, 132f, row.Height), SF.RightCenter);
                }
            }

            // Hotkey information.
            RectangleF hb = SettingsHotkeyBar;
            Draw.Fill(g, Color.FromArgb(232, 10, 20, 37), hb, 12f);
            Draw.Outline(g, Color.FromArgb(21, 255, 255, 255), Inset(hb, 0.5f), 11.5f, 1f);
            Draw.Text(g, "全局快捷键", _fonts.UI(9.2f, FontStyle.Regular), Palette.TextSecondary, new RectangleF(hb.X + 16f, hb.Y, 160f, hb.Height), SF.LeftCenter);
            if (_capturingHotkey)
            {
                Draw.Text(g, "请按下新组合键 · Esc 取消", _fonts.UI(8.8f, FontStyle.Bold), Palette.Mix(Palette.Orange, Color.White, 0.14f),
                    new RectangleF(hb.X + 140f, hb.Y, hb.Width - 156f, hb.Height), SF.RightCenter);
            }
            else if (_hotkeyOk)
            {
                Draw.Text(g, HotkeyDisplay(), _fonts.Num(9.4f, FontStyle.Bold), Palette.Mix(Palette.Cyan, Color.White, 0.14f),
                    new RectangleF(hb.X + 170f, hb.Y, hb.Width - 186f, hb.Height), SF.RightCenter);
            }
            else
            {
                Draw.Text(g, "注册失败，请点击上方行重新设置", _fonts.UI(8.6f, FontStyle.Regular), Palette.Danger,
                    new RectangleF(hb.X + 150f, hb.Y, hb.Width - 166f, hb.Height), SF.RightCenter);
            }

            // Footer buttons.
            bool soundHover = _hover == "settings_sound";
            Draw.Fill(g, Color.FromArgb(soundHover ? 24 : 10, 255, 255, 255), SettingsSoundRect, 19f);
            Draw.Outline(g, Color.FromArgb(soundHover ? 64 : 24, 255, 255, 255), Inset(SettingsSoundRect, 0.6f), 18.4f, 1.1f);
            Draw.Text(g, "打开系统声音设置", _fonts.UI(9.4f, FontStyle.Bold), soundHover ? Palette.TextPrimary : Color.FromArgb(211, 222, 238), SettingsSoundRect, SF.Center);

            bool doneHover = _hover == "settings_done";
            Draw.Fill(g, Color.FromArgb(42, 0, 0, 0), new RectangleF(SettingsDoneRect.X, SettingsDoneRect.Y + 2f, SettingsDoneRect.Width, SettingsDoneRect.Height), 19f);
            Color dc1 = doneHover ? Color.FromArgb(107, 232, 239) : Color.FromArgb(73, 217, 225);
            Color dc2 = doneHover ? Color.FromArgb(140, 181, 255) : Color.FromArgb(108, 159, 255);
            Draw.Gradient(g, SettingsDoneRect, 19f, dc1, dc2, 0f);
            Draw.Outline(g, Color.FromArgb(doneHover ? 112 : 55, 255, 255, 255), Inset(SettingsDoneRect, 0.8f), 18.2f, 1.1f);
            Draw.Text(g, "完成", _fonts.UI(10.6f, FontStyle.Bold), Palette.NavyText, SettingsDoneRect, SF.Center);
        }

        private void PaintToggle(Graphics g, RectangleF r, bool on)
        {
            if (on)
            {
                Draw.Gradient(g, r, 13f, Color.FromArgb(64, 219, 222), Color.FromArgb(91, 156, 255), 0f);
                Draw.Outline(g, Color.FromArgb(48, 255, 255, 255), Inset(r, 0.6f), 12.4f, 1f);
            }
            else
            {
                Draw.Fill(g, Color.FromArgb(34, 49, 74), r, 13f);
                Draw.Outline(g, Color.FromArgb(36, 255, 255, 255), Inset(r, 0.5f), 12.5f, 1f);
            }
            float kx = on ? r.Right - 13f : r.X + 13f;
            float ky = r.Y + r.Height / 2f;
            Draw.FillEllipse(g, Color.FromArgb(50, 0, 0, 0), kx, ky + 1.2f, 10.2f);
            Draw.FillEllipse(g, on ? Color.White : Color.FromArgb(183, 197, 216), kx, ky, 10.2f);
        }

        private void PaintToast(Graphics g)
        {
            if (!_toastDrawn || string.IsNullOrEmpty(_toastText)) return;
            long now = _clock.ElapsedMilliseconds;
            if (now >= _toastUntilMs) return;

            string txt = _toastText;
            Font f = _fonts.UI(9.3f, FontStyle.Bold);
            SizeF ts = Draw.Measure(g, txt, f);
            if (ts.Width > 460f)
            {
                f = _fonts.UI(8.4f, FontStyle.Bold);
                ts = Draw.Measure(g, txt, f);
            }
            if (ts.Width > 480f)
            {
                while (txt.Length > 4 && Draw.Measure(g, txt + "…", f).Width > 480f) txt = txt.Substring(0, txt.Length - 1);
                txt += "…";
                ts = Draw.Measure(g, txt, f);
            }

            float w = 68f + ts.Width;
            float x = 480f - w / 2f;
            float y = 18f;
            RectangleF pill = new RectangleF(x, y, w, 32f);
            Color baseC = _toastOk ? Palette.Green : Palette.Danger;
            Draw.Fill(g, Color.FromArgb(22, 0, 0, 0), new RectangleF(x, y + 2.5f, w, 32f), 16f);
            Draw.Fill(g, _toastOk ? Color.FromArgb(247, 12, 39, 42) : Color.FromArgb(247, 52, 24, 36), pill, 16f);
            Draw.Outline(g, Palette.Alpha(baseC, 132), Inset(pill, 0.6f), 15.4f, 1.1f);
            float cy = y + 16f;
            float icx = x + 26f;
            if (_toastOk)
            {
                Draw.FillEllipse(g, Palette.Alpha(baseC, 42), icx, cy, 9f);
                Icons.Check(g, icx, cy, 12f, Palette.Mix(baseC, Color.White, 0.12f), 1.9f);
            }
            else
            {
                Color ex = Palette.Mix(baseC, Color.White, 0.16f);
                Draw.FillEllipse(g, Palette.Alpha(baseC, 55), icx, cy, 9f);
                Draw.Line(g, ex, icx - 3.5f, cy - 3.5f, icx + 3.5f, cy + 3.5f, 1.9f);
                Draw.Line(g, ex, icx + 3.5f, cy - 3.5f, icx - 3.5f, cy + 3.5f, 1.9f);
            }
            Draw.Text(g, txt, f, _toastOk ? Palette.Mix(baseC, Color.White, 0.24f) : Color.FromArgb(255, 214, 220),
                new RectangleF(x + 48f, y, ts.Width + 10f, 32f), SF.LeftCenter);
        }

        private sealed class DarkColorTable : ProfessionalColorTable
        {
            private static readonly Color Background = Color.FromArgb(15, 24, 43);
            private static readonly Color Selected = Color.FromArgb(28, 47, 77);
            private static readonly Color Pressed = Color.FromArgb(24, 40, 66);
            private static readonly Color Border = Color.FromArgb(47, 66, 98);

            public override Color ToolStripDropDownBackground { get { return Background; } }
            public override Color ImageMarginGradientBegin { get { return Background; } }
            public override Color ImageMarginGradientMiddle { get { return Background; } }
            public override Color ImageMarginGradientEnd { get { return Background; } }
            public override Color MenuBorder { get { return Border; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color MenuItemSelected { get { return Selected; } }
            public override Color MenuItemSelectedGradientBegin { get { return Selected; } }
            public override Color MenuItemSelectedGradientEnd { get { return Selected; } }
            public override Color MenuItemPressedGradientBegin { get { return Pressed; } }
            public override Color MenuItemPressedGradientEnd { get { return Pressed; } }
            public override Color SeparatorDark { get { return Color.FromArgb(37, 54, 82); } }
            public override Color SeparatorLight { get { return Color.FromArgb(37, 54, 82); } }
            public override Color CheckBackground { get { return Color.FromArgb(30, 54, 80); } }
            public override Color CheckSelectedBackground { get { return Color.FromArgb(36, 67, 94); } }
            public override Color CheckPressedBackground { get { return Color.FromArgb(36, 67, 94); } }
        }

        private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
        {
            public DarkMenuRenderer() : base(new DarkColorTable())
            {
                RoundedEdges = false;
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                base.OnRenderToolStripBackground(e);
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (!e.Item.Enabled) e.TextColor = Color.FromArgb(98, 112, 138);
                else if (e.Item.Selected) e.TextColor = Color.FromArgb(244, 249, 255);
                else e.TextColor = Color.FromArgb(218, 229, 244);
                base.OnRenderItemText(e);
            }

            protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
            {
                Rectangle r = e.ImageRectangle;
                if (r.Width <= 0 || r.Height <= 0) r = new Rectangle(8, 8, 16, 16);
                Icons.Check(e.Graphics, r.X + r.Width / 2f, r.Y + r.Height / 2f, 11f, Palette.Cyan, 2f);
            }

            protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                Rectangle r = new Rectangle(3, e.Item.Bounds.Y, e.Item.Bounds.Width - 6, e.Item.Bounds.Height);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(28, 47, 77)))
                using (GraphicsPath p = Draw.RoundRect(r.X, r.Y, r.Width, r.Height, 6f))
                {
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.FillPath(b, p);
                }
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                Rectangle r = e.AffectedBounds;
                using (Pen p = new Pen(Color.FromArgb(50, 70, 102), 1f))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, r.Width - 1, r.Height - 1);
                }
            }
        }
    }
}
