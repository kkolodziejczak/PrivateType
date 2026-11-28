using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using PrivateType.App.Interop;
using PrivateType.Core.Settings;

namespace PrivateType.App.Hotkeys;

internal sealed class ShortcutHook : IDisposable
{
    internal const string NoAvailableShortcutMessage = "The dictation shortcut is in use by another program. Close another PrivateType copy that may be using it, or choose another shortcut in Settings.";

    private readonly NativeMethods.HookProc callback;
    private nint hook;
    private readonly HeldShortcutTracker held = new();
    private readonly HistoryShortcut history = new();
    private HotkeyReservation? reservation;

    public ShortcutHook() => callback = HookCallback;

    public event Action? Held;
    public event Action? Released;
    public event Action? HistoryRequested;

    public KeyChord HistoryShortcut
    {
        get => history.Chord;
        set => history.Chord = value;
    }

    // The history shortcut is claimed only while dictation history is on; otherwise Windows keeps it.
    public bool HistoryShortcutEnabled
    {
        get => historyShortcutEnabled;
        set
        {
            historyShortcutEnabled = value;
            if (!value)
                history.Clear();
        }
    }

    private bool historyShortcutEnabled;

    // Hold: dictate while the shortcut is down. Toggle: press to start, press again to stop.
    public bool ToggleMode
    {
        get => toggleMode;
        set
        {
            if (toggleMode != value)
                held.Clear();
            toggleMode = value;
        }
    }

    private bool toggleMode;

    // False when another program holds the shortcut: the hook still runs, and a later Resume can take another one.
    public bool Start(HotkeyDefinition hotkey)
    {
        hook = NativeMethods.SetWindowsHookExW(NativeMethods.WhKeyboardLl, callback, NativeMethods.GetModuleHandleW(Process.GetCurrentProcess().MainModule?.ModuleName), 0);
        if (hook == nint.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not register the global dictation shortcut.");

        reservation = HotkeyReservation.TryReserve(hotkey);
        return reservation is not null;
    }

    public void Suspend()
    {
        reservation?.Dispose();
        reservation = null;
        held.Clear();
        history.Clear();
    }

    public bool ReleaseIfKeyIsUp()
    {
        if (!held.ReleaseIfPhysicallyUp(NativeMethods.IsKeyDown))
            return false;

        Released?.Invoke();
        return true;
    }

    // False when the shortcut is taken; dictation then stays off until a resume succeeds.
    public bool Resume(HotkeyDefinition hotkey)
    {
        // Replace an active reservation rather than failing, so a repeated resume cannot leave
        // the app without a working shortcut.
        reservation?.Dispose();
        reservation = HotkeyReservation.TryReserve(hotkey);
        return reservation is not null;
    }

    public void Dispose()
    {
        if (hook != nint.Zero)
            NativeMethods.UnhookWindowsHookEx(hook);
        hook = nint.Zero;
        reservation?.Dispose();
        reservation = null;
        held.Clear();
    }

    private nint HookCallback(int code, nint wParam, nint lParam)
    {
        if (code < 0)
            return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);
        var key = Marshal.ReadInt32(lParam);
        if (history.TakeModifierRelease(wParam, key))
        {
            ModifierReleaseMask.Replay((ushort)key);
            return 1;
        }

        // Suspended along with the dictation shortcut while Settings or Teach is open.
        if (HistoryShortcutEnabled && reservation is not null && history.Handle(wParam, key, NativeMethods.IsKeyDown, out var opened))
        {
            if (opened)
                HistoryRequested?.Invoke();
            return 1;
        }

        var hotkey = reservation?.Hotkey.VirtualKey == key ? reservation.Hotkey : null;

        if (ToggleMode)
            return HandleToggle(code, wParam, lParam, key, hotkey);

        if (HotkeyMessage.IsKeyDown(wParam) && held.Held is null && hotkey is not null && NativeMethods.IsKeyDown(VirtualKeys.Control) && NativeMethods.IsKeyDown(VirtualKeys.Shift))
        {
            held.TryPress(hotkey);
            Held?.Invoke();
            return 1;
        }
        if (HotkeyMessage.IsKeyUp(wParam))
        {
            switch (held.KeyUp(key))
            {
                case HeldKeyUpResult.Released:
                    Released?.Invoke();
                    return 1;
                case HeldKeyUpResult.Swallowed:
                    return 1;
            }
        }
        return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);
    }

    private nint HandleToggle(int code, nint wParam, nint lParam, int key, HotkeyDefinition? hotkey)
    {
        if (HotkeyMessage.IsKeyDown(wParam) && hotkey is not null && NativeMethods.IsKeyDown(VirtualKeys.Control) && NativeMethods.IsKeyDown(VirtualKeys.Shift))
        {
            switch (held.ToggleKeyDown(hotkey))
            {
                case ToggleKeyResult.Started:
                    Held?.Invoke();
                    break;
                case ToggleKeyResult.Stopped:
                    Released?.Invoke();
                    break;
            }
            return 1;
        }
        if (HotkeyMessage.IsKeyUp(wParam) && held.ToggleKeyUp(key))
            return 1;
        return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);
    }

}
