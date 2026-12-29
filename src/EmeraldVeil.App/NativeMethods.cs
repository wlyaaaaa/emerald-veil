using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace EmeraldVeil.App;

internal static class NativeMethods
{
    internal const uint SpiGetScreenSaveActive = 0x0010;
    internal const uint SpiSetScreenSaveActive = 0x0011;
    internal const uint SpiGetScreenSaveTimeout = 0x000E;
    internal const uint SpiSetScreenSaveTimeout = 0x000F;
    internal const uint SpiGetScreenSaveSecure = 0x0076;
    internal const uint SpiSetScreenSaveSecure = 0x0077;
    internal const int GwlExStyle = -20;
    internal const long WsExTransparent = 0x0000_0020L;
    internal const long WsExToolWindow = 0x0000_0080L;
    internal const long WsExTopmost = 0x0000_0008L;
    internal const long WsExLayered = 0x0008_0000L;
    internal const long WsExNoActivate = 0x0800_0000L;

    internal const int WmNchittest = 0x0084;
    internal const int WmMouseActivate = 0x0021;
    internal const int WmDisplayChange = 0x007E;
    internal const int WmDpiChanged = 0x02E0;
    internal const int WmKeyDown = 0x0100;
    internal const int WmKeyUp = 0x0101;
    internal const int WmSysKeyDown = 0x0104;
    internal const int WmSysKeyUp = 0x0105;
    internal const int VkControl = 0x11;
    internal const int VkLeftControl = 0xA2;
    internal const int VkRightControl = 0xA3;
    internal const int VkE = 0x45;
    internal const int VkLeftWin = 0x5B;
    internal const int VkRightWin = 0x5C;
    internal const int HtTransparent = -1;
    internal const int MaNoActivate = 3;
    internal const int WhKeyboardLl = 13;
    internal const int WhMouseLl = 14;

    internal const uint SwpNoActivate = 0x0010;
    internal const uint SwpShowWindow = 0x0040;
    internal const uint LwaAlpha = 0x0000_0002;
    internal const int SwHide = 0;
    internal const uint JobObjectLimitKillOnJobClose = 0x0000_2000;
    internal const int JobObjectExtendedLimitInformationClass = 9;

    internal static readonly nint HwndTopmost = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    internal struct LastInputInfo
    {
        internal uint CbSize;
        internal uint DwTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        internal int X;
        internal int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MouseLowLevelHookData
    {
        internal Point Point;
        internal uint MouseData;
        internal uint Flags;
        internal uint Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardLowLevelHookData
    {
        internal uint VirtualKey;
        internal uint ScanCode;
        internal uint Flags;
        internal uint Time;
        internal nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct JobObjectBasicLimitInformation
    {
        internal long PerProcessUserTimeLimit;
        internal long PerJobUserTimeLimit;
        internal uint LimitFlags;
        internal nuint MinimumWorkingSetSize;
        internal nuint MaximumWorkingSetSize;
        internal uint ActiveProcessLimit;
        internal nuint Affinity;
        internal uint PriorityClass;
        internal uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct IoCounters
    {
        internal ulong ReadOperationCount;
        internal ulong WriteOperationCount;
        internal ulong OtherOperationCount;
        internal ulong ReadTransferCount;
        internal ulong WriteTransferCount;
        internal ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct JobObjectExtendedLimitInformation
    {
        internal JobObjectBasicLimitInformation BasicLimitInformation;
        internal IoCounters IoInfo;
        internal nuint ProcessMemoryLimit;
        internal nuint JobMemoryLimit;
        internal nuint PeakProcessMemoryUsed;
        internal nuint PeakJobMemoryUsed;
    }

    internal delegate bool EnumWindowsProc(nint windowHandle, nint parameter);
    internal delegate nint LowLevelHookProc(int code, nint message, nint dataPointer);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetLastInputInfo(ref LastInputInfo lastInputInfo);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoGet(
        uint action,
        uint parameter,
        ref uint value,
        uint flags);

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfoSet(
        uint action,
        uint parameter,
        nint value,
        uint flags);

    [DllImport("kernel32.dll")]
    internal static extern uint GetTickCount();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    internal static extern int RegisterApplicationRestart(string? commandLine, uint flags);

    [DllImport("kernel32.dll")]
    internal static extern ulong GetTickCount64();

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    internal static extern nint GetModuleHandle(string? moduleName);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    internal static extern nint SetWindowsHookEx(
        int hookType,
        LowLevelHookProc callback,
        nint moduleHandle,
        uint threadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWindowsHookEx(nint hookHandle);

    [DllImport("user32.dll")]
    internal static extern nint CallNextHookEx(
        nint hookHandle,
        int code,
        nint message,
        nint dataPointer);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetPhysicalCursorPos(out Point point);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern nint GetWindowLongPtr64(nint windowHandle, int index);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(nint windowHandle, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr64(nint windowHandle, int index, nint value);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(nint windowHandle, int index, int value);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(
        nint windowHandle,
        nint insertAfter,
        int x,
        int y,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(nint windowHandle, out Rect rectangle);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumWindows(EnumWindowsProc callback, nint parameter);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint GetWindowThreadProcessId(
        nint windowHandle,
        out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(nint windowHandle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ShowWindow(nint windowHandle, int command);

    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetLayeredWindowAttributes(
        nint windowHandle,
        uint colorKey,
        byte alpha,
        uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DestroyIcon(nint iconHandle);

    [DllImport("dwmapi.dll")]
    internal static extern int DwmFlush();

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true)]
    internal static extern SafeFileHandle CreateJobObject(
        nint securityAttributes,
        string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetInformationJobObject(
        SafeFileHandle jobHandle,
        int informationClass,
        ref JobObjectExtendedLimitInformation information,
        uint informationLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool AssignProcessToJobObject(
        SafeFileHandle jobHandle,
        nint processHandle);


    internal static bool AreImmediateDisplayChordKeysHeld() =>
        IsKeyDown(VkControl) || IsKeyDown(VkE) || IsKeyDown(VkLeftWin) || IsKeyDown(VkRightWin);

    internal static bool IsImmediateDisplayModifierDown() =>
        IsKeyDown(VkControl) && (IsKeyDown(VkLeftWin) || IsKeyDown(VkRightWin));

    private static bool IsKeyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    internal static nint GetWindowLongPtr(nint windowHandle, int index) =>
        nint.Size == 8
            ? GetWindowLongPtr64(windowHandle, index)
            : new nint(GetWindowLong32(windowHandle, index));

    internal static bool GetScreenSaverActive()
    {
        uint value = 0;
        if (!SystemParametersInfoGet(SpiGetScreenSaveActive, 0, ref value, 0))
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        return value != 0;
    }

    internal static uint GetScreenSaverTimeout()
    {
        uint value = 0;
        if (!SystemParametersInfoGet(SpiGetScreenSaveTimeout, 0, ref value, 0))
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        return value;
    }

    internal static bool GetScreenSaverSecure()
    {
        uint value = 0;
        if (!SystemParametersInfoGet(SpiGetScreenSaveSecure, 0, ref value, 0))
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }

        return value != 0;
    }

    internal static void SetScreenSaverActive(bool active)
    {
        if (!SystemParametersInfoSet(
                SpiSetScreenSaveActive,
                active ? 1u : 0u,
                nint.Zero,
                flags: 0))
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    internal static void SetScreenSaverRuntimePolicy(
        uint timeoutSeconds,
        bool secure,
        bool active)
    {
        SetScreenSaverValue(SpiSetScreenSaveTimeout, timeoutSeconds);
        SetScreenSaverValue(SpiSetScreenSaveSecure, secure ? 1u : 0u);
        SetScreenSaverValue(SpiSetScreenSaveActive, active ? 1u : 0u);
    }

    private static void SetScreenSaverValue(uint action, uint value)
    {
        if (!SystemParametersInfoSet(action, value, nint.Zero, flags: 0))
        {
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
    }

    internal static void SetWindowLongPtr(nint windowHandle, int index, nint value)
    {
        if (nint.Size == 8)
        {
            _ = SetWindowLongPtr64(windowHandle, index, value);
        }
        else
        {
            _ = SetWindowLong32(windowHandle, index, value.ToInt32());
        }
    }
}
