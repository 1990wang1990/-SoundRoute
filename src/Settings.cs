using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Microsoft.Win32;

namespace SoundRoute
{
    [DataContract]
    public sealed class FavoriteDevice
    {
        [DataMember] public string DeviceId { get; set; }
        [DataMember] public string StableId { get; set; }
        [DataMember] public string Name { get; set; }
        [DataMember] public uint HotkeyModifiers { get; set; }
        [DataMember] public int HotkeyKey { get; set; }

        public FavoriteDevice()
        {
            DeviceId = "";
            StableId = "";
            Name = "";
        }
    }

    [DataContract]
    public sealed class ScenePreset
    {
        [DataMember] public string Id { get; set; }
        [DataMember] public string Name { get; set; }
        [DataMember] public string DeviceId { get; set; }
        [DataMember] public string StableId { get; set; }
        [DataMember] public string DeviceName { get; set; }
        [DataMember] public int VolumePercent { get; set; }
        [DataMember] public int MuteMode { get; set; }
        [DataMember] public int CommsMode { get; set; }
        [DataMember] public string CommsDeviceId { get; set; }
        [DataMember] public string CommsStableId { get; set; }
        [DataMember] public string CommsDeviceName { get; set; }
        [DataMember] public uint HotkeyModifiers { get; set; }
        [DataMember] public int HotkeyKey { get; set; }

        public ScenePreset()
        {
            Id = "";
            Name = "";
            DeviceId = "";
            StableId = "";
            DeviceName = "";
            VolumePercent = -1;
            CommsDeviceId = "";
            CommsStableId = "";
            CommsDeviceName = "";
        }
    }

    public static class Hotkeys
    {
        public static bool IsValid(uint modifiers, int key)
        {
            uint mods = modifiers & 7u;
            return key != 0 && (modifiers & ~7u) == 0 && (mods & 3u) != 0;
        }

        public static bool IsOptionalValid(uint modifiers, int key)
        {
            return key == 0 ? modifiers == 0 : IsValid(modifiers, key);
        }

        public static string Display(uint modifiers, int key)
        {
            if (key == 0) return "未设置";
            return MainForm.HotkeyDisplayFor(modifiers, key);
        }
    }

    [DataContract]
    public sealed class AppSettings
    {
        [DataMember] public int Version { get; set; }
        [DataMember] public string SpeakerId { get; set; }
        [DataMember] public string SpeakerStableId { get; set; }
        [DataMember] public string SpeakerName { get; set; }
        [DataMember] public string HeadphoneId { get; set; }
        [DataMember] public string HeadphoneStableId { get; set; }
        [DataMember] public string HeadphoneName { get; set; }
        [DataMember] public bool AutoStart { get; set; }
        [DataMember] public bool StartMinimized { get; set; }
        [DataMember] public bool CloseToTray { get; set; }
        [DataMember] public bool ShowNotifications { get; set; }
        [DataMember] public bool AutoUpdate { get; set; }
        [DataMember] public uint HotkeyModifiers { get; set; }
        [DataMember] public int HotkeyKey { get; set; }
        [DataMember] public bool DebugMode { get; set; }
        [DataMember] public bool FollowCommunications { get; set; }
        [DataMember] public uint CycleHotkeyModifiers { get; set; }
        [DataMember] public int CycleHotkeyKey { get; set; }
        [DataMember] public uint VolumeUpModifiers { get; set; }
        [DataMember] public int VolumeUpKey { get; set; }
        [DataMember] public uint VolumeDownModifiers { get; set; }
        [DataMember] public int VolumeDownKey { get; set; }
        [DataMember] public uint MuteHotkeyModifiers { get; set; }
        [DataMember] public int MuteHotkeyKey { get; set; }
        [DataMember] public List<FavoriteDevice> Favorites { get; set; }
        [DataMember] public List<ScenePreset> Scenes { get; set; }

        public AppSettings()
        {
            Version = 2;
            SpeakerId = "";
            SpeakerStableId = "";
            SpeakerName = "";
            HeadphoneId = "";
            HeadphoneStableId = "";
            HeadphoneName = "";
            AutoStart = false;
            StartMinimized = false;
            CloseToTray = true;
            ShowNotifications = true;
            AutoUpdate = true;
            HotkeyModifiers = 0x0003; // MOD_CONTROL | MOD_ALT
            HotkeyKey = 0x53;        // S
            DebugMode = false;
            FollowCommunications = true;
            CycleHotkeyModifiers = 0x0003;
            CycleHotkeyKey = 0x44;   // D
            VolumeUpModifiers = 0x0003;
            VolumeUpKey = 0x26;      // Up
            VolumeDownModifiers = 0x0003;
            VolumeDownKey = 0x28;    // Down
            MuteHotkeyModifiers = 0x0003;
            MuteHotkeyKey = 0x4D;    // M
            Favorites = new List<FavoriteDevice>();
            Scenes = new List<ScenePreset>();
        }

        public void NormalizeAfterLoad()
        {
            if (Version < 1)
            {
                CloseToTray = true;
                ShowNotifications = true;
                Version = 1;
            }
            if (SpeakerId == null) SpeakerId = "";
            if (SpeakerStableId == null) SpeakerStableId = "";
            if (SpeakerName == null) SpeakerName = "";
            if (HeadphoneId == null) HeadphoneId = "";
            if (HeadphoneStableId == null) HeadphoneStableId = "";
            if (HeadphoneName == null) HeadphoneName = "";
            if (HotkeyKey == 0 || (HotkeyModifiers & 0x0007) == 0 || (HotkeyModifiers & ~0x0007u) != 0)
            {
                HotkeyModifiers = 0x0003;
                HotkeyKey = 0x53;
            }
            if (Version < 3)
            {
                // Version 2 always followed the communications role. Keep that behavior
                // when upgrading older files, whose missing bool would otherwise be false.
                FollowCommunications = true;
                CycleHotkeyModifiers = 0x0003; CycleHotkeyKey = 0x44;
                VolumeUpModifiers = 0x0003; VolumeUpKey = 0x26;
                VolumeDownModifiers = 0x0003; VolumeDownKey = 0x28;
                MuteHotkeyModifiers = 0x0003; MuteHotkeyKey = 0x4D;
                Version = 3;
            }
            if (Favorites == null) Favorites = new List<FavoriteDevice>();
            if (Scenes == null) Scenes = new List<ScenePreset>();
            if (Favorites.Count > 8) Favorites.RemoveRange(8, Favorites.Count - 8);
            if (Scenes.Count > 8) Scenes.RemoveRange(8, Scenes.Count - 8);
            for (int i = Favorites.Count - 1; i >= 0; i--)
            {
                FavoriteDevice f = Favorites[i];
                if (f == null || (string.IsNullOrEmpty(f.DeviceId) && string.IsNullOrEmpty(f.StableId))) { Favorites.RemoveAt(i); continue; }
                if (f.DeviceId == null) f.DeviceId = "";
                if (f.StableId == null) f.StableId = "";
                if (f.Name == null) f.Name = "";
                if (!Hotkeys.IsOptionalValid(f.HotkeyModifiers, f.HotkeyKey)) { f.HotkeyModifiers = 0; f.HotkeyKey = 0; }
            }
            for (int i = Scenes.Count - 1; i >= 0; i--)
            {
                ScenePreset s = Scenes[i];
                if (s == null || (string.IsNullOrEmpty(s.DeviceId) && string.IsNullOrEmpty(s.StableId))) { Scenes.RemoveAt(i); continue; }
                if (string.IsNullOrEmpty(s.Id)) s.Id = Guid.NewGuid().ToString("N");
                if (s.Name == null) s.Name = "";
                if (s.DeviceId == null) s.DeviceId = "";
                if (s.StableId == null) s.StableId = "";
                if (s.DeviceName == null) s.DeviceName = "";
                if (s.CommsDeviceId == null) s.CommsDeviceId = "";
                if (s.CommsStableId == null) s.CommsStableId = "";
                if (s.CommsDeviceName == null) s.CommsDeviceName = "";
                if (s.VolumePercent < 0) s.VolumePercent = -1;
                if (s.VolumePercent > 100) s.VolumePercent = 100;
                if (s.MuteMode < 0 || s.MuteMode > 2) s.MuteMode = 0;
                if (s.CommsMode < 0 || s.CommsMode > 2) s.CommsMode = 0;
                if (!Hotkeys.IsOptionalValid(s.HotkeyModifiers, s.HotkeyKey)) { s.HotkeyModifiers = 0; s.HotkeyKey = 0; }
            }
            if (!Hotkeys.IsOptionalValid(CycleHotkeyModifiers, CycleHotkeyKey)) { CycleHotkeyModifiers = 0; CycleHotkeyKey = 0; }
            if (!Hotkeys.IsOptionalValid(VolumeUpModifiers, VolumeUpKey)) { VolumeUpModifiers = 0; VolumeUpKey = 0; }
            if (!Hotkeys.IsOptionalValid(VolumeDownModifiers, VolumeDownKey)) { VolumeDownModifiers = 0; VolumeDownKey = 0; }
            if (!Hotkeys.IsOptionalValid(MuteHotkeyModifiers, MuteHotkeyKey)) { MuteHotkeyModifiers = 0; MuteHotkeyKey = 0; }
            if (Version < 5)
            {
                // Opt into signed automatic updates when upgrading existing profiles.
                // An explicit later opt-out is preserved because Version is already 5.
                AutoUpdate = true;
                Version = 5;
            }
            Version = 5;
        }
    }

    public static class SettingsStore
    {
        public static string DataDirectory
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SoundRoute");
            }
        }

        public static string SettingsPath
        {
            get { return Path.Combine(DataDirectory, "settings.json"); }
        }

        public static AppSettings Load()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return new AppSettings();
                using (FileStream fs = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(AppSettings));
                    AppSettings s = ser.ReadObject(fs) as AppSettings;
                    if (s == null) return new AppSettings();
                    s.NormalizeAfterLoad();
                    return s;
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("设置", "读取设置失败，本次使用默认值", ex);
                return new AppSettings();
            }
        }

        public static bool Save(AppSettings settings)
        {
            string stage = "准备";
            try
            {
                stage = "创建配置目录";
                Directory.CreateDirectory(DataDirectory);
                string tmp = SettingsPath + ".tmp";
                stage = "写入临时文件";
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(AppSettings));
                    ser.WriteObject(fs, settings);
                    fs.Flush(true);
                }
                string backup = SettingsPath + ".bak";
                stage = "原子替换正式配置";
                try
                {
                    if (File.Exists(SettingsPath)) File.Replace(tmp, SettingsPath, backup, true);
                    else File.Move(tmp, SettingsPath);
                }
                catch (Exception replaceError)
                {
                    AppLog.Warn("设置", "原子替换不可用（" + AppLog.Describe(replaceError) + "），尝试安全回退。");
                    // Fallback for unusual file systems; the backup is still written before
                    // the live file is touched so a failed save cannot silently lose config.
                    stage = "回退：备份并替换正式配置";
                    if (File.Exists(SettingsPath))
                    {
                        File.Copy(SettingsPath, backup, true);
                        File.Delete(SettingsPath);
                    }
                    File.Move(tmp, SettingsPath);
                }
                return true;
            }
            catch (Exception ex)
            {
                AppLog.Error("设置", "写入设置失败（阶段：" + stage + "）", ex);
                return false;
            }
        }

        public static AppSettings Clone(AppSettings settings)
        {
            if (settings == null) return new AppSettings();
            using (MemoryStream ms = new MemoryStream())
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(AppSettings));
                ser.WriteObject(ms, settings);
                ms.Position = 0;
                AppSettings copy = ser.ReadObject(ms) as AppSettings;
                if (copy == null) return new AppSettings();
                copy.NormalizeAfterLoad();
                return copy;
            }
        }
    }

    public static class AutoRun
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "SoundRoute";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (key == null) return false;
                    object value = key.GetValue(ValueName);
                    return value is string && ((string)value).Length > 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool SetEnabled(bool enabled, bool startMinimized, out string error)
        {
            error = "";
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (key == null)
                    {
                        error = "无法打开当前用户的开机启动项。";
                        return false;
                    }
                    if (!enabled)
                    {
                        key.DeleteValue(ValueName, false);
                        return true;
                    }
                    string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    string command = "\"" + exe + "\"" + (startMinimized ? " --minimized" : "");
                    key.SetValue(ValueName, command, RegistryValueKind.String);
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }

    public sealed class RoleState
    {
        public AudioDevice Speaker { get; set; }
        public AudioDevice Headphone { get; set; }
    }

    public static class RoleResolver
    {
        public static AudioDevice FindPinned(List<AudioDevice> devices, string id, string stableId)
        {
            if (devices == null) return null;
            if (!string.IsNullOrEmpty(id))
            {
                for (int i = 0; i < devices.Count; i++)
                    if (devices[i].Id == id) return devices[i];
            }
            if (!string.IsNullOrEmpty(stableId))
            {
                for (int i = 0; i < devices.Count; i++)
                    if (!string.IsNullOrEmpty(devices[i].StableId) && devices[i].StableId == stableId) return devices[i];
            }
            return null;
        }

        public static RoleState Resolve(List<AudioDevice> devices, AudioDevice current, AppSettings settings)
        {
            RoleState state = new RoleState();
            if (devices == null || settings == null) return state;

            state.Speaker = FindPinned(devices, settings.SpeakerId, settings.SpeakerStableId);
            state.Headphone = FindPinned(devices, settings.HeadphoneId, settings.HeadphoneStableId);
            // Guard against a legacy or hand-edited config that pins the same endpoint to both roles.
            if (state.Speaker != null && state.Headphone != null && state.Speaker.Id == state.Headphone.Id)
                state.Headphone = null;

            if (state.Speaker == null)
            {
                if (current != null && DeviceClassifier.Guess(current) == AudioChannel.Speaker &&
                    (state.Headphone == null || current.Id != state.Headphone.Id))
                {
                    state.Speaker = current;
                }
                else
                {
                    for (int i = 0; i < devices.Count; i++)
                    {
                        AudioDevice d = devices[i];
                        if (d.IsVirtual) continue;
                        if (state.Headphone != null && d.Id == state.Headphone.Id) continue;
                        if (DeviceClassifier.Guess(d) == AudioChannel.Speaker) { state.Speaker = d; break; }
                    }
                }
            }

            if (state.Headphone == null)
            {
                if (current != null && DeviceClassifier.Guess(current) == AudioChannel.Headphone &&
                    (state.Speaker == null || current.Id != state.Speaker.Id))
                {
                    state.Headphone = current;
                }
                else
                {
                    for (int i = 0; i < devices.Count; i++)
                    {
                        AudioDevice d = devices[i];
                        if (d.IsVirtual) continue;
                        if (state.Speaker != null && d.Id == state.Speaker.Id) continue;
                        if (DeviceClassifier.Guess(d) == AudioChannel.Headphone) { state.Headphone = d; break; }
                    }
                }
            }
            return state;
        }

        public static AudioChannel ChannelOf(AudioDevice device, RoleState state)
        {
            if (device == null || state == null) return AudioChannel.Other;
            if (state.Speaker != null && state.Speaker.Id == device.Id) return AudioChannel.Speaker;
            if (state.Headphone != null && state.Headphone.Id == device.Id) return AudioChannel.Headphone;
            return AudioChannel.Other;
        }

        public static void Pin(AppSettings settings, AudioChannel channel, AudioDevice device)
        {
            if (settings == null || device == null) return;
            if (channel == AudioChannel.Speaker)
            {
                if (!string.IsNullOrEmpty(settings.HeadphoneId) && settings.HeadphoneId == device.Id)
                {
                    settings.HeadphoneId = "";
                    settings.HeadphoneStableId = "";
                    settings.HeadphoneName = "";
                }
                settings.SpeakerId = device.Id;
                settings.SpeakerStableId = device.StableId ?? "";
                settings.SpeakerName = device.Name ?? "";
            }
            else if (channel == AudioChannel.Headphone)
            {
                if (!string.IsNullOrEmpty(settings.SpeakerId) && settings.SpeakerId == device.Id)
                {
                    settings.SpeakerId = "";
                    settings.SpeakerStableId = "";
                    settings.SpeakerName = "";
                }
                settings.HeadphoneId = device.Id;
                settings.HeadphoneStableId = device.StableId ?? "";
                settings.HeadphoneName = device.Name ?? "";
            }
        }

        public static void Unpin(AppSettings settings, AudioChannel channel)
        {
            if (settings == null) return;
            if (channel == AudioChannel.Speaker)
            {
                settings.SpeakerId = "";
                settings.SpeakerStableId = "";
                settings.SpeakerName = "";
            }
            else if (channel == AudioChannel.Headphone)
            {
                settings.HeadphoneId = "";
                settings.HeadphoneStableId = "";
                settings.HeadphoneName = "";
            }
        }
    }

    public static class ToggleLogic
    {
        /// <summary>
        /// Chooses the next output. Returns Other when no switch is possible.
        /// </summary>
        public static AudioChannel ChooseTarget(AudioDevice current, RoleState roles, AudioChannel lastActiveRole)
        {
            if (roles == null) return AudioChannel.Other;
            bool onSpeaker = current != null && roles.Speaker != null && current.Id == roles.Speaker.Id;
            bool onHeadphone = current != null && roles.Headphone != null && current.Id == roles.Headphone.Id;

            if (onSpeaker && roles.Headphone != null) return AudioChannel.Headphone;
            if (onHeadphone && roles.Speaker != null) return AudioChannel.Speaker;
            if (onSpeaker || onHeadphone) return AudioChannel.Other;

            // Current device is outside the two roles (or unknown): continue from the last role.
            if (lastActiveRole == AudioChannel.Speaker && roles.Headphone != null) return AudioChannel.Headphone;
            if (lastActiveRole == AudioChannel.Headphone && roles.Speaker != null) return AudioChannel.Speaker;
            if (roles.Headphone != null) return AudioChannel.Headphone;
            if (roles.Speaker != null) return AudioChannel.Speaker;
            return AudioChannel.Other;
        }
    }
}
