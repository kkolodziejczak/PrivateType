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
    private readonly ShortcutKeyRouter router = new();
    private HotkeyReservation? reservation;

    public ShortcutHook() => callback = HookCallback;

    // Carries the press number, read here as the key event happens, for EndToggle.
    public event Action<long>? Held;
    public event Action? Released;
    public event Action? HistoryRequested;

    public KeyChord HistoryShortcut
    {
        get => router.HistoryShortcut;
        set => router.HistoryShortcut = value;
    }

    public bool HistoryShortcutEnabled
    {
        get => router.HistoryShortcutEnabled;
        set => router.HistoryShortcutEnabled = value;
    }

    public bool ToggleMode
    {
        get => router.ToggleMode;
        set => router.ToggleMode = value;
    }

    // False when another program holds the shortcut: the hook still runs, and a later Resume can take another one.
    public bool Start(HotkeyDefinition hotkey)
    {
        hook = NativeMethods.SetWindowsHookExW(NativeMethods.WhKeyboardLl, callback, NativeMethods.GetModuleHandleW(Process.GetCurrentProcess().MainModule?.ModuleName), 0);
        if (hook == nint.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not register the global dictation shortcut.");

        reservation = HotkeyReservation.TryReserve(hotkey);
        return reservation is not null;
    }

    // A dictation still held is released, as its own release can no longer reach PrivateType.
    public void Suspend()
    {
        reservation?.Dispose();
        reservation = null;
        router.Suspended = true;
        ReleaseHeld();
    }

    // Ends a held or toggled-on dictation as its own release would. It is announced like a key release, so it
    // follows its press in the same queue. Called on the thread that runs the hook.
    public void ReleaseHeld()
    {
        if (router.Clear())
            Released?.Invoke();
    }

    public bool ReleaseIfKeyIsUp()
    {
        if (!router.ReleaseIfPhysicallyUp(NativeMethods.IsKeyDown))
            return false;

        Released?.Invoke();
        return true;
    }

    // True when this press's toggled-on dictation was ended, so the next press starts a new one. Called
    // on the thread that runs the hook, so it never races a key event.
    public bool EndToggle(long press) => router.EndToggle(press);

    // False when the shortcut is taken; dictation then stays off until a resume succeeds.
    public bool Resume(HotkeyDefinition hotkey)
    {
        // Replace an active reservation rather than failing, so a repeated resume cannot leave
        // the app without a working shortcut.
        reservation?.Dispose();
        reservation = HotkeyReservation.TryReserve(hotkey);
        router.Suspended = false;
        return reservation is not null;
    }

    public void Dispose()
    {
        if (hook != nint.Zero)
            NativeMethods.UnhookWindowsHookEx(hook);
        hook = nint.Zero;
        reservation?.Dispose();
        reservation = null;
        router.Clear();
    }

    private nint HookCallback(int code, nint wParam, nint lParam)
    {
        if (code < 0)
            return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);
        var key = Marshal.ReadInt32(lParam);
        var route = router.Route(wParam, key, reservation?.Hotkey, NativeMethods.IsKeyDown);
        if (route == KeyRoute.PassThrough)
            return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);

        Act(route, key);
        return 1;
    }

    private void Act(KeyRoute route, int key)
    {
        if (route == KeyRoute.ReplayModifierRelease)
            ModifierReleaseMask.Replay((ushort)key);
        if (route == KeyRoute.StartDictation)
        {
            Held?.Invoke(router.Press);
            return;
        }
        var announce = route switch
        {
            KeyRoute.OpenHistory => HistoryRequested,
            KeyRoute.StopDictation => Released,
            _ => null
        };
        announce?.Invoke();
    }
}
