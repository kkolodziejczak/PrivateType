using Xunit;
using PrivateType.App.Hotkeys;

namespace PrivateType.App.Tests.Hotkeys;

public sealed class ShortcutTests
{
    [Fact]
    public void Reports_a_shortcut_conflict_without_unrelated_storage_guidance()
    {
        var message = HoldHotkeyHook.NoAvailableShortcutMessage;

        Assert.Contains("another PrivateType copy", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("writable", message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(HotkeyMessage.KeyDown, true, false)]
    [InlineData(HotkeyMessage.SystemKeyDown, true, false)]
    [InlineData(HotkeyMessage.KeyUp, false, true)]
    [InlineData(HotkeyMessage.SystemKeyUp, false, true)]
    public void Recognizes_standard_and_alt_hotkey_messages(int message, bool expectedDown, bool expectedUp)
    {
        Assert.Equal(expectedDown, HotkeyMessage.IsKeyDown(message));
        Assert.Equal(expectedUp, HotkeyMessage.IsKeyUp(message));
    }

    private static readonly HotkeyDefinition Dictation = HotkeyCatalog.Dictation(0x52);

    [Fact]
    public void Releases_a_held_shortcut_on_its_key_up()
    {
        var tracker = new HeldShortcutTracker();

        Assert.True(tracker.TryPress(Dictation));
        Assert.False(tracker.TryPress(Dictation));
        Assert.Equal(HeldKeyUpResult.PassThrough, tracker.KeyUp(0x45));
        Assert.Equal(HeldKeyUpResult.Released, tracker.KeyUp(0x52));
        Assert.Null(tracker.Held);
    }

    [Fact]
    public void Watchdog_keeps_a_shortcut_held_while_its_key_is_down()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);

        Assert.False(tracker.ReleaseIfPhysicallyUp(_ => true));
        Assert.Same(Dictation, tracker.Held);
    }

    [Fact]
    public void Watchdog_ignores_the_key_reading_up_before_auto_repeat_shows_it_down()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);

        // The hook swallowed the key-down, so the async key state still reads up.
        Assert.False(tracker.ReleaseIfPhysicallyUp(_ => false));
        Assert.Same(Dictation, tracker.Held);
        Assert.False(tracker.TryPress(Dictation));
    }

    [Fact]
    public void Watchdog_needs_the_key_seen_down_again_for_every_press()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);
        tracker.ReleaseIfPhysicallyUp(_ => true);
        tracker.KeyUp(0x52);
        tracker.TryPress(Dictation);

        Assert.False(tracker.ReleaseIfPhysicallyUp(_ => false));
        Assert.Same(Dictation, tracker.Held);
    }

    [Fact]
    public void Watchdog_releases_a_missed_key_up_and_swallows_the_late_one()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);
        tracker.ReleaseIfPhysicallyUp(_ => true);

        Assert.True(tracker.ReleaseIfPhysicallyUp(_ => false));
        Assert.Null(tracker.Held);
        Assert.False(tracker.ReleaseIfPhysicallyUp(_ => false));
        Assert.Equal(HeldKeyUpResult.Swallowed, tracker.KeyUp(0x52));
        Assert.Equal(HeldKeyUpResult.PassThrough, tracker.KeyUp(0x52));
    }

    [Fact]
    public void Toggle_starts_on_the_first_press_and_stops_on_the_next()
    {
        var tracker = new HeldShortcutTracker();

        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(0x52));
        Assert.Same(Dictation, tracker.Held);
        Assert.Equal(ToggleKeyResult.Stopped, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(0x52));
        Assert.Null(tracker.Held);
    }

    [Fact]
    public void Toggle_ignores_auto_repeat_while_the_key_stays_down()
    {
        var tracker = new HeldShortcutTracker();

        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
        Assert.Equal(ToggleKeyResult.Swallowed, tracker.ToggleKeyDown(Dictation));
        Assert.Equal(ToggleKeyResult.Swallowed, tracker.ToggleKeyDown(Dictation));
        Assert.Same(Dictation, tracker.Held);
    }
}
