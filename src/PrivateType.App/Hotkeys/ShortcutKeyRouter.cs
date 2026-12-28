using PrivateType.App.Interop;
using PrivateType.Core.Settings;

namespace PrivateType.App.Hotkeys;

// What the dictation keyboard hook does with one key event. Everything except PassThrough swallows it.
internal enum KeyRoute
{
    PassThrough,
    Swallow,
    ReplayModifierRelease,
    OpenHistory,
    StartDictation,
    StopDictation
}

// Decides, for each key event the hook sees, whether it belongs to the dictation or history
// shortcut. Pure, so the hook stays fast and its swallow and pass-through decisions are testable.
internal sealed class ShortcutKeyRouter
{
    private readonly HeldShortcutTracker held = new();
    private readonly HistoryShortcut history = new();
    private readonly ModifiersHeldThroughInsertion throughInsertion = new();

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

    // True while Settings or Teach is open. Unlike a dictation shortcut another program holds, it also
    // leaves the history shortcut to Windows.
    public bool Suspended { get; set; }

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

    // Reserved is the dictation shortcut this process holds, or null while it is suspended or taken. isPressed is what
    // Windows reads as held; injected says a program sent this event.
    public KeyRoute Route(nint message, int key, HotkeyDefinition? reserved, Func<int, bool> isPressed, bool injected = false)
    {
        throughInsertion.See(message, key, reserved?.VirtualKey ?? 0, isPressed, injected);
        if (history.TakeModifierRelease(message, key))
            return KeyRoute.ReplayModifierRelease;
        if (ClaimsHistoryKey(message, key, isPressed, out var opened))
            return opened ? KeyRoute.OpenHistory : KeyRoute.Swallow;

        return RouteDictationKey(message, key, reserved, isPressed);
    }

    private KeyRoute RouteDictationKey(nint message, int key, HotkeyDefinition? reserved, Func<int, bool> isPressed)
    {
        if (IsStillDown(message, key) && !IsCtrlShiftKeyDown(message, isPressed))
            return KeyRoute.Swallow;
        var pressed = PressedDictationShortcut(message, key, reserved, modifier => isPressed(modifier) || throughInsertion.Holds(modifier));
        return ToggleMode
            ? RouteToggle(message, key, pressed)
            : RouteHold(message, key, pressed);
    }

    private bool ClaimsHistoryKey(nint message, int key, Func<int, bool> isPressed, out bool opened)
    {
        opened = false;
        return HistoryShortcutEnabled && !Suspended && history.Handle(message, key, isPressed, out opened);
    }

    // The reserved shortcut when this event presses it with Ctrl+Shift held, otherwise null.
    private static HotkeyDefinition? PressedDictationShortcut(nint message, int key, HotkeyDefinition? reserved, Func<int, bool> isPressed) =>
        reserved?.VirtualKey == key && IsCtrlShiftKeyDown(message, isPressed) ? reserved : null;

    private static bool IsCtrlShiftKeyDown(nint message, Func<int, bool> isPressed) =>
        HotkeyMessage.IsKeyDown(message) && isPressed(VirtualKeys.Control) && isPressed(VirtualKeys.Shift);

    // The auto-repeat of the shortcut's key. Inserting text releases Ctrl and Shift while the keys may still be held;
    // without them the repeat is a plain letter that would fill the document. Such a hold never reads as down in Windows,
    // so the watchdog can't end it when its release is missed over an elevated window; the next press of the key does.
    private bool IsStillDown(nint message, int key) =>
        HotkeyMessage.IsKeyDown(message) && (ToggleMode ? held.IsToggleKeyDown(key) : held.Held?.VirtualKey == key);

    private KeyRoute RouteHold(nint message, int key, HotkeyDefinition? pressed)
    {
        if (pressed is not null && held.TryPress(pressed))
            return KeyRoute.StartDictation;
        if (!HotkeyMessage.IsKeyUp(message))
            return KeyRoute.PassThrough;

        return held.KeyUp(key) switch
        {
            HeldKeyUpResult.Released => KeyRoute.StopDictation,
            HeldKeyUpResult.Swallowed => KeyRoute.Swallow,
            _ => KeyRoute.PassThrough
        };
    }

    private KeyRoute RouteToggle(nint message, int key, HotkeyDefinition? pressed)
    {
        if (pressed is not null)
        {
            return held.ToggleKeyDown(pressed) switch
            {
                ToggleKeyResult.Started => KeyRoute.StartDictation,
                ToggleKeyResult.Stopped => KeyRoute.StopDictation,
                _ => KeyRoute.Swallow
            };
        }

        return HotkeyMessage.IsKeyUp(message) && held.ToggleKeyUp(key) ? KeyRoute.Swallow : KeyRoute.PassThrough;
    }

    public bool ReleaseIfPhysicallyUp(Func<int, bool> isPressed) => held.ReleaseIfPhysicallyUp(isPressed);

    // The number of the latest press that started a dictation; StartDictation belongs to it.
    public long Press => held.Press;

    // In hold mode the key's own release ends a dictation that failed, so only a toggle needs ending.
    public bool EndToggle(long press) => ToggleMode && held.EndToggle(press);

    // True when a dictation was held; the caller must then release it.
    public bool Clear()
    {
        history.Clear();
        throughInsertion.Clear();
        return held.Clear();
    }
}
