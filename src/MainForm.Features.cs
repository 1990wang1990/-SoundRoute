using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace SoundRoute
{
    internal enum HotkeyKind
    {
        Toggle,
        Cycle,
        VolumeUp,
        VolumeDown,
        Mute,
        Favorite,
        Scene
    }

    public partial class MainForm
    {
        private const int HkCycle = 0x5360;
        private const int HkVolumeUp = 0x5361;
        private const int HkVolumeDown = 0x5362;
        private const int HkMute = 0x5363;
        private const int HkFavoriteBase = 0x5400;
        private const int HkSceneBase = 0x5480;

        private sealed class HotkeySpec
        {
            public int Id;
            public uint Modifiers;
            public int Key;
            public string Label;
            public HotkeyKind Kind;
            public int Index;
        }

        private readonly Dictionary<int, string> _registeredHotkeys = new Dictionary<int, string>();
        private SettingsCenterForm _settingsCenter;
        private string _sceneActionWarning = "";

        private void UnregisterAllHotkeys()
        {
            if (IsHandleCreated)
            {
                foreach (int id in new List<int>(_registeredHotkeys.Keys))
                    try { NativeMethods.UnregisterHotKey(Handle, id); } catch { }
            }
            _registeredHotkeys.Clear();
            _hotkeyOk = false;
        }

        private List<HotkeySpec> GetHotkeySpecs(AppSettings s)
        {
            List<HotkeySpec> list = new List<HotkeySpec>();
            if (s == null) return list;
            list.Add(new HotkeySpec { Id = HotkeyId, Modifiers = s.HotkeyModifiers, Key = s.HotkeyKey, Label = "外放/耳机切换", Kind = HotkeyKind.Toggle, Index = -1 });
            if (s.CycleHotkeyKey != 0) list.Add(new HotkeySpec { Id = HkCycle, Modifiers = s.CycleHotkeyModifiers, Key = s.CycleHotkeyKey, Label = "循环切换常用输出", Kind = HotkeyKind.Cycle, Index = -1 });
            if (s.VolumeUpKey != 0) list.Add(new HotkeySpec { Id = HkVolumeUp, Modifiers = s.VolumeUpModifiers, Key = s.VolumeUpKey, Label = "提高音量", Kind = HotkeyKind.VolumeUp, Index = -1 });
            if (s.VolumeDownKey != 0) list.Add(new HotkeySpec { Id = HkVolumeDown, Modifiers = s.VolumeDownModifiers, Key = s.VolumeDownKey, Label = "降低音量", Kind = HotkeyKind.VolumeDown, Index = -1 });
            if (s.MuteHotkeyKey != 0) list.Add(new HotkeySpec { Id = HkMute, Modifiers = s.MuteHotkeyModifiers, Key = s.MuteHotkeyKey, Label = "静音/取消静音", Kind = HotkeyKind.Mute, Index = -1 });
            for (int i = 0; i < s.Favorites.Count; i++)
            {
                FavoriteDevice f = s.Favorites[i];
                if (f.HotkeyKey != 0) list.Add(new HotkeySpec { Id = HkFavoriteBase + i, Modifiers = f.HotkeyModifiers, Key = f.HotkeyKey, Label = "直达常用输出：" + f.Name, Kind = HotkeyKind.Favorite, Index = i });
            }
            for (int i = 0; i < s.Scenes.Count; i++)
            {
                ScenePreset sc = s.Scenes[i];
                if (sc.HotkeyKey != 0) list.Add(new HotkeySpec { Id = HkSceneBase + i, Modifiers = sc.HotkeyModifiers, Key = sc.HotkeyKey, Label = "运行场景：" + sc.Name, Kind = HotkeyKind.Scene, Index = i });
            }
            return list;
        }

        private void RegisterAllHotkeys()
        {
            if (!IsHandleCreated || _cleanedUp) return;
            UnregisterAllHotkeys();
            foreach (HotkeySpec spec in GetHotkeySpecs(_settings))
            {
                if (!Hotkeys.IsValid(spec.Modifiers, spec.Key)) continue;
                uint mods = (spec.Modifiers & 7u) | NativeMethods.MOD_NOREPEAT;
                bool ok = NativeMethods.RegisterHotKey(Handle, spec.Id, mods, unchecked((uint)spec.Key));
                if (ok)
                {
                    _registeredHotkeys[spec.Id] = spec.Label;
                    AppLog.Info("快捷键", "已注册 " + Hotkeys.Display(spec.Modifiers, spec.Key) + " → " + spec.Label + "。");
                }
                else
                {
                    AppLog.Warn("快捷键", "无法注册 " + Hotkeys.Display(spec.Modifiers, spec.Key) + " → " + spec.Label + "，可能已被其他程序占用。");
                }
            }
            _hotkeyOk = _registeredHotkeys.ContainsKey(HotkeyId);
        }

        private bool HandleRegisteredHotkey(int id)
        {
            if (id == HotkeyId) { ToggleOutput(); return true; }
            if (id == HkCycle) { CycleFavoriteOutput(); return true; }
            if (id == HkVolumeUp) { AdjustVolumeByHotkey(1); return true; }
            if (id == HkVolumeDown) { AdjustVolumeByHotkey(-1); return true; }
            if (id == HkMute) { ToggleMuteFromHotkey(); return true; }
            if (id >= HkFavoriteBase && id < HkFavoriteBase + 8)
            {
                int index = id - HkFavoriteBase;
                if (index < _settings.Favorites.Count) ActivateFavorite(_settings.Favorites[index]);
                return true;
            }
            if (id >= HkSceneBase && id < HkSceneBase + 8)
            {
                int index = id - HkSceneBase;
                if (index < _settings.Scenes.Count) RunScene(_settings.Scenes[index]);
                return true;
            }
            return false;
        }

        internal bool IsHotkeyRegistered(HotkeyKind kind, int index)
        {
            int id;
            if (kind == HotkeyKind.Toggle) id = HotkeyId;
            else if (kind == HotkeyKind.Cycle) id = HkCycle;
            else if (kind == HotkeyKind.VolumeUp) id = HkVolumeUp;
            else if (kind == HotkeyKind.VolumeDown) id = HkVolumeDown;
            else if (kind == HotkeyKind.Mute) id = HkMute;
            else if (kind == HotkeyKind.Favorite) id = HkFavoriteBase + index;
            else id = HkSceneBase + index;
            return _registeredHotkeys.ContainsKey(id);
        }

        internal AppSettings CloneSettingsForEditing()
        {
            return SettingsStore.Clone(_settings);
        }

        internal AppSettings CloneSettingsFromEditingSafe()
        {
            return SettingsStore.Clone(_settings);
        }

        internal List<AudioDevice> CurrentDeviceSnapshot()
        {
            return new List<AudioDevice>(_devices);
        }

        internal string DeviceRoleSummary()
        {
            return "当前输出：" + (_current != null ? _current.Name : "无") +
                "\r\n设定外放：" + (_roles.Speaker != null ? _roles.Speaker.Name : "未指定") +
                "\r\n设定耳机：" + (_roles.Headphone != null ? _roles.Headphone.Name : "未指定") +
                "\r\n通信输出策略：" + (_settings.FollowCommunications ? "播放切换时同步切换通信设备" : "保留 Windows 原通信设备");
        }

        internal bool CommitSettings(AppSettings proposed, string reason, out string error)
        {
            error = "";
            if (proposed == null) { error = "没有可保存的设置。"; return false; }
            proposed.NormalizeAfterLoad();
            string duplicate = FindHotkeyConflict(proposed);
            if (duplicate != null) { error = duplicate; return false; }
            AppSettings old = _settings;
            List<HotkeySpec> oldSpecs = GetHotkeySpecs(old);
            Dictionary<int, string> oldKeys = new Dictionary<int, string>();
            foreach (HotkeySpec os in oldSpecs) oldKeys[os.Id] = os.Modifiers.ToString() + ":" + os.Key.ToString();
            _settings = proposed;
            try
            {
                RegisterAllHotkeys();
                foreach (HotkeySpec ns in GetHotkeySpecs(proposed))
                {
                    string newKey = ns.Modifiers.ToString() + ":" + ns.Key.ToString();
                    string oldKey;
                    bool existed = oldKeys.TryGetValue(ns.Id, out oldKey);
                    if ((!existed || oldKey != newKey) && !_registeredHotkeys.ContainsKey(ns.Id))
                    {
                        error = "无法注册快捷键 " + Hotkeys.Display(ns.Modifiers, ns.Key) + "（" + ns.Label + "），可能已被其他程序占用。已恢复原设置。";
                        RestoreSettingsAfterFailedCommit(old);
                        return false;
                    }
                }
                if (!SettingsStore.Save(_settings))
                {
                    error = "设置未能写入磁盘，已恢复原设置。详情请查看日志。";
                    RestoreSettingsAfterFailedCommit(old);
                    return false;
                }
                AppLog.Verbose = _settings.DebugMode;
                AppLog.Info("设置", "设置中心已保存：" + (reason ?? "更新设置"));
                InvalidateBase();
                OnUpdateSettingsChanged();
                return true;
            }
            catch (Exception ex)
            {
                error = "应用设置失败：" + ex.Message;
                AppLog.Error("设置", "提交设置中心更改失败", ex);
                RestoreSettingsAfterFailedCommit(old);
                return false;
            }
        }

        private void RestoreSettingsAfterFailedCommit(AppSettings old)
        {
            _settings = old;
            try { RegisterAllHotkeys(); AppLog.Verbose = _settings.DebugMode; } catch { }
        }

        private static string FindHotkeyConflict(AppSettings s)
        {
            List<HotkeySpec> specs = new List<HotkeySpec>();
            specs.Add(new HotkeySpec { Modifiers = s.HotkeyModifiers, Key = s.HotkeyKey, Label = "外放/耳机切换" });
            if (s.CycleHotkeyKey != 0) specs.Add(new HotkeySpec { Modifiers = s.CycleHotkeyModifiers, Key = s.CycleHotkeyKey, Label = "循环切换常用输出" });
            if (s.VolumeUpKey != 0) specs.Add(new HotkeySpec { Modifiers = s.VolumeUpModifiers, Key = s.VolumeUpKey, Label = "提高音量" });
            if (s.VolumeDownKey != 0) specs.Add(new HotkeySpec { Modifiers = s.VolumeDownModifiers, Key = s.VolumeDownKey, Label = "降低音量" });
            if (s.MuteHotkeyKey != 0) specs.Add(new HotkeySpec { Modifiers = s.MuteHotkeyModifiers, Key = s.MuteHotkeyKey, Label = "静音/取消静音" });
            foreach (FavoriteDevice f in s.Favorites)
                if (f.HotkeyKey != 0) specs.Add(new HotkeySpec { Modifiers = f.HotkeyModifiers, Key = f.HotkeyKey, Label = "直达常用输出：" + f.Name });
            foreach (ScenePreset sc in s.Scenes)
                if (sc.HotkeyKey != 0) specs.Add(new HotkeySpec { Modifiers = sc.HotkeyModifiers, Key = sc.HotkeyKey, Label = "场景：" + sc.Name });
            for (int i = 0; i < specs.Count; i++)
            {
                if (!Hotkeys.IsValid(specs[i].Modifiers, specs[i].Key)) return "快捷键设置无效：" + specs[i].Label + "。";
                for (int j = 0; j < i; j++)
                    if ((specs[i].Modifiers & 7u) == (specs[j].Modifiers & 7u) && specs[i].Key == specs[j].Key)
                        return "快捷键冲突：" + Hotkeys.Display(specs[i].Modifiers, specs[i].Key) + " 同时用于“" + specs[j].Label + "”和“" + specs[i].Label + "”。";
            }
            return null;
        }

        private AudioDevice FindConfiguredDevice(string id, string stableId)
        {
            return RoleResolver.FindPinned(_devices, id, stableId);
        }

        private AudioDevice ResolveFavorite(FavoriteDevice favorite)
        {
            if (favorite == null) return null;
            return FindConfiguredDevice(favorite.DeviceId, favorite.StableId);
        }

        private void ActivateFavorite(FavoriteDevice favorite)
        {
            if (_switching) return;
            AudioDevice target = ResolveFavorite(favorite);
            if (target == null)
            {
                string unavailable = "常用输出当前不可用：" + (favorite != null ? favorite.Name : "未知设备");
                ShowToast(false, unavailable);
                AppLog.Warn("收藏", unavailable);
                return;
            }
            SwitchToDevice(target, RoleResolver.ChannelOf(target, _roles));
        }

        private void CycleFavoriteOutput()
        {
            if (_switching) return;
            if (_settings.Favorites.Count == 0)
            {
                ShowToast(false, "还没有常用输出，请在设置中心添加。");
                return;
            }
            int count = _settings.Favorites.Count;
            int start = 0;
            for (int i = 0; i < count; i++)
            {
                AudioDevice currentFavorite = ResolveFavorite(_settings.Favorites[i]);
                if (currentFavorite != null && _current != null && currentFavorite.Id == _current.Id) { start = i + 1; break; }
            }
            AudioDevice target = null;
            for (int off = 0; off < count; off++)
            {
                FavoriteDevice candidate = _settings.Favorites[(start + off) % count];
                AudioDevice device = ResolveFavorite(candidate);
                if (device != null && (_current == null || device.Id != _current.Id)) { target = device; break; }
            }
            if (target == null)
            {
                ShowToast(false, "没有其他可用的常用输出。");
                return;
            }
            SwitchToDevice(target, RoleResolver.ChannelOf(target, _roles));
        }

        private void PopulateCommandMenus()
        {
            if (_miFavorites == null || _miScenes == null) return;
            while (_miFavorites.DropDownItems.Count > 0) _miFavorites.DropDownItems[0].Dispose();
            while (_miScenes.DropDownItems.Count > 0) _miScenes.DropDownItems[0].Dispose();

            foreach (FavoriteDevice favorite in _settings.Favorites)
            {
                FavoriteDevice captured = favorite;
                AudioDevice device = ResolveFavorite(favorite);
                ToolStripMenuItem item = new ToolStripMenuItem(device != null ? device.Name : favorite.Name + "（不可用）");
                item.Enabled = device != null && !_switching;
                if (favorite.HotkeyKey != 0) item.ShortcutKeyDisplayString = Hotkeys.Display(favorite.HotkeyModifiers, favorite.HotkeyKey);
                item.Click += delegate { ActivateFavorite(captured); };
                _miFavorites.DropDownItems.Add(item);
            }
            if (_settings.Favorites.Count == 0)
            {
                ToolStripMenuItem empty = new ToolStripMenuItem("在设置中心添加常用输出") { Enabled = false };
                _miFavorites.DropDownItems.Add(empty);
            }
            else if (_settings.CycleHotkeyKey != 0)
            {
                _miFavorites.DropDownItems.Add(new ToolStripSeparator());
                ToolStripMenuItem cycle = new ToolStripMenuItem("循环切换常用输出");
                cycle.ShortcutKeyDisplayString = Hotkeys.Display(_settings.CycleHotkeyModifiers, _settings.CycleHotkeyKey);
                cycle.Enabled = !_switching;
                cycle.Click += delegate { CycleFavoriteOutput(); };
                _miFavorites.DropDownItems.Add(cycle);
            }

            foreach (ScenePreset scene in _settings.Scenes)
            {
                ScenePreset captured = scene;
                bool available = FindConfiguredDevice(scene.DeviceId, scene.StableId) != null;
                ToolStripMenuItem item = new ToolStripMenuItem(scene.Name + (available ? "" : "（输出不可用）"));
                item.Enabled = available && !_switching;
                if (scene.HotkeyKey != 0) item.ShortcutKeyDisplayString = Hotkeys.Display(scene.HotkeyModifiers, scene.HotkeyKey);
                item.Click += delegate { RunScene(captured); };
                _miScenes.DropDownItems.Add(item);
            }
            if (_settings.Scenes.Count == 0) _miScenes.DropDownItems.Add(new ToolStripMenuItem("在设置中心创建场景预设") { Enabled = false });
        }

        private bool TryResolveCommsPolicy(ScenePreset scene, out bool followComms, out string fixedCommsId, out string error)
        {
            followComms = _settings.FollowCommunications;
            fixedCommsId = null;
            error = "";
            if (scene == null || scene.CommsMode == 0) return true;
            if (scene.CommsMode == 1) { followComms = true; return true; }
            AudioDevice comm = FindConfiguredDevice(scene.CommsDeviceId, scene.CommsStableId);
            if (comm == null)
            {
                error = "场景所需的通信设备当前不可用：" + scene.CommsDeviceName;
                return false;
            }
            followComms = false;
            fixedCommsId = comm.Id;
            return true;
        }

        internal void RunScene(ScenePreset scene)
        {
            RunSceneCore(scene, null);
        }

        private void RunSceneCore(ScenePreset scene, Action<bool, string> externalDone)
        {
            if (scene == null) { if (externalDone != null) externalDone(false, "场景不存在。"); return; }
            if (_switching) { if (externalDone != null) externalDone(false, "正在切换输出，请稍后重试。"); return; }
            AudioDevice target = FindConfiguredDevice(scene.DeviceId, scene.StableId);
            if (target == null)
            {
                string message = "场景“" + scene.Name + "”的目标输出当前不可用。";
                ShowToast(false, message);
                AppLog.Warn("场景", message);
                if (externalDone != null) externalDone(false, message);
                return;
            }
            _sceneActionWarning = "";
            AppLog.Info("场景", "执行“" + scene.Name + "” → " + target.Name + " | 音量=" + (scene.VolumePercent < 0 ? "保持" : scene.VolumePercent + "%") +
                " | 静音=" + (scene.MuteMode == 1 ? "是" : scene.MuteMode == 2 ? "否" : "保持") + " | 通信策略=" + scene.CommsMode);
            ScenePreset captured = scene;
            Action<bool, string> finished = delegate(bool ok, string message)
            {
                if (!ok)
                {
                    AppLog.Warn("场景", "“" + captured.Name + "”未完成：" + message);
                    if (externalDone != null) externalDone(false, message);
                    return;
                }
                if (string.IsNullOrEmpty(_sceneActionWarning))
                {
                    ShowToast(true, "场景已应用：" + captured.Name);
                    AppLog.Info("场景", "完成“" + captured.Name + "”。");
                    if (externalDone != null) externalDone(true, "场景“" + captured.Name + "”已应用。");
                }
                else
                {
                    ShowToast(false, "场景输出已切换，但" + _sceneActionWarning);
                    AppLog.Warn("场景", "“" + captured.Name + "”部分完成：" + _sceneActionWarning);
                    if (externalDone != null) externalDone(false, "场景输出已切换，但" + _sceneActionWarning);
                }
            };
            SwitchToDevice(target, RoleResolver.ChannelOf(target, _roles), finished, scene);
        }

        internal void RunSceneById(string id)
        {
            foreach (ScenePreset scene in _settings.Scenes)
                if (scene.Id == id) { RunScene(scene); return; }
        }

        private void ApplySceneAudioActions(ScenePreset scene)
        {
            _sceneActionWarning = "";
            bool action = false;
            if (_current == null) { _sceneActionWarning = "当前输出不可用，音量/静音未调整。"; return; }
            if (scene.VolumePercent >= 0)
            {
                action = true;
                float v = Math.Max(0, Math.Min(100, scene.VolumePercent)) / 100f;
                if (!_audio.TrySetVolume(v)) _sceneActionWarning = "音量未能设置为 " + scene.VolumePercent + "%。";
            }
            if (scene.MuteMode == 1 || scene.MuteMode == 2)
            {
                action = true;
                bool wantMute = scene.MuteMode == 1;
                if (!_audio.TrySetMute(wantMute))
                {
                    if (_sceneActionWarning.Length > 0) _sceneActionWarning += " ";
                    _sceneActionWarning += (wantMute ? "静音" : "取消静音") + "未生效。";
                }
            }
            if (action)
            {
                RefreshVolumeState();
                InvalidateDynamicAll();
                AppLog.Info("场景", "音量/静音动作完成" + (string.IsNullOrEmpty(_sceneActionWarning) ? "。" : "（有警告：" + _sceneActionWarning + "）。"));
            }
        }

        private void ShowSettingsCenter()
        {
            if (IsDisposed || _cleanedUp) return;
            if (_settingsCenter != null && !_settingsCenter.IsDisposed) { _settingsCenter.Activate(); return; }
            if (!Visible) ShowFromTray();
            AppSettings working = SettingsStore.Clone(_settings);
            using (SettingsCenterForm dialog = new SettingsCenterForm(this, working))
            {
                _settingsCenter = dialog;
                try { dialog.ShowDialog(this); }
                finally { _settingsCenter = null; }
            }
            if (!_cleanedUp && !IsDisposed)
            {
                RefreshSnapshot(false, "settings-closed");
                InvalidateDynamicAll();
            }
        }

        internal void CenterOpenSystemSounds() { OpenSystemSoundSettings(); }
        internal void CenterOpenLogFolder() { OpenLogFolder(); }
    }
}
