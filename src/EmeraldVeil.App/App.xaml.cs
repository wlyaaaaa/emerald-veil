using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using EmeraldVeil.Core;
using Microsoft.Win32;

namespace EmeraldVeil.App;

public partial class App : System.Windows.Application
{
    private const string SingletonName = @"Local\EmeraldVeil.Singleton";
    private Mutex? _singleton;
    private bool _ownsSingleton;
    private string? _residentResultPath;
    private string? _residentFailure;
    private VeilWindow? _veilWindow;
    private VeilController? _controller;
    private TrayIconHost? _trayIcon;
    private LowLevelInputObserver? _inputObserver;
    private SessionCommandChannel? _commands;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (!Environment.UserInteractive || System.Diagnostics.Process.GetCurrentProcess().SessionId == 0)
        {
            WriteCommandResponse("{\"status\":\"interactive-session-required\"}");
            Shutdown(2);
            return;
        }
        var executablePath = Environment.ProcessPath
            ?? throw new InvalidOperationException("The executable path is unavailable.");
        var startAtLogin = new StartAtLoginService(executablePath);
        if (TryHandleMaintenanceCommand(e.Args, startAtLogin)) return;

        string? command = ReadCommand(e.Args);
        _singleton = new Mutex(initiallyOwned: true, SingletonName, out _ownsSingleton);
        if (!_ownsSingleton)
        {
            try
            {
                WriteCommandResponse(SessionCommandChannel.SendAsync(command ?? "status").GetAwaiter().GetResult());
                Shutdown(0);
            }
            catch (Exception exception)
            {
                WriteCommandResponse(JsonSerializer.Serialize(new { status = "command-unavailable", error = exception.Message }));
                Shutdown(2);
            }
            return;
        }
        if (command is "status")
        {
            WriteCommandResponse(JsonSerializer.Serialize(new
            {
                status = "not-running",
                reason_zh = "屏保常驻程序未运行，自动屏保和快捷键不可用",
            }));
            Shutdown(2);
            return;
        }

        _residentResultPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "EmeraldVeil", "last-result.json");
        DispatcherUnhandledException += (_, args) => RecordFailure(args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) => RecordFailure(args.ExceptionObject as Exception);
        // The resident is the sole hotkey owner. Ask Windows to restart this same
        // executable after an unexpected crash/hang or Restart Manager event; normal
        // shutdown is not restarted and no second helper/service/task is introduced.
        int restartRegistration = NativeMethods.RegisterApplicationRestart(commandLine: null, flags: 0);
        if (restartRegistration < 0)
            System.Diagnostics.Debug.WriteLine($"RegisterApplicationRestart failed: 0x{restartRegistration:X8}");

        var activationDelay = ReadActivationDelay(e.Args);
        var inputFilter = new InputActivityFilter();
        _inputObserver = new LowLevelInputObserver(inputFilter);
        _veilWindow = new VeilWindow();
        _controller = new VeilController(_veilWindow, new Win32IdleInputSource(inputFilter), activationDelay);
        _inputObserver.ImmediateDisplayHotKeyPressed += (_, _) => _ = _controller.RequestImmediateDisplayFromHotKeyAsync(_inputObserver);
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        StartInputObserver();
        _trayIcon = new TrayIconHost(_controller, startAtLogin);
        _commands = new SessionCommandChannel(request => Dispatcher.InvokeAsync(() => HandleCommand(request)).Task);
        _ = WallpaperEngineBackground.RecoverStaleAsync();
        _controller.Start();
        if (command == "show-now") _controller.RequestImmediateDisplay();
        else if (command == "preview") _controller.RequestPreview();
        ResidentResult.TryWrite(_residentResultPath, "success", "屏保常驻程序已启动");
    }

    private void StartInputObserver()
    {
        bool started = _inputObserver!.TryStart();
        _controller!.SetHotKeyAvailability(started, started ? null : "The existing low-level input observer could not be installed.");
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.SessionUnlock)
            ResetShortcut(e.Reason == SessionSwitchReason.SessionUnlock);
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode is PowerModes.Suspend or PowerModes.Resume)
            ResetShortcut(e.Mode == PowerModes.Resume);
    }

    private void ResetShortcut(bool returning) => _ = Dispatcher.InvokeAsync(() =>
    {
        _inputObserver!.ResetChord();
        if (returning) StartInputObserver();
    }, System.Windows.Threading.DispatcherPriority.Send);

    private string HandleCommand(string command)
    {
        if (_controller is null) return "{\"status\":\"not-running\"}";
        switch (command)
        {
            case "status": break;
            case "preview": _controller.RequestPreview(); break;
            case "show-now": _controller.RequestImmediateDisplay(); break;
            default: return "{\"status\":\"unknown-command\"}";
        }
        return JsonSerializer.Serialize(_controller.ReadStatus());
    }

    private static string? ReadCommand(IEnumerable<string> arguments)
    {
        foreach (string command in new[] { "status", "show-now", "preview" })
            if (arguments.Contains("--" + command, StringComparer.OrdinalIgnoreCase)) return command;
        return null;
    }

    private static void WriteCommandResponse(string response)
    {
        // A WinExe has no console of its own; redirected callers still receive JSON.
        try
        {
            using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
            output.WriteLine(response);
        }
        catch (IOException) { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_inputObserver is not null)
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        }
        _commands?.Dispose();
        _trayIcon?.Dispose();
        if (_controller is not null) _controller.DisposeAsync().AsTask().GetAwaiter().GetResult();
        if (_controller is not null) LiveSnapshot.Stopped();
        _veilWindow?.Dispose();
        _inputObserver?.Dispose();
        if (_ownsSingleton && _residentResultPath is not null && _residentFailure is null)
            ResidentResult.TryWrite(_residentResultPath, "stopped", "屏保常驻程序已退出");
        if (_singleton is not null)
        {
            if (_ownsSingleton) _singleton.ReleaseMutex();
            _singleton.Dispose();
        }
        base.OnExit(e);
    }

    private void RecordFailure(Exception? exception) => ResidentResult.TryWrite(_residentResultPath!, "failed",
        _residentFailure = "屏保常驻程序异常退出：" + (exception?.Message ?? "未知异常"));
    private bool TryHandleMaintenanceCommand(IReadOnlyCollection<string> arguments, StartAtLoginService startAtLogin)
    {
        try
        {
            if (arguments.Contains("--install-startup", StringComparer.OrdinalIgnoreCase))
            {
                startAtLogin.Enable();
                Environment.Exit(0);
                return true;
            }
            if (arguments.Contains("--remove-startup", StringComparer.OrdinalIgnoreCase))
            {
                startAtLogin.Disable();
                Environment.Exit(0);
                return true;
            }
            return false;
        }
        catch
        {
            Environment.Exit(1);
            return true;
        }
    }

    private static TimeSpan ReadActivationDelay(IEnumerable<string> arguments)
    {
        const string prefix = "--idle-seconds=";
        var value = arguments.FirstOrDefault(argument => argument.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (value is null) return TimeSpan.FromMinutes(6);
        if (!int.TryParse(value[prefix.Length..], out var seconds) || seconds is < 1 or > 86_400)
            throw new ArgumentException("--idle-seconds must be between 1 and 86400.");
        return TimeSpan.FromSeconds(seconds);
    }
}
