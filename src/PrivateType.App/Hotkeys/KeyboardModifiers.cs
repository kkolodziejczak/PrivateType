using PrivateType.App.Interop;
using PrivateType.Core.Settings;

namespace PrivateType.App.Hotkeys;

// Reads which modifiers are held, as a chord without a key yet.
internal static class HeldModifiers
{
    public static KeyChord Read(Func<int, bool> isPressed, int virtualKey = 0) => new(
        Control: isPressed(VirtualKeys.Control),
        Shift: isPressed(VirtualKeys.Shift),
        Alt: isPressed(VirtualKeys.Menu),
        Windows: isPressed(VirtualKeys.LeftWindows) || isPressed(VirtualKeys.RightWindows),
        VirtualKey: virtualKey);
}

// Inserting text releases Ctrl and Shift for Windows while the person may still hold them for the next dictation. This
// remembers those, so the next press of the shortcut's key still counts.
internal sealed class ModifiersHeldThroughInsertion
{
    private readonly HashSet<int> pressed = [];
    private readonly HashSet<int> released = [];

    public bool Holds(int modifier) => modifier switch
    {
        VirtualKeys.Control => released.Contains(VirtualKeys.LeftControl) || released.Contains(VirtualKeys.RightControl),
        VirtualKeys.Shift => released.Contains(VirtualKeys.LeftShift) || released.Contains(VirtualKeys.RightShift),
        _ => false
    };

    // Every key event passes here. injected: sent by a program, such as PrivateType inserting text.
    public void See(nint message, int key, int shortcutKey, Func<int, bool> isPressed, bool injected)
    {
        ForgetMissedReleases(isPressed);
        if (injected)
        {
            if (HotkeyMessage.IsKeyUp(message) && pressed.Contains(key))
                released.Add(key);
        }
        else if (key is >= VirtualKeys.LeftShift and <= VirtualKeys.RightControl)
        {
            SeePerson(message, key);
        }
        else if (key != shortcutKey)
        {
            // The same can happen after a program released it; any other key ends the assumption.
            released.Clear();
        }
    }

    // A release over an elevated window never gets here: Windows then reads the key as up, though no program released it.
    private void ForgetMissedReleases(Func<int, bool> isPressed) =>
        pressed.RemoveWhere(key => !released.Contains(key) && !isPressed(key));

    private void SeePerson(nint message, int key)
    {
        released.Remove(key);
        if (HotkeyMessage.IsKeyDown(message))
            pressed.Add(key);
        else
            pressed.Remove(key);
    }

    public void Clear()
    {
        pressed.Clear();
        released.Clear();
    }
}

// After a swallowed shortcut key, releasing Win alone opens Start and releasing Alt alone opens the
// focused app's menu bar, because the swallowed key does not count as a combination. The first such
// release is held back so the hook can replay it after an unassigned key.
internal sealed class ModifierReleaseMask
{
    private bool windows;
    private bool alt;

    public void Arm(KeyChord chord)
    {
        windows = chord.Windows;
        alt = chord.Alt;
    }

    // True once for the first Win or Alt key-up after arming; that key-up must be swallowed and
    // replayed with Replay.
    public bool Take(nint message, int key)
    {
        var isWindows = key is VirtualKeys.LeftWindows or VirtualKeys.RightWindows;
        var isAlt = key is VirtualKeys.Menu or VirtualKeys.LeftMenu or VirtualKeys.RightMenu;
        if (!(windows && isWindows) && !(alt && isAlt))
            return false;
        // A fresh press means the earlier release was missed; never mask a later lone tap.
        var release = HotkeyMessage.IsKeyUp(message);
        Clear();
        return release;
    }

    public void Clear()
    {
        windows = false;
        alt = false;
    }

    // For a hook that is going away before the release arrives: an unassigned key pressed while Win
    // or Alt is still held makes the later release count as a combination.
    public void Neutralize()
    {
        if (!windows && !alt)
            return;
        Clear();
        NativeMethods.Input[] inputs =
        [
            new() { Type = NativeMethods.InputKeyboard, Data = new NativeMethods.InputUnion { Keyboard = new NativeMethods.KeybdInput { Vk = VirtualKeys.Unassigned } } },
            new() { Type = NativeMethods.InputKeyboard, Data = new NativeMethods.InputUnion { Keyboard = new NativeMethods.KeybdInput { Vk = VirtualKeys.Unassigned, Flags = NativeMethods.KeyEventKeyUp } } }
        ];
        NativeMethods.SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.Input>());
    }

    // An unassigned key followed by the held-back key-up, sent as one batch, keeps that order
    // however fast the keys were released.
    public static void Replay(ushort modifierKey)
    {
        NativeMethods.Input[] inputs =
        [
            new() { Type = NativeMethods.InputKeyboard, Data = new NativeMethods.InputUnion { Keyboard = new NativeMethods.KeybdInput { Vk = VirtualKeys.Unassigned } } },
            new() { Type = NativeMethods.InputKeyboard, Data = new NativeMethods.InputUnion { Keyboard = new NativeMethods.KeybdInput { Vk = VirtualKeys.Unassigned, Flags = NativeMethods.KeyEventKeyUp } } },
            new() { Type = NativeMethods.InputKeyboard, Data = new NativeMethods.InputUnion { Keyboard = new NativeMethods.KeybdInput { Vk = modifierKey, Flags = NativeMethods.KeyEventKeyUp } } }
        ];
        NativeMethods.SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.Input>());
    }
}
