using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SoundRoute
{
    public sealed partial class MainForm
    {
        // The interface is owner-drawn, so keyboard focus is tracked separately
        // from mouse hover and rendered as a lightweight dynamic overlay.
        private bool _keyboardNav;
        private string _focusKey = "";
        private bool _dpiChangeInProgress;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeDpiRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        private sealed class KeyboardFocusItem
        {
            public string Key;
            public string Name;
            public string Description;
            public AccessibleRole Role;
            public bool IsSlider;
            public bool Checked;
            public bool Pressed;
            public bool Current;
        }

        private static KeyboardFocusItem MakeFocusItem(string key, string name, string description, AccessibleRole role)
        {
            KeyboardFocusItem item = new KeyboardFocusItem();
            item.Key = key;
            item.Name = name;
            item.Description = description;
            item.Role = role;
            return item;
        }

        private static string CurrentDeviceName(MainForm owner)
        {
            return owner._current != null && !string.IsNullOrEmpty(owner._current.Name) ? owner._current.Name : "未检测到输出设备";
        }

        private List<KeyboardFocusItem> BuildKeyboardFocusItems()
        {
            List<KeyboardFocusItem> items = new List<KeyboardFocusItem>();
            if (_debugOpen)
            {
                items.Add(MakeFocusItem("debug_copy", "复制诊断摘要", "把当前诊断摘要复制到剪贴板。", AccessibleRole.PushButton));
                items.Add(MakeFocusItem("debug_logs", "打开日志文件夹", "打开声路的本地日志目录。", AccessibleRole.PushButton));
                items.Add(MakeFocusItem("debug_refresh", "立即重新枚举", "重新枚举播放设备并读取当前输出。", AccessibleRole.PushButton));
                items.Add(MakeFocusItem("debug_close", "关闭诊断面板", "关闭诊断与运行状态面板，返回主界面。", AccessibleRole.PushButton));
                return items;
            }

            items.Add(MakeFocusItem("settings", "设置中心", "打开声路设置中心。", AccessibleRole.PushButton));
            items.Add(MakeFocusItem("debug", "诊断与运行状态", "打开诊断与运行状态面板。", AccessibleRole.PushButton));
            items.Add(MakeFocusItem("min", "最小化窗口", "最小化声路窗口。", AccessibleRole.PushButton));
            items.Add(MakeFocusItem("close", _settings.CloseToTray ? "隐藏到托盘" : "退出声路", _settings.CloseToTray ? "关闭主窗口并留在系统托盘。" : "关闭声路。", AccessibleRole.PushButton));

            string current = CurrentDeviceName(this);
            items.Add(MakeFocusItem("swap", "切换到" + (_lastRole == AudioChannel.Headphone ? "外放扬声器" : "耳机"),
                "一键切换外放与耳机。当前使用：" + current + "。", AccessibleRole.PushButton));

            AudioDevice speaker = _roles != null ? _roles.Speaker : null;
            if (speaker != null && !SameDeviceId(speaker.Id, _currentId))
            {
                KeyboardFocusItem card = MakeFocusItem("card:speaker", "切换到外放扬声器：" + speaker.Name,
                    "将默认输出切换为外放扬声器：" + speaker.Name + "。当前使用：" + current + "。", AccessibleRole.PushButton);
                items.Add(card);
            }
            AudioDevice headphone = _roles != null ? _roles.Headphone : null;
            if (headphone != null && !SameDeviceId(headphone.Id, _currentId))
            {
                KeyboardFocusItem card = MakeFocusItem("card:headphone", "切换到耳机：" + headphone.Name,
                    "将默认输出切换为耳机：" + headphone.Name + "。当前使用：" + current + "。", AccessibleRole.PushButton);
                items.Add(card);
            }

            if (_hasVolume)
            {
                KeyboardFocusItem mute = MakeFocusItem("mute", _muted ? "取消静音" : "静音",
                    _muted ? "当前已静音。按下取消静音。" : "将当前输出设备静音。", AccessibleRole.CheckButton);
                mute.Pressed = _muted;
                mute.Checked = _muted;
                items.Add(mute);
                int percent = (int)Math.Round(_volume * 100f);
                KeyboardFocusItem slider = MakeFocusItem("slider", "当前输出音量 " + percent + "%",
                    "当前设备：" + current + "。音量 " + percent + "%" + (_muted ? "，已静音" : "") + "。按左右方向键每次调整 2%。", AccessibleRole.Slider);
                slider.IsSlider = true;
                items.Add(slider);
            }

            KeyboardFocusItem filter = MakeFocusItem("filter", _showAll ? "只显示常用输出" : "显示全部输出设备",
                _showAll ? "切换回只显示常用播放设备。" : "显示全部播放设备，包括虚拟设备和显示器音频。", AccessibleRole.CheckButton);
            filter.Checked = _showAll;
            items.Add(filter);

            for (int i = 0; i < _visible.Count; i++)
            {
                AudioDevice device = _visible[i];
                bool currentRow = SameDeviceId(device.Id, _currentId);
                KeyboardFocusItem row = MakeFocusItem("row:" + i, device.Name + (currentRow ? "，当前正在使用" : ""),
                    currentRow ? "当前输出设备。" : "按 Enter 切换到这个播放设备。", AccessibleRole.PushButton);
                row.Current = currentRow;
                items.Add(row);

                KeyboardFocusItem chipSpeaker = MakeFocusItem("chipS:" + i, "设为外放扬声器：" + device.Name,
                    SameDeviceId(speaker != null ? speaker.Id : "", device.Id) ? "当前已指定为外放扬声器。" : "把此设备指定为外放扬声器。", AccessibleRole.RadioButton);
                chipSpeaker.Checked = SameDeviceId(speaker != null ? speaker.Id : "", device.Id);
                items.Add(chipSpeaker);

                KeyboardFocusItem chipHeadphone = MakeFocusItem("chipH:" + i, "设为耳机：" + device.Name,
                    SameDeviceId(headphone != null ? headphone.Id : "", device.Id) ? "当前已指定为耳机。" : "把此设备指定为耳机。", AccessibleRole.RadioButton);
                chipHeadphone.Checked = SameDeviceId(headphone != null ? headphone.Id : "", device.Id);
                items.Add(chipHeadphone);
            }
            return items;
        }

        private static bool SameDeviceId(string a, string b)
        {
            return !string.IsNullOrEmpty(a) && !string.IsNullOrEmpty(b) && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static KeyboardFocusItem FindFocusItem(List<KeyboardFocusItem> items, string key)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].Key, key, StringComparison.Ordinal)) return items[i];
            }
            return null;
        }

        private static int FocusDeviceIndex(string key)
        {
            if (string.IsNullOrEmpty(key)) return -1;
            string suffix = null;
            if (key.StartsWith("row:", StringComparison.Ordinal)) suffix = key.Substring(4);
            else if (key.StartsWith("chipS:", StringComparison.Ordinal)) suffix = key.Substring(6);
            else if (key.StartsWith("chipH:", StringComparison.Ordinal)) suffix = key.Substring(6);
            int index;
            return suffix != null && int.TryParse(suffix, out index) ? index : -1;
        }

        private bool EnsureKeyboardFocusVisible(string key)
        {
            int index = FocusDeviceIndex(key);
            if (index < 0) return false;
            int maxScroll = Math.Max(0, _visible.Count - MaxRows);
            int next = _listScroll;
            if (index < next) next = index;
            if (index >= next + MaxRows) next = index - MaxRows + 1;
            if (next < 0) next = 0;
            if (next > maxScroll) next = maxScroll;
            if (next == _listScroll) return false;
            _listScroll = next;
            return true;
        }

        private void MoveKeyboardFocus(int direction)
        {
            List<KeyboardFocusItem> items = BuildKeyboardFocusItems();
            if (items.Count == 0) return;
            int index = -1;
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].Key, _focusKey, StringComparison.Ordinal)) { index = i; break; }
            }
            if (index < 0) index = direction > 0 ? 0 : items.Count - 1;
            else index = (index + direction + items.Count) % items.Count;
            _keyboardNav = true;
            _focusKey = items[index].Key;
            AppLog.Info("键盘", "焦点 → " + items[index].Key + "（" + items[index].Name + "）");
            if (EnsureKeyboardFocusVisible(_focusKey)) InvalidateBase();
            else InvalidateDynamicAll();
        }

        private void FocusKeyboardItem(string key)
        {
            List<KeyboardFocusItem> items = BuildKeyboardFocusItems();
            if (FindFocusItem(items, key) == null) return;
            _keyboardNav = true;
            _focusKey = key;
            if (EnsureKeyboardFocusVisible(key)) InvalidateBase();
            else InvalidateDynamicAll();
        }

        private void DismissKeyboardFocusForMouse()
        {
            if (!_keyboardNav && string.IsNullOrEmpty(_focusKey)) return;
            _keyboardNav = false;
            _focusKey = "";
            AppLog.Info("键盘", "鼠标接管，退出焦点环显示。");
            InvalidateDynamicAll();
        }

        private bool ActivateKeyboardItem(KeyboardFocusItem item)
        {
            if (item == null || item.IsSlider) return false;
            AppLog.Info("键盘", "激活 → " + item.Key + "（" + item.Name + "）");
            if (_debugOpen)
            {
                if (item.Key == "debug_refresh" && _manualRefreshPending) return true;
                HandleDebugHit(item.Key);
                return true;
            }
            HandleMainHit(item.Key);
            return true;
        }

        private bool ActivateFocusedKeyboardItem()
        {
            if (!_keyboardNav || string.IsNullOrEmpty(_focusKey)) return false;
            List<KeyboardFocusItem> items = BuildKeyboardFocusItems();
            KeyboardFocusItem item = FindFocusItem(items, _focusKey);
            if (item == null)
            {
                _focusKey = items.Count > 0 ? items[0].Key : "";
                InvalidateDynamicAll();
                return false;
            }
            return ActivateKeyboardItem(item);
        }

        private bool HandleFocusedSliderKey(KeyEventArgs e)
        {
            if (!_keyboardNav || _focusKey != "slider" || !_hasVolume || e.Modifiers != Keys.None) return false;
            if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up)
            {
                AdjustVolumeByHotkey(1);
                return true;
            }
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down)
            {
                AdjustVolumeByHotkey(-1);
                return true;
            }
            return false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (!_capturingHotkey && !_settingsOpen && (keyData == Keys.Tab || keyData == (Keys.Tab | Keys.Shift)))
            {
                MoveKeyboardFocus(keyData == Keys.Tab ? 1 : -1);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private static void PaintFocusRounded(Graphics g, RectangleF rect, float radius)
        {
            Draw.Outline(g, Color.FromArgb(235, 3, 10, 22), rect, radius, 5.6f);
            Draw.Outline(g, Color.FromArgb(255, 132, 239, 255), rect, radius, 2.6f);
        }

        private static RectangleF InflateFocusRect(RectangleF rect, float amount)
        {
            return new RectangleF(rect.X - amount, rect.Y - amount, rect.Width + amount * 2f, rect.Height + amount * 2f);
        }

        private void PaintKeyboardFocus(Graphics g)
        {
            if (!_keyboardNav || string.IsNullOrEmpty(_focusKey) || _capturingHotkey || _settingsCenter != null) return;
            string key = _focusKey;
            if (_debugOpen)
            {
                RectangleF dr = RectangleF.Empty;
                if (key == "debug_copy") dr = DebugCopyRect;
                else if (key == "debug_logs") dr = DebugLogsRect;
                else if (key == "debug_refresh") dr = DebugRefreshRect;
                else if (key == "debug_close") dr = DebugCloseRect;
                if (dr != RectangleF.Empty) PaintFocusRounded(g, InflateFocusRect(dr, 2f), 8f);
                return;
            }

            if (key == "settings") { PaintFocusRounded(g, InflateFocusRect(SettingsBtnRect, 2f), 12f); return; }
            if (key == "debug") { PaintFocusRounded(g, InflateFocusRect(DebugBtnRect, 2f), 12f); return; }
            if (key == "min") { PaintFocusRounded(g, InflateFocusRect(MinRect, 2f), 12f); return; }
            if (key == "close") { PaintFocusRounded(g, InflateFocusRect(CloseRect, 2f), 12f); return; }
            if (key == "swap")
            {
                float r = SwapRadius + 4f;
                using (Pen halo = new Pen(Color.FromArgb(235, 3, 10, 22), 5.6f))
                using (Pen ring = new Pen(Color.FromArgb(255, 132, 239, 255), 2.6f))
                {
                    g.DrawEllipse(halo, SwapCx - r, SwapCy - r, r * 2f, r * 2f);
                    g.DrawEllipse(ring, SwapCx - r, SwapCy - r, r * 2f, r * 2f);
                }
                return;
            }
            if (key == "card:speaker" && _roles.Speaker != null && !SameDeviceId(_roles.Speaker.Id, _currentId))
            {
                PaintFocusRounded(g, InflateFocusRect(CardL, 2.5f), 27f);
                return;
            }
            if (key == "card:headphone" && _roles.Headphone != null && !SameDeviceId(_roles.Headphone.Id, _currentId))
            {
                PaintFocusRounded(g, InflateFocusRect(CardR, 2.5f), 27f);
                return;
            }
            if (key == "mute" && _hasVolume)
            {
                float r = 20.5f;
                float cx = MuteRect.X + MuteRect.Width / 2f;
                float cy = MuteRect.Y + MuteRect.Height / 2f;
                using (Pen halo = new Pen(Color.FromArgb(235, 3, 10, 22), 5.6f))
                using (Pen ring = new Pen(Color.FromArgb(255, 132, 239, 255), 2.6f))
                {
                    g.DrawEllipse(halo, cx - r, cy - r, r * 2f, r * 2f);
                    g.DrawEllipse(ring, cx - r, cy - r, r * 2f, r * 2f);
                }
                return;
            }
            if (key == "slider" && _hasVolume)
            {
                PaintFocusRounded(g, new RectangleF(161f, 360f, 424f, 48f), 24f);
                return;
            }
            if (key == "filter")
            {
                PaintFocusRounded(g, InflateFocusRect(FilterRect, 2f), 16f);
                return;
            }

            int index = FocusDeviceIndex(key);
            if (index >= 0)
            {
                int slot = index - _listScroll;
                if (slot < 0 || slot >= MaxRows) return;
                RectangleF row = RowRect(slot);
                if (key.StartsWith("row:", StringComparison.Ordinal))
                {
                    PaintFocusRounded(g, InflateFocusRect(row, 1.5f), 13f);
                }
                else if (key.StartsWith("chipS:", StringComparison.Ordinal))
                {
                    PaintFocusRounded(g, InflateFocusRect(ChipRect(row, AudioChannel.Speaker), 2f), 15f);
                }
                else if (key.StartsWith("chipH:", StringComparison.Ordinal))
                {
                    PaintFocusRounded(g, InflateFocusRect(ChipRect(row, AudioChannel.Headphone), 2f), 15f);
                }
            }
        }

        // WM_DPICHANGED (0x02E0): the manifest already opts into PerMonitorV2,
        // so Windows supplies both the new DPI and the suggested window bounds.
        private void HandleDpiChangedMessage(ref Message m)
        {
            if (_dpiChangeInProgress) return;
            int dpi = (int)(((long)m.WParam >> 16) & 0xFFFF);
            if (dpi < 96 || dpi > 480)
            {
                try { dpi = (int)GetDpiForWindow(Handle); } catch { return; }
            }
            if (dpi < 96 || dpi > 480) return;
            float oldScale = _scale;
            float newScale = (float)dpi / 96f;
            if (newScale > 3f) newScale = 3f;
            if (Math.Abs(newScale - oldScale) < 0.001f) return;
            _dpiChangeInProgress = true;
            try
            {
                if (_draggingSlider) EndSliderDrag();
                _scale = newScale;
                _hover = "";
                ReleaseRenderCaches();
                bool moved = true;
                if (m.LParam != IntPtr.Zero)
                {
                    NativeDpiRect suggested = (NativeDpiRect)Marshal.PtrToStructure(m.LParam, typeof(NativeDpiRect));
                    int width = Math.Max(1, suggested.Right - suggested.Left);
                    int height = Math.Max(1, suggested.Bottom - suggested.Top);
                    moved = SetWindowPos(Handle, IntPtr.Zero, suggested.Left, suggested.Top, width, height, 0x0004u | 0x0010u | 0x0200u);
                }
                InvalidateBase();
                AppLog.Info("界面", "DPI 已更新：" + (oldScale * 96f).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " → " + dpi + "，缩放 " + newScale.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + "x，窗口 " + ClientSize.Width + "×" + ClientSize.Height + (moved ? "" : "（SetWindowPos 未成功，稍后由重绘校正缓存）"));
            }
            catch (Exception ex)
            {
                AppLog.Warn("界面", "处理 DPI 变化时异常：" + AppLog.Describe(ex));
            }
            finally
            {
                _dpiChangeInProgress = false;
            }
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new MainFormAccessibleObject(this);
        }

        private sealed class MainFormAccessibleObject : Control.ControlAccessibleObject
        {
            private readonly MainForm _owner;
            private readonly Dictionary<string, KeyboardFocusChild> _children = new Dictionary<string, KeyboardFocusChild>();

            public MainFormAccessibleObject(MainForm owner) : base(owner)
            {
                _owner = owner;
            }

            public override string Name
            {
                get { return "声路 SoundRoute"; }
                set { }
            }

            public override string Description
            {
                get { return "外放与耳机一键切换。当前输出：" + CurrentDeviceName(_owner) + "。按 Tab 或 Shift+Tab 移动焦点，按 Enter 或空格执行操作。"; }
            }

            public override AccessibleRole Role
            {
                get { return AccessibleRole.Application; }
            }

            public override int GetChildCount()
            {
                return _owner.BuildKeyboardFocusItems().Count;
            }

            public override AccessibleObject GetChild(int index)
            {
                List<KeyboardFocusItem> items = _owner.BuildKeyboardFocusItems();
                if (index < 0 || index >= items.Count) return null;
                return GetOrCreateChild(items[index].Key);
            }

            public override AccessibleObject GetFocused()
            {
                if (!_owner._keyboardNav || string.IsNullOrEmpty(_owner._focusKey)) return null;
                if (FindFocusItem(_owner.BuildKeyboardFocusItems(), _owner._focusKey) == null) return null;
                return GetOrCreateChild(_owner._focusKey);
            }

            private KeyboardFocusChild GetOrCreateChild(string key)
            {
                KeyboardFocusChild child;
                if (!_children.TryGetValue(key, out child))
                {
                    child = new KeyboardFocusChild(_owner, key);
                    _children[key] = child;
                }
                return child;
            }
        }

        private sealed class KeyboardFocusChild : AccessibleObject
        {
            private readonly MainForm _owner;
            private readonly string _key;

            public KeyboardFocusChild(MainForm owner, string key)
            {
                _owner = owner;
                _key = key;
            }

            private KeyboardFocusItem Item()
            {
                return FindFocusItem(_owner.BuildKeyboardFocusItems(), _key);
            }

            public override string Name
            {
                get { KeyboardFocusItem item = Item(); return item != null ? item.Name : "声路控件"; }
            }

            public override string Description
            {
                get { KeyboardFocusItem item = Item(); return item != null ? item.Description : ""; }
            }

            public override AccessibleRole Role
            {
                get { KeyboardFocusItem item = Item(); return item != null ? item.Role : AccessibleRole.None; }
            }

            public override AccessibleStates State
            {
                get
                {
                    KeyboardFocusItem item = Item();
                    if (item == null) return AccessibleStates.Unavailable;
                    AccessibleStates state = AccessibleStates.Focusable | AccessibleStates.Selectable;
                    if (_owner._keyboardNav && _owner._focusKey == _key) state |= AccessibleStates.Focused;
                    if (item.Checked) state |= AccessibleStates.Checked;
                    if (item.Pressed) state |= AccessibleStates.Pressed;
                    if (item.Current) state |= AccessibleStates.Selected;
                    return state;
                }
            }

            public override string DefaultAction
            {
                get
                {
                    KeyboardFocusItem item = Item();
                    if (item == null) return "";
                    return item.IsSlider ? "使用左右方向键调节" : "按下";
                }
            }

            public override void DoDefaultAction()
            {
                KeyboardFocusItem item = Item();
                if (item != null) _owner.ActivateKeyboardItem(item);
            }

            public override void Select(AccessibleSelection flags)
            {
                if ((flags & (AccessibleSelection.TakeFocus | AccessibleSelection.TakeSelection)) != 0)
                    _owner.FocusKeyboardItem(_key);
            }
        }
    }
}
