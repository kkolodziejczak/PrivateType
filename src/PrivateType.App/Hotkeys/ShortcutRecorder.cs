using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using PrivateType.App.Interop;
using PrivateType.Core.Settings;

namespace PrivateType.App.Hotkeys;

// Records a combination such as Win+Shift+V. Windows claims many Win combinations before a window
// sees them, so recording uses a keyboard hook that runs only while the shortcut box has focus.
internal sealed class ShortcutRecorderHook : IDisposable
{
    private const int LlkhfInjected = 0x10;
    private readonly KeyChordRecorder recorder = new();
    private readonly NativeMethods.HookProc callback;
    private readonly Action<KeyChord> recorded;
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private nint hook;

    public ShortcutRecorderHook(Action<KeyChord> recorded)
    {
        this.recorded = recorded;
        callback = HookCallback;
        hook = NativeMethods.SetWindowsHookExW(NativeMethods.WhKeyboardLl, callback, NativeMethods.GetModuleHandleW(Process.GetCurrentProcess().MainModule?.ModuleName), 0);
        if (hook == nint.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not listen for the new shortcut.");
    }

    public void Dispose()
    {
        recorder.ReleaseModifiers();
        if (hook != nint.Zero)
            NativeMethods.UnhookWindowsHookEx(hook);
        hook = nint.Zero;
    }

    private nint HookCallback(int code, nint wParam, nint lParam)
    {
        if (code < 0)
            return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);
        var key = Marshal.ReadInt32(lParam);
        // The replayed release below arrives as injected input while Win or Alt still reads as held;
        // recording it would swallow the replay and open Start or the menu bar after all.
        if ((Marshal.ReadInt32(lParam, 8) & LlkhfInjected) != 0)
            return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);
        if (recorder.TakeModifierRelease(wParam, key))
        {
            ModifierReleaseMask.Replay((ushort)key);
            return 1;
        }

        if (recorder.Handle(wParam, key, NativeMethods.IsKeyDown, out var chord))
        {
            // Leave the hook quickly; the window updates on its own turn.
            if (chord is not null)
                dispatcher.BeginInvoke(recorded, chord);
            return 1;
        }

        return NativeMethods.CallNextHookEx(hook, code, wParam, lParam);
    }

}

internal sealed class KeyChordRecorder
{
    private readonly ModifierReleaseMask releaseMask = new();
    private int? swallowedKey;

    // Returns true when the event must be swallowed. Recorded is set once per pressed combination.
    public bool Handle(nint message, int key, Func<int, bool> isPressed, out KeyChord? recorded)
    {
        recorded = null;
        if (HotkeyMessage.IsKeyUp(message))
            return TakeSwallowedKeyUp(key);
        if (!HotkeyMessage.IsKeyDown(message) || IsModifier(key))
            return false;
        return RecordKeyDown(key, isPressed, out recorded);
    }

    private bool TakeSwallowedKeyUp(int key)
    {
        if (key != swallowedKey)
            return false;
        swallowedKey = null;
        return true;
    }

    private bool RecordKeyDown(int key, Func<int, bool> isPressed, out KeyChord? recorded)
    {
        recorded = null;
        var chord = HeldModifiers.Read(isPressed, key);
        // Plain keys and Shift+key pass through, so Tab moves on and Esc closes Settings.
        if (IsPlainOrShiftOnly(chord))
            return false;
        if (swallowedKey == key)
            return true;

        swallowedKey = key;
        releaseMask.Arm(chord);
        recorded = chord;
        return true;
    }

    private static bool IsPlainOrShiftOnly(KeyChord chord) => !chord.Control && !chord.Alt && !chord.Windows;

    public bool TakeModifierRelease(nint message, int key) => releaseMask.Take(message, key);

    public void ReleaseModifiers() => releaseMask.Neutralize();

    private static bool IsModifier(int key) => key is VirtualKeys.Shift or VirtualKeys.Control or VirtualKeys.Menu
        or VirtualKeys.LeftWindows or VirtualKeys.RightWindows or (>= VirtualKeys.LeftShift and <= VirtualKeys.RightMenu);
}
