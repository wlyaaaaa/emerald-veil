using System.Text.Json;

namespace EmeraldVeil.Core;

public sealed class LiveSnapshot(string? output = null)
{
    private static readonly string Output = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EmeraldVeil", "live.json");
    // The live reader marks a resident stale after five seconds.
    private const ulong HeartbeatMilliseconds = 4_000;
    private object? _lastMetrics;
    private ulong _heartbeatAt;

    public static object Project(JsonElement status, DateTimeOffset since, DateTimeOffset at) =>
        Snapshot(Metrics(status, since), since, at);

    private static object Snapshot(object metrics, DateTimeOffset since, DateTimeOffset at)
    {
        var beijing = since.ToOffset(TimeSpan.FromHours(8));
        return new { v = 1, at, scope = "现役程序只读状态；可用窗口不等于已观察到原生运动", session_scope = $"从 {beijing:yyyy-MM-dd HH:mm:ss zzz} 起，仅本次常驻；重启清零，不算成功率", metrics };
    }

    private static object Metrics(JsonElement status, DateTimeOffset since)
    {
        var p = status.GetProperty("presentation");
        bool enabled = status.GetProperty("enabled").GetBoolean(), visible = p.GetProperty("visible").GetBoolean();
        bool target = p.GetProperty("eligibleTarget").ValueKind != JsonValueKind.Null;
        bool suspended = p.GetProperty("automaticRetrySuspended").GetBoolean();
        int attempts = p.GetProperty("launchCount").GetInt32(), failures = p.GetProperty("failureCount").GetInt32();
        string? failure = p.GetProperty("lastFailure").GetString();
        var beijing = since.ToOffset(TimeSpan.FromHours(8));
        const string standby = "待命", noTarget = "没有能放的显示器";
        object headline = !enabled ? "关着" : suspended ? "出错停了" : visible ? "正在放" : target ? standby :
            new { text = $"{standby}：{noTarget}", short_text = standby, explanation_text = noTarget };
        return new {
            status = headline,
            enabled = enabled ? "开着" : "关着", target = target ? "有" : "没有",
            hotkey = status.GetProperty("hotKeyAvailable").GetBoolean() ? "能" : "不能",
            session = new { text = $"{beijing:MM-dd HH:mm} 起，试着放 {attempts} 次，出错 {failures} 次", attempts, failures, since },
            last_failure = failures == 0 ? (object)0 : failure?.Contains("initialization deadline", StringComparison.Ordinal) == true ? "Windows 自带泡泡没按时出窗口" : "画面启动或维护失败",
            retry = suspended ? "不会（已暂停自动重试）" : "会（没暂停）", consecutive_failures = p.GetProperty("consecutiveFailures").GetInt32()
        };
    }

    public ulong Write(object status, DateTimeOffset since, ulong tick)
    {
        // Anonymous types compare their fields by value, including the nested headline and session.
        var metrics = Metrics(JsonSerializer.SerializeToElement(status), since);
        if (tick < _heartbeatAt && metrics.Equals(_lastMetrics)) return _heartbeatAt;
        if (!Save(output ?? Output, Snapshot(metrics, since, DateTimeOffset.UtcNow))) return tick + 1_000;
        _lastMetrics = metrics;
        return _heartbeatAt = tick + HeartbeatMilliseconds;
    }

    public static void Stopped() => Save(Output, new { v = 1, at = DateTimeOffset.UtcNow, scope = "常驻程序已退出；其他状态未取", metrics = new { status = "没在运行" } });

    private static bool Save(string path, object value)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(value));
            File.Move(path + ".tmp", path, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine($"Live snapshot unavailable: {error.GetType().Name}");
            return false;
        }
    }
}
