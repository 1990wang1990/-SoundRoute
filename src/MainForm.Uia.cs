using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Provider;
using System.Windows.Forms;

namespace SoundRoute
{
    // The main surface is owner-drawn rather than a collection of native child
    // controls.  Expose the same semantic controls through an in-process UI
    // Automation provider so Narrator and other UIA clients can inspect and
    // invoke them directly, without changing the visual layout.
    public sealed partial class MainForm
    {
        private SoundRouteUiaRoot _uiaRoot;

        private bool GetFocusBoundsPhysical(string key, out Rectangle bounds)
        {
            bounds = Rectangle.Empty;
            RectangleF r = RectangleF.Empty;
            if (_debugOpen)
            {
                if (key == "debug_copy") r = DebugCopyRect;
                else if (key == "debug_logs") r = DebugLogsRect;
                else if (key == "debug_refresh") r = DebugRefreshRect;
                else if (key == "debug_close") r = DebugCloseRect;
            }
            else if (key == "settings") r = InflateFocusRect(SettingsBtnRect, 2f);
            else if (key == "debug") r = InflateFocusRect(DebugBtnRect, 2f);
            else if (key == "min") r = InflateFocusRect(MinRect, 2f);
            else if (key == "close") r = InflateFocusRect(CloseRect, 2f);
            else if (key == "swap")
            {
                float radius = SwapRadius + 4f;
                r = new RectangleF(SwapCx - radius, SwapCy - radius, radius * 2f, radius * 2f);
            }
            else if (key == "card:speaker" && _roles != null && _roles.Speaker != null && !SameDeviceId(_roles.Speaker.Id, _currentId)) r = InflateFocusRect(CardL, 2.5f);
            else if (key == "card:headphone" && _roles != null && _roles.Headphone != null && !SameDeviceId(_roles.Headphone.Id, _currentId)) r = InflateFocusRect(CardR, 2.5f);
            else if (key == "mute" && _hasVolume)
            {
                float radius = 20.5f;
                r = new RectangleF(MuteRect.X + MuteRect.Width / 2f - radius, MuteRect.Y + MuteRect.Height / 2f - radius, radius * 2f, radius * 2f);
            }
            else if (key == "slider" && _hasVolume) r = new RectangleF(161f, 360f, 424f, 48f);
            else if (key == "filter") r = InflateFocusRect(FilterRect, 2f);
            else
            {
                int index = FocusDeviceIndex(key);
                if (index >= 0)
                {
                    int slot = index - _listScroll;
                    if (slot >= 0 && slot < MaxRows)
                    {
                        RectangleF row = RowRect(slot);
                        if (key.StartsWith("row:", StringComparison.Ordinal)) r = InflateFocusRect(row, 1.5f);
                        else if (key.StartsWith("chipS:", StringComparison.Ordinal)) r = InflateFocusRect(ChipRect(row, AudioChannel.Speaker), 2f);
                        else if (key.StartsWith("chipH:", StringComparison.Ordinal)) r = InflateFocusRect(ChipRect(row, AudioChannel.Headphone), 2f);
                    }
                }
            }
            if (r.IsEmpty) return false;
            Rectangle client = new Rectangle(
                (int)Math.Floor(r.X * _scale), (int)Math.Floor(r.Y * _scale),
                Math.Max(1, (int)Math.Ceiling(r.Width * _scale)), Math.Max(1, (int)Math.Ceiling(r.Height * _scale)));
            bounds = RectangleToScreen(client);
            return true;
        }

        private void FocusFromUia(string key)
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (!Visible) Show();
            Activate();
            FocusKeyboardItem(key);
        }

        private void SetVolumeFromUia(double value)
        {
            if (!_hasVolume || _switching) return;
            if (double.IsNaN(value) || double.IsInfinity(value)) return;
            float percent = (float)Math.Max(0.0, Math.Min(100.0, value));
            float x = TrackX + TrackW * (percent / 100f);
            SetSliderPercentFromX(x, true);
            EndSliderDrag();
        }

        [ComVisible(true)]
        public sealed class SoundRouteUiaRoot : IRawElementProviderFragmentRoot
        {
            private readonly MainForm _owner;
            private readonly Dictionary<string, SoundRouteUiaNode> _nodes = new Dictionary<string, SoundRouteUiaNode>();
            private readonly int _processId = Process.GetCurrentProcess().Id;

            public SoundRouteUiaRoot(MainForm owner)
            {
                _owner = owner;
            }

            public ProviderOptions ProviderOptions { get { return ProviderOptions.ServerSideProvider; } }
            public IRawElementProviderSimple HostRawElementProvider { get { return AutomationInteropProvider.HostProviderFromHandle(_owner.Handle); } }
            public object GetPatternProvider(int patternId) { return null; }
            public IRawElementProviderFragmentRoot FragmentRoot { get { return this; } }
            public IRawElementProviderSimple[] GetEmbeddedFragmentRoots() { return null; }
            public IRawElementProviderFragment Navigate(NavigateDirection direction)
            {
                if (direction == NavigateDirection.FirstChild || direction == NavigateDirection.LastChild)
                {
                    List<KeyboardFocusItem> items = _owner.BuildKeyboardFocusItems();
                    if (items.Count == 0) return null;
                    return GetOrCreateNode(items[direction == NavigateDirection.FirstChild ? 0 : items.Count - 1].Key);
                }
                return null;
            }
            public int[] GetRuntimeId() { return new int[] { _processId, 0x5352, 1 }; }
            public void SetFocus() { _owner.Activate(); }
            public System.Windows.Rect BoundingRectangle
            {
                get
                {
                    Rectangle r = _owner.RectangleToScreen(_owner.ClientRectangle);
                    return new System.Windows.Rect(r.X, r.Y, r.Width, r.Height);
                }
            }

            public object GetPropertyValue(int propertyId)
            {
                if (propertyId == AutomationElementIdentifiers.NameProperty.Id) return "声路 SoundRoute";
                if (propertyId == AutomationElementIdentifiers.ControlTypeProperty.Id) return ControlType.Window.Id;
                if (propertyId == AutomationElementIdentifiers.LocalizedControlTypeProperty.Id) return "窗口";
                if (propertyId == AutomationElementIdentifiers.HelpTextProperty.Id) return "外放与耳机切换工具。使用 Tab 或 Shift+Tab 移动焦点，Enter 或空格激活，方向键调整音量。";
                if (propertyId == AutomationElementIdentifiers.IsEnabledProperty.Id) return _owner.IsHandleCreated;
                if (propertyId == AutomationElementIdentifiers.IsControlElementProperty.Id) return true;
                if (propertyId == AutomationElementIdentifiers.IsContentElementProperty.Id) return true;
                if (propertyId == AutomationElementIdentifiers.IsOffscreenProperty.Id) return !_owner.Visible || _owner.WindowState == FormWindowState.Minimized;
                if (propertyId == AutomationElementIdentifiers.IsKeyboardFocusableProperty.Id) return false;
                if (propertyId == AutomationElementIdentifiers.HasKeyboardFocusProperty.Id) return _owner.ContainsFocus;
                if (propertyId == AutomationElementIdentifiers.ClassNameProperty.Id) return "SoundRoute.MainForm";
                if (propertyId == AutomationElementIdentifiers.FrameworkIdProperty.Id) return "WinForms";
                if (propertyId == AutomationElementIdentifiers.ProcessIdProperty.Id) return _processId;
                if (propertyId == AutomationElementIdentifiers.AutomationIdProperty.Id) return "SoundRoute.Main";
                return null;
            }

            public IRawElementProviderFragment GetFocus()
            {
                if (!_owner._keyboardNav || string.IsNullOrEmpty(_owner._focusKey)) return null;
                if (FindFocusItem(_owner.BuildKeyboardFocusItems(), _owner._focusKey) == null) return null;
                return GetOrCreateNode(_owner._focusKey);
            }

            public IRawElementProviderFragment ElementProviderFromPoint(double x, double y)
            {
                if (!_owner.Visible || _owner.WindowState == FormWindowState.Minimized) return null;
                List<KeyboardFocusItem> items = _owner.BuildKeyboardFocusItems();
                for (int i = 0; i < items.Count; i++)
                {
                    Rectangle bounds;
                    if (_owner.GetFocusBoundsPhysical(items[i].Key, out bounds) && bounds.Contains((int)x, (int)y)) return GetOrCreateNode(items[i].Key);
                }
                return null;
            }

            internal SoundRouteUiaNode GetOrCreateNode(string key)
            {
                SoundRouteUiaNode node;
                if (!_nodes.TryGetValue(key, out node))
                {
                    node = new SoundRouteUiaNode(_owner, this, key, _processId);
                    _nodes[key] = node;
                }
                return node;
            }
        }

        [ComVisible(true)]
        public sealed class SoundRouteUiaNode : IRawElementProviderFragment, IInvokeProvider, IToggleProvider, IRangeValueProvider, ISelectionItemProvider
        {
            private readonly MainForm _owner;
            private readonly SoundRouteUiaRoot _root;
            private readonly string _key;
            private readonly int _processId;

            internal SoundRouteUiaNode(MainForm owner, SoundRouteUiaRoot root, string key, int processId)
            {
                _owner = owner;
                _root = root;
                _key = key;
                _processId = processId;
            }

            private KeyboardFocusItem Item()
            {
                return FindFocusItem(_owner.BuildKeyboardFocusItems(), _key);
            }

            private int[] RuntimeId()
            {
                uint hash = 2166136261u;
                for (int i = 0; i < _key.Length; i++) { hash ^= _key[i]; hash *= 16777619u; }
                return new int[] { _processId, 0x5352, 2, unchecked((int)hash) };
            }

            public ProviderOptions ProviderOptions { get { return ProviderOptions.ServerSideProvider; } }
            public IRawElementProviderSimple HostRawElementProvider { get { return null; } }
            public IRawElementProviderFragmentRoot FragmentRoot { get { return _root; } }
            public IRawElementProviderSimple[] GetEmbeddedFragmentRoots() { return null; }
            public int[] GetRuntimeId() { return RuntimeId(); }
            public void SetFocus() { _owner.FocusFromUia(_key); }

            public object GetPropertyValue(int propertyId)
            {
                KeyboardFocusItem item = Item();
                if (propertyId == AutomationElementIdentifiers.NameProperty.Id) return item != null ? item.Name : "声路控件";
                if (propertyId == AutomationElementIdentifiers.ControlTypeProperty.Id) return item != null ? ControlTypeId(item) : ControlType.Custom.Id;
                if (propertyId == AutomationElementIdentifiers.LocalizedControlTypeProperty.Id) return item != null ? LocalizedType(item) : "控件";
                if (propertyId == AutomationElementIdentifiers.HelpTextProperty.Id) return item != null ? item.Description : "";
                if (propertyId == AutomationElementIdentifiers.AutomationIdProperty.Id) return _key;
                if (propertyId == AutomationElementIdentifiers.IsEnabledProperty.Id) return item != null;
                if (propertyId == AutomationElementIdentifiers.IsOffscreenProperty.Id)
                {
                    Rectangle bounds;
                    return item == null || !_owner.Visible || _owner.WindowState == FormWindowState.Minimized || !_owner.GetFocusBoundsPhysical(_key, out bounds);
                }
                if (propertyId == AutomationElementIdentifiers.IsKeyboardFocusableProperty.Id) return item != null;
                if (propertyId == AutomationElementIdentifiers.HasKeyboardFocusProperty.Id) return item != null && _owner._keyboardNav && _owner._focusKey == _key;
                if (propertyId == AutomationElementIdentifiers.IsControlElementProperty.Id) return true;
                if (propertyId == AutomationElementIdentifiers.IsContentElementProperty.Id) return true;
                if (propertyId == AutomationElementIdentifiers.IsInvokePatternAvailableProperty.Id) return item != null && !item.IsSlider;
                if (propertyId == AutomationElementIdentifiers.IsTogglePatternAvailableProperty.Id) return item != null && item.Role == AccessibleRole.CheckButton;
                if (propertyId == AutomationElementIdentifiers.IsRangeValuePatternAvailableProperty.Id) return item != null && item.IsSlider;
                if (propertyId == AutomationElementIdentifiers.IsSelectionItemPatternAvailableProperty.Id) return item != null && item.Role == AccessibleRole.RadioButton;
                if (propertyId == AutomationElementIdentifiers.ClassNameProperty.Id) return "SoundRoute.Control";
                if (propertyId == AutomationElementIdentifiers.FrameworkIdProperty.Id) return "WinForms";
                if (propertyId == AutomationElementIdentifiers.ProcessIdProperty.Id) return _processId;
                if (propertyId == RangeValuePattern.ValueProperty.Id) return _owner._hasVolume ? _owner._volume * 100.0 : 0.0;
                if (propertyId == RangeValuePattern.MinimumProperty.Id) return 0.0;
                if (propertyId == RangeValuePattern.MaximumProperty.Id) return 100.0;
                if (propertyId == RangeValuePattern.SmallChangeProperty.Id) return 2.0;
                if (propertyId == RangeValuePattern.LargeChangeProperty.Id) return 10.0;
                if (propertyId == RangeValuePattern.IsReadOnlyProperty.Id) return item == null || !_owner._hasVolume || _owner._switching;
                if (propertyId == AutomationElementIdentifiers.BoundingRectangleProperty.Id || propertyId == AutomationElementIdentifiers.ClickablePointProperty.Id)
                {
                    Rectangle bounds;
                    if (item == null || !_owner.GetFocusBoundsPhysical(_key, out bounds)) return propertyId == AutomationElementIdentifiers.BoundingRectangleProperty.Id ? System.Windows.Rect.Empty : (object)null;
                    if (propertyId == AutomationElementIdentifiers.BoundingRectangleProperty.Id) return new System.Windows.Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                    return new System.Windows.Point(bounds.X + bounds.Width / 2.0, bounds.Y + bounds.Height / 2.0);
                }
                return null;
            }

            private static int ControlTypeId(KeyboardFocusItem item)
            {
                if (item.Role == AccessibleRole.CheckButton) return ControlType.CheckBox.Id;
                if (item.Role == AccessibleRole.RadioButton) return ControlType.RadioButton.Id;
                if (item.Role == AccessibleRole.Slider) return ControlType.Slider.Id;
                return ControlType.Button.Id;
            }

            private static string LocalizedType(KeyboardFocusItem item)
            {
                if (item.Role == AccessibleRole.CheckButton) return "复选框";
                if (item.Role == AccessibleRole.RadioButton) return "单选按钮";
                if (item.Role == AccessibleRole.Slider) return "滑块";
                return "按钮";
            }

            public object GetPatternProvider(int patternId)
            {
                KeyboardFocusItem item = Item();
                if (item == null) return null;
                if (patternId == InvokePattern.Pattern.Id && !item.IsSlider) return this;
                if (patternId == TogglePattern.Pattern.Id && item.Role == AccessibleRole.CheckButton) return this;
                if (patternId == RangeValuePattern.Pattern.Id && item.IsSlider) return this;
                if (patternId == SelectionItemPattern.Pattern.Id && item.Role == AccessibleRole.RadioButton) return this;
                return null;
            }

            public IRawElementProviderFragment Navigate(NavigateDirection direction)
            {
                KeyboardFocusItem item = Item();
                if (item == null) return null;
                if (direction == NavigateDirection.Parent) return _root;
                if (direction == NavigateDirection.FirstChild || direction == NavigateDirection.LastChild) return null;
                if (direction == NavigateDirection.NextSibling || direction == NavigateDirection.PreviousSibling)
                {
                    List<KeyboardFocusItem> items = _owner.BuildKeyboardFocusItems();
                    int index = -1;
                    for (int i = 0; i < items.Count; i++) { if (items[i].Key == _key) { index = i; break; } }
                    if (index < 0) return null;
                    index += direction == NavigateDirection.NextSibling ? 1 : -1;
                    return index >= 0 && index < items.Count ? _root.GetOrCreateNode(items[index].Key) : null;
                }
                return null;
            }

            public System.Windows.Rect BoundingRectangle
            {
                get
                {
                    Rectangle bounds;
                    if (Item() == null || !_owner.GetFocusBoundsPhysical(_key, out bounds)) return System.Windows.Rect.Empty;
                    return new System.Windows.Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
                }
            }

            public void Invoke()
            {
                KeyboardFocusItem item = Item();
                if (item != null)
                {
                    if (_owner.InvokeRequired) _owner.BeginInvoke((MethodInvoker)delegate { _owner.ActivateKeyboardItem(item); });
                    else _owner.ActivateKeyboardItem(item);
                }
            }

            public void Toggle() { Invoke(); }
            public System.Windows.Automation.ToggleState ToggleState
            {
                get
                {
                    KeyboardFocusItem item = Item();
                    return item != null && item.Checked ? System.Windows.Automation.ToggleState.On : System.Windows.Automation.ToggleState.Off;
                }
            }

            public double Value { get { return _owner._hasVolume ? _owner._volume * 100.0 : 0.0; } }
            public double Minimum { get { return 0.0; } }
            public double Maximum { get { return 100.0; } }
            public double SmallChange { get { return 2.0; } }
            public double LargeChange { get { return 10.0; } }
            public bool IsReadOnly { get { return Item() == null || !_owner._hasVolume || _owner._switching; } }
            public void SetValue(double newValue)
            {
                if (IsReadOnly) return;
                if (_owner.InvokeRequired) _owner.BeginInvoke((MethodInvoker)delegate { _owner.SetVolumeFromUia(newValue); });
                else _owner.SetVolumeFromUia(newValue);
            }

            public bool IsSelected { get { KeyboardFocusItem item = Item(); return item != null && item.Checked; } }
            public IRawElementProviderSimple SelectionContainer { get { return _root; } }
            public void Select() { Invoke(); }
            public void AddToSelection() { Select(); }
            public void RemoveFromSelection() { }
        }
    }
}
