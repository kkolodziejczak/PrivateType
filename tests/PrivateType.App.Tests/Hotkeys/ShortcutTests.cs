using Xunit;
using PrivateType.App.Hotkeys;

namespace PrivateType.App.Tests.Hotkeys;

public sealed class ShortcutTests
{
    // Product copy: the tray notice shown when another program holds the shortcut. Showing it needs
    // the running app's tray icon, so only the wording is checked here.
    [Fact]
    public void Taken_shortcut_notice_points_to_another_copy_without_storage_guidance()
    {
        var message = ShortcutHook.NoAvailableShortcutMessage;

        Assert.Contains("another PrivateType copy", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("writable", message, StringComparison.OrdinalIgnoreCase);
    }

    // WM_KEYDOWN, WM_SYSKEYDOWN (Alt held), WM_KEYUP and WM_SYSKEYUP.
    [Theory]
    [InlineData(0x0100, true, false)]
    [InlineData(0x0104, true, false)]
    [InlineData(0x0101, false, true)]
    [InlineData(0x0105, false, true)]
    [InlineData(0x0102, false, false)]
    public void Recognizes_standard_and_alt_hotkey_messages(int message, bool expectedDown, bool expectedUp)
    {
        Assert.Equal(expectedDown, HotkeyMessage.IsKeyDown(message));
        Assert.Equal(expectedUp, HotkeyMessage.IsKeyUp(message));
    }

    private const int VkR = 0x52, VkE = 0x45;
    private static readonly HotkeyDefinition Dictation = DictationHotkey.Dictation(VkR);

    [Fact]
    public void Releases_a_held_shortcut_on_its_key_up()
    {
        var tracker = new HeldShortcutTracker();

        Assert.True(tracker.TryPress(Dictation));
        Assert.False(tracker.TryPress(Dictation));
        Assert.Equal(HeldKeyUpResult.PassThrough, tracker.KeyUp(VkE));
        Assert.Equal(HeldKeyUpResult.Released, tracker.KeyUp(VkR));
        Assert.Null(tracker.Held);
    }

    [Fact]
    public void Watchdog_keeps_a_shortcut_held_while_its_key_is_down()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);

        Assert.False(tracker.ReleaseIfPhysicallyUp(_ => true));
        Assert.False(tracker.TryPress(Dictation));
        Assert.Equal(HeldKeyUpResult.Released, tracker.KeyUp(VkR));
    }

    [Fact]
    public void Watchdog_ignores_the_key_reading_up_before_auto_repeat_shows_it_down()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);

        // The hook swallowed the key-down, so the async key state still reads up.
        Assert.False(tracker.ReleaseIfPhysicallyUp(_ => false));
        Assert.False(tracker.TryPress(Dictation));
        Assert.Equal(HeldKeyUpResult.Released, tracker.KeyUp(VkR));
    }

    [Fact]
    public void Watchdog_needs_the_key_seen_down_again_for_every_press()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);
        tracker.ReleaseIfPhysicallyUp(_ => true);
        tracker.KeyUp(VkR);
        tracker.TryPress(Dictation);

        Assert.False(tracker.ReleaseIfPhysicallyUp(_ => false));
        Assert.Equal(HeldKeyUpResult.Released, tracker.KeyUp(VkR));
    }

    [Fact]
    public void Watchdog_releases_a_missed_key_up_and_swallows_the_late_one()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);
        // Only the shortcut's own key counts: another key reads the opposite way each time.
        tracker.ReleaseIfPhysicallyUp(key => key == VkR);

        Assert.True(tracker.ReleaseIfPhysicallyUp(key => key != VkR));
        Assert.Null(tracker.Held);
        Assert.False(tracker.ReleaseIfPhysicallyUp(key => key != VkR));
        Assert.Equal(HeldKeyUpResult.Swallowed, tracker.KeyUp(VkR));
        Assert.Equal(HeldKeyUpResult.PassThrough, tracker.KeyUp(VkR));
    }

    [Fact]
    public void Toggle_starts_on_the_first_press_and_stops_on_the_next()
    {
        var tracker = new HeldShortcutTracker();

        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(VkR));
        Assert.Equal(ToggleKeyResult.Stopped, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(VkR));
        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
    }

    [Fact]
    public void Toggle_ignores_auto_repeat_while_the_key_stays_down()
    {
        var tracker = new HeldShortcutTracker();

        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
        Assert.Equal(ToggleKeyResult.Swallowed, tracker.ToggleKeyDown(Dictation));
        Assert.Equal(ToggleKeyResult.Swallowed, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(VkR));
        Assert.Equal(ToggleKeyResult.Stopped, tracker.ToggleKeyDown(Dictation));
    }

    // A toggled dictation that failed has ended by itself; the next press starts a new one instead of stopping it.
    [Fact]
    public void A_toggled_dictation_that_ended_by_itself_starts_again_on_the_next_press()
    {
        var tracker = new HeldShortcutTracker();
        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(VkR));

        Assert.True(tracker.EndToggle(tracker.TogglePress));

        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
    }

    [Fact]
    public void Ending_a_toggle_while_its_key_is_still_down_keeps_swallowing_that_key()
    {
        var tracker = new HeldShortcutTracker();
        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));

        Assert.True(tracker.EndToggle(tracker.TogglePress));

        Assert.Equal(ToggleKeyResult.Swallowed, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(VkR));
        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
    }

    [Fact]
    public void Ending_a_toggle_that_was_already_stopped_does_nothing()
    {
        var tracker = new HeldShortcutTracker();
        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(VkR));
        var press = tracker.TogglePress;
        Assert.Equal(ToggleKeyResult.Stopped, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(VkR));

        Assert.False(tracker.EndToggle(press));
        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
    }

    // The user stopped the failed dictation and started a new one before its failure was handled:
    // the failure belongs to the older press and must not end the new dictation.
    [Fact]
    public void A_failure_of_an_older_press_does_not_end_a_newer_toggle()
    {
        var tracker = new HeldShortcutTracker();
        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(VkR));
        var olderPress = tracker.TogglePress;
        Assert.Equal(ToggleKeyResult.Stopped, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(VkR));
        Assert.Equal(ToggleKeyResult.Started, tracker.ToggleKeyDown(Dictation));
        Assert.True(tracker.ToggleKeyUp(VkR));

        Assert.False(tracker.EndToggle(olderPress));

        Assert.Equal(ToggleKeyResult.Stopped, tracker.ToggleKeyDown(Dictation));
    }
}
