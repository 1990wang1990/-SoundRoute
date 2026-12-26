using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace SoundRoute
{
    public enum AudioNotificationKind
    {
        DeviceAdded,
        DeviceRemoved,
        DeviceStateChanged,
        DefaultChanged,
        PropertyChanged
    }

    public sealed class AudioNotification
    {
        public AudioNotificationKind Kind { get; set; }
        public string DeviceId { get; set; }
        public string Detail { get; set; }
    }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMNotificationClient
    {
        [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId, uint dwNewState);
        [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId);
        [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId);
        [PreserveSig] int OnDefaultDeviceChanged(EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string pwstrDefaultDeviceId);
        [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string pwstrDeviceId, PROPERTYKEY key);
    }

    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    internal sealed class AudioNotificationSink : IMMNotificationClient
    {
        private readonly AudioService _owner;

        public AudioNotificationSink(AudioService owner)
        {
            _owner = owner;
        }

        public int OnDeviceStateChanged(string pwstrDeviceId, uint dwNewState)
        {
            _owner.ReceiveNotification(AudioNotificationKind.DeviceStateChanged, pwstrDeviceId, "state=" + dwNewState);
            return 0;
        }

        public int OnDeviceAdded(string pwstrDeviceId)
        {
            _owner.ReceiveNotification(AudioNotificationKind.DeviceAdded, pwstrDeviceId, "");
            return 0;
        }

        public int OnDeviceRemoved(string pwstrDeviceId)
        {
            _owner.ReceiveNotification(AudioNotificationKind.DeviceRemoved, pwstrDeviceId, "");
            return 0;
        }

        public int OnDefaultDeviceChanged(EDataFlow flow, ERole role, string pwstrDefaultDeviceId)
        {
            if (flow == EDataFlow.eRender)
                _owner.ReceiveNotification(AudioNotificationKind.DefaultChanged, pwstrDefaultDeviceId, role.ToString());
            return 0;
        }

        public int OnPropertyValueChanged(string pwstrDeviceId, PROPERTYKEY key)
        {
            _owner.ReceiveNotification(AudioNotificationKind.PropertyChanged, pwstrDeviceId, "pid=" + key.pid);
            return 0;
        }
    }

    /// <summary>
    /// Owns Core Audio resources for the lifetime of one caller. MMDeviceEnumerator,
    /// the active render endpoint, its volume and meter controls are kept alive
    /// instead of being created and torn down for every poll. Workers that switch the
    /// default endpoint must create their own instance; instances are not thread-safe
    /// and are not shared across threads.
    ///
    /// COM cleanup deliberately uses Marshal.ReleaseComObject, never
    /// FinalReleaseComObject. The CLR can hand the same agile COM object (the MMDevice
    /// enumerator, for example) to two instances on different threads as one shared RCW.
    /// A final release in the worker zeroes that RCW and breaks the long-lived UI
    /// instance with InvalidComObjectException. Releasing only our own reference lets
    /// the cached UI instance keep its interfaces alive.
    /// </summary>
    public sealed class AudioService : IDisposable
    {
        private static readonly PROPERTYKEY PKEY_FriendlyName = new PROPERTYKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        private static readonly PROPERTYKEY PKEY_DeviceDesc = new PROPERTYKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 2);
        private static readonly PROPERTYKEY PKEY_InterfaceFriendlyName = new PROPERTYKEY("026e516e-b814-414b-83cd-856d6fef4822", 2);
        private static readonly PROPERTYKEY PKEY_StableId = new PROPERTYKEY("1da5d803-d492-4edd-8c23-e0c0ffee7f0e", 12);

        private readonly object _sync = new object();
        private readonly object _notifyLock = new object();
        private readonly Queue<AudioNotification> _notifications = new Queue<AudioNotification>();
        private IMMDeviceEnumerator _enumerator;
        private IMMDevice _renderDevice;
        private IAudioEndpointVolume _renderVolume;
        private IAudioMeterInformation _renderMeter;
        private string _renderId = "";
        private AudioNotificationSink _sink;
        private IntPtr _notifyPtr = IntPtr.Zero;
        private bool _notificationsRegistered;
        private bool _disposed;

        public event Action NotificationsAvailable;

        private IMMDeviceEnumerator RequireEnumerator()
        {
            if (_disposed) throw new ObjectDisposedException("AudioService");
            if (_enumerator == null) _enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            return _enumerator;
        }

        private static bool SameId(string a, string b)
        {
            return string.Equals(a ?? "", b ?? "", StringComparison.OrdinalIgnoreCase);
        }

        public List<AudioDevice> GetDevices()
        {
            lock (_sync)
            {
                List<AudioDevice> result = new List<AudioDevice>();
                IMMDeviceCollection collection = null;
                try
                {
                    IMMDeviceEnumerator enumerator = RequireEnumerator();
                    int hr = enumerator.EnumAudioEndpoints(EDataFlow.eRender, DeviceState.Active, out collection);
                    if (hr != 0) throw new COMException("无法枚举音频输出设备。", hr);
                    uint count;
                    hr = collection.GetCount(out count);
                    if (hr != 0) throw new COMException("无法读取音频设备数量。", hr);
                    for (uint i = 0; i < count; i++)
                    {
                        IMMDevice device = null;
                        IPropertyStore store = null;
                        try
                        {
                            hr = collection.Item(i, out device);
                            if (hr != 0 || device == null) continue;
                            string id;
                            hr = device.GetId(out id);
                            if (hr != 0 || string.IsNullOrEmpty(id)) continue;
                            DeviceState state;
                            if (device.GetState(out state) != 0 || (state & DeviceState.Active) == 0) continue;

                            AudioDevice info = new AudioDevice();
                            info.Id = id;
                            info.Name = id;
                            info.ShortName = "";
                            info.InterfaceName = "";
                            info.StableId = "";

                            if (device.OpenPropertyStore(AudioNative.STGM_READ, out store) == 0 && store != null)
                            {
                                string value = ReadString(store, PKEY_FriendlyName);
                                if (!string.IsNullOrEmpty(value)) info.Name = value;
                                value = ReadString(store, PKEY_DeviceDesc);
                                if (!string.IsNullOrEmpty(value)) info.ShortName = value;
                                value = ReadString(store, PKEY_InterfaceFriendlyName);
                                if (!string.IsNullOrEmpty(value)) info.InterfaceName = value;
                                value = ReadString(store, PKEY_StableId);
                                if (!string.IsNullOrEmpty(value)) info.StableId = value;
                            }
                            info.IsVirtual = DeviceClassifier.IsVirtualName(info.Name, info.InterfaceName);
                            result.Add(info);
                        }
                        finally
                        {
                            if (store != null) { try { Marshal.ReleaseComObject(store); } catch { } }
                            if (device != null) { try { Marshal.ReleaseComObject(device); } catch { } }
                        }
                    }
                }
                finally
                {
                    if (collection != null) { try { Marshal.ReleaseComObject(collection); } catch { } }
                }
                result.Sort(delegate(AudioDevice a, AudioDevice b)
                {
                    int v = a.IsVirtual.CompareTo(b.IsVirtual);
                    if (v != 0) return v;
                    return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                });
                return result;
            }
        }

        private static string ReadString(IPropertyStore store, PROPERTYKEY key)
        {
            PropVariant pv = new PropVariant();
            try
            {
                int hr = store.GetValue(ref key, out pv);
                if (hr == 0 && (pv.vt & 0x0FFF) == 31 && pv.ptr != IntPtr.Zero)
                    return Marshal.PtrToStringUni(pv.ptr);
                return "";
            }
            finally
            {
                AudioNative.PropVariantClear(ref pv);
            }
        }

        public string GetDefaultDeviceId(ERole role)
        {
            lock (_sync)
            {
                IMMDevice device = null;
                try
                {
                    IMMDeviceEnumerator enumerator = RequireEnumerator();
                    int hr = enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, role, out device);
                    if (hr != 0 || device == null) return null;
                    string id;
                    hr = device.GetId(out id);
                    return hr == 0 ? id : null;
                }
                catch
                {
                    return null;
                }
                finally
                {
                    if (device != null) { try { Marshal.ReleaseComObject(device); } catch { } }
                }
            }
        }

        public string GetDefaultDeviceId()
        {
            string id = GetDefaultDeviceId(ERole.eMultimedia);
            if (string.IsNullOrEmpty(id)) id = GetDefaultDeviceId(ERole.eConsole);
            return id;
        }

        public AudioDevice GetDefaultDevice()
        {
            try
            {
                string id = GetDefaultDeviceId();
                if (string.IsNullOrEmpty(id)) return null;
                List<AudioDevice> devices = GetDevices();
                for (int i = 0; i < devices.Count; i++)
                {
                    if (SameId(devices[i].Id, id)) return devices[i];
                }
            }
            catch { }
            return null;
        }

        private bool IsDeviceActive(string id)
        {
            IMMDevice device = null;
            try
            {
                IMMDeviceEnumerator enumerator = RequireEnumerator();
                if (enumerator.GetDevice(id, out device) != 0 || device == null) return false;
                DeviceState state;
                return device.GetState(out state) == 0 && (state & DeviceState.Active) != 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (device != null) { try { Marshal.ReleaseComObject(device); } catch { } }
            }
        }

        /// <summary>
        /// Points the cached controls at the endpoint Windows actually reports as current.
        /// Changing the observed id drops every cached interface before the next bind.
        /// </summary>
        public void SyncRenderEndpoint(string observedId)
        {
            lock (_sync)
            {
                if (_disposed) return;
                if (string.IsNullOrEmpty(observedId))
                {
                    if (!string.IsNullOrEmpty(_renderId)) ReleaseRenderControls();
                    return;
                }
                if (!SameId(_renderId, observedId))
                {
                    ReleaseRenderControls();
                    _renderId = observedId;
                }
            }
        }

        private void ReleaseRenderControls()
        {
            if (_renderMeter != null) { try { Marshal.ReleaseComObject(_renderMeter); } catch { } _renderMeter = null; }
            if (_renderVolume != null) { try { Marshal.ReleaseComObject(_renderVolume); } catch { } _renderVolume = null; }
            if (_renderDevice != null) { try { Marshal.ReleaseComObject(_renderDevice); } catch { } _renderDevice = null; }
            _renderId = "";
        }

        private bool EnsureRenderControls(string observedId, bool needVolume, bool needMeter)
        {
            if (_disposed) return false;
            if (!string.IsNullOrEmpty(observedId) && !SameId(_renderId, observedId))
            {
                ReleaseRenderControls();
                _renderId = observedId;
            }
            if (_renderDevice == null)
            {
                IMMDevice device = null;
                int hr;
                try
                {
                    IMMDeviceEnumerator enumerator = RequireEnumerator();
                    if (!string.IsNullOrEmpty(_renderId)) hr = enumerator.GetDevice(_renderId, out device);
                    else hr = enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out device);
                }
                catch
                {
                    if (device != null) { try { Marshal.ReleaseComObject(device); } catch { } }
                    return false;
                }
                if (hr != 0 || device == null) return false;
                _renderDevice = device;
                if (string.IsNullOrEmpty(_renderId))
                {
                    string id;
                    if (device.GetId(out id) == 0) _renderId = id ?? "";
                }
            }
            if (needVolume && _renderVolume == null)
            {
                try
                {
                    Guid iid = typeof(IAudioEndpointVolume).GUID;
                    object obj;
                    int hr = _renderDevice.Activate(ref iid, AudioNative.CLSCTX_ALL, IntPtr.Zero, out obj);
                    if (hr != 0 || obj == null) return false;
                    _renderVolume = obj as IAudioEndpointVolume;
                    if (_renderVolume == null)
                    {
                        try { Marshal.ReleaseComObject(obj); } catch { }
                        return false;
                    }
                }
                catch { return false; }
            }
            if (needMeter && _renderMeter == null)
            {
                try
                {
                    Guid iid = typeof(IAudioMeterInformation).GUID;
                    object obj;
                    int hr = _renderDevice.Activate(ref iid, AudioNative.CLSCTX_ALL, IntPtr.Zero, out obj);
                    if (hr != 0 || obj == null) return false;
                    _renderMeter = obj as IAudioMeterInformation;
                    if (_renderMeter == null)
                    {
                        try { Marshal.ReleaseComObject(obj); } catch { }
                        return false;
                    }
                }
                catch { return false; }
            }
            return true;
        }

        public bool TryGetVolume(out float volume, out bool muted)
        {
            volume = 0f;
            muted = false;
            lock (_sync)
            {
                try
                {
                    if (_disposed || !EnsureRenderControls(null, true, false) || _renderVolume == null) return false;
                    float level;
                    if (_renderVolume.GetMasterVolumeLevelScalar(out level) != 0) return false;
                    bool isMuted;
                    if (_renderVolume.GetMute(out isMuted) != 0) isMuted = false;
                    volume = Math.Max(0f, Math.Min(1f, level));
                    muted = isMuted;
                    return true;
                }
                catch
                {
                    return false;
                }
            }
        }

        public bool TrySetVolume(float volume)
        {
            if (float.IsNaN(volume) || float.IsInfinity(volume)) return false;
            volume = Math.Max(0f, Math.Min(1f, volume));
            lock (_sync)
            {
                try
                {
                    if (_disposed || !EnsureRenderControls(null, true, false) || _renderVolume == null) return false;
                    return _renderVolume.SetMasterVolumeLevelScalar(volume, IntPtr.Zero) == 0;
                }
                catch
                {
                    return false;
                }
            }
        }

        public bool TrySetMute(bool muted)
        {
            lock (_sync)
            {
                try
                {
                    if (_disposed || !EnsureRenderControls(null, true, false) || _renderVolume == null) return false;
                    return _renderVolume.SetMute(muted, IntPtr.Zero) == 0;
                }
                catch
                {
                    return false;
                }
            }
        }

        public float GetPeakValue()
        {
            lock (_sync)
            {
                try
                {
                    if (_disposed || !EnsureRenderControls(null, false, true) || _renderMeter == null) return 0f;
                    float peak;
                    if (_renderMeter.GetPeakValue(out peak) != 0) return 0f;
                    if (float.IsNaN(peak) || float.IsInfinity(peak) || peak < 0f) return 0f;
                    return Math.Min(1f, peak);
                }
                catch
                {
                    return 0f;
                }
            }
        }

        public AudioSwitchResult SetDefaultDevice(string id)
        {
            // Legacy callers keep the original behavior: playback and communications together.
            return SetDefaultDevice(id, true, null);
        }

        public AudioSwitchResult SetDefaultDevice(string id, bool followCommunications, string fixedCommunicationsId)
        {
            AudioSwitchResult result = new AudioSwitchResult();
            if (string.IsNullOrEmpty(id))
            {
                result.Message = "没有可切换的目标设备。";
                result.Detail = "empty-target";
                return result;
            }

            object policyObject = null;
            bool useVista = false;
            StringBuilder trace = new StringBuilder();
            try
            {
                if (!IsDeviceActive(id))
                {
                    result.HResult = unchecked((int)0x80070490);
                    result.Message = "目标设备已断开，或暂时不可用。";
                    result.Detail = "target-not-active";
                    return result;
                }
                try
                {
                    policyObject = new PolicyConfigComObject();
                    IPolicyConfig modern = (IPolicyConfig)policyObject;
                    GC.KeepAlive(modern);
                    trace.Append("api=modern ");
                }
                catch (Exception ex)
                {
                    AppLog.Debug("音频", "IPolicyConfig 不可用，回退 Vista 接口：" + AppLog.Describe(ex));
                    if (policyObject != null)
                    {
                        try { Marshal.ReleaseComObject(policyObject); } catch { }
                        policyObject = null;
                    }
                    policyObject = new PolicyConfigVistaComObject();
                    useVista = true;
                    trace.Append("api=vista ");
                }

                string originalComms = GetDefaultDeviceId(ERole.eCommunications);
                string desiredComms = followCommunications ? id : (string.IsNullOrEmpty(fixedCommunicationsId) ? null : fixedCommunicationsId);
                string expectedComms = desiredComms ?? originalComms;
                if (followCommunications) trace.Append("comms=follow ");
                else if (desiredComms == null) trace.Append("comms=keep ");
                else trace.Append("comms=fixed ");
                ERole[] roles = new ERole[] { ERole.eConsole, ERole.eMultimedia, ERole.eCommunications };
                bool anyChanged = false;
                int failedCount = 0;
                int firstFailure = 0;
                for (int i = 0; i < roles.Length; i++)
                {
                    try
                    {
                        string desired = roles[i] == ERole.eCommunications ? desiredComms : id;
                        if (desired == null)
                        {
                            trace.Append(roles[i].ToString()).Append("=keep ");
                            continue;
                        }
                        string current = GetDefaultDeviceId(roles[i]);
                        if (SameId(current, desired))
                        {
                            trace.Append(roles[i].ToString()).Append("=already ");
                            continue;
                        }
                        int hr;
                        if (useVista)
                        {
                            IPolicyConfigVista vista = (IPolicyConfigVista)policyObject;
                            hr = vista.SetDefaultEndpoint(desired, roles[i]);
                        }
                        else
                        {
                            IPolicyConfig modern = (IPolicyConfig)policyObject;
                            hr = modern.SetDefaultEndpoint(desired, roles[i]);
                        }
                        if (hr != 0)
                        {
                            failedCount++;
                            if (firstFailure == 0) firstFailure = hr;
                            trace.Append(roles[i].ToString()).Append("=").Append(AppLog.HResult(hr)).Append(" ");
                        }
                        else
                        {
                            anyChanged = true;
                            trace.Append(roles[i].ToString()).Append("=ok ");
                        }
                    }
                    catch (Exception ex)
                    {
                        failedCount++;
                        if (firstFailure == 0) firstFailure = ex.HResult != 0 ? ex.HResult : unchecked((int)0x80004005);
                        trace.Append(roles[i].ToString()).Append("=exception(").Append(AppLog.Describe(ex)).Append(") ");
                        AppLog.Debug("音频", "设置 " + roles[i] + " 角色时发生异常：" + AppLog.Describe(ex));
                    }
                }

                // Both the shell/default role and the multimedia role must actually point at
                // the target. The communications role is confirmed separately and reported
                // as a partial result rather than pretending the whole switch failed.
                string nowMedia = GetDefaultDeviceId(ERole.eMultimedia);
                string nowConsole = GetDefaultDeviceId(ERole.eConsole);
                string nowComms = GetDefaultDeviceId(ERole.eCommunications);
                bool mainOk = SameId(nowMedia, id) && SameId(nowConsole, id);
                bool commsOk = SameId(nowComms, expectedComms);
                trace.Append("confirm[media=").Append(SameId(nowMedia, id) ? "ok" : "other")
                    .Append(",console=").Append(SameId(nowConsole, id) ? "ok" : "other")
                    .Append(",comms=").Append(commsOk ? "ok" : "other").Append("] ");
                result.Detail = trace.ToString();

                if (mainOk)
                {
                    result.Success = true;
                    if (!commsOk || failedCount > 0)
                    {
                        result.Warning = followCommunications ? "通讯设备角色未同步" : "通讯设备未按策略设置";
                        result.Message = followCommunications ? "已切换默认播放设备，但通讯设备角色未同步。" : "已切换默认播放设备，但通讯设备未按所选策略设置。";
                        result.HResult = firstFailure;
                    }
                    else result.Message = anyChanged ? "已切换默认播放设备。" : "该设备已经是当前输出。";
                }
                else
                {
                    result.HResult = firstFailure != 0 ? firstFailure : unchecked((int)0x80004005);
                    result.Message = firstFailure != 0
                        ? "Windows 拒绝了这次切换（错误码 " + AppLog.HResult(firstFailure) + "）。"
                        : "切换请求已发送，但 Windows 没有应用新的默认设备。";
                    if (failedCount > 0) result.Message += " 可查看日志中的角色明细。";
                }
                return result;
            }
            catch (COMException ex)
            {
                result.HResult = ex.ErrorCode;
                result.Message = "切换失败（错误码 " + AppLog.HResult(ex.ErrorCode) + "）。";
                result.Detail = trace + "exception=" + AppLog.Describe(ex);
                return result;
            }
            catch (Exception ex)
            {
                result.HResult = ex.HResult;
                result.Message = "切换失败：" + ex.Message;
                result.Detail = trace + "exception=" + AppLog.Describe(ex);
                return result;
            }
            finally
            {
                if (policyObject != null)
                {
                    try { Marshal.ReleaseComObject(policyObject); } catch { }
                }
                lock (_sync) { ReleaseRenderControls(); }
            }
        }

        public bool StartNotifications()
        {
            lock (_sync)
            {
                if (_disposed) return false;
                if (_notificationsRegistered) return true;
                try
                {
                    IMMDeviceEnumerator enumerator = RequireEnumerator();
                    if (_sink == null) _sink = new AudioNotificationSink(this);
                    _notifyPtr = Marshal.GetComInterfaceForObject(_sink, typeof(IMMNotificationClient));
                    int hr = enumerator.RegisterEndpointNotificationCallback(_notifyPtr);
                    if (hr != 0)
                    {
                        AppLog.Warn("音频", "订阅 Windows 端点通知失败，错误码 " + AppLog.HResult(hr) + "；改用定时刷新。");
                        ReleaseNotificationPointer();
                        return false;
                    }
                    _notificationsRegistered = true;
                    AppLog.Info("音频", "已订阅 Windows 端点通知（设备热插拔与默认输出变更）。");
                    return true;
                }
                catch (Exception ex)
                {
                    AppLog.Warn("音频", "订阅 Windows 端点通知异常：" + AppLog.Describe(ex));
                    ReleaseNotificationPointer();
                    return false;
                }
            }
        }

        private void ReleaseNotificationPointer()
        {
            if (_notifyPtr != IntPtr.Zero)
            {
                try { Marshal.Release(_notifyPtr); } catch { }
                _notifyPtr = IntPtr.Zero;
            }
        }

        internal void ReceiveNotification(AudioNotificationKind kind, string id, string detail)
        {
            try
            {
                lock (_notifyLock)
                {
                    if (_notifications.Count >= 128) _notifications.Dequeue();
                    AudioNotification item = new AudioNotification();
                    item.Kind = kind;
                    item.DeviceId = id ?? "";
                    item.Detail = detail ?? "";
                    _notifications.Enqueue(item);
                }
                Action handler = NotificationsAvailable;
                if (handler != null) handler();
            }
            catch { }
        }

        public List<AudioNotification> DrainNotifications()
        {
            lock (_notifyLock)
            {
                List<AudioNotification> copy = new List<AudioNotification>(_notifications);
                _notifications.Clear();
                return copy;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                if (_notificationsRegistered && _notifyPtr != IntPtr.Zero && _enumerator != null)
                {
                    try { _enumerator.UnregisterEndpointNotificationCallback(_notifyPtr); } catch { }
                }
                _notificationsRegistered = false;
                ReleaseNotificationPointer();
                ReleaseRenderControls();
                if (_enumerator != null) { try { Marshal.ReleaseComObject(_enumerator); } catch { } _enumerator = null; }
                _sink = null;
                _disposed = true;
            }
        }
    }
}
