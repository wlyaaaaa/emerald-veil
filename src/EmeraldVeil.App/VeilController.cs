using System.Diagnostics;
using System.Windows.Threading;
using EmeraldVeil.Core;
using Microsoft.Win32;

namespace EmeraldVeil.App;

internal sealed class VeilController : IAsyncDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan PreviewDuration = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan RendererRecoveryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RuntimePolicyMaintenanceInterval = TimeSpan.FromSeconds(30);
    private readonly VeilWindow _window;
    private readonly IIdleInputSource _inputSource;
    private readonly IdleTimeline _timeline = new();
    private readonly GamepadActivity _gamepad = new();
    private readonly AudioPlaybackActivity _audio = new();
    private readonly VeilActivationPolicy _policy;
    private readonly VeilModeReconciler _reconciler = new(RendererRecoveryDelay, Stopwatch.Frequency);
    private readonly CancellationTokenSource _cancellation = new();
    private readonly object _stateLock = new();
    private Task? _monitorTask;
    private bool _hotKeyAvailable;
    private string? _hotKeyError;
    private readonly PreviewSession _preview = new();
    private ulong _suppressIdleUntilTick64;
    // Check on the first monitor tick. Windows can reject setting changes during logon.
    private ulong _nextRuntimePolicyCheckTick64;
    private IdleObservation _lastObservation = new(false, TimeSpan.Zero);
    private bool _audioActive;
    private string? _lastMonitorError;
    private string? _runtimePolicyError;
    private string? _applyError;
    private VeilMode _desiredMode;
    private bool _applyQueued;
    private ulong _nextLiveTick64;
    private readonly LiveSnapshot _live = new();
    private (bool Enabled, bool HotKey, bool Active, bool Visible) _lastLiveState;
    private volatile bool _refreshLive;
    private volatile bool _liveQueued;
    private readonly DateTimeOffset _started = Process.GetCurrentProcess().StartTime.ToUniversalTime();

    internal VeilController(VeilWindow window, IIdleInputSource inputSource, TimeSpan activationDelay)
    {
        _window = window;
        _inputSource = inputSource;
        _policy = new VeilActivationPolicy(activationDelay);
    }

    internal TimeSpan ActivationDelay => _policy.ActivationDelay;
    internal void SetHotKeyAvailability(bool available, string? error)
    {
        lock (_stateLock)
        {
            _hotKeyAvailable = available;
            _hotKeyError = error;
        }
    }
    internal void Start()
    {
        if (_monitorTask is not null) return;
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
        _audio.Start();
        _monitorTask = Task.Run(MonitorLoopAsync);
    }

    internal object ReadStatus()
    {
        lock (_stateLock)
        {
            return new
            {
                schema = "emerald-veil.status.v1",
                version = typeof(VeilController).Assembly.GetName().Version?.ToString(),
                processId = Environment.ProcessId,
                enabled = NativeBubblesSettings.IsEnabled(),
                activationSeconds = ActivationDelay.TotalSeconds,
                idleSeconds = _lastObservation.IdleDuration.TotalSeconds,
                inputReliable = _lastObservation.IsReliable,
                audioActive = _audioActive,
                desiredMode = _desiredMode.ToString(),
                lastMonitorError = _lastMonitorError ?? _runtimePolicyError ?? _applyError,
                immediateHotKey = "Ctrl+Win+E",
                hotKeyAvailable = _hotKeyAvailable,
                hotKeyError = _hotKeyError,
                presentation = _window.ReadStatus(),
            };
        }
    }

    internal void RequestPreview() => RequestExplicitDisplay(PreviewDuration);
    internal void RequestImmediateDisplay() => RequestExplicitDisplay(timeout: null);

    internal async Task RequestImmediateDisplayFromHotKeyAsync(LowLevelInputObserver observer)
    {
        try
        {
            int sequence = observer.ChordSequence;
            // Check after the hook returns. If a modifier is still down its
            // release will signal us again, with no polling while keys are held.
            await Task.Delay(20, _cancellation.Token).ConfigureAwait(true);
            if (sequence != observer.ChordSequence || NativeMethods.AreImmediateDisplayChordKeysHeld()) return;

            // Low-level input and GetLastInputInfo can settle on adjacent scheduler
            // turns, and an older owner of this chord may also receive key-up. Do
            // not baseline the screen saver until input has stayed unchanged for
            // a short bounded quiet period after every chord key is released.
            uint stableTick = 0;
            ulong? stableSince = null;
            for (int poll = 0; poll < 150 && sequence == observer.ChordSequence; poll++)
            {
                var sample = _inputSource.Read();
                if (!sample.Succeeded) break;
                if (stableSince is null || sample.LastInputTick32 != stableTick)
                {
                    stableTick = sample.LastInputTick32;
                    stableSince = sample.CurrentTick64;
                }
                if (sample.CurrentTick64 - stableSince.Value >= 250)
                {
                    RequestImmediateDisplay();
                    break;
                }
                await Task.Delay(20, _cancellation.Token).ConfigureAwait(true);
            }
            if (sequence == observer.ChordSequence) observer.ResetChord();
        }
        catch (OperationCanceledException) { }
    }

    private void RequestExplicitDisplay(TimeSpan? timeout)
    {
        var sample = _inputSource.Read();
        lock (_stateLock)
        {
            if (!sample.Succeeded || !NativeBubblesSettings.IsEnabled()) return;
            _preview.Request(sample.LastInputTick32, sample.CurrentTick64, timeout);
            // A command without local input must not turn an expired preview into another idle launch.
            _suppressIdleUntilTick64 = sample.CurrentTick64 + (ulong)ActivationDelay.TotalMilliseconds;
        }
        _window.ResetRecovery();
        _refreshLive = true;
        QueueMode(VeilMode.Preview);
    }

    public async ValueTask DisposeAsync()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        _cancellation.Cancel();
        if (_monitorTask is not null)
        {
            try { await _monitorTask.ConfigureAwait(false); }
            catch (OperationCanceledException) { }
        }
        _cancellation.Dispose();
        _audio.Dispose();
    }

    private async Task MonitorLoopAsync()
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (await timer.WaitForNextTickAsync(_cancellation.Token).ConfigureAwait(false))
        {
            try
            {
                var sample = _inputSource.Read();
                bool gamepadActive = _gamepad.IsActive(sample.CurrentTick64);
                bool audioActive = _audio.IsActive(sample.CurrentTick64);
                var observation = _timeline.Observe(sample.Succeeded, sample.CurrentTick32,
                    sample.CurrentTick64, sample.LastInputTick32, gamepadActive, audioActive);
                MaintainRuntimePolicy(sample.CurrentTick64);
                bool enabled, hotKey, suppressed;
                bool preview;
                lock (_stateLock)
                {
                    _lastObservation = observation;
                    _audioActive = audioActive;
                    enabled = NativeBubblesSettings.IsEnabled();
                    hotKey = _hotKeyAvailable;
                    suppressed = !enabled;
                    preview = _preview.Observe(sample.Succeeded, sample.LastInputTick32,
                        sample.CurrentTick64, allowed: !suppressed && !gamepadActive);
                    suppressed |= !preview && sample.CurrentTick64 < _suppressIdleUntilTick64;
                }
                // Display-specific blackout exclusion belongs to the display resolver;
                // it must not freeze the shared user-session idle clock.
                QueueMode(_policy.Evaluate(observation, suppressed, preview));
                QueueLive(sample.CurrentTick64, enabled, hotKey);
                lock (_stateLock) { _lastMonitorError = null; }
            }
            catch (Exception exception)
            {
                lock (_stateLock) { _lastMonitorError = exception.Message; }
                QueueMode(VeilMode.Hidden);
            }
        }
    }

    private void OnDisplayChanged(object? sender, EventArgs args) => _refreshLive = true;

    private void QueueLive(ulong tick, bool enabled, bool hotKey)
    {
        var state = (enabled, hotKey, _window.IsPresentationActive, _window.IsVeilVisible);
        if (_liveQueued || (!_refreshLive && state == _lastLiveState && tick < _nextLiveTick64)) return;
        _refreshLive = false;
        _lastLiveState = state;
        _liveQueued = true;
        _ = _window.Dispatcher.InvokeAsync(() =>
        {
            try { _nextLiveTick64 = _live.Write(ReadStatus(), _started, (ulong)Environment.TickCount64); }
            finally { _liveQueued = false; }
        }, DispatcherPriority.Background);
    }

    private void MaintainRuntimePolicy(ulong currentTick64)
    {
        if (currentTick64 < _nextRuntimePolicyCheckTick64) return;
        _nextRuntimePolicyCheckTick64 = currentTick64 + (ulong)RuntimePolicyMaintenanceInterval.TotalMilliseconds;
        // A skipped policy check says nothing about recovery from the previous failure.
        string? error = null;
        try { _ = NativeBubblesSettings.EnsureRuntimePolicy(); }
        catch (Exception exception) { error = exception.Message; }
        lock (_stateLock) { _runtimePolicyError = error; }
    }

    private void QueueMode(VeilMode mode)
    {
        lock (_stateLock)
        {
            if (_desiredMode != mode) _refreshLive = true;
            _desiredMode = mode;
            if (!_reconciler.ShouldApply(mode, _window.IsPresentationActive, Stopwatch.GetTimestamp()) || _applyQueued)
                return;
            _applyQueued = true;
        }
        if (_window.Dispatcher.CheckAccess()) ApplyLatestMode();
        else _ = _window.Dispatcher.InvokeAsync(ApplyLatestMode, DispatcherPriority.Send);
    }

    private void ApplyLatestMode()
    {
        VeilMode mode;
        lock (_stateLock)
        {
            _applyQueued = false;
            mode = _desiredMode;
        }
        try
        {
            if (mode == VeilMode.Hidden) _window.HideVeil();
            else _window.ShowVeil();
            lock (_stateLock) { _applyError = null; }
        }
        catch (Exception exception)
        {
            lock (_stateLock) { _applyError = exception.Message; }
            _window.HideVeil();
        }
    }
}
