using PrivateType.Core.Settings;

namespace PrivateType.App.Hotkeys;

// The recent dictations shortcut (Win+Shift+V by default). Its key-down, auto-repeats, and key-up
// are all swallowed so the shortcut never reaches the focused app or the shell.
internal sealed class HistoryShortcut
{
    private KeyChord chord = KeyChord.DefaultHistory;
    private readonly ModifierReleaseMask releaseMask = new();
    private bool keyDown;

    public KeyChord Chord
    {
        get => chord;
        set
        {
            chord = value;
            Clear();
        }
    }

    // Returns true when the event belongs to the shortcut and must be swallowed. Opened is true
    // once per physical press.
    public bool Handle(nint message, int key, Func<int, bool> isPressed, out bool opened)
    {
        opened = false;
        if (key != chord.VirtualKey)
            return false;
        if (HotkeyMessage.IsKeyDown(message))
            return HandleKeyDown(key, isPressed, out opened);
        return HotkeyMessage.IsKeyUp(message) && TakeKeyUp();
    }

    private bool HandleKeyDown(int key, Func<int, bool> isPressed, out bool opened)
    {
        opened = false;
        var combination = HeldModifiers.Read(isPressed, key) == chord;
        // An auto-repeat arrives while the combination is still held. Without it, the key-up
        // was missed (for example inside an elevated window), so this is an ordinary press.
        if (keyDown && combination)
            return true;
        keyDown = combination;
        if (!combination)
            return false;

        releaseMask.Arm(chord);
        opened = true;
        return true;
    }

    private bool TakeKeyUp()
    {
        if (!keyDown)
            return false;
        keyDown = false;
        return true;
    }

    public bool TakeModifierRelease(nint message, int key) => releaseMask.Take(message, key);

    public void Clear()
    {
        keyDown = false;
        releaseMask.Clear();
    }
}
