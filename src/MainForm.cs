using System;
using System.Collections.Generic;
using System.Text;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Automation.Provider;

namespace SoundRoute
{
    public sealed partial class MainForm : Form
    {
        // All layout below is expressed in logical pixels at 96 DPI.
        private const float UiW = 960f;
        private const float UiH = 680f;

        private static readonly RectangleF CloseRect = new RectangleF(880f, 22f, 40f, 40f);
        private static readonly RectangleF MinRect = new RectangleF(832f, 22f, 40f, 40f);
        private static readonly RectangleF SettingsBtnRect = new RectangleF(784f, 22f, 40f, 40f);
        private static readonly RectangleF DebugBtnRect = new RectangleF(736f, 22f, 40f, 40f);

        private static readonly RectangleF CardL = new RectangleF(40f, 140f, 392f, 208f);
        private static readonly RectangleF CardR = new RectangleF(528f, 140f, 392f, 208f);

        private const float SwapCx = 480f;
        private const float SwapCy = 240f;
        private const float SwapRadius = 36f;
        private static readonly RectangleF SwapHit = new RectangleF(437f, 197f, 86f, 86f);
        private static readonly RectangleF SwapLabelRect = new RectangleF(410f, 284f, 140f, 24f);
        private static readonly RectangleF HotkeyRect = new RectangleF(432f, 312f, 96f, 26f);

        private static readonly RectangleF VolumeRect = new RectangleF(40f, 358f, 880f, 52f);
        private static readonly RectangleF MuteRect = new RectangleF(50f, 366f, 36f, 36f);
        private static readonly RectangleF SliderHit = new RectangleF(164f, 362f, 416f, 44f);
        private const float TrackX = 174f;
        private const float TrackW = 396f;
        private const float TrackY = 381.5f;
        private const float StripCenterY = 384f;

        private const int MeterBarCount = 27;
        private const float MeterStartX = 652f;
        private const float MeterStep = 9.2f;
        private const float MeterBarW = 3.6f;
        private const float MeterHalfHeight = 15f;

        private static readonly RectangleF FilterRect = new RectangleF(752f, 416f, 168f, 28f);
        private const float ListTop = 452f;
        private const float RowH = 46f;
        private const int MaxRows = 4;
        private static readonly RectangleF FooterRect = new RectangleF(48f, 656f, 740f, 18f);

        private static readonly RectangleF SettingsPanel = new RectangleF(230f, 34f, 500f, 620f);
        private static readonly RectangleF SettingsCloseRect = new RectangleF(SettingsPanel.Right - 48f, SettingsPanel.Y + 14f, 36f, 36f);
        private static readonly RectangleF SettingsHotkeyBar = new RectangleF(SettingsPanel.X + 28f, SettingsPanel.Y + 488f, 444f, 36f);
        private static readonly RectangleF SettingsSoundRect = new RectangleF(SettingsPanel.X + 28f, SettingsPanel.Y + 542f, 216f, 38f);
        private static readonly RectangleF SettingsDoneRect = new RectangleF(SettingsPanel.X + 256f, SettingsPanel.Y + 542f, 216f, 38f);
        private static readonly RectangleF[] SettingRows = new RectangleF[]
        {
            new RectangleF(SettingsPanel.X + 28f, SettingsPanel.Y + 94f, 444f, 52f),
            new RectangleF(SettingsPanel.X + 28f, SettingsPanel.Y + 148f, 444f, 52f),
            new RectangleF(SettingsPanel.X + 28f, SettingsPanel.Y + 202f, 444f, 52f),
            new RectangleF(SettingsPanel.X + 28f, SettingsPanel.Y + 256f, 444f, 52f),
            new RectangleF(SettingsPanel.X + 28f, SettingsPanel.Y + 310f, 444f, 52f),
            new RectangleF(SettingsPanel.X + 28f, SettingsPanel.Y + 364f, 444f, 52f),
            new RectangleF(SettingsPanel.X + 28f, SettingsPanel.Y + 418f, 444f, 52f)
        };

        private const int HotkeyId = 0x5352;

        private readonly bool _startMinimized;
        private readonly EventWaitHandle _showEvent;
        private bool _allowVisible;
        private Thread _showThread;
        private ManualResetEvent _stopThread;
        private bool _cleanedUp;

        private readonly AudioService _audio = new AudioService();
        private AppSettings _settings;
        private readonly FontCache _fonts = new FontCache();
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        private float _scale = 1f;
        private readonly List<AudioDevice> _devices = new List<AudioDevice>();
        private readonly List<AudioDevice> _visible = new List<AudioDevice>();
        private RoleState _roles = new RoleState();
        private AudioDevice _current;
        private string _currentId = "";
        private AudioChannel _lastRole = AudioChannel.Other;

        private readonly float[] _bars = new float[MeterBarCount];
        private float _peakSmooth;
        private float _meterPhase;
        private float _volume;
        private bool _muted;
        private bool _hasVolume;
        private bool _draggingSlider;
        private float _dragPercent;
        private bool _hasPendingVolume;
        private float _pendingVolume;
        private long _lastVolumeWriteMs;
        private const int VolumeWriteIntervalMs = 36;

        private bool _showAll;
        private int _listScroll;
        private bool _settingsOpen;
        private string _hover = "";
        private bool _switching;
        private long _spinStartMs;
        private long _spinUntilMs;
        private bool _wasSpinning;

        private string _toastText = "";
        private bool _toastOk = true;
        private long _toastUntilMs;
        private bool _toastDrawn;

        private bool _hotkeyOk;
        private bool _capturingHotkey;
        private bool _trayHintShown;
        private bool _reallyExit;

        private System.Windows.Forms.Timer _refreshTimer;
        private System.Windows.Forms.Timer _tickTimer;
        private System.Windows.Forms.Timer _deviceDebounceTimer;
        private IntPtr _notifyHwnd = IntPtr.Zero;
        private string _lastInventorySignature = "";
        private int _volumeReadFailures;
        private string _lastRefreshError = "";
        private bool _volumeWriteWarned;

        private NotifyIcon _tray;
        private Icon _trayIcon;
        private Icon _formIcon;
        private ContextMenuStrip _menu;
        private Font _menuFont;
        private ToolStripMenuItem _miShow;
        private ToolStripMenuItem _miSpeaker;
        private ToolStripMenuItem _miHeadphone;
        private ToolStripMenuItem _miFavorites;
        private ToolStripMenuItem _miScenes;
        private ToolStripMenuItem _miSettingsCenter;
        private ToolStripMenuItem _miAuto;
        private ToolStripMenuItem _miUpdate;
        private ToolStripMenuItem _miExit;

        private readonly PointF[] _stars = new PointF[48];
        private readonly float[] _starSizes = new float[48];

        public MainForm(bool startMinimized, EventWaitHandle showEvent)
        {
            _startMinimized = startMinimized;
            _showEvent = showEvent;
            _settings = SettingsStore.Load();
            _settings.AutoStart = AutoRun.IsEnabled();
            AppLog.Verbose = _settings.DebugMode;
            _debugOpen = _settings.DebugMode;
            _audio.NotificationsAvailable += OnAudioNotificationsAvailable;
            if (_settings.AutoStart)
            {
                // Keep a relocated executable's auto-run entry fresh.
                string ignored;
                AutoRun.SetEnabled(true, _settings.StartMinimized, out ignored);
            }

            Random rnd = new Random(20261224);
            for (int i = 0; i < _stars.Length; i++)
            {
                _stars[i] = new PointF(18f + (float)rnd.NextDouble() * 924f, 8f + (float)rnd.NextDouble() * 660f);
                _starSizes[i] = 0.7f + (float)rnd.NextDouble() * 1.0f;
            }

            InitializeWindow();
            InitializeTray();
            InitializeTimers();
            RefreshSnapshot(true);
            InitializeDebugTelemetry();
            InitializeUpdates();
        }

        private void InitializeWindow()
        {
            AutoScaleMode = AutoScaleMode.None;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = true;
            Text = "声路 · SoundRoute";
            AccessibleName = "声路 SoundRoute 主窗口";
            AccessibleDescription = "外放与耳机一键切换。按 Tab 或 Shift+Tab 移动焦点，按 Enter 或空格执行操作。";
            AccessibleRole = AccessibleRole.Application;
            BackColor = Palette.BgBottom;
            KeyPreview = true;
            DoubleBuffered = true;
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                {
                    _scale = g.DpiX / 96f;
                }
            }
            catch { _scale = 1f; }
            if (_scale < 1f) _scale = 1f;
            if (_scale > 3f) _scale = 3f;

            _formIcon = LoadAppIcon();
            if (_formIcon != null) Icon = _formIcon;

            ClientSize = new Size((int)Math.Round(UiW * _scale), (int)Math.Round(UiH * _scale));
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int x = area.Left + (area.Width - Width) / 2;
            int y = area.Top + (area.Height - Height) / 2;
            if (y < area.Top) y = area.Top;
            Location = new Point(x, y);
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("SoundRoute.app.ico"))
                {
                    if (s != null) return new Icon(s);
                }
            }
            catch { }
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { return null; }
        }

        private void InitializeTimers()
        {
            _refreshTimer = new System.Windows.Forms.Timer();
            _refreshTimer.Interval = 4000;
            _refreshTimer.Tick += delegate
            {
                if (!Visible || _settingsOpen || _debugOpen || _switching) return;
                RefreshSnapshot(false, "safety-refresh");
            };

            _deviceDebounceTimer = new System.Windows.Forms.Timer();
            _deviceDebounceTimer.Interval = 160;
            _deviceDebounceTimer.Tick += delegate
            {
                _deviceDebounceTimer.Stop();
                int pendingRequests = _pendingDebouncedRequestCount;
                _pendingDebouncedRequestCount = 0;
                if (_cleanedUp) return;
                if (_movingWindow)
                {
                    _refreshSkippedCount += Math.Max(1, pendingRequests);
                    AppLog.Debug("热插拔", "窗口移动期间跳过一次已去抖的热插拔刷新。");
                    return;
                }
                _debouncedRefreshExecutedCount++;
                RefreshSnapshot(false, "hotplug-debounced");
            };

            _tickTimer = new System.Windows.Forms.Timer();
            _tickTimer.Interval = 45;
            _tickTimer.Tick += OnTick;
            _refreshTimer.Start();
            _tickTimer.Start();
        }

        private void InitializeTray()
        {
            _menuFont = new Font("Microsoft YaHei UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
            _menu = new ContextMenuStrip();
            _menu.Font = _menuFont;
            _menu.BackColor = Color.FromArgb(15, 24, 43);
            _menu.ForeColor = Palette.TextPrimary;
            _menu.Renderer = new DarkMenuRenderer();
            _menu.ShowImageMargin = false;
            _menu.ShowCheckMargin = true;
            _menu.Padding = new Padding(0, 4, 0, 4);

            _miShow = new ToolStripMenuItem("打开声路");
            _miShow.Font = new Font(_menuFont, FontStyle.Bold);
            _miShow.Padding = new Padding(0, 3, 0, 3);
            _miShow.Click += delegate { ShowFromTray(); };
            _miSpeaker = new ToolStripMenuItem("切换到外放扬声器");
            _miSpeaker.Click += delegate { SwitchToDevice(_roles.Speaker, AudioChannel.Speaker); };
            _miHeadphone = new ToolStripMenuItem("切换到耳机");
            _miHeadphone.Click += delegate { SwitchToDevice(_roles.Headphone, AudioChannel.Headphone); };
            _miFavorites = new ToolStripMenuItem("常用输出");
            _miScenes = new ToolStripMenuItem("场景预设");
            _miSettingsCenter = new ToolStripMenuItem("设置中心…");
            _miSettingsCenter.Click += delegate { ShowSettingsCenter(); };
            _miAuto = new ToolStripMenuItem("开机自动启动");
            _miAuto.Click += delegate { ToggleAutoStartFromTray(); };
            _miUpdate = new ToolStripMenuItem("检查更新");
            _miUpdate.Click += delegate { HandleUpdateMenuClick(); };
            _miExit = new ToolStripMenuItem("退出声路");
            _miExit.Click += delegate { ExitApplication(); };

            _menu.Items.Add(_miShow);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miSpeaker);
            _menu.Items.Add(_miHeadphone);
            _menu.Items.Add(_miFavorites);
            _menu.Items.Add(_miScenes);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miSettingsCenter);
            _menu.Items.Add(new ToolStripSeparator());
            _menu.Items.Add(_miAuto);
            _menu.Items.Add(_miUpdate);
            _menu.Items.Add(_miExit);

            _menu.Opening += delegate
            {
                bool onSpeaker = _current != null && _roles.Speaker != null && _current.Id == _roles.Speaker.Id;
                bool onHeadphone = _current != null && _roles.Headphone != null && _current.Id == _roles.Headphone.Id;
                _miSpeaker.Enabled = _roles.Speaker != null && !onSpeaker;
                _miHeadphone.Enabled = _roles.Headphone != null && !onHeadphone;
                PopulateCommandMenus();
                _miAuto.Checked = _settings.AutoStart && AutoRun.IsEnabled();
                RefreshUpdatePresentation();
            };

            _trayIcon = LoadAppIcon();
            _tray = new NotifyIcon();
            _tray.Icon = _trayIcon ?? SystemIcons.Application;
            _tray.Text = "声路 · 一键切换外放与耳机";
            _tray.ContextMenuStrip = _menu;
            _tray.DoubleClick += delegate { ShowFromTray(); };
            _tray.BalloonTipClicked += delegate { ShowFromTray(); };
            _tray.Visible = true;
        }

        protected override void SetVisibleCore(bool value)
        {
            if (!_allowVisible)
            {
                if (!IsHandleCreated) CreateHandle();
                if (!_startMinimized)
                {
                    _allowVisible = true;
                }
                else
                {
                    base.SetVisibleCore(false);
                    return;
                }
            }
            base.SetVisibleCore(value);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= NativeMethods.CS_DROPSHADOW;
                cp.Style |= NativeMethods.WS_MINIMIZEBOX | NativeMethods.WS_SYSMENU;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                NativeMethods.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
                int corner = 2;
                if (NativeMethods.DwmSetWindowAttribute(Handle, 33, ref corner, 4) != 0)
                {
                    int oldCorner = 2;
                    NativeMethods.DwmSetWindowAttribute(Handle, 33, ref oldCorner, 4);
                }
            }
            catch { }

            try
            {
                RegisterAllHotkeys();
            }
            catch (Exception ex)
            {
                _hotkeyOk = false;
                AppLog.Error("快捷键", "注册全局快捷键异常：" + AppLog.Describe(ex));
            }

            _notifyHwnd = Handle;
            _audio.StartNotifications();

            StartShowListener();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _notifyHwnd = IntPtr.Zero;
            UnregisterAllHotkeys();
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x003D && m.LParam.ToInt64() == -25) // WM_GETOBJECT, UiaRootObjectId
            {
                try
                {
                    if (_uiaRoot == null) _uiaRoot = new SoundRouteUiaRoot(this);
                    m.Result = AutomationInteropProvider.ReturnRawElementProvider(m.HWnd, m.WParam, m.LParam, _uiaRoot);
                    return;
                }
                catch (Exception ex)
                {
                    AppLog.Debug("读屏", "UIA 根提供程序不可用：" + AppLog.Describe(ex));
                }
            }
            if (m.Msg == 0x02E0) // WM_DPICHANGED
            {
                HandleDpiChangedMessage(ref m);
            }
            // Windows runs a modal move loop while a caption is dragged. Stop the
            // audio polling / device refresh timers for that short period so COM
            // calls can never steal a frame from the window movement, then refresh
            // the retained frame as soon as the drag ends.
            if (m.Msg == 0x0231) // WM_ENTERSIZEMOVE
            {
                _movingWindow = true;
                SuspendLiveTimers();
            }
            else if (m.Msg == 0x0232) // WM_EXITSIZEMOVE
            {
                _movingWindow = false;
                ResumeLiveTimers();
                InvalidateDynamicAll();
            }
            if (m.Msg == NativeMethods.WM_AUDIO_NOTIFY)
            {
                DrainAudioNotifications();
                return;
            }
            if (m.Msg == NativeMethods.WM_DEVICECHANGE)
            {
                _windowsDeviceMessageCount++;
                ScheduleDeviceRefresh("Windows 设备事件");
            }
            if (m.Msg == NativeMethods.WM_HOTKEY)
            {
                if (!_capturingHotkey && HandleRegisteredHotkey(m.WParam.ToInt32())) return;
            }
            base.WndProc(ref m);
        }

        private void SuspendLiveTimers()
        {
            if (_tickTimer != null) { try { _tickTimer.Stop(); } catch { } }
            if (_refreshTimer != null) { try { _refreshTimer.Stop(); } catch { } }
        }

        private void ResumeLiveTimers()
        {
            if (_cleanedUp) return;
            if (_tickTimer != null) { try { _tickTimer.Start(); } catch { } }
            if (_refreshTimer != null) { try { _refreshTimer.Start(); } catch { } }
        }

        private void StartShowListener()
        {
            if (_showThread != null || _showEvent == null) return;
            _stopThread = new ManualResetEvent(false);
            _showThread = new Thread(ShowListenerLoop);
            _showThread.IsBackground = true;
            _showThread.Name = "SoundRoute.ShowListener";
            _showThread.Start();
        }

        private void ShowListenerLoop()
        {
            WaitHandle[] handles = new WaitHandle[] { _showEvent, _stopThread };
            while (true)
            {
                int idx;
                try { idx = WaitHandle.WaitAny(handles); }
                catch { break; }
                if (idx == 1) break;
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                    {
                        BeginInvoke(new MethodInvoker(delegate
                        {
                            try { ShowFromTray(); } catch { }
                        }));
                    }
                }
                catch { }
            }
        }

        private void ShowFromTray()
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new MethodInvoker(ShowFromTray)); } catch { }
                return;
            }
            _allowVisible = true;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (_tickTimer != null) _tickTimer.Start();
            RefreshSnapshot(false, "show-from-tray");
            Activate();
            BringToFront();
            try { AudioNative.SetForegroundWindow(Handle); } catch { }
            InvalidateBase();
        }

        private void HideToTray()
        {
            Hide();
            if (_tickTimer != null) { try { _tickTimer.Stop(); } catch { } }
            AppLog.Debug("窗口", "主窗口隐藏到托盘；停止动画定时器，保留设备通知。");
            if (!_trayHintShown && _settings.ShowNotifications && _tray != null)
            {
                _trayHintShown = true;
                ShowBalloon("声路正在后台运行", "按 " + HotkeyDisplay() + " 可随时切换外放与耳机；右键托盘图标可退出。", 2600);
            }
        }

        private void ExitApplication()
        {
            _reallyExit = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_reallyExit && e.CloseReason == CloseReason.UserClosing && _settings.CloseToTray)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            Cleanup();
            base.OnFormClosing(e);
        }

        private void Cleanup()
        {
            if (_cleanedUp) return;
            _cleanedUp = true;
            if (_refreshTimer != null) { try { _refreshTimer.Stop(); _refreshTimer.Dispose(); } catch { } }
            if (_tickTimer != null) { try { _tickTimer.Stop(); _tickTimer.Dispose(); } catch { } }
            if (_deviceDebounceTimer != null) { try { _deviceDebounceTimer.Stop(); _deviceDebounceTimer.Dispose(); } catch { } }
            if (_updateTimer != null) { try { _updateTimer.Stop(); _updateTimer.Dispose(); } catch { } }
            try { _audio.NotificationsAvailable -= OnAudioNotificationsAvailable; } catch { }
            try { _audio.Dispose(); } catch (Exception ex) { AppLog.Warn("音频", "释放音频资源时异常：" + AppLog.Describe(ex)); }
            try { if (_debugProcess != null) _debugProcess.Dispose(); _debugProcess = null; } catch { }
            DisposeOsd();
            UnregisterAllHotkeys();
            if (_stopThread != null)
            {
                try { _stopThread.Set(); } catch { }
            }
            if (_tray != null)
            {
                try { _tray.Visible = false; _tray.Dispose(); } catch { }
                _tray = null;
            }
            if (_menu != null) { try { _menu.Dispose(); } catch { } _menu = null; }
            if (_menuFont != null) { try { _menuFont.Dispose(); } catch { } _menuFont = null; }
            if (_formIcon != null) { try { _formIcon.Dispose(); } catch { } _formIcon = null; }
            if (_trayIcon != null) { try { _trayIcon.Dispose(); } catch { } _trayIcon = null; }
            ReleaseRenderCaches();
            try { _fonts.Dispose(); } catch { }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (_capturingHotkey)
            {
                HandleHotkeyCapture(e);
                return;
            }
            if (e.KeyCode == Keys.Escape && _debugOpen)
            {
                CloseDebug();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.Escape && _settingsOpen)
            {
                CloseSettings();
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            if (!_capturingHotkey && !_settingsOpen)
            {
                if (e.Modifiers == Keys.None && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space))
                {
                    AppLog.Info("键盘", "按键 " + e.KeyCode + "，当前焦点=" + (_focusKey ?? ""));
                    if (ActivateFocusedKeyboardItem())
                    {
                        e.Handled = true;
                        e.SuppressKeyPress = true;
                        return;
                    }
                }
                if (HandleFocusedSliderKey(e))
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    return;
                }
            }
            base.OnKeyDown(e);
        }

        // ---------------------------------------------------------------------
        // Device state
        // ---------------------------------------------------------------------

        private struct RefreshSnapshotResult
        {
            public bool EnumerationOk;
            public bool DefaultReadOk;
            public int DeviceCount;
            public bool FullySucceeded { get { return EnumerationOk && DefaultReadOk; } }
        }

        private RefreshSnapshotResult RefreshSnapshot(bool initial, string reason = "")
        {
            Stopwatch watch = Stopwatch.StartNew();
            string oldCurrent = _currentId;
            string oldSpeaker = _roles.Speaker != null ? _roles.Speaker.Id : "";
            string oldHeadphone = _roles.Headphone != null ? _roles.Headphone.Id : "";
            Dictionary<string, string> previousNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _devices.Count; i++) previousNames[_devices[i].Id] = _devices[i].Name ?? "";

            Exception deviceError = null;
            List<AudioDevice> newest = null;
            try { newest = _audio.GetDevices(); }
            catch (Exception ex) { deviceError = ex; newest = new List<AudioDevice>(); }
            _devices.Clear();
            if (newest != null) _devices.AddRange(newest);

            _currentId = "";
            bool defaultReadOk = true;
            try { string tmp = _audio.GetDefaultDeviceId(); if (!string.IsNullOrEmpty(tmp)) _currentId = tmp; }
            catch (Exception ex) { defaultReadOk = false; AppLog.Warn("刷新", "读取默认播放设备失败：" + AppLog.Describe(ex)); }
            _current = null;
            for (int i = 0; i < _devices.Count; i++)
            {
                if (_devices[i].Id == _currentId) { _current = _devices[i]; break; }
            }

            _roles = RoleResolver.Resolve(_devices, _current, _settings);
            AudioChannel curRole = RoleResolver.ChannelOf(_current, _roles);
            if (curRole == AudioChannel.Speaker || curRole == AudioChannel.Headphone) _lastRole = curRole;
            _audio.SyncRenderEndpoint(_currentId);

            RebuildVisible();
            if (!_draggingSlider) RefreshVolumeState();

            string newSpeaker = _roles.Speaker != null ? _roles.Speaker.Id : "";
            string newHeadphone = _roles.Headphone != null ? _roles.Headphone.Id : "";
            string inventory = InventorySignature(_devices);
            bool inventoryChanged = initial || !string.Equals(inventory, _lastInventorySignature, StringComparison.Ordinal);
            bool defaultChanged = !initial && !string.Equals(oldCurrent, _currentId, StringComparison.OrdinalIgnoreCase);
            bool rolesChanged = !initial && (oldSpeaker != newSpeaker || oldHeadphone != newHeadphone);

            if (deviceError != null)
            {
                string detail = AppLog.Describe(deviceError);
                if (!string.Equals(_lastRefreshError, detail, StringComparison.Ordinal))
                    AppLog.Error("刷新", "枚举播放设备失败：" + detail);
                _lastRefreshError = detail;
            }
            else if (_lastRefreshError.Length > 0)
            {
                AppLog.Info("刷新", "播放设备枚举已恢复。");
                _lastRefreshError = "";
            }

            if (inventoryChanged && deviceError == null)
            {
                if (initial)
                {
                    AppLog.Info("刷新", "初始快照 | 播放设备 " + _devices.Count + " 台 | 当前：" + (_current != null ? _current.Name : "无可用的默认输出"));
                    for (int i = 0; i < _devices.Count; i++)
                    {
                        AudioDevice d = _devices[i];
                        AppLog.Debug("设备", "#" + (i + 1) + " " + d.Name + " | 接口：" + d.InterfaceName + " | 角色：" + RoleResolver.ChannelOf(d, _roles) + " | 虚拟：" + (d.IsVirtual ? "是" : "否") + " | " + d.Id);
                    }
                }
                else
                {
                    List<string> added = new List<string>();
                    List<string> removed = new List<string>();
                    for (int i = 0; i < _devices.Count; i++) if (!previousNames.ContainsKey(_devices[i].Id)) added.Add(_devices[i].Name);
                    foreach (KeyValuePair<string, string> pair in previousNames)
                    {
                        bool stillThere = false;
                        for (int i = 0; i < _devices.Count; i++) if (string.Equals(_devices[i].Id, pair.Key, StringComparison.OrdinalIgnoreCase)) { stillThere = true; break; }
                        if (!stillThere) removed.Add(pair.Value);
                    }
                    string change = added.Count == 0 && removed.Count == 0 ? "设备属性/名称更新" : "新增 " + added.Count + " 台，移除 " + removed.Count + " 台";
                    AppLog.Info("热插拔", "设备列表变更（" + reason + "）| " + change + " | 现在 " + _devices.Count + " 台"
                        + (added.Count > 0 ? " | 新增：" + string.Join("；", added) : "")
                        + (removed.Count > 0 ? " | 移除：" + string.Join("；", removed) : ""));
                }
                _lastInventorySignature = inventory;
            }
            if (defaultChanged)
            {
                string before = previousNames.ContainsKey(oldCurrent) ? previousNames[oldCurrent] : (oldCurrent.Length > 0 ? oldCurrent : "无");
                string after = _current != null ? _current.Name : (_currentId.Length > 0 ? _currentId : "无");
                AppLog.Info("默认设备", "默认输出变化（" + reason + "）：" + before + " → " + after);
            }
            if (rolesChanged)
            {
                AppLog.Info("角色", "角色绑定变化：" + (oldSpeaker == newSpeaker ? "外放未变" : "外放已更新") + "，" + (oldHeadphone == newHeadphone ? "耳机未变" : "耳机已更新")
                    + " | 外放=" + (_roles.Speaker != null ? _roles.Speaker.Name : "未设置") + " | 耳机=" + (_roles.Headphone != null ? _roles.Headphone.Name : "未设置"));
            }
            if (initial)
                AppLog.Info("刷新", "角色：" + (oldRoleName(false) ?? "未设置") + " / " + (oldRoleName(true) ?? "未设置") + " | 快照耗时 " + watch.Elapsed.TotalMilliseconds.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms");

            if (!initial && (inventoryChanged || defaultChanged || rolesChanged))
            {
                // Device list changes can invalidate a hover target or scroll position.
                _hover = "";
            }
            if (initial || inventoryChanged || defaultChanged || rolesChanged) InvalidateBase();
            RecordRefresh(watch.Elapsed.TotalMilliseconds);
            RefreshSnapshotResult result = new RefreshSnapshotResult();
            result.EnumerationOk = deviceError == null;
            result.DefaultReadOk = defaultReadOk;
            result.DeviceCount = _devices.Count;
            return result;
        }

        private string oldRoleName(bool headphone)
        {
            AudioDevice d = headphone ? _roles.Headphone : _roles.Speaker;
            return d != null ? d.Name : null;
        }

        private static string InventorySignature(List<AudioDevice> devices)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < devices.Count; i++)
            {
                AudioDevice d = devices[i];
                sb.Append(d.Id).Append('\u001f').Append(d.StableId).Append('\u001f').Append(d.Name).Append('\u001f').Append(d.InterfaceName).Append('\u001f')
                  .Append(d.IsVirtual ? '1' : '0').Append('\u001e');
            }
            return sb.ToString();
        }

        private void RefreshVolumeState()
        {
            float v;
            bool m;
            bool wasAvailable = _hasVolume;
            if (_audio.TryGetVolume(out v, out m))
            {
                if (wasAvailable == false && _volumeReadFailures > 0)
                    AppLog.Info("音量", "当前输出的音量读取已恢复。");
                _volumeReadFailures = 0;
                if (v < 0f) v = 0f;
                if (v > 1f) v = 1f;
                _volume = v;
                _muted = m;
                _hasVolume = true;
            }
            else
            {
                _volumeReadFailures++;
                if (_volumeReadFailures == 1) AppLog.Warn("音量", "无法读取当前输出的音量/静音状态，音量控件暂不可用。");
                _hasVolume = false;
            }
        }

        private int VisibleRank(AudioDevice d)
        {
            if (_roles.Speaker != null && d.Id == _roles.Speaker.Id) return 0;
            if (_roles.Headphone != null && d.Id == _roles.Headphone.Id) return 1;
            if (_current != null && d.Id == _current.Id) return 2;
            return d.IsVirtual ? 4 : 3;
        }

        private void RebuildVisible()
        {
            _visible.Clear();
            for (int i = 0; i < _devices.Count; i++)
            {
                AudioDevice d = _devices[i];
                if (_showAll || !d.IsVirtual || VisibleRank(d) <= 2) _visible.Add(d);
            }
            _visible.Sort(delegate(AudioDevice a, AudioDevice b)
            {
                int ra = VisibleRank(a);
                int rb = VisibleRank(b);
                if (ra != rb) return ra.CompareTo(rb);
                if (a.IsVirtual != b.IsVirtual) return a.IsVirtual ? 1 : -1;
                int c = string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                if (c != 0) return c;
                return string.Compare(a.Id, b.Id, StringComparison.Ordinal);
            });
            int maxScroll = Math.Max(0, _visible.Count - MaxRows);
            if (_listScroll > maxScroll) _listScroll = maxScroll;
            if (_listScroll < 0) _listScroll = 0;
        }

        private static string ShortLabel(AudioDevice d)
        {
            if (d == null) return "";
            if (!string.IsNullOrEmpty(d.ShortName)) return d.ShortName;
            string n = d.Name ?? "";
            int p = n.IndexOf(" (", StringComparison.Ordinal);
            if (p > 0) n = n.Substring(0, p);
            return n;
        }

        private string HotkeyDisplay()
        {
            uint m = _settings.HotkeyModifiers & 0x7u;
            StringBuilder sb = new StringBuilder();
            if ((m & NativeMethods.MOD_CONTROL) != 0) sb.Append("Ctrl + ");
            if ((m & NativeMethods.MOD_ALT) != 0) sb.Append("Alt + ");
            if ((m & NativeMethods.MOD_SHIFT) != 0) sb.Append("Shift + ");
            int key = _settings.HotkeyKey;
            if (key >= (int)Keys.D1 && key <= (int)Keys.D9) sb.Append((char)('1' + key - (int)Keys.D1));
            else if (key == (int)Keys.D0) sb.Append('0');
            else sb.Append(((Keys)key).ToString());
            return sb.ToString();
        }

        private bool RegisterConfiguredHotkey()
        {
            uint mods = (_settings.HotkeyModifiers & 0x7u) | NativeMethods.MOD_NOREPEAT;
            return NativeMethods.RegisterHotKey(Handle, HotkeyId, mods, unchecked((uint)_settings.HotkeyKey));
        }

        private bool TryRegisterHotkey(uint mods, int key)
        {
            if (_hotkeyOk)
            {
                try { NativeMethods.UnregisterHotKey(Handle, HotkeyId); } catch { }
                _hotkeyOk = false;
            }
            bool ok = NativeMethods.RegisterHotKey(Handle, HotkeyId, (mods & 0x7u) | NativeMethods.MOD_NOREPEAT, unchecked((uint)key));
            _hotkeyOk = ok;
            return ok;
        }

        private void HandleHotkeyCapture(KeyEventArgs e)
        {
            e.Handled = true;
            e.SuppressKeyPress = true;
            Keys key = e.KeyCode;
            if (key == Keys.Escape)
            {
                _capturingHotkey = false;
                AppLog.Debug("快捷键", "取消自定义，保留 " + HotkeyDisplay());
                InvalidateDynamicAll();
                return;
            }
            if (key == Keys.ControlKey || key == Keys.LControlKey || key == Keys.RControlKey || key == Keys.ShiftKey || key == Keys.LShiftKey
                || key == Keys.RShiftKey || key == Keys.Menu || key == Keys.LMenu || key == Keys.RMenu || key == Keys.LWin || key == Keys.RWin)
                return;
            uint mods = 0;
            if ((e.Modifiers & Keys.Control) != 0) mods |= NativeMethods.MOD_CONTROL;
            if ((e.Modifiers & Keys.Alt) != 0) mods |= NativeMethods.MOD_ALT;
            if ((e.Modifiers & Keys.Shift) != 0) mods |= NativeMethods.MOD_SHIFT;
            if ((mods & (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT)) == 0)
            {
                AppLog.Warn("快捷键", "用户尝试绑定 " + key + "，但缺少 Ctrl 或 Alt 修饰键。");
                ShowToast(false, "请同时按住 Ctrl 或 Alt，再按一个主键。");
                InvalidateDynamicAll();
                return;
            }
            uint oldMods = _settings.HotkeyModifiers;
            int oldKey = _settings.HotkeyKey;
            if (!TryRegisterHotkey(mods, (int)key))
            {
                bool restored = false;
                try { restored = TryRegisterHotkey(oldMods, oldKey); } catch { }
                AppLog.Warn("快捷键", "注册 " + HotkeyDisplayFor(mods, (int)key) + " 失败（可能被其他程序占用），恢复原快捷键 " + HotkeyDisplay() + (restored ? " 成功。" : " 也失败。"));
                ShowToast(false, "该快捷键已被占用或系统不允许，已保留原快捷键。");
                InvalidateDynamicAll();
                return;
            }
            _settings.HotkeyModifiers = mods;
            _settings.HotkeyKey = (int)key;
            _capturingHotkey = false;
            bool saved = SettingsStore.Save(_settings);
            AppLog.Info("快捷键", "已绑定 " + HotkeyDisplayFor(mods, (int)key) + "，原为 " + HotkeyDisplayFor(oldMods, oldKey) + "；保存设置=" + (saved ? "成功" : "失败"));
            ShowToast(saved, saved ? "快捷键已更新为 " + HotkeyDisplay() : "快捷键已临时更新，但设置未能保存。");
            InvalidateDynamicAll();
        }

        internal static string HotkeyDisplayFor(uint m, int key)
        {
            m &= 0x7u;
            StringBuilder sb = new StringBuilder();
            if ((m & NativeMethods.MOD_CONTROL) != 0) sb.Append("Ctrl + ");
            if ((m & NativeMethods.MOD_ALT) != 0) sb.Append("Alt + ");
            if ((m & NativeMethods.MOD_SHIFT) != 0) sb.Append("Shift + ");
            if (key >= (int)Keys.D1 && key <= (int)Keys.D9) sb.Append((char)('1' + key - (int)Keys.D1));
            else if (key == (int)Keys.D0) sb.Append('0');
            else sb.Append(((Keys)key).ToString());
            return sb.ToString();
        }

        // ---------------------------------------------------------------------
        // Actions
        // ---------------------------------------------------------------------

        private void ToggleOutput()
        {
            if (_switching) return;
            AudioChannel target = ToggleLogic.ChooseTarget(_current, _roles, _lastRole);
            if (target == AudioChannel.Speaker && _roles.Speaker != null)
            {
                SwitchToDevice(_roles.Speaker, AudioChannel.Speaker);
                return;
            }
            if (target == AudioChannel.Headphone && _roles.Headphone != null)
            {
                SwitchToDevice(_roles.Headphone, AudioChannel.Headphone);
                return;
            }

            string msg;
            AudioChannel curRole = RoleResolver.ChannelOf(_current, _roles);
            if (_roles.Speaker == null && _roles.Headphone == null)
                msg = "未找到可用的播放设备，请检查连接。";
            else if (curRole == AudioChannel.Speaker)
                msg = "未检测到耳机，请连接耳机后再试。";
            else if (curRole == AudioChannel.Headphone)
                msg = "未检测到外放扬声器，请检查设备连接。";
            else
                msg = "设备尚未就绪，请稍后再试。";
            ShowToast(false, msg);
            if (_settings.ShowNotifications) ShowBalloon("无法切换", msg);
        }

        private void SwitchToDevice(AudioDevice target, AudioChannel channel, Action<bool, string> onFinished = null, ScenePreset scene = null)
        {
            if (_switching) return;
            if (target == null)
            {
                ShowToast(false, "没有可切换的目标设备。");
                if (onFinished != null) { try { onFinished(false, "没有可切换的目标设备。"); } catch { } }
                return;
            }
            if (_current != null && _current.Id == target.Id)
            {
                RefreshSnapshot(false, "already-current");
                if (scene != null)
                {
                    try { ApplySceneAudioActions(scene); } catch (Exception ex) { AppLog.Warn("场景", "场景后续音量/静音动作异常：" + AppLog.Describe(ex)); }
                }
                if (onFinished != null) { try { onFinished(true, "该设备已经是当前输出。"); } catch { } }
                return;
            }

            bool followComms;
            string fixedCommsId;
            string policyError;
            if (!TryResolveCommsPolicy(scene, out followComms, out fixedCommsId, out policyError))
            {
                ShowToast(false, policyError);
                if (onFinished != null) { try { onFinished(false, policyError); } catch { } }
                return;
            }

            long now = _clock.ElapsedMilliseconds;
            Stopwatch requestWatch = Stopwatch.StartNew();
            string targetId = target.Id;
            string targetName = target.Name ?? "";
            string fromName = _current != null ? _current.Name : "无";
            _spinStartMs = now;
            _spinUntilMs = now + 900;
            _switching = true;
            InvalidateDynamicLogical(new RectangleF(378f, 140f, 204f, 204f));
            AppLog.Info("切换", "请求 → " + targetName + " | 角色=" + channel + " | 从 " + fromName + " 切换");

            Thread worker = new Thread(delegate()
            {
                AudioSwitchResult result = null;
                Exception failure = null;
                Stopwatch call = Stopwatch.StartNew();
                try
                {
                    using (AudioService requestAudio = new AudioService())
                    {
                        result = requestAudio.SetDefaultDevice(targetId, followComms, fixedCommsId);
                    }
                }
                catch (Exception ex) { failure = ex; }
                call.Stop();
                double callMs = call.Elapsed.TotalMilliseconds;
                try
                {
                    if (IsHandleCreated)
                        BeginInvoke(new MethodInvoker(delegate { CompleteSwitch(targetId, targetName, channel, callMs, requestWatch, result, failure, onFinished, scene); }));
                }
                catch (Exception ex)
                {
                    AppLog.Warn("切换", "音频切换线程无法把结果送回界面：" + AppLog.Describe(ex));
                }
            });
            worker.IsBackground = true;
            worker.Name = "SoundRoute.AudioSwitch";
            worker.Start();
        }

        private void CompleteSwitch(string targetId, string targetName, AudioChannel channel, double callMs, Stopwatch requestWatch, AudioSwitchResult result, Exception failure, Action<bool, string> onFinished = null, ScenePreset scene = null)
        {
            if (_cleanedUp || IsDisposed) return;
            _switching = false;
            double arrivalMs = requestWatch.Elapsed.TotalMilliseconds;
            bool success = failure == null && result != null && result.Success;
            if (success)
            {
                if (channel == AudioChannel.Speaker || channel == AudioChannel.Headphone) _lastRole = channel;
                string label;
                if (channel == AudioChannel.Speaker) label = "已切换到外放扬声器";
                else if (channel == AudioChannel.Headphone) label = "已切换到耳机";
                else label = "已切换到 · " + ShortLabel(_roles.Speaker != null && _roles.Speaker.Id == targetId ? _roles.Speaker : _roles.Headphone != null && _roles.Headphone.Id == targetId ? _roles.Headphone : null);
                if (label.EndsWith(" · ", StringComparison.Ordinal)) label = "已切换到所选输出";
                if (!string.IsNullOrEmpty(result.Warning))
                {
                    ShowToast(true, label + "（" + result.Warning + "）");
                    if (_settings.ShowNotifications) ShowBalloon(label, targetName + " · " + result.Warning, 3000);
                }
                else
                {
                    ShowToast(true, label);
                    if (_settings.ShowNotifications) ShowBalloon(label, targetName, 2000);
                }
            }
            else
            {
                string msg = failure != null ? "切换失败：" + failure.Message : (result != null && !string.IsNullOrEmpty(result.Message) ? result.Message : "切换失败，请稍后重试。");
                ShowToast(false, msg);
                if (_settings.ShowNotifications) ShowBalloon("未能切换输出", msg, 3000);
            }

            // The request is not complete merely because the worker returned: include
            // the UI-thread snapshot that re-reads the default endpoint and repaints.
            Stopwatch confirmWatch = Stopwatch.StartNew();
            RefreshSnapshotResult snapshot = new RefreshSnapshotResult();
            Exception confirmFailure = null;
            try { snapshot = RefreshSnapshot(false, "switch-complete"); }
            catch (Exception ex)
            {
                confirmFailure = ex;
                AppLog.Error("切换", "结果回传后的确认刷新异常：" + AppLog.Describe(ex));
            }
            confirmWatch.Stop();
            requestWatch.Stop();

            SwitchTiming timing = new SwitchTiming();
            timing.CallMs = callMs;
            timing.HandoffMs = Math.Max(0.0, arrivalMs - callMs);
            timing.ConfirmMs = confirmWatch.Elapsed.TotalMilliseconds;
            timing.EndToEndMs = requestWatch.Elapsed.TotalMilliseconds;
            timing.ConfirmOk = confirmFailure == null && snapshot.FullySucceeded;
            RecordSwitch(success, timing, result, failure, targetName, channel);

            System.Globalization.CultureInfo inv = System.Globalization.CultureInfo.InvariantCulture;
            string stages = "音频调用=" + callMs.ToString("0.0", inv) + " ms | 回传等待=" + timing.HandoffMs.ToString("0.0", inv)
                + " ms | 确认刷新=" + timing.ConfirmMs.ToString("0.0", inv) + " ms (" + (timing.ConfirmOk ? "成功" : "失败") + ")"
                + " | 端到端(含确认刷新)=" + timing.EndToEndMs.ToString("0.0", inv) + " ms";
            if (success)
            {
                AppLog.Info("切换", "完成 OK | 目标=" + targetName + " | 角色=" + channel + " | " + stages
                    + (!string.IsNullOrEmpty(result.Detail) ? " | " + result.Detail : ""));
                if (!string.IsNullOrEmpty(result.Warning)) AppLog.Warn("切换", "部分成功：" + result.Warning);
            }
            else
            {
                string detail = failure != null ? AppLog.Describe(failure) : (result != null ? result.Detail : "result=null");
                AppLog.Warn("切换", "失败 | 目标=" + targetName + " | 角色=" + channel + " | " + stages + " | " + detail);
            }
            if (!timing.ConfirmOk)
                AppLog.Warn("切换", "切换结果回传后的确认刷新未完全成功；界面可能尚未与系统默认输出同步。");
            string outcomeText = success
                ? (result != null && !string.IsNullOrEmpty(result.Warning) ? result.Warning : "已切换到 " + targetName)
                : (result != null && !string.IsNullOrEmpty(result.Message) ? result.Message : "切换失败");
            if (success && scene != null)
            {
                try { ApplySceneAudioActions(scene); } catch (Exception ex) { AppLog.Warn("场景", "场景后续音量/静音动作异常：" + AppLog.Describe(ex)); }
            }
            if (onFinished != null) { try { onFinished(success, outcomeText); } catch (Exception ex) { AppLog.Warn("命令", "切换完成回调异常：" + AppLog.Describe(ex)); } }
        }

        private void AssignRole(AudioChannel channel, AudioDevice device)
        {
            if (device == null) return;
            if (RoleResolver.ChannelOf(device, _roles) == channel) return;
            RoleResolver.Pin(_settings, channel, device);
            bool saved = SettingsStore.Save(_settings);
            AppLog.Info("角色", "用户指定 " + channel + " = " + device.Name + " | 保存设置=" + (saved ? "成功" : "失败"));
            if (!saved) ShowToast(false, "角色已临时更新，但设置未能保存到磁盘。");
            else ShowToast(true, channel == AudioChannel.Speaker ? "已指定为外放扬声器" : "已指定为耳机");
            RefreshSnapshot(false);
        }

        private void ToggleMute()
        {
            if (!_hasVolume) return;
            bool target = !_muted;
            bool ok = false;
            try { ok = _audio.TrySetMute(target); } catch { ok = false; }
            if (ok)
            {
                _muted = target;
                AppLog.Info("音量", (_muted ? "已静音" : "已取消静音") + " | 当前输出=" + (_current != null ? _current.Name : "未知"));
                RefreshVolumeState();
            }
            else
            {
                ShowToast(false, "无法调整当前输出设备的音量。");
                RefreshVolumeState();
            }
            InvalidateDynamicLogical(new RectangleF(40f, 356f, 600f, 56f));
        }

        private void SetSliderPercentFromX(float x, bool force)
        {
            if (!_hasVolume) return;
            float pct = (x - TrackX) / TrackW;
            if (pct < 0f) pct = 0f;
            if (pct > 1f) pct = 1f;
            int newInt = (int)Math.Round(pct * 100f);
            int curInt = (int)Math.Round((_draggingSlider ? _dragPercent : _volume) * 100f);
            if (!force && newInt == curInt) return;
            float val = newInt / 100f;
            _draggingSlider = true;
            _dragPercent = val;
            _volume = val;
            _hasVolume = true;
            // The on-screen thumb tracks the pointer at event rate. Endpoint writes
            // are coalesced to the latest value so a slow audio driver can never
            // make the drag feel sticky; the final value is flushed on release.
            _pendingVolume = val;
            _hasPendingVolume = true;
            long now = _clock.ElapsedMilliseconds;
            if (force || now - _lastVolumeWriteMs >= VolumeWriteIntervalMs) ApplyPendingVolume(now);
            InvalidateDynamicLogical(new RectangleF(40f, 356f, 600f, 56f));
        }

        private void ApplyPendingVolume(long now)
        {
            if (!_hasPendingVolume) return;
            float val = _pendingVolume;
            _hasPendingVolume = false;
            _lastVolumeWriteMs = now;
            bool ok = false;
            try { ok = _audio.TrySetVolume(val); } catch { ok = false; }
            if (ok)
            {
                if (_volumeWriteWarned) AppLog.Info("音量", "音量写入已恢复。");
                _volumeWriteWarned = false;
            }
            else if (!_volumeWriteWarned)
            {
                _volumeWriteWarned = true;
                AppLog.Warn("音量", "设置当前输出音量为 " + (val * 100f).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "% 失败，松手后将恢复为设备实际音量。");
                ShowToast(false, "音量调整未生效，将恢复为设备当前音量。");
            }
            if (ok && _muted && val > 0f)
            {
                try { if (_audio.TrySetMute(false)) _muted = false; } catch { }
            }
        }

        private void EndSliderDrag()
        {
            if (!_draggingSlider) return;
            ApplyPendingVolume(_clock.ElapsedMilliseconds);
            _draggingSlider = false;
            try { if (Capture) Capture = false; } catch { }
            RefreshVolumeState();
            InvalidateDynamicLogical(new RectangleF(40f, 356f, 600f, 56f));
        }

        private void OpenSettings()
        {
            ShowSettingsCenter();
        }

        private void CloseSettings()
        {
            if (!_settingsOpen) return;
            _capturingHotkey = false;
            _settingsOpen = false;
            _hover = "";
            Cursor = Cursors.Default;
            InvalidateDynamicAll();
        }

        private void OpenSystemSoundSettings()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("control.exe", "mmsys.cpl");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                ShowToast(false, "无法打开系统声音设置：" + ex.Message);
            }
        }

        private void ToggleSetting(int index)
        {
            if (index == 0)
            {
                bool target = !_settings.AutoStart;
                string err;
                if (!AutoRun.SetEnabled(target, _settings.StartMinimized, out err))
                {
                    ShowToast(false, "无法修改开机启动项：" + err);
                    return;
                }
                _settings.AutoStart = target;
            }
            else if (index == 1)
            {
                bool old = _settings.StartMinimized;
                _settings.StartMinimized = !old;
                if (_settings.AutoStart)
                {
                    string err;
                    if (!AutoRun.SetEnabled(true, _settings.StartMinimized, out err))
                    {
                        _settings.StartMinimized = old;
                        ShowToast(false, "无法更新开机启动项：" + err);
                        return;
                    }
                }
            }
            else if (index == 2)
            {
                _settings.CloseToTray = !_settings.CloseToTray;
            }
            else if (index == 3)
            {
                _settings.ShowNotifications = !_settings.ShowNotifications;
            }
            else if (index == 4)
            {
                _settings.DebugMode = !_settings.DebugMode;
                AppLog.Verbose = _settings.DebugMode;
                if (_settings.DebugMode) AppLog.Info("设置", "调试日志记录已开启（详细级别）。");
            }
            else if (index == 5)
            {
                _capturingHotkey = true;
                _hover = "";
                AppLog.Info("快捷键", "等待用户按下新的组合键，当前 " + HotkeyDisplay() + "；Esc 取消。");
                InvalidateDynamicAll();
                return;
            }
            else if (index == 6)
            {
                OpenLogFolder();
                return;
            }
            else return;

            if (!SettingsStore.Save(_settings))
            {
                ShowToast(false, "设置已生效，但未能写入设置文件。");
                AppLog.Warn("设置", "设置变更后保存失败。");
            }
            else
            {
                AppLog.Info("设置", "已保存：开机启动=" + (_settings.AutoStart ? "开" : "关") + "，启动后最小化=" + (_settings.StartMinimized ? "是" : "否")
                    + "，关闭到托盘=" + (_settings.CloseToTray ? "开" : "关") + "，系统通知=" + (_settings.ShowNotifications ? "开" : "关") + "，调试日志=" + (_settings.DebugMode ? "开" : "关"));
            }
            if (index == 4 && !_settings.DebugMode) AppLog.Info("设置", "调试日志记录已关闭。");
            InvalidateDynamicAll();
        }

        private void ToggleAutoStartFromTray()
        {
            bool target = !(_settings.AutoStart && AutoRun.IsEnabled());
            string err;
            if (!AutoRun.SetEnabled(target, _settings.StartMinimized, out err))
            {
                ShowToast(false, "无法修改开机启动项：" + err);
                if (_settings.ShowNotifications) ShowBalloon("无法修改开机启动项", err, 2600);
                return;
            }
            _settings.AutoStart = target;
            SettingsStore.Save(_settings);
            if (!Visible) _tray.ShowBalloonTip(1500, "声路", target ? "已开启开机自动启动" : "已关闭开机自动启动", ToolTipIcon.None);
            else InvalidateDynamicAll();
        }

        private void ShowToast(bool ok, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            _toastText = text;
            _toastOk = ok;
            _toastUntilMs = _clock.ElapsedMilliseconds + (ok ? 2300 : 3600);
            _toastDrawn = true;
            InvalidateDynamicAll();
        }

        private void ShowBalloon(string title, string text, int timeoutMs = 3000)
        {
            if (_tray == null) return;
            try
            {
                _tray.BalloonTipTitle = title ?? "";
                _tray.BalloonTipText = text ?? "";
                _tray.BalloonTipIcon = ToolTipIcon.None;
                _tray.ShowBalloonTip(timeoutMs);
            }
            catch { }
        }

        private void OnTick(object sender, EventArgs e)
        {
            if (_movingWindow || !Visible) return;
            long now = _clock.ElapsedMilliseconds;
            if (_debugOpen)
            {
                bool expired = false;
                if (_toastDrawn && now >= _toastUntilMs)
                {
                    _toastDrawn = false;
                    _toastText = "";
                    expired = true;
                }
                if (now >= _debugNextSampleMs)
                {
                    SampleDebugTelemetry(now);
                    _debugNextSampleMs = now + 250;
                    if (expired) InvalidateDynamicAll();
                    else InvalidateDynamicLogical(DebugPanel);
                }
                else if (expired) InvalidateDynamicAll();
                return;
            }
            if (_settingsOpen) return;
            if (_draggingSlider && _hasPendingVolume && now - _lastVolumeWriteMs >= VolumeWriteIntervalMs)
                ApplyPendingVolume(now);

            // Peak meter: normalized with a square root so quiet speech still moves the bars.
            float target = 0f;
            if (!_muted && _hasVolume)
            {
                float raw = 0f;
                long pollStart = Stopwatch.GetTimestamp();
                try { raw = _audio.GetPeakValue(); } catch { raw = 0f; }
                RecordPeakPoll((Stopwatch.GetTimestamp() - pollStart) * 1000.0 / Stopwatch.Frequency);
                if (raw < 0f) raw = 0f;
                if (raw > 1f) raw = 1f;
                target = (float)Math.Sqrt(raw);
            }
            if (target > _peakSmooth) _peakSmooth = target;
            else _peakSmooth = _peakSmooth * 0.86f + target * 0.14f;
            if (_peakSmooth < 0.0015f) _peakSmooth = 0f;
            _meterPhase += 0.17f;
            if (_meterPhase > 6283f) _meterPhase = 0f;
            bool meterChanged = false;
            for (int j = 0; j < MeterBarCount; j++)
            {
                float shape = 0.34f + 0.66f * (float)Math.Abs(Math.Sin(_meterPhase * 1.15f + j * 0.59f + 0.35f * Math.Sin(_meterPhase * 0.71f + j * 0.19f)));
                float value = (_muted || !_hasVolume) ? 0f : _peakSmooth * shape;
                float previous = _bars[j];
                if (value >= _bars[j]) _bars[j] = value;
                else _bars[j] = _bars[j] * 0.72f + value * 0.28f;
                if (_bars[j] < 0.002f) _bars[j] = 0f;
                if (Math.Abs(_bars[j] - previous) > 0.0004f) meterChanged = true;
            }
            // In silence the bars are already at rest: skip repainting entirely.
            if (meterChanged) InvalidateDynamicLogical(new RectangleF(630f, 360f, 290f, 46f));

            if (now >= _spinStartMs && now < _spinUntilMs)
            {
                InvalidateDynamicLogical(new RectangleF(372f, 142f, 216f, 204f));
                _wasSpinning = true;
            }
            else if (_wasSpinning)
            {
                _wasSpinning = false;
                InvalidateDynamicLogical(new RectangleF(372f, 142f, 216f, 204f));
            }

            if (_toastDrawn && now >= _toastUntilMs)
            {
                _toastDrawn = false;
                _toastText = "";
                InvalidateDynamicAll();
            }
        }

        // ---------------------------------------------------------------------
        // Geometry / hit testing
        // ---------------------------------------------------------------------

        private float CurrentListHeight
        {
            get
            {
                int rows = Math.Min(MaxRows, _visible.Count);
                if (rows < 1) return 92f;
                return 12f + rows * RowH;
            }
        }

        private RectangleF ListRect
        {
            get { return new RectangleF(40f, ListTop, 880f, CurrentListHeight); }
        }

        private RectangleF RowRect(int slot)
        {
            RectangleF lr = ListRect;
            return new RectangleF(lr.X + 8f, lr.Y + 6f + slot * RowH, lr.Width - 16f, 44f);
        }

        private static RectangleF ChipRect(RectangleF row, AudioChannel channel)
        {
            if (channel == AudioChannel.Speaker) return new RectangleF(row.Right - 158f, row.Y + 8f, 68f, 28f);
            return new RectangleF(row.Right - 82f, row.Y + 8f, 68f, 28f);
        }

        private static bool Inside(RectangleF r, PointF p)
        {
            return p.X >= r.X && p.Y >= r.Y && p.X <= r.Right && p.Y <= r.Bottom;
        }

        private static bool InsideCircle(PointF p, float cx, float cy, float radius)
        {
            float dx = p.X - cx, dy = p.Y - cy;
            return dx * dx + dy * dy <= radius * radius;
        }

        private string HitTest(PointF p)
        {
            if (_debugOpen)
            {
                for (int i = 0; i < DebugHitRects.Length; i++)
                {
                    if (!Inside(DebugHitRects[i].Rect, p)) continue;
                    if (DebugHitRects[i].Hit == "debug_refresh" && _manualRefreshPending) return "";
                    return DebugHitRects[i].Hit;
                }
                if (!Inside(DebugPanel, p)) return "modal_outside";
                return "";
            }
            if (_settingsOpen)
            {
                if (Inside(SettingsCloseRect, p)) return "settings_close";
                if (Inside(SettingsDoneRect, p)) return "settings_done";
                if (Inside(SettingsSoundRect, p)) return "settings_sound";
                for (int i = 0; i < SettingRows.Length; i++)
                {
                    if (Inside(SettingRows[i], p)) return "set:" + i;
                }
                if (!Inside(SettingsPanel, p)) return "modal_outside";
                return "";
            }

            if (Inside(CloseRect, p)) return "close";
            if (Inside(MinRect, p)) return "min";
            if (Inside(SettingsBtnRect, p)) return "settings";
            if (Inside(DebugBtnRect, p)) return "debug";

            if (InsideCircle(p, SwapCx, SwapCy, SwapRadius + 9f)) return "swap";

            if (Inside(CardL, p) && _roles.Speaker != null && (_current == null || _current.Id != _roles.Speaker.Id)) return "card:speaker";
            if (Inside(CardR, p) && _roles.Headphone != null && (_current == null || _current.Id != _roles.Headphone.Id)) return "card:headphone";

            if (_hasVolume && Inside(MuteRect, p)) return "mute";
            if (_hasVolume && Inside(SliderHit, p)) return "slider";
            if (Inside(FilterRect, p)) return "filter";

            RectangleF lr = ListRect;
            if (Inside(lr, p))
            {
                int shown = Math.Min(MaxRows, _visible.Count);
                for (int slot = 0; slot < shown; slot++)
                {
                    int i = _listScroll + slot;
                    if (i < 0 || i >= _visible.Count) continue;
                    RectangleF row = RowRect(slot);
                    if (!Inside(row, p)) continue;
                    if (Inside(ChipRect(row, AudioChannel.Speaker), p)) return "chipS:" + i;
                    if (Inside(ChipRect(row, AudioChannel.Headphone), p)) return "chipH:" + i;
                    return "row:" + i;
                }
            }
            return "";
        }

        private void UpdateCursorFor(string hit)
        {
            if (_settingsOpen) return;
            if (_debugOpen)
            {
                Cursor desiredDebug = hit.StartsWith("debug_", StringComparison.Ordinal) || hit == "modal_outside" ? Cursors.Hand : Cursors.Default;
                try { if (Cursor != desiredDebug) Cursor = desiredDebug; } catch { }
                return;
            }
            Cursor desired = (_draggingSlider) ? Cursors.SizeWE : (string.IsNullOrEmpty(hit) ? Cursors.Default : Cursors.Hand);
            if (hit == "settings" || hit == "close" || hit == "min") desired = Cursors.Hand;
            try { if (Cursor != desired) Cursor = desired; } catch { }
        }

        // ---------------------------------------------------------------------
        // Input
        // ---------------------------------------------------------------------

        protected override void OnMouseMove(MouseEventArgs e)
        {
            PointF p = new PointF(e.X / _scale, e.Y / _scale);
            if (_draggingSlider)
            {
                SetSliderPercentFromX(p.X, false);
                return;
            }
            string hit = HitTest(p) ?? "";
            if (hit != _hover)
            {
                _hover = hit;
                UpdateCursorFor(hit);
                if (_settingsOpen || _debugOpen) InvalidateDynamicAll();
                else InvalidateBase();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_draggingSlider) return;
            if (_hover != "")
            {
                _hover = "";
                try { Cursor = Cursors.Default; } catch { }
                if (_settingsOpen || _debugOpen) InvalidateDynamicAll();
                else InvalidateBase();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            DismissKeyboardFocusForMouse();
            PointF p = new PointF(e.X / _scale, e.Y / _scale);
            string hit = HitTest(p) ?? "";

            if (_debugOpen)
            {
                HandleDebugHit(hit);
                return;
            }
            if (_settingsOpen)
            {
                HandleSettingsHit(hit);
                return;
            }

            if (hit == "slider")
            {
                if (!_hasVolume) return;
                _draggingSlider = true;
                _dragPercent = _volume;
                try { Capture = true; } catch { }
                SetSliderPercentFromX(p.X, true);
                try { Cursor = Cursors.SizeWE; } catch { }
                return;
            }

            if (hit == "")
            {
                if (p.Y < 72f)
                {
                    try
                    {
                        AudioNative.ReleaseCapture();
                        AudioNative.SendMessage(Handle, NativeMethods.WM_NCLBUTTONDOWN, (IntPtr)NativeMethods.HTCAPTION, IntPtr.Zero);
                    }
                    catch { }
                }
                return;
            }
            HandleMainHit(hit);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingSlider && e.Button == MouseButtons.Left)
            {
                EndSliderDrag();
                PointF p = new PointF(e.X / _scale, e.Y / _scale);
                string hit = HitTest(p) ?? "";
                _hover = hit;
                UpdateCursorFor(hit);
                if (_debugOpen || _settingsOpen) InvalidateDynamicAll();
                else InvalidateBase();
            }
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (_draggingSlider && !Capture) EndSliderDrag();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            DismissKeyboardFocusForMouse();
            if (_settingsOpen || _debugOpen) return;
            PointF p = new PointF(e.X / _scale, e.Y / _scale);
            if (!Inside(ListRect, p)) return;
            int maxScroll = Math.Max(0, _visible.Count - MaxRows);
            if (maxScroll <= 0) return;
            int delta = e.Delta > 0 ? -1 : 1;
            int next = _listScroll + delta;
            if (next < 0) next = 0;
            if (next > maxScroll) next = maxScroll;
            if (next != _listScroll)
            {
                _listScroll = next;
                _hover = HitTest(p) ?? "";
                InvalidateBase();
            }
        }

        private void HandleSettingsHit(string hit)
        {
            if (string.IsNullOrEmpty(hit)) return;
            if (hit == "modal_outside" || hit == "settings_close" || hit == "settings_done")
            {
                CloseSettings();
                return;
            }
            if (hit == "settings_sound")
            {
                OpenSystemSoundSettings();
                return;
            }
            if (hit.StartsWith("set:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(hit.Substring(4), out idx)) ToggleSetting(idx);
            }
        }

        private void HandleMainHit(string hit)
        {
            if (hit == "close") { Close(); return; }
            if (hit == "min") { WindowState = FormWindowState.Minimized; return; }
            if (hit == "settings") { OpenSettings(); return; }
            if (hit == "debug") { OpenDebug(); return; }
            if (hit == "swap") { ToggleOutput(); return; }
            if (hit == "card:speaker") { SwitchToDevice(_roles.Speaker, AudioChannel.Speaker); return; }
            if (hit == "card:headphone") { SwitchToDevice(_roles.Headphone, AudioChannel.Headphone); return; }
            if (hit == "mute") { ToggleMute(); return; }
            if (hit == "filter")
            {
                _showAll = !_showAll;
                _listScroll = 0;
                _hover = "";
                RebuildVisible();
                InvalidateBase();
                return;
            }
            if (hit.StartsWith("row:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(hit.Substring(4), out idx) && idx >= 0 && idx < _visible.Count)
                {
                    AudioDevice d = _visible[idx];
                    if (_current != null && _current.Id == d.Id) return;
                    AudioChannel ch = RoleResolver.ChannelOf(d, _roles);
                    SwitchToDevice(d, ch);
                }
                return;
            }
            if (hit.StartsWith("chipS:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(hit.Substring(6), out idx) && idx >= 0 && idx < _visible.Count)
                    AssignRole(AudioChannel.Speaker, _visible[idx]);
                return;
            }
            if (hit.StartsWith("chipH:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(hit.Substring(6), out idx) && idx >= 0 && idx < _visible.Count)
                    AssignRole(AudioChannel.Headphone, _visible[idx]);
                return;
            }
        }
    }
}
