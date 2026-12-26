using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SoundRoute
{
    public partial class MainForm
    {
        private static string JStr(string value)
        {
            return "\"" + CommandLine.JsonEscape(value ?? "") + "\"";
        }

        private static string JDeviceRef(AudioDevice d)
        {
            if (d == null) return "null";
            return "{\"id\":" + JStr(d.Id) + ",\"name\":" + JStr(d.Name) + "}";
        }

        internal void DispatchAutomation(CommandRequest req, Action<CommandReply> done)
        {
            if (done == null) return;
            if (_cleanedUp || IsDisposed) { done(AutomationServer.MakeReply(req, false, 4, "声路正在退出。", null)); return; }
            string cmd = (req.Command ?? "").Trim().ToLowerInvariant();
            string[] args = req.Args ?? new string[0];
            try
            {
                if (cmd == "list" || cmd == "devices") { AutomationList(req, done); return; }
                if (cmd == "status") { AutomationStatus(req, done); return; }
                if (cmd == "scenes") { AutomationScenes(req, done); return; }
                if (cmd == "switch") { AutomationSwitch(req, done, args); return; }
                if (cmd == "favorite") { AutomationFavorite(req, done, args); return; }
                if (cmd == "scene") { AutomationScene(req, done, args); return; }
                if (cmd == "volume") { AutomationVolume(req, done, args); return; }
                if (cmd == "mute") { AutomationMute(req, done, args); return; }
                if (cmd == "policy") { AutomationPolicy(req, done, args); return; }
                if (cmd == "update") { AutomationUpdate(req, done, args); return; }
                done(AutomationServer.MakeReply(req, false, 2, "未知命令：" + cmd + "。请使用 --help 查看用法。", null));
            }
            catch (Exception ex)
            {
                AppLog.Error("命令", "执行本地命令异常：" + cmd, ex);
                done(AutomationServer.MakeReply(req, false, 4, "执行命令时发生异常：" + ex.Message, null));
            }
        }

        private static void FinishAutomation(CommandRequest req, Action<CommandReply> done, bool ok, int code, string message, string dataJson, string plain)
        {
            done(AutomationServer.MakeReply(req, ok, code, message, dataJson, plain));
        }

        private string DeviceAutomationJson(AudioDevice d)
        {
            AudioChannel guess = DeviceClassifier.Guess(d);
            AudioChannel role = RoleResolver.ChannelOf(d, _roles);
            return "{\"id\":" + JStr(d.Id) + ",\"stableId\":" + JStr(d.StableId) + ",\"name\":" + JStr(d.Name) +
                ",\"isVirtual\":" + (d.IsVirtual ? "true" : "false") + ",\"classifier\":" + JStr(guess.ToString()) +
                ",\"role\":" + JStr(role.ToString()) + ",\"isCurrent\":" + (_current != null && _current.Id == d.Id ? "true" : "false") + "}";
        }

        private void AutomationList(CommandRequest req, Action<CommandReply> done)
        {
            List<AudioDevice> devices = new List<AudioDevice>(_devices);
            StringBuilder js = new StringBuilder();
            StringBuilder text = new StringBuilder();
            text.Append("当前输出：").Append(_current != null ? _current.Name : "无").Append("\r\n");
            text.Append("播放设备（").Append(devices.Count.ToString(CultureInfo.InvariantCulture)).Append("）：\r\n");
            for (int i = 0; i < devices.Count; i++)
            {
                AudioDevice d = devices[i];
                if (i > 0) js.Append(",");
                js.Append(DeviceAutomationJson(d));
                bool current = _current != null && _current.Id == d.Id;
                string role = RoleResolver.ChannelOf(d, _roles).ToString();
                text.Append(current ? "  * [当前] " : "    ").Append(d.Name);
                if (role != "Other") text.Append("  [").Append(role == "Speaker" ? "外放" : "耳机").Append("]");
                if (d.IsVirtual) text.Append("  [虚拟]");
                text.Append("\r\n      ").Append(d.Id).Append("\r\n");
            }
            string data = "{\"current\":" + JDeviceRef(_current) + ",\"count\":" + devices.Count.ToString(CultureInfo.InvariantCulture) + ",\"devices\":[" + js + "]}";
            FinishAutomation(req, done, true, 0, "播放设备列表", data, text.ToString().TrimEnd('\r', '\n'));
        }

        private void AutomationStatus(CommandRequest req, Action<CommandReply> done)
        {
            float vol; bool muted;
            bool hasVolume = _audio.TryGetVolume(out vol, out muted);
            int pct = hasVolume ? (int)Math.Round(Math.Max(0f, Math.Min(1f, vol)) * 100f) : 0;
            string version;
            version = UpdateBuildInfo.ProductVersion ?? "";
            StringBuilder js = new StringBuilder();
            js.Append("{\"version\":").Append(JStr(version)).Append(",\"current\":").Append(JDeviceRef(_current));
            js.Append(",\"volumePercent\":").Append(hasVolume ? pct.ToString(CultureInfo.InvariantCulture) : "null");
            js.Append(",\"muted\":").Append(hasVolume ? (muted ? "true" : "false") : "null");
            js.Append(",\"switching\":").Append(_switching ? "true" : "false");
            js.Append(",\"roles\":{\"speaker\":").Append(JDeviceRef(_roles != null ? _roles.Speaker : null));
            js.Append(",\"headphone\":").Append(JDeviceRef(_roles != null ? _roles.Headphone : null)).Append("}");
            js.Append(",\"followCommunications\":").Append(_settings.FollowCommunications ? "true" : "false");
            js.Append(",\"registeredHotkeys\":").Append(_registeredHotkeys.Count.ToString(CultureInfo.InvariantCulture));
            js.Append(",\"update\":").Append(UpdateAutomationJson()).Append("}");
            StringBuilder text = new StringBuilder();
            text.Append("声路 SoundRoute ").Append(version).Append("\r\n");
            text.Append("当前输出：").Append(_current != null ? _current.Name : "无").Append("\r\n");
            text.Append("音量：").Append(hasVolume ? pct + "%" + (muted ? "（已静音）" : "") : "暂不可用").Append("\r\n");
            text.Append("外放：").Append(_roles.Speaker != null ? _roles.Speaker.Name : "未指定").Append("\r\n");
            text.Append("耳机：").Append(_roles.Headphone != null ? _roles.Headphone.Name : "未指定").Append("\r\n");
            text.Append("通信设备策略：").Append(_settings.FollowCommunications ? "跟随播放输出" : "保留原通信设备").Append("\r\n");
            text.Append("已注册快捷键：").Append(_registeredHotkeys.Count.ToString(CultureInfo.InvariantCulture)).Append(" 条").Append(_switching ? "；正在切换输出…" : "");
            FinishAutomation(req, done, true, 0, "声路运行状态", js.ToString(), text.ToString());
        }

        private static string SceneDataJson(ScenePreset s, AudioDevice target, bool registered)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("{\"id\":").Append(JStr(s.Id)).Append(",\"name\":").Append(JStr(s.Name));
            sb.Append(",\"available\":").Append(target != null ? "true" : "false");
            sb.Append(",\"target\":").Append(target != null ? JDeviceRef(target) : "{\"id\":" + JStr(s.DeviceId) + ",\"name\":" + JStr(s.DeviceName) + "}");
            sb.Append(",\"volumePercent\":").Append(s.VolumePercent >= 0 ? s.VolumePercent.ToString(CultureInfo.InvariantCulture) : "null");
            sb.Append(",\"mute\":").Append(JStr(s.MuteMode == 1 ? "mute" : s.MuteMode == 2 ? "unmute" : "keep"));
            sb.Append(",\"communications\":").Append(JStr(s.CommsMode == 1 ? "follow-output" : s.CommsMode == 2 ? "fixed" : "global"));
            if (s.CommsMode == 2) sb.Append(",\"communicationsDevice\":{\"id\":").Append(JStr(s.CommsDeviceId)).Append(",\"name\":").Append(JStr(s.CommsDeviceName)).Append("}");
            sb.Append(",\"hotkey\":").Append(s.HotkeyKey != 0 ? JStr(Hotkeys.Display(s.HotkeyModifiers, s.HotkeyKey)) : "null");
            sb.Append(",\"hotkeyRegistered\":").Append(registered ? "true" : "false").Append("}");
            return sb.ToString();
        }

        private static string ScenePlainLine(ScenePreset s, AudioDevice target, bool registered, int index)
        {
            string line = "  " + (index + 1).ToString(CultureInfo.InvariantCulture) + ". " + s.Name + " → " + (target != null ? target.Name : s.DeviceName + "（不可用）");
            if (s.VolumePercent >= 0) line += " | 音量 " + s.VolumePercent + "%"; else line += " | 音量保持";
            line += s.MuteMode == 1 ? " | 静音" : s.MuteMode == 2 ? " | 取消静音" : " | 静音保持";
            line += s.CommsMode == 1 ? " | 通信跟随输出" : s.CommsMode == 2 ? " | 通信固定 " + s.CommsDeviceName : " | 通信跟随全局";
            if (s.HotkeyKey != 0) line += " | 快捷键 " + Hotkeys.Display(s.HotkeyModifiers, s.HotkeyKey) + (registered ? "" : "（未生效）");
            return line;
        }

        private void AutomationScenes(CommandRequest req, Action<CommandReply> done)
        {
            StringBuilder js = new StringBuilder();
            StringBuilder text = new StringBuilder();
            text.Append("场景预设（").Append(_settings.Scenes.Count.ToString(CultureInfo.InvariantCulture)).Append("）：");
            for (int i = 0; i < _settings.Scenes.Count; i++)
            {
                ScenePreset s = _settings.Scenes[i];
                AudioDevice target = FindConfiguredDevice(s.DeviceId, s.StableId);
                bool registered = s.HotkeyKey != 0 && IsHotkeyRegistered(HotkeyKind.Scene, i);
                if (i > 0) js.Append(",");
                js.Append(SceneDataJson(s, target, registered));
                text.Append("\r\n").Append(ScenePlainLine(s, target, registered, i));
            }
            if (_settings.Scenes.Count == 0) text.Append("\r\n  尚未创建场景，可在声路的“设置中心 → 场景预设”中添加。");
            FinishAutomation(req, done, true, 0, "场景预设", "{\"count\":" + _settings.Scenes.Count.ToString(CultureInfo.InvariantCulture) + ",\"scenes\":[" + js + "]}", text.ToString());
        }

        private AudioDevice ResolveDeviceQuery(string query, out string error)
        {
            error = "";
            query = (query ?? "").Trim();
            if (query.Length == 0) { error = "请指定目标播放设备（名称、ID，或 speaker / headphone）。"; return null; }
            string lower = query.ToLowerInvariant();
            if (lower == "speaker" || lower == "外放" || query == "扬声器")
            {
                if (_roles.Speaker == null) { error = "当前没有可用的外放扬声器。"; return null; }
                return _roles.Speaker;
            }
            if (lower == "headphone" || lower == "耳机")
            {
                if (_roles.Headphone == null) { error = "当前没有可用的耳机。"; return null; }
                return _roles.Headphone;
            }
            List<AudioDevice> matches = new List<AudioDevice>();
            foreach (AudioDevice d in _devices)
                if (string.Equals(d.Id, query, StringComparison.OrdinalIgnoreCase) || string.Equals(d.StableId, query, StringComparison.OrdinalIgnoreCase)) return d;
            foreach (AudioDevice d in _devices)
                if (string.Equals((d.Name ?? "").Trim(), query, StringComparison.OrdinalIgnoreCase)) matches.Add(d);
            if (matches.Count == 1) return matches[0];
            if (matches.Count > 1) { error = "有多台设备同名：" + query + "，请改用设备 ID 或别名 speaker / headphone。"; return null; }
            foreach (AudioDevice d in _devices)
                if ((d.Name ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) matches.Add(d);
            if (matches.Count == 1) return matches[0];
            if (matches.Count > 1) { error = "匹配到多台播放设备，请指定更完整的名称或设备 ID。"; return null; }
            error = "没有找到可用的播放设备：" + query;
            return null;
        }

        private void AutomationSwitch(CommandRequest req, Action<CommandReply> done, string[] args)
        {
            if (args.Length == 0) { FinishAutomation(req, done, false, 2, "用法：SoundRoute.exe switch <设备名称|ID|speaker|headphone>", null, null); return; }
            string err;
            AudioDevice target = ResolveDeviceQuery(string.Join(" ", args), out err);
            if (target == null) { FinishAutomation(req, done, false, 3, err, null, null); return; }
            RunAutomatedSwitch(req, done, target);
        }

        private void AutomationFavorite(CommandRequest req, Action<CommandReply> done, string[] args)
        {
            if (_switching) { FinishAutomation(req, done, false, 3, "正在切换输出，请稍后重试。", null, null); return; }
            if (args.Length == 0) { FinishAutomation(req, done, false, 2, "用法：SoundRoute.exe favorite <常用输出名称|设备ID>", null, null); return; }
            string q = string.Join(" ", args).Trim();
            FavoriteDevice found = null;
            int count = 0;
            foreach (FavoriteDevice f in _settings.Favorites)
            {
                if (f.DeviceId == q || f.StableId == q || string.Equals(f.Name, q, StringComparison.OrdinalIgnoreCase)) { found = f; count++; }
            }
            if (count > 1)
            {
                foreach (FavoriteDevice f in _settings.Favorites)
                    if (f.DeviceId == q || f.StableId == q) { found = f; count = 1; break; }
            }
            if (found == null)
            {
                foreach (FavoriteDevice f in _settings.Favorites)
                    if ((f.Name ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) { found = f; count++; }
            }
            if (found == null || count != 1) { FinishAutomation(req, done, false, 3, found == null ? "没有找到常用输出：" + q : "匹配到多个常用输出，请使用更完整的名称。", null, null); return; }
            AudioDevice target = ResolveFavorite(found);
            if (target == null) { FinishAutomation(req, done, false, 3, "常用输出当前不可用：" + found.Name, null, null); return; }
            RunAutomatedSwitch(req, done, target);
        }

        private void RunAutomatedSwitch(CommandRequest req, Action<CommandReply> done, AudioDevice target)
        {
            if (_switching) { FinishAutomation(req, done, false, 3, "正在切换输出，请稍后重试。", null, null); return; }
            bool wasCurrent = _current != null && _current.Id == target.Id;
            AudioDevice previous = _current;
            AudioChannel channel = RoleResolver.ChannelOf(target, _roles);
            string targetId = target.Id, targetName = target.Name;
            AppLog.Info("命令", "命令行请求切换到 " + targetName);
            SwitchToDevice(target, channel, delegate(bool ok, string msg)
            {
                string human;
                if (ok)
                {
                    if (wasCurrent) human = "已经是当前输出：" + targetName + "。";
                    else if (msg != null && msg.StartsWith("已切换到", StringComparison.Ordinal)) human = "已切换到 " + targetName + "。";
                    else human = "已切换到 " + targetName + "（" + (msg ?? "完成").TrimEnd('。') + "）。";
                }
                else human = "切换失败：" + (msg ?? "未知错误");
                string data = "{\"status\":" + JStr(wasCurrent ? "already" : ok ? "switched" : "failed") + ",\"previous\":" + JDeviceRef(previous) +
                    ",\"target\":{\"id\":" + JStr(targetId) + ",\"name\":" + JStr(targetName) + "},\"role\":" + JStr(channel.ToString()) + "}";
                FinishAutomation(req, done, ok, ok ? 0 : 3, human, data, human);
            });
        }

        private void AutomationScene(CommandRequest req, Action<CommandReply> done, string[] args)
        {
            if (_switching) { FinishAutomation(req, done, false, 3, "正在切换输出，请稍后重试。", null, null); return; }
            if (args.Length == 0) { FinishAutomation(req, done, false, 2, "用法：SoundRoute.exe scene <场景名称|ID>", null, null); return; }
            string q = string.Join(" ", args).Trim();
            ScenePreset found = null;
            int count = 0;
            foreach (ScenePreset s in _settings.Scenes)
            {
                if (s.Id == q) { found = s; count = 1; break; }
                if (string.Equals(s.Name, q, StringComparison.OrdinalIgnoreCase)) { found = s; count++; }
            }
            if (count == 0)
            {
                foreach (ScenePreset s in _settings.Scenes)
                    if ((s.Name ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) { found = s; count++; }
            }
            if (found == null || count != 1)
            {
                FinishAutomation(req, done, false, 2, found == null ? "没有找到场景：" + q + "。可用 scenes 查看。" : "匹配到多个场景，请指定更完整的名称。", null, null);
                return;
            }
            ScenePreset captured = found;
            RunSceneCore(captured, delegate(bool ok, string msg)
            {
                string data = "{\"status\":" + JStr(ok ? "applied" : "failed") + ",\"scene\":" + SceneDataJson(captured, FindConfiguredDevice(captured.DeviceId, captured.StableId), captured.HotkeyKey != 0 && IsHotkeyRegistered(HotkeyKind.Scene, _settings.Scenes.IndexOf(captured))) + "}";
                FinishAutomation(req, done, ok, ok ? 0 : 3, msg ?? "", data, msg ?? "");
            });
        }

        private void AutomationVolume(CommandRequest req, Action<CommandReply> done, string[] args)
        {
            if (_switching) { FinishAutomation(req, done, false, 3, "正在切换输出，请稍后重试。", null, null); return; }
            if (args.Length == 0 || args.Length > 2) { FinishAutomation(req, done, false, 2, "用法：SoundRoute.exe volume <0-100 | +N | -N | up | down> [步长]", null, null); return; }
            float current; bool muted;
            if (!_audio.TryGetVolume(out current, out muted)) { FinishAutomation(req, done, false, 3, "当前输出不可用，无法读取音量。", null, null); return; }
            int cur = (int)Math.Round(Math.Max(0f, Math.Min(1f, current)) * 100f);
            string a = (args[0] ?? "").Trim().ToLowerInvariant();
            int target;
            if (a == "up" || a == "down")
            {
                int step = 2;
                if (args.Length == 2 && (!int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out step) || step < 1 || step > 100))
                { FinishAutomation(req, done, false, 2, "音量步长必须是 1 到 100 的整数。", null, null); return; }
                target = cur + (a == "up" ? step : -step);
            }
            else if (a.StartsWith("+", StringComparison.Ordinal) || a.StartsWith("-", StringComparison.Ordinal))
            {
                int delta;
                if (!int.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out delta))
                { FinishAutomation(req, done, false, 2, "无效的音量增量：" + a, null, null); return; }
                target = cur + delta;
            }
            else
            {
                if (!int.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out target) || target < 0 || target > 100)
                { FinishAutomation(req, done, false, 2, "音量必须是 0 到 100 的整数。", null, null); return; }
            }
            target = Math.Max(0, Math.Min(100, target));
            bool ok = false;
            try { ok = _audio.TrySetVolume(target / 100f); } catch { ok = false; }
            if (!ok)
            {
                AppLog.Warn("命令", "设置音量 " + target + "% 失败。");
                FinishAutomation(req, done, false, 3, "当前输出设备未接受这次音量设置。", null, null);
                return;
            }
            bool unmuted = false; bool warning = false;
            if (muted && target > 0)
            {
                try { unmuted = _audio.TrySetMute(false); } catch { unmuted = false; }
                if (!unmuted) warning = true;
            }
            _hasPendingVolume = false;
            RefreshVolumeState();
            InvalidateDynamicAll();
            AppLog.Info("命令", "命令行设置音量 → " + target + "%" + (muted && target > 0 ? (unmuted ? "（已取消静音）" : "（取消静音未生效）") : ""));
            string human = "音量 " + target + "%（" + (_current != null ? _current.Name : "当前输出") + "）" + (muted && target > 0 ? (unmuted ? "，已取消静音" : "，但取消静音未生效") : "") + "。";
            string data = "{\"volumePercent\":" + target.ToString(CultureInfo.InvariantCulture) + ",\"muted\":" + (_muted ? "true" : "false") + ",\"warning\":" + JStr(warning ? "取消静音未生效" : "") + ",\"device\":" + JDeviceRef(_current) + "}";
            FinishAutomation(req, done, true, 0, human, data, human);
        }

        private void AutomationMute(CommandRequest req, Action<CommandReply> done, string[] args)
        {
            if (_switching) { FinishAutomation(req, done, false, 3, "正在切换输出，请稍后重试。", null, null); return; }
            if (args.Length > 1) { FinishAutomation(req, done, false, 2, "用法：SoundRoute.exe mute [on|off|toggle]", null, null); return; }
            string a = args.Length == 0 ? "toggle" : (args[0] ?? "").Trim().ToLowerInvariant();
            if (a != "toggle" && a != "on" && a != "off") { FinishAutomation(req, done, false, 2, "静音参数必须是 on、off 或 toggle。", null, null); return; }
            float vol; bool muted;
            if (!_audio.TryGetVolume(out vol, out muted)) { FinishAutomation(req, done, false, 3, "当前输出不可用，无法读取静音状态。", null, null); return; }
            bool want = a == "toggle" ? !muted : a == "on";
            bool ok = false;
            try { ok = _audio.TrySetMute(want); } catch { ok = false; }
            if (!ok)
            {
                AppLog.Warn("命令", "命令行" + (want ? "静音" : "取消静音") + "失败。");
                FinishAutomation(req, done, false, 3, "当前输出设备未接受这次静音设置。", null, null);
                return;
            }
            RefreshVolumeState();
            InvalidateDynamicAll();
            int percent = (int)Math.Round(Math.Max(0f, Math.Min(1f, _volume)) * 100f);
            AppLog.Info("命令", "命令行" + (want ? "静音" : "取消静音") + " | 音量=" + percent + "%");
            string human = (want ? "已静音" : "已取消静音") + "（" + (_current != null ? _current.Name : "当前输出") + "）。";
            string data = "{\"muted\":" + (want ? "true" : "false") + ",\"volumePercent\":" + percent.ToString(CultureInfo.InvariantCulture) + ",\"device\":" + JDeviceRef(_current) + "}";
            FinishAutomation(req, done, true, 0, human, data, human);
        }

        private void AutomationPolicy(CommandRequest req, Action<CommandReply> done, string[] args)
        {
            if (args.Length != 1) { FinishAutomation(req, done, false, 2, "用法：SoundRoute.exe policy <follow|keep>", null, null); return; }
            string a = (args[0] ?? "").Trim().ToLowerInvariant();
            if (a != "follow" && a != "keep") { FinishAutomation(req, done, false, 2, "通信策略必须是 follow（随播放输出切换）或 keep（保留原通信设备）。", null, null); return; }
            bool want = a == "follow";
            if (_settings.FollowCommunications == want)
            {
                string same = "通信设备策略未变化：" + (want ? "跟随播放输出。" : "保留原通信设备。");
                FinishAutomation(req, done, true, 0, same, "{\"followCommunications\":" + (want ? "true" : "false") + "}", same);
                return;
            }
            AppSettings c = SettingsStore.Clone(_settings);
            c.FollowCommunications = want;
            string err;
            if (!CommitSettings(c, "命令行通信策略 → " + (want ? "跟随播放输出" : "保留原通信设备"), out err))
            { FinishAutomation(req, done, false, 5, err, null, null); return; }
            string human = "通信设备策略已设为：" + (want ? "跟随播放输出。" : "保留原通信设备。");
            FinishAutomation(req, done, true, 0, human, "{\"followCommunications\":" + (want ? "true" : "false") + "}", human);
        }
    }
}
