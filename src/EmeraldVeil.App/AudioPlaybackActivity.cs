using System.Runtime.InteropServices;
using EmeraldVeil.Core;

namespace EmeraldVeil.App;

/// <summary>
/// Watches the default multimedia render endpoint on a background thread.
/// Ignores muted/zero-volume output, excludes the Windows System Sounds session,
/// and requires sustained non-system audio so brief notification chimes do not reset idle time.
/// </summary>
internal sealed class AudioPlaybackActivity : IDisposable
{
    private const float NoiseFloor = 0.0001f;
    private const ulong StaleWatchdogMilliseconds = 250;
    private const int DefaultDeviceCheckMilliseconds = 1_000;
    // Peak meters report only a short audio period. Keep the original burst/gap resolution.
    private const int SampleIntervalMilliseconds = 40;

    private readonly CancellationTokenSource _cancellation = new();
    private readonly AudioPlaybackFilter _filter = new();
    private Thread? _thread;
    private long _lastSustainedTick64 = -1;
    private bool _disposed;

    internal void Start()
    {
        if (_disposed || _thread is not null) return;
        _thread = new Thread(WatchLoop)
        {
            Name = "EmeraldVeil.AudioPlayback",
            IsBackground = true,
        };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    internal bool IsActive(ulong nowTick64)
    {
        long last = Volatile.Read(ref _lastSustainedTick64);
        if (last < 0) return false;
        ulong lastTick = (ulong)last;
        return nowTick64 >= lastTick && nowTick64 - lastTick <= StaleWatchdogMilliseconds;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cancellation.Cancel();
        if (_thread is { IsAlive: true })
            _thread.Join(TimeSpan.FromMilliseconds(300));
        _cancellation.Dispose();
    }

    private void WatchLoop()
    {
        var token = _cancellation.Token;
        while (!token.IsCancellationRequested)
        {
            try
            {
                SampleDefaultDevice(token);
            }
            catch
            {
                _ = _filter.Observe((ulong)Environment.TickCount64, nonSystemAudible: false);
                WaitRetry(token);
            }
        }
    }

    internal void SampleDefaultDevice(CancellationToken token)
    {
        IMMDeviceEnumerator? devices = null;
        IMMDevice? device = null;
        object? meterObject = null;
        object? volumeObject = null;
        object? sessionManagerObject = null;
        IAudioSessionControl? audibleSession = null;
        try
        {
            devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            devices.GetDefaultAudioEndpoint(0, 1, out device);
            device.GetId(out string deviceId);
            Guid meterId = typeof(IAudioMeterInformation).GUID;
            Guid volumeId = typeof(IAudioEndpointVolume).GUID;
            Guid sessionManagerId = typeof(IAudioSessionManager2).GUID;
            device.Activate(ref meterId, 23, IntPtr.Zero, out meterObject);
            device.Activate(ref volumeId, 23, IntPtr.Zero, out volumeObject);
            device.Activate(ref sessionManagerId, 23, IntPtr.Zero, out sessionManagerObject);
            var meter = (IAudioMeterInformation)meterObject;
            var volume = (IAudioEndpointVolume)volumeObject;
            var sessionManager = (IAudioSessionManager2)sessionManagerObject;

            long checkAt = Environment.TickCount64 + DefaultDeviceCheckMilliseconds;
            while (!token.IsCancellationRequested)
            {
                if (Environment.TickCount64 >= checkAt)
                {
                    if (!IsStillDefault(devices, deviceId)) break;
                    checkAt = Environment.TickCount64 + DefaultDeviceCheckMilliseconds;
                }
                bool nonSystemAudible = false;
                meter.GetPeakValue(out float peak);
                if (peak > NoiseFloor)
                {
                    volume.GetMute(out int muted);
                    volume.GetMasterVolumeLevelScalar(out float level);
                    if (muted == 0 && level > 0f)
                        nonSystemAudible = HasAudibleNonSystemSession(sessionManager, ref audibleSession);
                }
                if (!nonSystemAudible && audibleSession is not null)
                {
                    ReleaseCom(audibleSession);
                    audibleSession = null;
                }

                long now = Environment.TickCount64;
                if (_filter.Observe((ulong)now, nonSystemAudible))
                    Volatile.Write(ref _lastSustainedTick64, now);

                if (token.WaitHandle.WaitOne(SampleIntervalMilliseconds))
                    break;
            }
        }
        finally
        {
            ReleaseCom(audibleSession);
            ReleaseCom(sessionManagerObject);
            ReleaseCom(volumeObject);
            ReleaseCom(meterObject);
            ReleaseCom(device);
            ReleaseCom(devices);
        }
    }

    private static bool IsStillDefault(IMMDeviceEnumerator devices, string deviceId)
    {
        devices.GetDefaultAudioEndpoint(0, 1, out var current);
        try
        {
            current.GetId(out string id);
            return id == deviceId;
        }
        finally { ReleaseCom(current); }
    }

    private static bool IsAudible(IAudioSessionControl control)
    {
        if (control is not ISimpleAudioVolume volume || control is not IAudioMeterInformation meter)
            return false;
        volume.GetMute(out int muted);
        volume.GetMasterVolume(out float level);
        if (muted != 0 || level <= 0f) return false;
        meter.GetPeakValue(out float peak);
        return peak * level > NoiseFloor;
    }

    private static bool HasAudibleNonSystemSession(IAudioSessionManager2 sessionManager, ref IAudioSessionControl? audible)
    {
        // A single positive session is sufficient. If it went quiet or expired, search
        // all sessions on this same sample so switching players never introduces a gap.
        if (audible is not null)
        {
            try { if (IsAudible(audible)) return true; }
            catch (COMException) { }
            ReleaseCom(audible);
            audible = null;
        }
        IAudioSessionEnumerator? enumerator = null;
        try
        {
            sessionManager.GetSessionEnumerator(out enumerator);
            enumerator.GetCount(out int count);
            for (int index = 0; index < count; index++)
            {
                IAudioSessionControl? control = null;
                try
                {
                    enumerator.GetSession(index, out control);
                    if (control is IAudioSessionControl2 control2 && control2.IsSystemSoundsSession() == 0)
                        continue;

                    if (!IsAudible(control)) continue;
                    audible = control;
                    control = null; // Ownership moves to the device loop.
                    return true;
                }
                catch
                {
                    // Skip a session that expired mid-enumeration.
                }
                finally
                {
                    ReleaseCom(control);
                }
            }
            return false;
        }
        finally
        {
            ReleaseCom(enumerator);
        }
    }

    private static void WaitRetry(CancellationToken token) =>
        _ = token.WaitHandle.WaitOne(DefaultDeviceCheckMilliseconds);

    private static void ReleaseCom(object? value)
    {
        if (value is not null && Marshal.IsComObject(value))
            Marshal.ReleaseComObject(value);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints();
        void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        void OpenPropertyStore();
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioMeterInformation
    {
        void GetPeakValue(out float peak);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        // Retain native vtable slot order for methods prior to GetMute.
        void RegisterControlChangeNotify();
        void UnregisterControlChangeNotify();
        void GetChannelCount();
        void SetMasterVolumeLevel();
        void SetMasterVolumeLevelScalar();
        void GetMasterVolumeLevel();
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel();
        void SetChannelVolumeLevelScalar();
        void GetChannelVolumeLevel();
        void GetChannelVolumeLevelScalar();
        void SetMute();
        void GetMute(out int muted);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        void GetAudioSessionControl();
        void GetSimpleAudioVolume();
        void GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        void GetCount(out int sessionCount);
        void GetSession(int sessionIndex, out IAudioSessionControl session);
    }

    [ComImport, Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string displayName);
        void SetDisplayName();
        void GetIconPath();
        void SetIconPath();
        void GetGroupingParam();
        void SetGroupingParam();
        void RegisterAudioSessionNotification();
        void UnregisterAudioSessionNotification();
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string displayName);
        void SetDisplayName();
        void GetIconPath();
        void SetIconPath();
        void GetGroupingParam();
        void SetGroupingParam();
        void RegisterAudioSessionNotification();
        void UnregisterAudioSessionNotification();
        void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetProcessId(out uint processId);
        [PreserveSig]
        int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        void SetMasterVolume();
        void GetMasterVolume(out float level);
        void SetMute();
        void GetMute(out int muted);
    }
}
