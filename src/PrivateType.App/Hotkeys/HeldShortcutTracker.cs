namespace PrivateType.App.Hotkeys;

internal enum HeldKeyUpResult
{
    PassThrough,
    Released,
    Swallowed
}

// Tracks the one held dictation shortcut. Low-level hooks miss key-up events delivered to
// elevated windows, so the watchdog poll can release a shortcut whose key is physically up.
internal sealed class HeldShortcutTracker
{
    private int? recoveredVirtualKey;
    private bool heldKeySeenDown;
    private int? toggleKeyDown;

    public HotkeyDefinition? Held { get; private set; }

    public bool TryPress(HotkeyDefinition hotkey)
    {
        if (Held is not null)
            return false;

        Held = hotkey;
        Press++;
        recoveredVirtualKey = null;
        heldKeySeenDown = false;
        return true;
    }

    public HeldKeyUpResult KeyUp(int virtualKey)
    {
        if (Held?.VirtualKey == virtualKey)
        {
            Held = null;
            return HeldKeyUpResult.Released;
        }

        // The key-down was swallowed, so also swallow a late key-up after a watchdog release.
        if (recoveredVirtualKey == virtualKey)
        {
            recoveredVirtualKey = null;
            return HeldKeyUpResult.Swallowed;
        }

        return HeldKeyUpResult.PassThrough;
    }

    public bool ReleaseIfPhysicallyUp(Func<int, bool> isPressed)
    {
        if (Held is null)
            return false;

        // The swallowed key-down never reaches the async key state, so the key reads as up until
        // auto-repeat shows it down. Only an up after that proves a missed key-up.
        if (isPressed(Held.VirtualKey))
        {
            heldKeySeenDown = true;
            return false;
        }
        if (!heldKeySeenDown)
            return false;

        recoveredVirtualKey = Held.VirtualKey;
        Held = null;
        return true;
    }

    // True when a dictation was held, so whoever clears it must release that dictation. The press
    // numbers go on counting, so a late step of a cleared press never matches a new one.
    public bool Clear()
    {
        var wasHeld = Held is not null;
        Held = null;
        recoveredVirtualKey = null;
        heldKeySeenDown = false;
        toggleKeyDown = null;
        return wasHeld;
    }

    // Toggle mode: the first press starts, the next press stops.
    // Auto-repeat while the key stays down and every matching key-up are swallowed.
    public ToggleKeyResult ToggleKeyDown(HotkeyDefinition hotkey)
    {
        if (toggleKeyDown == hotkey.VirtualKey)
            return ToggleKeyResult.Swallowed;

        toggleKeyDown = hotkey.VirtualKey;
        if (Held is null)
        {
            Held = hotkey;
            Press++;
            return ToggleKeyResult.Started;
        }

        Held = null;
        return ToggleKeyResult.Stopped;
    }

    // Counts the presses that started a dictation, in either mode, so a late step can name its press.
    public long Press { get; private set; }

    // A toggled dictation that ended by itself (it failed) is no longer held, so the next press starts
    // one. A key still down stays swallowed until its key-up. False when that press is no longer the one
    // toggled on: it was stopped, or a newer press started since.
    public bool EndToggle(long press)
    {
        if (Held is null || press != Press)
            return false;

        Held = null;
        return true;
    }

    public bool IsToggleKeyDown(int virtualKey) => toggleKeyDown == virtualKey;

    public bool ToggleKeyUp(int virtualKey)
    {
        if (toggleKeyDown != virtualKey)
            return false;

        toggleKeyDown = null;
        return true;
    }
}

internal enum ToggleKeyResult
{
    Started,
    Stopped,
    Swallowed
}
