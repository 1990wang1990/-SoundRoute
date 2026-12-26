using System;
using System.Drawing;

namespace SoundRoute
{
    public partial class MainForm
    {
        private VolumeOsd _volumeOsd;

        private void ShowOsd(string title, string detail, int percent, bool muted)
        {
            try
            {
                if (_volumeOsd == null || _volumeOsd.IsDisposed) _volumeOsd = new VolumeOsd();
                _volumeOsd.Present(title, detail, percent, muted);
            }
            catch (Exception ex)
            {
                AppLog.Warn("OSD", "无法显示快捷键提示：" + AppLog.Describe(ex));
            }
        }

        private void DisposeOsd()
        {
            if (_volumeOsd != null)
            {
                try { _volumeOsd.Close(); _volumeOsd.Dispose(); } catch { }
                _volumeOsd = null;
            }
        }

        private void AdjustVolumeByHotkey(int direction)
        {
            float currentVolume;
            bool currentMuted;
            if (_switching || !_audio.TryGetVolume(out currentVolume, out currentMuted))
            {
                AppLog.Warn("音量", "快捷键音量调整失败：当前输出不可用或暂时无法读取音量。");
                ShowOsd("音量调整失败", _switching ? "正在切换输出，请稍后重试" : "当前输出设备暂时不可用", -1, true);
                return;
            }
            int current = (int)Math.Round(Math.Max(0f, Math.Min(1f, currentVolume)) * 100f);
            int next = Math.Max(0, Math.Min(100, current + (direction > 0 ? 2 : -2)));
            bool ok = next == current || _audio.TrySetVolume(next / 100f);
            bool unmuted = false;
            if (ok && currentMuted && next > 0)
            {
                try { unmuted = _audio.TrySetMute(false); } catch { unmuted = false; }
            }
            _hasPendingVolume = false;
            RefreshVolumeState();
            string device = _current != null && !string.IsNullOrEmpty(_current.Name) ? _current.Name : "当前输出设备";
            if (!ok)
            {
                AppLog.Warn("音量", "快捷键设置音量 " + next + "% 失败。");
                ShowOsd("音量调整失败", device + " 未接受此次写入", Math.Max(0, Math.Min(100, current)), _muted);
                return;
            }
            AppLog.Info("音量", "快捷键音量 → " + next + "%" + (currentMuted && next > 0 ? (unmuted ? "（已取消静音）" : "（取消静音未生效）") : "") + " | " + device);
            if (_muted)
                ShowOsd("已静音", "当前设备音量 " + next + "% · " + device, next, true);
            else
                ShowOsd("音量  " + next + "%", device, next, false);
            InvalidateDynamicAll();
        }

        private void ToggleMuteFromHotkey()
        {
            if (_switching)
            {
                ShowOsd("静音切换失败", "正在切换输出，请稍后重试", -1, true);
                return;
            }
            float volume;
            bool muted;
            if (!_audio.TryGetVolume(out volume, out muted))
            {
                AppLog.Warn("音量", "快捷键切换静音失败：无法读取当前输出。");
                ShowOsd("静音切换失败", "当前输出设备暂时不可用", -1, true);
                return;
            }
            bool wantMute = !muted;
            bool ok = false;
            try { ok = _audio.TrySetMute(wantMute); } catch { ok = false; }
            RefreshVolumeState();
            int percent = (int)Math.Round(Math.Max(0f, Math.Min(1f, _volume)) * 100f);
            string device = _current != null && !string.IsNullOrEmpty(_current.Name) ? _current.Name : "当前输出设备";
            if (ok)
            {
                AppLog.Info("音量", "快捷键" + (wantMute ? "静音" : "取消静音") + " | 音量=" + percent + "% | " + device);
                if (_muted) ShowOsd("已静音", device + " · 音量 " + percent + "%", percent, true);
                else ShowOsd("声音已恢复", device + " · 音量 " + percent + "%", percent, false);
            }
            else
            {
                AppLog.Warn("音量", "快捷键切换静音失败（设备未接受写入）。");
                ShowOsd("静音切换失败", device + " 未接受此次写入", percent, _muted);
            }
            InvalidateDynamicAll();
        }
    }
}
