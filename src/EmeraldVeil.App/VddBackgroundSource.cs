using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using EmeraldVeil.Core;

namespace EmeraldVeil.App;

internal sealed record VddBackground(string MonitorId, string Image, uint Color, int Position,
    int EnginePid = 0, string? EngineExe = null, WallpaperSelection? Selection = null, string? Preview = null);

internal static class VddBackgroundSource
{
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string path);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out NativeMethods.Rect rect);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
    }
    internal static VddBackground Read()
    {
        var desktop = (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(
            new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"))!)!;
        VddBackground result;
        try
        {
            var monitorIds = Enumerable.Range(0, checked((int)desktop.GetMonitorDevicePathCount()))
                .Select(index => desktop.GetMonitorDevicePathAt((uint)index)).ToArray();
            string id = WallpaperSelection.SingleScreenFallback(monitorIds) ??
                monitorIds.Single(monitor => monitor.Contains("#MTT1337#", StringComparison.OrdinalIgnoreCase));
            result = new VddBackground(id, desktop.GetWallpaper(id), desktop.GetBackgroundColor(), desktop.GetPosition());
        }
        finally { Marshal.FinalReleaseComObject(desktop); }

        // The registered install locates the Workshop copy even when the engine is off.
        // Never start the desktop engine or select the user's current desktop scene.
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\WallpaperEngine", "installPath", null)
            is not string executable || !Path.IsPathFullyQualified(executable)) return result;
        string directory = Path.GetDirectoryName(executable)!;
        string work = Path.GetFullPath(Path.Combine(directory, "..", "..", "workshop", "content", "431960", "2408302288"));
        string preview = Path.Combine(work, "preview.jpg");
        if (File.Exists(preview)) result = result with { Preview = preview };
        string scene = Path.Combine(work, "scene.pkg");
        if (!File.Exists(scene)) return result;

        foreach (var process in Process.GetProcessesByName("wallpaper64").Concat(Process.GetProcessesByName("wallpaper32")))
        {
            using (process)
            {
                try
                {
                    if (process.SessionId != Process.GetCurrentProcess().SessionId || process.HasExited ||
                        !string.Equals(process.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase)) continue;
                    var selected = new WallpaperSelection("", scene, """{"volume":0}""");
                    try
                    {
                        using var stream = new FileStream(Path.Combine(directory, "config.json"), FileMode.Open,
                            FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        using var reader = new StreamReader(stream);
                        selected = WallpaperSelection.Read(reader.ReadToEnd(), Environment.UserName, result.MonitorId, scene) ?? selected;
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                        System.Text.Json.JsonException or InvalidOperationException) { }
                    return result with { EnginePid = process.Id, EngineExe = executable, Selection = selected };
                }
                catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException) { }
            }
        }
        return result;
    }
}
