using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace SoundRoute
{
    public enum AudioChannel
    {
        Other = 0,
        Speaker = 1,
        Headphone = 2,
        Virtual = 3
    }

    public sealed class AudioDevice
    {
        public string Id { get; set; }
        public string StableId { get; set; }
        public string Name { get; set; }
        public string ShortName { get; set; }
        public string InterfaceName { get; set; }
        public bool IsVirtual { get; set; }

        public bool SameHardware(AudioDevice other)
        {
            if (other == null) return false;
            if (!string.IsNullOrEmpty(StableId) && StableId == other.StableId) return true;
            return Id == other.Id;
        }
    }

    public sealed class AudioSwitchResult
    {
        public bool Success { get; set; }
        public int HResult { get; set; }
        public string Message { get; set; }
        public string Warning { get; set; }
        public string Detail { get; set; }
    }

    internal static class AudioGuids
    {
        public static readonly Guid CLSID_MMDeviceEnumerator = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        public static readonly Guid CLSID_PolicyConfig = new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9");
        public static readonly Guid CLSID_PolicyConfigVista = new Guid("294935ce-f637-4e7c-a41b-ab255460b862");
    }

    internal static class AudioNative
    {
        public const int CLSCTX_ALL = 23;
        public const int STGM_READ = 0;
        public const int S_OK = 0;

        [DllImport("ole32.dll")]
        public static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

        [DllImport("ole32.dll")]
        public static extern void CoUninitialize();

        [DllImport("ole32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int PropVariantClear(ref PropVariant pvar);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    }

    [Flags]
    internal enum DeviceState
    {
        Active = 0x1,
        Disabled = 0x2,
        NotPresent = 0x4,
        Unplugged = 0x8,
        All = 0xF
    }

    internal enum EDataFlow
    {
        eRender = 0,
        eCapture = 1,
        eAll = 2
    }

    public enum ERole
    {
        eConsole = 0,
        eMultimedia = 1,
        eCommunications = 2
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct PROPERTYKEY
    {
        public Guid fmtid;
        public uint pid;

        public PROPERTYKEY(string fmtid, uint propertyId)
        {
            this.fmtid = new Guid(fmtid);
            this.pid = propertyId;
        }
    }

    [StructLayout(LayoutKind.Explicit)]
    internal struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(2)] public ushort wReserved1;
        [FieldOffset(4)] public ushort wReserved2;
        [FieldOffset(6)] public ushort wReserved3;
        [FieldOffset(8)] public IntPtr ptr;
        [FieldOffset(8)] public long longValue;
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, DeviceState dwStateMask, out IMMDeviceCollection ppDevices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr pClient);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr pClient);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint pcDevices);
        [PreserveSig] int Item(uint nDevice, out IMMDevice ppDevice);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        [PreserveSig] int OpenPropertyStore(int stgmAccess, out IPropertyStore ppProperties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string ppstrId);
        [PreserveSig] int GetState(out DeviceState pdwState);
    }

    [ComImport, Guid("886d8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint cProps);
        [PreserveSig] int GetAt(uint iProp, out PROPERTYKEY pkey);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PropVariant pv);
        [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PropVariant pv);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class MMDeviceEnumeratorComObject { }

    // IPolicyConfig (Windows 7 through Windows 11). SetDefaultEndpoint is vtable slot 13.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr pszDeviceName, IntPtr ppFormat);
        [PreserveSig] int GetDeviceFormat(IntPtr pszDeviceName, IntPtr bDefault, IntPtr ppFormat);
        [PreserveSig] int ResetDeviceFormat(IntPtr pszDeviceName);
        [PreserveSig] int SetDeviceFormat(IntPtr pszDeviceName, IntPtr pEndpointFormat, IntPtr pMixFormat);
        [PreserveSig] int GetProcessingPeriod(IntPtr pszDeviceName, IntPtr bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod(IntPtr pszDeviceName, IntPtr pmftPeriod);
        [PreserveSig] int GetShareMode(IntPtr pszDeviceName, IntPtr pMode);
        [PreserveSig] int SetShareMode(IntPtr pszDeviceName, IntPtr pMode);
        [PreserveSig] int GetPropertyValue(IntPtr pszDeviceName, IntPtr key, IntPtr pv);
        [PreserveSig] int SetPropertyValue(IntPtr pszDeviceName, IntPtr key, IntPtr pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, ERole eRole);
        [PreserveSig] int SetEndpointVisibility(IntPtr pszDeviceName, IntPtr bVisible);
    }

    // IPolicyConfigVista fallback. Note: no ResetDeviceFormat before SetDefaultEndpoint (slot 12).
    [ComImport, Guid("568b9108-44bf-40b4-9006-86afe5b5a620"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfigVista
    {
        [PreserveSig] int GetMixFormat(IntPtr pszDeviceName, IntPtr ppFormat);
        [PreserveSig] int GetDeviceFormat(IntPtr pszDeviceName, IntPtr bDefault, IntPtr ppFormat);
        [PreserveSig] int SetDeviceFormat(IntPtr pszDeviceName, IntPtr pEndpointFormat, IntPtr pMixFormat);
        [PreserveSig] int GetProcessingPeriod(IntPtr pszDeviceName, IntPtr bDefault, IntPtr pmftDefaultPeriod, IntPtr pmftMinimumPeriod);
        [PreserveSig] int SetProcessingPeriod(IntPtr pszDeviceName, IntPtr pmftPeriod);
        [PreserveSig] int GetShareMode(IntPtr pszDeviceName, IntPtr pMode);
        [PreserveSig] int SetShareMode(IntPtr pszDeviceName, IntPtr pMode);
        [PreserveSig] int GetPropertyValue(IntPtr pszDeviceName, IntPtr key, IntPtr pv);
        [PreserveSig] int SetPropertyValue(IntPtr pszDeviceName, IntPtr key, IntPtr pv);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string wszDeviceId, ERole eRole);
        [PreserveSig] int SetEndpointVisibility(IntPtr pszDeviceName, IntPtr bVisible);
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    internal class PolicyConfigComObject { }

    [ComImport, Guid("294935ce-f637-4e7c-a41b-ab255460b862")]
    internal class PolicyConfigVistaComObject { }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr pNotify);
        [PreserveSig] int GetChannelCount(out uint pnChannelCount);
        [PreserveSig] int SetMasterVolumeLevel(float fLevelDB, IntPtr pguidEventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float fLevel, IntPtr pguidEventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float pfLevelDB);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float pfLevel);
        [PreserveSig] int SetChannelVolumeLevel(uint nChannel, float fLevelDB, IntPtr pguidEventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint nChannel, float fLevel, IntPtr pguidEventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint nChannel, out float pfLevelDB);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint nChannel, out float pfLevel);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool bMute, IntPtr pguidEventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool pbMute);
        [PreserveSig] int GetVolumeStepInfo(out uint pnStep, out uint pnStepCount);
        [PreserveSig] int VolumeStepUp(IntPtr pguidEventContext);
        [PreserveSig] int VolumeStepDown(IntPtr pguidEventContext);
        [PreserveSig] int QueryHardwareSupport(out uint pdwHardwareSupportMask);
        [PreserveSig] int GetVolumeRange(out float pflVolumeMindB, out float pflVolumeMaxdB, out float pflVolumeIncrementdB);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float pfPeak);
        [PreserveSig] int GetMeteringChannelCount(out uint pnChannelCount);
        [PreserveSig] int GetChannelsPeakValues(uint u32ChannelCount, IntPtr afPeakValues);
        [PreserveSig] int QueryHardwareSupport(out uint pdwHardwareSupportMask);
    }

    public static class DeviceClassifier
    {
        private static readonly Regex VirtualPattern = new Regex(
            @"voicemeeter|vb-audio|virtual\s*(audio|cable|device|speaker|mic)|cable\s*(input|output)|steam\s*streaming|nvidia\s*broadcast|obs\s*virtual|wave\s*link|sound\s*mapper|primary\s*sound|dolby\s*atmos|spatial\s*sound|remote\s*audio|rdp\s*audio",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex HeadphonePattern = new Regex(
            @"耳机|耳塞|耳麦|头戴|headphone|headset|earphone|earbud|airpods|earpods|freebuds|buds\b|hands[- ]?free|wh-?\d|wf-?\d|quietcomfort|tws\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SpeakerPattern = new Regex(
            @"扬声器|喇叭|音箱|外放|speaker|realtek|soundmax|conexant|stereo\s*mix",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static bool IsVirtualName(string name, string interfaceName)
        {
            string text = (name ?? "") + " " + (interfaceName ?? "");
            return VirtualPattern.IsMatch(text);
        }

        public static AudioChannel Guess(AudioDevice device)
        {
            if (device == null) return AudioChannel.Other;
            string name = device.Name ?? "";
            if (HeadphonePattern.IsMatch(name)) return AudioChannel.Headphone;
            // A "headset" style name can also be a dock speaker; explicit headphone words win above.
            if (SpeakerPattern.IsMatch(name)) return AudioChannel.Speaker;
            if (!string.IsNullOrEmpty(device.ShortName) && HeadphonePattern.IsMatch(device.ShortName)) return AudioChannel.Headphone;
            return AudioChannel.Other;
        }

        public static bool LooksLikeHeadphone(AudioDevice device)
        {
            if (device == null) return false;
            return HeadphonePattern.IsMatch((device.Name ?? "") + " " + (device.InterfaceName ?? ""));
        }

        public static bool LooksLikeSpeaker(AudioDevice device)
        {
            if (device == null) return false;
            return SpeakerPattern.IsMatch((device.Name ?? "") + " " + (device.InterfaceName ?? ""));
        }
    }
}
