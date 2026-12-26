using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SoundRoute
{
    public sealed partial class MainForm
    {
        // ------------------------------------------------------------------
        // In-app diagnostics overlay. All counters are sampled on the UI thread.
        // ------------------------------------------------------------------
        private sealed class DebugHitTarget
        {
            public RectangleF Rect;
            public string Hit;
            public DebugHitTarget(RectangleF rect, string hit) { Rect = rect; Hit = hit; }
        }

        private static readonly RectangleF DebugPanel = new RectangleF(104f, 32f, 752f, 616f);
        private static readonly RectangleF DebugCloseRect = new RectangleF(DebugPanel.Right - 104f, DebugPanel.Y + 16f, 80f, 30f);
        private static readonly RectangleF DebugCopyRect = new RectangleF(DebugPanel.X + 24f, DebugPanel.Y + 574f, 172f, 30f);
        private static readonly RectangleF DebugLogsRect = new RectangleF(DebugPanel.X + 206f, DebugPanel.Y + 574f, 156f, 30f);
        private static readonly RectangleF DebugRefreshRect = new RectangleF(DebugPanel.X + 372f, DebugPanel.Y + 574f, 168f, 30f);
        private static readonly DebugHitTarget[] DebugHitRects = new DebugHitTarget[]
        {
            new DebugHitTarget(DebugCloseRect, "debug_close"),
            new DebugHitTarget(DebugCopyRect, "debug_copy"),
            new DebugHitTarget(DebugLogsRect, "debug_logs"),
            new DebugHitTarget(DebugRefreshRect, "debug_refresh")
        };

        private bool _debugOpen;
        private long _debugNextSampleMs;
        private Process _debugProcess;
        private long _debugLastCpuTimestamp;
        private double _debugLastCpuMs;
        private double _debugCpuPercent;
        private double _debugWorkingSetMb;
        private double _debugPrivateMb;
        private uint _debugGdi;
        private uint _debugUser;
        private int _debugHandles;
        private int _debugThreads;
        private long _debugUptimeMs;
        // Static overlay artwork (dimmed backdrop, shadows, cards, captions) is
        // rendered once to an opaque physical-pixel bitmap. Telemetry refreshes
        // then cost a bitmap blit plus the changing text instead of rebuilding
        // large gradients on every sample.
        private Bitmap _debugBackdropCache;
        private Size _debugBackdropSize;
        private float _debugBackdropScale;

        private int _refreshCount;
        private double _refreshTotalMs;
        private double _refreshLastMs;
        private int _peakPollCount;
        private double _peakTotalMs;
        private double _peakLastMs;

        // Switch timings are kept as separate, non-overlapping stages where possible:
        // call = Core Audio request only; handoff = thread dispatch + callback queue;
        // confirm = RefreshSnapshot after the result reaches the UI; end-to-end = from
        // the request until that confirmation refresh has returned.
        private struct SwitchTiming
        {
            public double CallMs;
            public double HandoffMs;
            public double ConfirmMs;
            public double EndToEndMs;
            public bool ConfirmOk;
        }

        private int _switchTotalCount;
        private int _switchSuccessCount;
        private double _switchLastCallMs;
        private double _switchLastHandoffMs;
        private double _switchLastConfirmMs;
        private double _switchLastEndToEndMs;
        private double _switchTotalCallMs;
        private double _switchTotalEndToEndMs;
        private bool _switchLastConfirmOk;
        private int _switchLastHr;
        private bool _switchLastSuccess;
        private bool _switchLastWarning;
        private string _switchLastTarget = "尚无切换";
        private string _switchLastDetail = "";

        // Event sources and refresh work are counted independently. Only the
        // debounced refresh job actually changes the device snapshot; coalesced
        // requests are merged into that job and skipped jobs did not run it.
        private int _windowsDeviceMessageCount;
        private int _audioNotificationCount;
        private int _refreshRequestCount;
        private int _refreshCoalescedCount;
        private int _debouncedRefreshExecutedCount;
        private int _refreshSkippedCount;
        private int _pendingDebouncedRequestCount;
        private bool _manualRefreshPending;
        private string _lastDeviceEventReason = "无";
        private string _lastAudioEvent = "无";

        [DllImport("user32.dll")]
        private static extern uint GetGuiResources(IntPtr hProcess, uint flags);

        private void InitializeDebugTelemetry()
        {
            try
            {
                _debugProcess = Process.GetCurrentProcess();
                ResetDebugCpuBaseline();
            }
            catch (Exception ex)
            {
                AppLog.Debug("调试", "无法初始化进程遥测：" + AppLog.Describe(ex));
            }
            _debugNextSampleMs = _clock.ElapsedMilliseconds + 250;
            SampleDebugTelemetry(_clock.ElapsedMilliseconds);
        }

        private void ResetDebugCpuBaseline()
        {
            try
            {
                if (_debugProcess == null) return;
                _debugProcess.Refresh();
                _debugLastCpuMs = _debugProcess.TotalProcessorTime.TotalMilliseconds;
                _debugLastCpuTimestamp = Stopwatch.GetTimestamp();
            }
            catch { }
        }

        private void SampleDebugTelemetry(long now)
        {
            try
            {
                if (_debugProcess == null) _debugProcess = Process.GetCurrentProcess();
                _debugProcess.Refresh();
                long stamp = Stopwatch.GetTimestamp();
                double cpu = _debugProcess.TotalProcessorTime.TotalMilliseconds;
                if (_debugLastCpuTimestamp != 0 && stamp > _debugLastCpuTimestamp)
                {
                    double wallMs = (stamp - _debugLastCpuTimestamp) * 1000.0 / Stopwatch.Frequency;
                    if (wallMs > 1.0)
                    {
                        double percent = Math.Max(0.0, (cpu - _debugLastCpuMs) / wallMs * 100.0);
                        _debugCpuPercent = percent;
                    }
                }
                _debugLastCpuMs = cpu;
                _debugLastCpuTimestamp = stamp;
                _debugWorkingSetMb = _debugProcess.WorkingSet64 / 1048576.0;
                _debugPrivateMb = _debugProcess.PrivateMemorySize64 / 1048576.0;
                _debugHandles = _debugProcess.HandleCount;
                _debugThreads = _debugProcess.Threads.Count;
                IntPtr handle = _debugProcess.Handle;
                _debugGdi = GetGuiResources(handle, 0);
                _debugUser = GetGuiResources(handle, 1);
                _debugUptimeMs = _clock.ElapsedMilliseconds;
            }
            catch { }
        }

        private void RecordRefresh(double elapsedMs)
        {
            _refreshCount++;
            _refreshTotalMs += elapsedMs;
            _refreshLastMs = elapsedMs;
        }

        private void RecordPeakPoll(double elapsedMs)
        {
            _peakPollCount++;
            _peakTotalMs += elapsedMs;
            _peakLastMs = elapsedMs;
        }

        private void RecordSwitch(bool success, SwitchTiming timing, AudioSwitchResult result, Exception failure, string targetName, AudioChannel channel)
        {
            _switchTotalCount++;
            if (success) _switchSuccessCount++;
            _switchLastCallMs = timing.CallMs;
            _switchLastHandoffMs = timing.HandoffMs;
            _switchLastConfirmMs = timing.ConfirmMs;
            _switchLastEndToEndMs = timing.EndToEndMs;
            _switchLastConfirmOk = timing.ConfirmOk;
            _switchTotalCallMs += timing.CallMs;
            _switchTotalEndToEndMs += timing.EndToEndMs;
            _switchLastTarget = targetName ?? "";
            _switchLastHr = result != null ? result.HResult : (failure != null ? Marshal.GetHRForException(failure) : 0);
            _switchLastSuccess = success;
            _switchLastWarning = success && result != null && !string.IsNullOrEmpty(result.Warning);
            _switchLastDetail = failure != null ? AppLog.Describe(failure) : (result != null ? (result.Detail ?? "") : "");
            AppLog.Debug("调试", "切换遥测：" + (success ? "成功" : "失败") + " | 目标=" + _switchLastTarget + " | 角色=" + channel
                + " | 音频调用=" + timing.CallMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " ms | 回传等待=" + timing.HandoffMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " ms | 确认刷新=" + timing.ConfirmMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " ms (" + (timing.ConfirmOk ? "成功" : "失败") + ")"
                + " | 端到端(含确认刷新)=" + timing.EndToEndMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " ms | HRESULT=" + AppLog.HResult(_switchLastHr));
        }

        private void OpenDebug()
        {
            _debugOpen = true;
            _hover = "";
            _focusKey = _keyboardNav ? "debug_copy" : "";
            Cursor = Cursors.Default;
            ResetDebugCpuBaseline();
            _debugNextSampleMs = _clock.ElapsedMilliseconds + 100;
            AppLog.Info("调试", "打开诊断面板。");
            InvalidateDynamicAll();
        }

        private void CloseDebug()
        {
            if (!_debugOpen) return;
            _debugOpen = false;
            _hover = "";
            _focusKey = _keyboardNav ? "debug" : "";
            try { Cursor = Cursors.Default; } catch { }
            AppLog.Info("调试", "关闭诊断面板。");
            InvalidateDynamicAll();
        }

        private void HandleDebugHit(string hit)
        {
            if (hit == "debug_close" || hit == "modal_outside")
            {
                CloseDebug();
                return;
            }
            if (hit == "debug_copy")
            {
                CopyDebugSummary();
                return;
            }
            if (hit == "debug_logs")
            {
                OpenLogFolder();
                return;
            }
            if (hit == "debug_refresh")
            {
                RunManualDebugRefresh();
            }
        }

        private void RunManualDebugRefresh()
        {
            if (_manualRefreshPending || _cleanedUp) return;
            _manualRefreshPending = true;
            _hover = "";
            try { Cursor = Cursors.Default; } catch { }
            _debugNextSampleMs = _clock.ElapsedMilliseconds;
            AppLog.Info("调试", "用户从诊断面板手动重新枚举输出设备：开始。");
            // Paint the busy face before the synchronous snapshot work starts. Update()
            // only presents the pending paint; it does not pump mouse/keyboard input.
            InvalidateDynamicAll();
            try { Update(); } catch { }

            RefreshSnapshotResult result = new RefreshSnapshotResult();
            bool unexpectedFailure = false;
            try
            {
                result = RefreshSnapshot(false, "debug-manual-refresh");
            }
            catch (Exception ex)
            {
                unexpectedFailure = true;
                AppLog.Error("调试", "手动重新枚举发生异常：" + AppLog.Describe(ex));
            }
            finally
            {
                _manualRefreshPending = false;
                _debugNextSampleMs = _clock.ElapsedMilliseconds;
            }

            if (unexpectedFailure)
                ShowToast(false, "重新枚举播放设备失败，请查看诊断日志。");
            else if (result.FullySucceeded)
                ShowToast(true, "已重新枚举播放设备（共 " + result.DeviceCount + " 台）");
            else if (result.EnumerationOk)
                ShowToast(false, "已枚举 " + result.DeviceCount + " 台设备，但读取默认输出失败。");
            else
                ShowToast(false, "重新枚举播放设备失败，请查看诊断日志。");

            AppLog.Info("调试", "手动重新枚举结束：" + (unexpectedFailure ? "异常" : (result.FullySucceeded ? "成功" : (result.EnumerationOk ? "部分成功" : "失败")))
                + " | 设备枚举=" + (result.EnumerationOk ? "成功" : "失败") + " | 读取默认输出=" + (result.DefaultReadOk ? "成功" : "失败")
                + " | 枚举=" + result.DeviceCount + " 台");
            InvalidateDynamicAll();
        }

        private void OpenLogFolder()
        {
            try
            {
                Directory.CreateDirectory(AppLog.LogDirectory);
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + AppLog.LogDirectory + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
                AppLog.Info("日志", "用户打开日志文件夹：" + AppLog.LogDirectory);
            }
            catch (Exception ex)
            {
                AppLog.Warn("日志", "无法打开日志文件夹：" + AppLog.Describe(ex));
                ShowToast(false, "无法打开日志文件夹：" + ex.Message);
                InvalidateDynamicAll();
            }
        }

        // ------------------------------------------------------------------
        // Device notifications: callbacks only coalesce work onto the UI thread.
        // ------------------------------------------------------------------
        private void StartAudioNotifications()
        {
            // Registration itself happens in OnHandleCreated. This hook is kept as a
            // single extension point for startup diagnostics.
        }

        private void OnAudioNotificationsAvailable()
        {
            IntPtr hwnd = _notifyHwnd;
            if (hwnd == IntPtr.Zero) return;
            try
            {
                if (!NativeMethods.PostMessage(hwnd, NativeMethods.WM_AUDIO_NOTIFY, IntPtr.Zero, IntPtr.Zero))
                    AppLog.Warn("热插拔", "无法向界面线程投递音频通知消息。");
            }
            catch (Exception ex)
            {
                AppLog.Warn("热插拔", "音频通知回调异常：" + AppLog.Describe(ex));
            }
        }

        private void DrainAudioNotifications()
        {
            if (_cleanedUp) return;
            List<AudioNotification> batch;
            try { batch = _audio.DrainNotifications(); }
            catch (Exception ex)
            {
                AppLog.Warn("热插拔", "读取音频通知队列失败：" + AppLog.Describe(ex));
                return;
            }
            if (batch == null || batch.Count == 0) return;
            for (int i = 0; i < batch.Count; i++)
            {
                AudioNotification n = batch[i];
                _audioNotificationCount++;
                string kind;
                switch (n.Kind)
                {
                    case AudioNotificationKind.DeviceAdded: kind = "设备到达"; break;
                    case AudioNotificationKind.DeviceRemoved: kind = "设备移除"; break;
                    case AudioNotificationKind.DeviceStateChanged: kind = "状态变化"; break;
                    case AudioNotificationKind.DefaultChanged: kind = "默认设备变化"; break;
                    default: kind = "属性变化"; break;
                }
                _lastAudioEvent = kind + " · " + (string.IsNullOrEmpty(n.Detail) ? n.DeviceId : n.Detail);
                AppLog.Debug("热插拔", "音频通知批次 #" + i + "：" + kind + " | " + n.Detail + " | " + n.DeviceId);
            }
            ScheduleDeviceRefresh("音频端点通知 ×" + batch.Count);
        }

        private void ScheduleDeviceRefresh(string reason)
        {
            if (_cleanedUp) return;
            _refreshRequestCount++;
            _lastDeviceEventReason = reason ?? "系统事件";
            if (_deviceDebounceTimer == null)
            {
                _refreshSkippedCount++;
                return;
            }
            try
            {
                bool alreadyPending = _deviceDebounceTimer.Enabled;
                _deviceDebounceTimer.Stop();
                _deviceDebounceTimer.Interval = 160;
                _deviceDebounceTimer.Start();
                if (alreadyPending)
                {
                    _refreshCoalescedCount++;
                    _pendingDebouncedRequestCount++;
                }
                else _pendingDebouncedRequestCount = 1;
                AppLog.Debug("热插拔", "收到 " + reason + "，已合并刷新请求（160 ms 去抖）。");
            }
            catch (Exception ex)
            {
                // This request and any requests already in the pending debounce batch
                // no longer have a timer that can deliver them.
                _refreshSkippedCount += _pendingDebouncedRequestCount + 1;
                _pendingDebouncedRequestCount = 0;
                AppLog.Warn("热插拔", "调度设备刷新失败：" + AppLog.Describe(ex));
            }
        }

        // ------------------------------------------------------------------
        // Paint
        // ------------------------------------------------------------------
        private void EnsureDebugBackdrop()
        {
            Size want = ClientSize;
            if (want.Width <= 0 || want.Height <= 0) return;
            if (_debugBackdropCache != null && _debugBackdropSize == want && Math.Abs(_debugBackdropScale - _scale) < 0.0001f) return;
            if (_debugBackdropCache != null) { try { _debugBackdropCache.Dispose(); } catch { } }
            _debugBackdropCache = NewCanvas(want.Width, want.Height);
            _debugBackdropSize = want;
            _debugBackdropScale = _scale;
            using (Graphics bg = Graphics.FromImage(_debugBackdropCache))
            {
                // Start from the opaque static base so the dimmer really overlays
                // the normal UI, as before, without carrying alpha into the frame blit.
                BeginPixel(bg);
                bg.CompositingMode = CompositingMode.SourceCopy;
                if (_baseCache != null) bg.DrawImageUnscaled(_baseCache, 0, 0);
                else bg.Clear(Palette.BgBottom);
                BeginWorld(bg);
                PaintDebugBackdrop(bg);
            }
        }

        private void PaintDebugBackdrop(Graphics g)
        {
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(190, 3, 7, 15)))
                g.FillRectangle(dim, 0f, 0f, UiW, UiH);
            RectangleF p = DebugPanel;
            for (int i = 4; i >= 1; i--)
                Draw.Fill(g, Color.FromArgb(18, 0, 0, 0), new RectangleF(p.X - i * 3f, p.Y + i * 2.5f + 5f, p.Width + i * 6f, p.Height + i * 2f), 24f + i * 2f);
            Draw.Gradient(g, p, 22f, Color.FromArgb(24, 40, 66), Color.FromArgb(9, 18, 34), 90f);
            Draw.Outline(g, Color.FromArgb(42, 255, 255, 255), Inset(p, 0.6f), 21.6f, 1.2f);
            Draw.Text(g, "诊断与运行状态", _fonts.UI(15.5f, FontStyle.Bold), Palette.TextPrimary,
                new RectangleF(p.X + 24f, p.Y + 13f, 480f, 30f), SF.LeftCenter);
            Draw.Text(g, "实时遥测 · 每 250 ms 刷新 · 所有耗时均在当前设备上实测", _fonts.UI(8.4f, FontStyle.Regular), Palette.TextSecondary,
                new RectangleF(p.X + 24f, p.Y + 40f, 560f, 18f), SF.LeftCenter);
            Draw.Line(g, Color.FromArgb(22, 255, 255, 255), p.X + 22f, p.Y + 66f, p.Right - 22f, p.Y + 66f, 1f);
            DrawDebugCard(g, new RectangleF(p.X + 24f, p.Y + 78f, 344f, 142f), "进程资源");
            DrawDebugCard(g, new RectangleF(p.X + 384f, p.Y + 78f, 344f, 142f), "当前状态");
            Draw.Text(g, "音频与响应", _fonts.UI(10.4f, FontStyle.Bold), Palette.TextPrimary,
                new RectangleF(p.X + 24f, p.Y + 232f, 300f, 20f), SF.LeftCenter);
            Draw.Text(g, "最近日志", _fonts.UI(10.4f, FontStyle.Bold), Palette.TextPrimary,
                new RectangleF(p.X + 24f, p.Y + 382f, 300f, 20f), SF.LeftCenter);
            RectangleF logBox = new RectangleF(p.X + 24f, p.Y + 406f, 704f, 154f);
            Draw.Fill(g, Color.FromArgb(210, 7, 15, 28), logBox, 12f);
            Draw.Outline(g, Color.FromArgb(22, 255, 255, 255), Inset(logBox, 0.6f), 11.4f, 1f);
            Draw.Text(g, "Esc 关闭", _fonts.UI(8.4f, FontStyle.Regular), Palette.TextMuted,
                new RectangleF(p.Right - 178f, DebugCopyRect.Y, 152f, DebugCopyRect.Height), SF.RightCenter);
        }

        private void PaintDebugOverlay(Graphics g)
        {
            EnsureDebugBackdrop();
            if (_debugBackdropCache == null) return;
            GraphicsState saved = g.Save();
            try
            {
                // The cache is already at physical resolution and fully opaque.
                // Restore the world transform before drawing the changing text.
                g.ResetTransform();
                g.ResetClip();
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.SmoothingMode = SmoothingMode.None;
                g.CompositingQuality = CompositingQuality.HighSpeed;
                g.DrawImageUnscaled(_debugBackdropCache, 0, 0);
            }
            finally { g.Restore(saved); }
            g.CompositingMode = CompositingMode.SourceOver;

            RectangleF p = DebugPanel;
            DrawDebugButton(g, DebugCloseRect, "关闭", "debug_close", false);
            RectangleF cpuCard = new RectangleF(p.X + 24f, p.Y + 78f, 344f, 142f);
            RectangleF stateCard = new RectangleF(p.X + 384f, p.Y + 78f, 344f, 142f);
            Color cpuColor = _debugCpuPercent >= 40.0 ? Palette.Danger : (_debugCpuPercent >= 10.0 ? Palette.Orange : Palette.Cyan);
            Draw.Text(g, _debugCpuPercent.ToString("0.0", CultureInfo.InvariantCulture) + "% CPU", _fonts.Num(17.0f, FontStyle.Bold), cpuColor,
                new RectangleF(cpuCard.X + 16f, cpuCard.Y + 31f, 190f, 32f), SF.LeftCenter);
            Draw.Text(g, "单核当量 · 进程合计", _fonts.UI(8.2f, FontStyle.Regular), Palette.TextSecondary,
                new RectangleF(cpuCard.X + 194f, cpuCard.Y + 34f, 140f, 26f), SF.LeftCenter);
            Draw.Text(g, "工作集 " + _debugWorkingSetMb.ToString("0.0", CultureInfo.InvariantCulture) + " MB  ·  私有 " + _debugPrivateMb.ToString("0.0", CultureInfo.InvariantCulture) + " MB",
                _fonts.UI(8.7f, FontStyle.Regular), Palette.TextPrimary, new RectangleF(cpuCard.X + 16f, cpuCard.Y + 68f, 316f, 18f), SF.LeftCenterEllipsis);
            Draw.Text(g, "GDI " + _debugGdi + "  ·  USER " + _debugUser + "  ·  句柄 " + _debugHandles + "  ·  线程 " + _debugThreads,
                _fonts.UI(8.7f, FontStyle.Regular), Palette.TextPrimary, new RectangleF(cpuCard.X + 16f, cpuCard.Y + 88f, 316f, 18f), SF.LeftCenterEllipsis);
            Draw.Text(g, "运行 " + FormatUptime(_debugUptimeMs) + "  ·  PID " + (_debugProcess != null ? SafePid() : 0) + "  ·  v" + AppVersion(),
                _fonts.UI(8.4f, FontStyle.Regular), Palette.TextSecondary, new RectangleF(cpuCard.X + 16f, cpuCard.Y + 108f, 316f, 18f), SF.LeftCenterEllipsis);

            AudioChannel curRole = RoleResolver.ChannelOf(_current, _roles);
            string roleHeadline = _current == null ? "未检测到输出设备" : (curRole == AudioChannel.Speaker ? "外放扬声器" : (curRole == AudioChannel.Headphone ? "耳机" : "其他输出"));
            Color roleColor = curRole == AudioChannel.Speaker ? Palette.Cyan : (curRole == AudioChannel.Headphone ? Palette.Orange : Palette.TextPrimary);
            Draw.Text(g, roleHeadline, _fonts.UI(13.5f, FontStyle.Bold), roleColor, new RectangleF(stateCard.X + 16f, stateCard.Y + 31f, 312f, 28f), SF.LeftCenterEllipsis);
            Draw.Text(g, "当前  " + (_current != null ? _current.Name : "无"), _fonts.UI(8.6f, FontStyle.Regular), Palette.TextPrimary,
                new RectangleF(stateCard.X + 16f, stateCard.Y + 62f, 312f, 18f), SF.LeftCenterEllipsis);
            Draw.Text(g, "外放  " + (_roles.Speaker != null ? _roles.Speaker.Name : "未设置"), _fonts.UI(8.6f, FontStyle.Regular), Palette.TextSecondary,
                new RectangleF(stateCard.X + 16f, stateCard.Y + 82f, 312f, 18f), SF.LeftCenterEllipsis);
            Draw.Text(g, "耳机  " + (_roles.Headphone != null ? _roles.Headphone.Name : "未设置"), _fonts.UI(8.6f, FontStyle.Regular), Palette.TextSecondary,
                new RectangleF(stateCard.X + 16f, stateCard.Y + 102f, 312f, 18f), SF.LeftCenterEllipsis);
            Draw.Text(g, "热键  " + HotkeyDisplay() + (_hotkeyOk ? " · 已注册" : " · 未注册") + "  ·  日志 " + (AppLog.Verbose ? "详细" : "标准"),
                _fonts.UI(8.2f, FontStyle.Regular), _hotkeyOk ? Palette.TextSecondary : Palette.Danger,
                new RectangleF(stateCard.X + 16f, stateCard.Y + 121f, 312f, 17f), SF.LeftCenterEllipsis);

            float lx = p.X + 26f;
            float rx = p.X + 386f;
            float my = p.Y + 257f;
            Font metricFont = _fonts.UI(8.7f, FontStyle.Regular);
            Draw.Text(g, "设备快照  共 " + _refreshCount + " 次 · 平均 " + Average(_refreshTotalMs, _refreshCount, "0.00") + " ms", metricFont, Palette.TextSecondary,
                new RectangleF(lx, my, 344f, 20f), SF.LeftCenterEllipsis);
            Draw.Text(g, "最近刷新  " + _refreshLastMs.ToString("0.00", CultureInfo.InvariantCulture) + " ms · 当前枚举 " + _devices.Count + " 台", metricFont, Palette.TextPrimary,
                new RectangleF(lx, my + 20f, 344f, 20f), SF.LeftCenterEllipsis);
            Draw.Text(g, "Peak 轮询 共 " + _peakPollCount + " 次 · 平均 " + Average(_peakTotalMs, _peakPollCount, "0.000") + " ms", metricFont, Palette.TextSecondary,
                new RectangleF(lx, my + 40f, 344f, 20f), SF.LeftCenterEllipsis);
            Draw.Text(g, "最近轮询  " + _peakLastMs.ToString("0.000", CultureInfo.InvariantCulture) + " ms · 仅主界面可见且有声时进行", metricFont, Palette.TextPrimary,
                new RectangleF(lx, my + 60f, 344f, 20f), SF.LeftCenterEllipsis);
            Draw.Text(g, "切换请求  " + _switchSuccessCount + "/" + _switchTotalCount + " 成功" + (_switching ? " · 正在切换…" : " · 无进行中的请求"), metricFont, Palette.TextPrimary,
                new RectangleF(lx, my + 80f, 344f, 20f), SF.LeftCenterEllipsis);

            // Detail contains the successful API trace as well, so it must not be
            // mistaken for a warning. Only a non-empty Warning marks a partial result.
            string lastSwitchPrefix = _switchTotalCount == 0 ? "尚无切换" : (_switchLastSuccess ? (_switchLastWarning ? "部分成功" : "成功") : "失败");
            Draw.Text(g, "上次切换  " + lastSwitchPrefix + " · " + _switchLastTarget, metricFont, Palette.TextPrimary,
                new RectangleF(rx, my, 344f, 20f), SF.LeftCenterEllipsis);
            Draw.Text(g, "阶段耗时  调用 " + _switchLastCallMs.ToString("0.0", CultureInfo.InvariantCulture) + " · 回传等待 " + _switchLastHandoffMs.ToString("0.0", CultureInfo.InvariantCulture)
                + " · 确认刷新 " + _switchLastConfirmMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms", metricFont, Palette.TextSecondary,
                new RectangleF(rx, my + 20f, 344f, 20f), SF.LeftCenterEllipsis);
            Draw.Text(g, "端到端  " + _switchLastEndToEndMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms（含确认刷新）"
                + (_switchTotalCount > 0 && !_switchLastConfirmOk ? " · 确认刷新失败" : ""), metricFont, Palette.TextPrimary,
                new RectangleF(rx, my + 40f, 344f, 20f), SF.LeftCenterEllipsis);
            Draw.Text(g, "累计均  端到端 " + Average(_switchTotalEndToEndMs, _switchTotalCount, "0.0") + " ms · 音频调用 " + Average(_switchTotalCallMs, _switchTotalCount, "0.0") + " ms", metricFont, Palette.TextSecondary,
                new RectangleF(rx, my + 60f, 344f, 20f), SF.LeftCenterEllipsis);
            Draw.Text(g, "事件  WM_DEVICECHANGE " + _windowsDeviceMessageCount + " 条 · 音频通知 " + _audioNotificationCount + " 条", metricFont, Palette.TextSecondary,
                new RectangleF(rx, my + 80f, 344f, 20f), SF.LeftCenterEllipsis);
            Draw.Text(g, "热插拔刷新  请求 " + _refreshRequestCount + " · 合并 " + _refreshCoalescedCount + " · 执行 " + _debouncedRefreshExecutedCount + " · 跳过 " + _refreshSkippedCount,
                metricFont, Palette.TextSecondary, new RectangleF(rx, my + 100f, 344f, 20f), SF.LeftCenterEllipsis);

            Draw.Text(g, AppLog.Verbose ? "级别：详细（DEBUG+）" : "级别：标准（INFO+）", _fonts.UI(8.2f, FontStyle.Regular), Palette.TextSecondary,
                new RectangleF(p.X + 450f, p.Y + 382f, 278f, 20f), SF.RightCenter);
            RectangleF logBox = new RectangleF(p.X + 24f, p.Y + 406f, 704f, 154f);
            LogItem[] recent = AppLog.Snapshot();
            int shown = Math.Min(7, recent.Length);
            int start = recent.Length - shown;
            Font logFont = _fonts.Num(7.4f, FontStyle.Regular);
            for (int i = 0; i < shown; i++)
            {
                LogItem item = recent[start + i];
                Color c = item.Level == LogLevel.Error ? Color.FromArgb(255, 170, 180) : (item.Level == LogLevel.Warn ? Color.FromArgb(255, 205, 160) : (item.Level == LogLevel.Debug ? Palette.TextMuted : Color.FromArgb(190, 218, 238)));
                string text = item.Time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + "  " + item.LevelText + "  " + item.Category + " · " + item.Message;
                Draw.Text(g, text, logFont, c, new RectangleF(logBox.X + 12f, logBox.Y + 7f + i * 19.5f, logBox.Width - 24f, 18f), SF.LeftCenterEllipsis);
            }
            if (shown == 0)
                Draw.Text(g, "暂无日志。", _fonts.UI(8.8f, FontStyle.Regular), Palette.TextMuted, new RectangleF(logBox.X + 12f, logBox.Y + 8f, logBox.Width - 24f, 20f), SF.LeftCenter);

            DrawDebugButton(g, DebugCopyRect, "复制诊断摘要", "debug_copy", true);
            DrawDebugButton(g, DebugLogsRect, "打开日志文件夹", "debug_logs", false);
            DrawDebugButton(g, DebugRefreshRect, _manualRefreshPending ? "正在重新枚举…" : "立即重新枚举", "debug_refresh", false);
        }

        private void DrawDebugCard(Graphics g, RectangleF r, string title)
        {
            Draw.Fill(g, Color.FromArgb(128, 12, 25, 45), r, 16f);
            Draw.Outline(g, Color.FromArgb(28, 255, 255, 255), Inset(r, 0.6f), 15.4f, 1f);
            Draw.Text(g, title, _fonts.UI(8.8f, FontStyle.Bold), Palette.TextSecondary,
                new RectangleF(r.X + 16f, r.Y + 9f, r.Width - 32f, 20f), SF.LeftCenter);
        }

        private void DrawDebugButton(Graphics g, RectangleF r, string label, string token, bool primary)
        {
            if (token == "debug_refresh" && _manualRefreshPending)
            {
                Draw.Fill(g, Color.FromArgb(10, 255, 255, 255), r, 10f);
                Draw.Outline(g, Color.FromArgb(20, 255, 255, 255), Inset(r, 0.6f), 9.4f, 1f);
                Draw.Text(g, label, _fonts.UI(8.9f, FontStyle.Bold), Palette.TextMuted, r, SF.Center);
                return;
            }
            bool hover = _hover == token;
            if (primary)
            {
                Draw.Gradient(g, r, 10f,
                    hover ? Color.FromArgb(107, 232, 239) : Color.FromArgb(71, 214, 224),
                    hover ? Color.FromArgb(140, 181, 255) : Color.FromArgb(104, 158, 255), 0f);
                Draw.Outline(g, Color.FromArgb(hover ? 112 : 55, 255, 255, 255), Inset(r, 0.7f), 9.3f, 1f);
                Draw.Text(g, label, _fonts.UI(9.0f, FontStyle.Bold), Palette.NavyText, r, SF.Center);
            }
            else
            {
                Draw.Fill(g, Color.FromArgb(hover ? 30 : 12, 255, 255, 255), r, 10f);
                Draw.Outline(g, Color.FromArgb(hover ? 72 : 26, 255, 255, 255), Inset(r, 0.6f), 9.4f, 1f);
                Draw.Text(g, label, _fonts.UI(8.9f, FontStyle.Bold), hover ? Color.White : Color.FromArgb(210, 224, 242), r, SF.Center);
            }
        }

        private static string Average(double total, int count, string format)
        {
            return count > 0 ? (total / count).ToString(format, CultureInfo.InvariantCulture) : "—";
        }

        private static string FormatUptime(long ms)
        {
            long seconds = Math.Max(0, ms) / 1000;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", seconds / 3600, (seconds / 60) % 60, seconds % 60);
        }

        private int SafePid()
        {
            try { return _debugProcess.Id; } catch { return 0; }
        }

        private static string AppVersion()
        {
            try { return typeof(MainForm).Assembly.GetName().Version.ToString(3); } catch { return "?"; }
        }

        private void CopyDebugSummary()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("声路 SoundRoute 诊断摘要");
                sb.AppendLine("版本: " + AppVersion() + " | 时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                sb.AppendLine("CPU(单核当量): " + _debugCpuPercent.ToString("0.0", CultureInfo.InvariantCulture) + "% | 工作集: " + _debugWorkingSetMb.ToString("0.0", CultureInfo.InvariantCulture)
                    + " MB | 私有: " + _debugPrivateMb.ToString("0.0", CultureInfo.InvariantCulture) + " MB | GDI: " + _debugGdi + " | USER: " + _debugUser + " | 句柄: " + _debugHandles + " | 线程: " + _debugThreads);
                sb.AppendLine("运行时长: " + FormatUptime(_debugUptimeMs) + " | 日志级别: " + (AppLog.Verbose ? "DEBUG+" : "INFO+"));
                sb.AppendLine("当前输出: " + (_current != null ? _current.Name : "无") + " | 角色=" + RoleResolver.ChannelOf(_current, _roles));
                sb.AppendLine("外放=" + (_roles.Speaker != null ? _roles.Speaker.Name : "未设置") + " | 耳机=" + (_roles.Headphone != null ? _roles.Headphone.Name : "未设置"));
                sb.AppendLine("热键: " + HotkeyDisplay() + " | 已注册=" + _hotkeyOk + " | 枚举设备=" + _devices.Count);
                sb.AppendLine("快照: " + _refreshCount + " 次, 平均 " + Average(_refreshTotalMs, _refreshCount, "0.00") + " ms, 最近 " + _refreshLastMs.ToString("0.00", CultureInfo.InvariantCulture) + " ms");
                sb.AppendLine("Peak: " + _peakPollCount + " 次, 平均 " + Average(_peakTotalMs, _peakPollCount, "0.000") + " ms, 最近 " + _peakLastMs.ToString("0.000", CultureInfo.InvariantCulture) + " ms");
                sb.AppendLine("切换: " + _switchSuccessCount + "/" + _switchTotalCount + " 成功, 上次端到端(含确认刷新) " + _switchLastEndToEndMs.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms, 音频调用 " + _switchLastCallMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms, 回传等待 " + _switchLastHandoffMs.ToString("0.0", CultureInfo.InvariantCulture)
                    + " ms, 确认刷新 " + _switchLastConfirmMs.ToString("0.0", CultureInfo.InvariantCulture) + " ms (" + (_switchTotalCount == 0 ? "尚无切换" : (_switchLastConfirmOk ? "成功" : "失败")) + "), 目标=" + _switchLastTarget + ", 详情=" + _switchLastDetail);
                sb.AppendLine("热插拔刷新: 请求=" + _refreshRequestCount + " 次, 合并=" + _refreshCoalescedCount + " 次, 执行=" + _debouncedRefreshExecutedCount + " 次, 跳过=" + _refreshSkippedCount + " 次");
                sb.AppendLine("事件: Windows设备消息(WM_DEVICECHANGE)=" + _windowsDeviceMessageCount + " 条, 音频通知=" + _audioNotificationCount + " 条, 最近音频=" + _lastAudioEvent);
                sb.AppendLine("日志文件: " + AppLog.CurrentFile);
                sb.AppendLine("--- 最近日志 ---");
                LogItem[] items = AppLog.Snapshot();
                for (int i = 0; i < items.Length; i++) sb.AppendLine(items[i].Line);
                Clipboard.SetText(sb.ToString());
                ShowToast(true, "诊断摘要已复制到剪贴板");
                AppLog.Info("调试", "用户复制了诊断摘要（含 " + items.Length + " 条内存日志）。");
            }
            catch (Exception ex)
            {
                AppLog.Warn("调试", "复制诊断摘要失败：" + AppLog.Describe(ex));
                ShowToast(false, "复制失败，剪贴板可能正被其他程序占用。");
            }
            InvalidateDynamicAll();
        }
    }
}
