using System.Diagnostics;
using System.Text.Json;
namespace EmeraldVeil.Core;
public static class ResidentResult {
    public static void TryWrite(string path, string state, string reason) => TryWrite(path, state, reason, out _);

    public static bool TryWrite(string path, string state, string reason, out string? error, int maxAttempts = 4, int retryDelayMs = 25) {
        error = null;
        string? tempPath = null;
        try
        {
            var fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            tempPath = $"{fullPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(new {
                schema = "emerald-veil.result.v1", state, result = "resident_" + state, reason_zh = reason,
                observed_at = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)), process_id = Environment.ProcessId }));
            var attempts = Math.Max(1, maxAttempts);
            for (var attempt = 0; attempt < attempts; attempt++)
            {
                try
                {
                    File.Move(tempPath, fullPath, overwrite: true);
                    tempPath = null;
                    return true;
                }
                catch (Exception ex) when (attempt + 1 < attempts && (ex is IOException or UnauthorizedAccessException))
                {
                    if (retryDelayMs > 0) Thread.Sleep(retryDelayMs);
                }
            }
            return false;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            Trace.WriteLine($"[EmeraldVeil] ResidentResult.TryWrite failed ({state}): {ex.GetType().Name}: {ex.Message}");
            return false;
        }
        finally
        {
            if (tempPath is not null)
            {
                try { File.Delete(tempPath); } catch (Exception) { }
            }
        }
    }
}
