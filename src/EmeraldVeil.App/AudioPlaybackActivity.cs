using System.Runtime.InteropServices;

namespace EmeraldVeil.App;

/// <summary>
/// Watches the default multimedia render endpoint on a background thread using the same
/// threshold as PrimaryOledBlackout: muted, zero master volume, or peak &lt;= 0.0001 counts as quiet.
/// </summary>
internal sealed class AudioPlaybackActivity : IDisposable
{
    private const float NoiseFloor = 0.0001f;
    private const ulong ActivityHoldMilliseconds = 250;
    private const int DeviceReopenIntervalMilliseconds = 1_000;
    private const int SampleIntervalMilliseconds = 40;
    private const int ErrorNotFoundHResult = unchecked((int)0x80070490);

    private readonly CancellationTokenSource _cancellation = new();
    private Thread? _thread;
    private long _lastAudibleTick64 = -1;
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
        long last = Volatile.Read(ref _lastAudibleTick64);
        if (last < 0) return false;
        ulong lastTick = (ulong)last;
        return nowTick64 >= lastTick && nowTick64 - lastTick <= ActivityHoldMilliseconds;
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
            catch (COMException exception) when (exception.HResult == ErrorNotFoundHResult)
            {
                WaitRetry(token);
            }
            catch
            {
                WaitRetry(token);
            }
        }
    }

    private void SampleDefaultDevice(CancellationToken token)
    {
        IMMDeviceEnumerator? devices = null;
        IMMDevice? device = null;
        object? meterObject = null;
        object? volumeObject = null;
        try
        {
            devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            devices.GetDefaultAudioEndpoint(0, 1, out device);
            Guid meterId = typeof(IAudioMeterInformation).GUID;
            Guid volumeId = typeof(IAudioEndpointVolume).GUID;
            device.Activate(ref meterId, 23, IntPtr.Zero, out meterObject);
            device.Activate(ref volumeId, 23, IntPtr.Zero, out volumeObject);
            var meter = (IAudioMeterInformation)meterObject;
            var volume = (IAudioEndpointVolume)volumeObject;

            long reopenAt = Environment.TickCount64 + DeviceReopenIntervalMilliseconds;
            while (!token.IsCancellationRequested && Environment.TickCount64 < reopenAt)
            {
                meter.GetPeakValue(out float peak);
                if (peak > NoiseFloor)
                {
                    volume.GetMute(out int muted);
                    volume.GetMasterVolumeLevelScalar(out float level);
                    if (muted == 0 && level > 0f)
                        Volatile.Write(ref _lastAudibleTick64, Environment.TickCount64);
                }

                if (token.WaitHandle.WaitOne(SampleIntervalMilliseconds))
                    break;
            }
        }
        finally
        {
            ReleaseCom(volumeObject);
            ReleaseCom(meterObject);
            ReleaseCom(device);
            ReleaseCom(devices);
        }
    }

    private static void WaitRetry(CancellationToken token) =>
        _ = token.WaitHandle.WaitOne(DeviceReopenIntervalMilliseconds);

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
}
