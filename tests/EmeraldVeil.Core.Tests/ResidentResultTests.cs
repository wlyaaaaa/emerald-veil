using System.Text.Json;
using EmeraldVeil.Core;
namespace EmeraldVeil.Core.Tests;
public sealed class ResidentResultTests {
    [Fact] public void FreshSuccessReplacesTheFailureReason()
    {
        var path = Path.Combine(Path.GetTempPath(), "EmeraldVeil.Tests", Guid.NewGuid().ToString("N"), "last-result.json");
        ResidentResult.TryWrite(path, "failed", "屏保常驻程序异常退出：测试异常");
        using var failed = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal("failed", failed.RootElement.GetProperty("state").GetString());
        Assert.Equal("屏保常驻程序异常退出：测试异常", failed.RootElement.GetProperty("reason_zh").GetString());
        var failedTime = failed.RootElement.GetProperty("observed_at").GetDateTimeOffset();
        Thread.Sleep(20);
        ResidentResult.TryWrite(path, "success", "屏保常驻程序已启动");
        using var success = JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal("success", success.RootElement.GetProperty("state").GetString());
        Assert.Equal("屏保常驻程序已启动", success.RootElement.GetProperty("reason_zh").GetString());
        Assert.True(success.RootElement.GetProperty("observed_at").GetDateTimeOffset() > failedTime);
    }

    [Fact] public void SharingConflictRetriesBrieflyAndCleansTempOnFinalFailure()
    {
        var dir = Path.Combine(Path.GetTempPath(), "EmeraldVeil.Tests", Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "last-result.json");
        try
        {
            ResidentResult.TryWrite(path, "success", "屏保常驻程序已启动");
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Assert.False(ResidentResult.TryWrite(path, "failed", "锁定测试", out var error, maxAttempts: 2, retryDelayMs: 5));
                Assert.False(string.IsNullOrWhiteSpace(error));
                Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
            }
            using var transient = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            _ = Task.Run(() => { Thread.Sleep(20); transient.Dispose(); });
            Assert.True(ResidentResult.TryWrite(path, "failed", "释放后成功", out var retryError, maxAttempts: 8, retryDelayMs: 15));
            Assert.Null(retryError);
            using var updated = JsonDocument.Parse(File.ReadAllText(path));
            Assert.Equal("failed", updated.RootElement.GetProperty("state").GetString());
            Assert.Empty(Directory.GetFiles(dir, "*.tmp"));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
