using System.Text.Json;
using EmeraldVeil.Core;

namespace EmeraldVeil.Core.Tests;

public class LiveSnapshotTests
{
    [Fact]
    public void WritesOnPublicChangeOrHeartbeatButNotIdleTimeAlone()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "live.json");
        var writer = new LiveSnapshot(path);
        ulong Write(ulong tick, int attempts) => writer.Write(new { idleSeconds = tick / 1000, enabled = true,
            hotKeyAvailable = true, presentation = new { visible = false, eligibleTarget = (string?)null,
                automaticRetrySuspended = false, launchCount = attempts, failureCount = 0,
                consecutiveFailures = 0, lastFailure = (string?)null } }, DateTimeOffset.UnixEpoch, tick);
        try
        {
            ulong due = Write(0, 0);
            Assert.InRange(due, 2_001UL, 4_999UL);
            Assert.True(File.Exists(path));
            File.Delete(path);
            Assert.Equal(due, Write(2_000, 0));
            Assert.False(File.Exists(path));
            due = Write(2_050, 1);
            Assert.True(File.Exists(path));
            File.Delete(path);
            Write(due, 1);
            Assert.True(File.Exists(path));
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(false, false, false, false, "关着")]
    [InlineData(true, false, false, true, "出错停了")]
    [InlineData(true, false, false, false, "待命：没有能放的显示器")]
    [InlineData(true, true, false, false, "待命")]
    [InlineData(true, true, true, false, "正在放")]
    public void ReportsSessionCountsWithoutPublishingIdentityOrFailurePaths(bool enabled, bool target, bool visible, bool suspended, string expected)
    {
        var status = JsonSerializer.SerializeToElement(new { enabled, hotKeyAvailable = true, presentation = new {
            visible, eligibleTarget = target ? "PRIVATE-MONITOR" : null, automaticRetrySuspended = suspended,
            launchCount = 3, failureCount = 2, consecutiveFailures = 0, lastFailure = @"C:\PRIVATE\failed.png" } });
        string json = JsonSerializer.Serialize(LiveSnapshot.Project(status, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
        var metrics = JsonDocument.Parse(json).RootElement.GetProperty("metrics");
        Assert.Equal(expected, (metrics.GetProperty("status") is { ValueKind: JsonValueKind.Object } headline ? headline.GetProperty("text") : metrics.GetProperty("status")).GetString());
        Assert.Equal(3, metrics.GetProperty("session").GetProperty("attempts").GetInt32());
        Assert.Equal(2, metrics.GetProperty("session").GetProperty("failures").GetInt32());
        Assert.DoesNotContain("PRIVATE", json);
    }
}
