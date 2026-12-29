using System.Text.Json;
using System.Windows.Threading;
using EmeraldVeil.App;

// Run with a stable Windows default playback endpoint. No resident startup or settings changes.
using var audio = new AudioPlaybackActivity();
using var stop = new CancellationTokenSource(2500);
audio.SampleDefaultDevice(stop.Token);
if (!stop.IsCancellationRequested) throw new Exception("Unexpected device reopen.");
var input = new Input();
await using var controller = new VeilController(new VeilWindow(), input, TimeSpan.FromMinutes(6));
void Expect(string? expected)
{
    if (!SpinWait.SpinUntil(() => JsonSerializer.SerializeToElement(controller.ReadStatus())
        .GetProperty("lastMonitorError").GetString() == expected, 2000))
        throw new Exception($"Expected monitor error: {expected ?? "none"}");
}
controller.Start();
Expect("policy");
input.Fault = true;
Expect("input");
input.Fault = false;
Expect("policy");
input.Tick += 31_000;
Expect(null);
Console.WriteLine("Default endpoint reuse and independent monitor/policy recovery passed.");

sealed class Input : IIdleInputSource
{
    public volatile bool Fault;
    public volatile uint Tick = 1000;
    public NativeIdleSample Read() => Fault ? throw new Exception("input") : new(true, Tick, Tick, Tick);
}
static class NativeBubblesSettings
{
    static int checks;
    public static bool IsEnabled() => false;
    public static bool EnsureRuntimePolicy() => ++checks == 1 ? throw new Exception("policy") : false;
}
sealed class VeilWindow
{
    public Dispatcher Dispatcher { get; } = Dispatcher.CurrentDispatcher;
    public bool IsPresentationActive => false;
    public bool IsVeilVisible => false;
    public object ReadStatus() => new { };
    public void ShowVeil() => throw new Exception("Unexpected launch");
    public void HideVeil() { }
    public void ResetRecovery() { }
}
