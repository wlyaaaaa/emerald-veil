using System.Diagnostics;
using System.Runtime.InteropServices;
using EmeraldVeil.Core;

namespace EmeraldVeil.App;

/// <summary>
/// Classifies only the latest low-level mouse/keyboard timestamp so the idle
/// source can distinguish a zero-displacement mouse move. Hooks are
/// observational except for that exact no-op event and the display shortcut.
/// No event is logged or persisted.
/// </summary>
internal sealed class LowLevelInputObserver : IDisposable
{
    private readonly InputActivityFilter _filter;
    private readonly NativeMethods.LowLevelHookProc _mouseCallback;
    private readonly NativeMethods.LowLevelHookProc _keyboardCallback;

    private nint _mouseHook;
    private nint _keyboardHook;
    private bool _disposed;
    private bool _chordLatched, _pendingChord;
    internal int ChordSequence { get; private set; }

    // A desktop transition can take the matching key-up away from this hook.
    internal void ResetChord()
    {
        _chordLatched = false;
        CancelRequest();
    }

    private void CancelRequest()
    {
        _pendingChord = false;
        ChordSequence++;
    }

    internal event EventHandler? ImmediateDisplayHotKeyPressed;

    internal LowLevelInputObserver(InputActivityFilter filter)
    {
        _filter = filter;
        _mouseCallback = MouseHook;
        _keyboardCallback = KeyboardHook;
    }

    internal bool TryStart()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_mouseHook != nint.Zero && _keyboardHook != nint.Zero)
        {
            return true;
        }

        if (!NativeMethods.GetPhysicalCursorPos(out var cursor))
        {
            Debug.WriteLine("Unable to establish the initial pointer position.");
            return false;
        }

        _filter.InitializePointerPosition(cursor.X, cursor.Y);
        nint moduleHandle = NativeMethods.GetModuleHandle(moduleName: null);
        _mouseHook = NativeMethods.SetWindowsHookEx(
            NativeMethods.WhMouseLl,
            _mouseCallback,
            moduleHandle,
            threadId: 0);
        _keyboardHook = NativeMethods.SetWindowsHookEx(
            NativeMethods.WhKeyboardLl,
            _keyboardCallback,
            moduleHandle,
            threadId: 0);

        if (_mouseHook != nint.Zero && _keyboardHook != nint.Zero)
        {
            return true;
        }

        Stop();
        Debug.WriteLine("Unable to install the narrow zero-movement observer.");
        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Stop();
        _disposed = true;
    }

    private void Stop()
    {
        if (_mouseHook != nint.Zero)
        {
            _ = NativeMethods.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = nint.Zero;
        }

        if (_keyboardHook != nint.Zero)
        {
            _ = NativeMethods.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = nint.Zero;
        }
    }

    private nint MouseHook(int code, nint message, nint dataPointer)
    {
        if (code >= 0)
        {
            try
            {
                var data = Marshal.PtrToStructure<NativeMethods.MouseLowLevelHookData>(
                    dataPointer);
                bool shouldSuppress = _filter.ObserveMouse(
                    data.Time,
                    message.ToInt32(),
                    data.Flags,
                    data.Point.X,
                    data.Point.Y,
                    out bool isActivity);
                if (_pendingChord && isActivity) CancelRequest();
                if (shouldSuppress)
                {
                    return new nint(1);
                }
            }
            catch (Exception exception)
            {
                Debug.WriteLine($"Unable to classify low-level mouse input: {exception}");
            }
        }

        return NativeMethods.CallNextHookEx(_mouseHook, code, message, dataPointer);
    }

    private nint KeyboardHook(int code, nint message, nint dataPointer)
    {
        if (code >= 0)
        {
            try
            {
                var data = Marshal.PtrToStructure<NativeMethods.KeyboardLowLevelHookData>(
                    dataPointer);
                _filter.ObserveKeyboard(data.Time);
                int messageId = message.ToInt32();
                bool keyDown = messageId is NativeMethods.WmKeyDown or NativeMethods.WmSysKeyDown;
                bool keyUp = messageId is NativeMethods.WmKeyUp or NativeMethods.WmSysKeyUp;
                if (data.VirtualKey == NativeMethods.VkE && keyDown && (_chordLatched || NativeMethods.IsImmediateDisplayModifierDown()))
                {
                    if (!_chordLatched)
                    {
                        _chordLatched = _pendingChord = true;
                        ChordSequence++;
                    }
                    // Ctrl+Win+E belongs to Emerald Veil once the resident observer is active.
                    // Consume E so an older WM_HOTKEY registration cannot also fire.
                    return new nint(1);
                }
                // A new press starts unrelated input. Still consume the original E-up.
                if (_pendingChord && keyDown) CancelRequest();
                bool releasedE = data.VirtualKey == NativeMethods.VkE && keyUp && _chordLatched;
                if (releasedE) _chordLatched = false;
                if (_pendingChord && !_chordLatched && keyUp && (releasedE || data.VirtualKey is NativeMethods.VkControl
                    or NativeMethods.VkLeftControl or NativeMethods.VkRightControl or NativeMethods.VkLeftWin or NativeMethods.VkRightWin))
                {
                    ChordSequence++;
                    ImmediateDisplayHotKeyPressed?.Invoke(this, EventArgs.Empty);
                }
                if (releasedE) return new nint(1);
            }
            catch (Exception exception)
            {
                Debug.WriteLine($"Unable to classify low-level keyboard input: {exception}");
            }
        }

        return NativeMethods.CallNextHookEx(_keyboardHook, code, message, dataPointer);
    }
}
