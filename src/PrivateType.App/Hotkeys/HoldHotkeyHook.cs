using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using PrivateType.Core.Settings;

namespace PrivateType.App.Hotkeys;

internal sealed class HoldHotkeyHook : IDisposable
{
    internal const string NoAvailableShortcutMessage = "The dictation shortcut is in use by another program. Close another PrivateType copy that may be using it, then try again.";

    private const int WhKeyboardLl = 13;
    private const int VkControl = 0x11;
    private const int VkShift = 0x10;
    private readonly HookProcedure callback;
    private nint hook;
    private readonly HeldShortcutTracker held = new();
    private readonly HistoryShortcut history = new();
    private HotkeyReservation? reservation;

    public HoldHotkeyHook() => callback = HookCallback;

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

    public void Start(HotkeyDefinition hotkey)
    {
        reservation = HotkeyReservation.TryReserve(hotkey) ?? throw new Win32Exception(NoAvailableShortcutMessage);

        hook = SetWindowsHookEx(WhKeyboardLl, callback, GetModuleHandle(Process.GetCurrentProcess().MainModule?.ModuleName), 0);
        if (hook == nint.Zero)
        {
            reservation.Dispose();
            reservation = null;
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not register the global dictation shortcut.");
        }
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
        if (!held.ReleaseIfPhysicallyUp(IsPressed))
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
            UnhookWindowsHookEx(hook);
        hook = nint.Zero;
        reservation?.Dispose();
        reservation = null;
        held.Clear();
    }

    private nint HookCallback(int code, nint wParam, nint lParam)
    {
        if (code < 0)
            return CallNextHookEx(hook, code, wParam, lParam);
        var key = Marshal.ReadInt32(lParam);
        if (history.TakeModifierRelease(wParam, key))
        {
            ModifierReleaseMask.Replay((ushort)key);
            return 1;
        }

        // Suspended along with the dictation shortcut while Settings or Teach is open.
        if (HistoryShortcutEnabled && reservation is not null && history.Handle(wParam, key, IsPressed, out var opened))
        {
            if (opened)
                HistoryRequested?.Invoke();
            return 1;
        }

        var hotkey = reservation?.Hotkey.VirtualKey == key ? reservation.Hotkey : null;

        if (ToggleMode)
            return HandleToggle(code, wParam, lParam, key, hotkey);

        if (HotkeyMessage.IsKeyDown(wParam) && held.Held is null && hotkey is not null && IsPressed(VkControl) && IsPressed(VkShift))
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
        return CallNextHookEx(hook, code, wParam, lParam);
    }

    private nint HandleToggle(int code, nint wParam, nint lParam, int key, HotkeyDefinition? hotkey)
    {
        if (HotkeyMessage.IsKeyDown(wParam) && hotkey is not null && IsPressed(VkControl) && IsPressed(VkShift))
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
        return CallNextHookEx(hook, code, wParam, lParam);
    }

    private static bool IsPressed(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    private delegate nint HookProcedure(int code, nint wParam, nint lParam);
    [DllImport("user32.dll", SetLastError = true)] private static extern nint SetWindowsHookEx(int idHook, HookProcedure procedure, nint module, uint threadId);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] private static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int virtualKey);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? moduleName);
}
