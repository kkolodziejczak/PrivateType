using Xunit;
using PrivateType.App.Hotkeys;

namespace PrivateType.App.Tests.Hotkeys;

// The hook runs on its own thread, and Windows ties a reserved shortcut to the thread that reserved it. No key is
// pressed here: Ctrl+Shift+F24 has no key on a normal keyboard.
public sealed class ShortcutHookTests
{
    private static readonly HotkeyDefinition Shortcut =
        new(0x7A12, 0x87, DictationHotkey.ModifierControl | DictationHotkey.ModifierShift, "Ctrl+Shift+F24");

    [Fact]
    public void Suspending_and_closing_give_the_shortcut_back()
    {
        using var hook = new ShortcutHook();

        Assert.True(hook.Start(Shortcut));
        Assert.True(IsTaken());

        hook.Suspend();
        Assert.False(IsTaken());

        Assert.True(hook.Resume(Shortcut));
        Assert.True(IsTaken());

        hook.Dispose();
        Assert.False(IsTaken());
    }

    // A late step of a dictation can still ask after shutdown began.
    [Fact]
    public void Asking_after_closing_does_nothing()
    {
        var hook = new ShortcutHook();
        hook.Start(Shortcut);
        hook.Dispose();

        Assert.False(hook.EndToggle(1));
        Assert.False(hook.ReleaseIfKeyIsUp());
        hook.ReleaseHeld();
        hook.Dispose();
    }

    private static bool IsTaken()
    {
        using var reservation = HotkeyReservation.TryReserve(Shortcut with { Id = 0x7A13 });
        return reservation is null;
    }
}
