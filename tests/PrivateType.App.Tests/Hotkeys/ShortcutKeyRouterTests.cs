using Xunit;
using PrivateType.App.Hotkeys;

namespace PrivateType.App.Tests.Hotkeys;

// What the dictation keyboard hook does with each key event: swallow it (and why) or pass it on.
public sealed class ShortcutKeyRouterTests
{
    private const int VkShift = 0x10, VkControl = 0x11, VkLeftWindows = 0x5B, VkR = 0x52, VkE = 0x45, VkV = 0x56, VkLeftShift = 0xA0, VkLeftControl = 0xA2;
    private static readonly HotkeyDefinition Dictation = DictationHotkey.Dictation(VkR);
    private static readonly Func<int, bool> CtrlShift = Pressed(VkControl, VkShift);
    private static readonly Func<int, bool> WinShift = Pressed(VkLeftWindows, VkShift);

    [Fact]
    public void Hold_mode_starts_on_ctrl_shift_key_and_stops_on_its_key_up()
    {
        var router = new ShortcutKeyRouter();

        Assert.Equal(KeyRoute.StartDictation, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift));
        // Auto-repeat passes on, so the key reaches the async key state the watchdog reads.
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkE, Dictation, CtrlShift));
        Assert.Equal(KeyRoute.StopDictation, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift));
    }

    [Theory]
    [InlineData(VkR, VkControl)]
    [InlineData(VkR, VkShift)]
    [InlineData(VkR)]
    [InlineData(VkE, VkControl, VkShift)]
    public void Hold_mode_passes_on_anything_but_the_full_shortcut(int key, params int[] held)
    {
        var router = new ShortcutKeyRouter();

        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyDown, key, Dictation, Pressed(held)));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, key, Dictation, Pressed(held)));
    }

    [Fact]
    public void Passes_the_shortcut_on_while_it_is_not_reserved()
    {
        var router = new ShortcutKeyRouter();

        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyDown, VkR, null, CtrlShift));
        router.ToggleMode = true;
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyDown, VkR, null, CtrlShift));
    }

    [Fact]
    public void Hold_mode_swallows_the_late_key_up_after_a_watchdog_release()
    {
        var router = new ShortcutKeyRouter();
        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);

        Assert.False(router.ReleaseIfPhysicallyUp(_ => true));
        Assert.True(router.ReleaseIfPhysicallyUp(_ => false));
        Assert.Equal(KeyRoute.Swallow, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift));
    }

    [Fact]
    public void Toggle_mode_starts_and_stops_on_presses_and_swallows_repeats_and_key_ups()
    {
        var router = new ShortcutKeyRouter { ToggleMode = true };

        Assert.Equal(KeyRoute.StartDictation, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift));
        Assert.Equal(KeyRoute.Swallow, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkE, Dictation, CtrlShift));
        Assert.Equal(KeyRoute.Swallow, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift));
        Assert.Equal(KeyRoute.StopDictation, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift));
        Assert.Equal(KeyRoute.Swallow, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift));
    }

    // Inserting the previous dictation releases Ctrl and Shift while the keys are still held; the shortcut's own key
    // would then repeat as a plain letter into the document.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_held_key_types_nothing_after_ctrl_shift_are_released_first(bool toggleMode)
    {
        var router = new ShortcutKeyRouter { ToggleMode = toggleMode };
        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);

        Assert.Equal(KeyRoute.Swallow, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, Pressed()));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyDown, VkE, Dictation, Pressed()));

        Assert.Equal(toggleMode ? KeyRoute.Swallow : KeyRoute.StopDictation, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, Pressed()));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, Pressed()));
    }

    // Ctrl+Shift stay held between two dictations, and inserting the first one released them for Windows only.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_next_press_counts_while_ctrl_shift_are_still_held_after_an_insertion(bool toggleMode)
    {
        var router = new ShortcutKeyRouter { ToggleMode = toggleMode };
        HoldCtrlShiftThroughInsertion(router);

        Assert.Equal(KeyRoute.StartDictation, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, Pressed()));
        // Windows would hand the repeat to the app as a plain letter.
        Assert.Equal(KeyRoute.Swallow, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, Pressed()));
    }

    [Theory]
    [InlineData(VkLeftControl)]
    [InlineData(VkLeftShift)]
    public void The_key_is_a_plain_letter_again_once_a_modifier_is_really_released(int released)
    {
        var router = new ShortcutKeyRouter();
        HoldCtrlShiftThroughInsertion(router);
        router.Route(HotkeyMessage.KeyUp, released, Dictation, Pressed());

        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, Pressed()));
    }

    // The real release can be missed over an elevated window. Typing anything then ends the assumption, so the
    // shortcut's letter alone never starts a dictation later.
    [Fact]
    public void Typing_another_key_ends_the_hold_that_outlived_an_insertion()
    {
        var router = new ShortcutKeyRouter();
        HoldCtrlShiftThroughInsertion(router);
        router.Route(HotkeyMessage.KeyDown, VkE, Dictation, Pressed());

        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, Pressed()));
    }

    // Ctrl went down here and up over an elevated window, where the hook sees nothing. A later paste sends its own Ctrl;
    // a capital letter typed after it must stay a letter.
    [Fact]
    public void A_ctrl_whose_release_was_missed_is_not_held_after_a_later_paste()
    {
        var router = new ShortcutKeyRouter();
        router.Route(HotkeyMessage.KeyDown, VkLeftControl, Dictation, Pressed());
        router.Route(HotkeyMessage.KeyDown, VkE, Dictation, Pressed());

        router.Route(HotkeyMessage.KeyDown, VkLeftControl, Dictation, Pressed(), injected: true);
        router.Route(HotkeyMessage.KeyUp, VkLeftControl, Dictation, Pressed(VkControl, VkLeftControl), injected: true);

        router.Route(HotkeyMessage.KeyDown, VkLeftShift, Dictation, Pressed());
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, Pressed(VkShift, VkLeftShift)));
    }

    private static void HoldCtrlShiftThroughInsertion(ShortcutKeyRouter router)
    {
        router.Route(HotkeyMessage.KeyDown, VkLeftControl, Dictation, Pressed());
        router.Route(HotkeyMessage.KeyDown, VkLeftShift, Dictation, Pressed(VkControl, VkLeftControl));
        router.Route(HotkeyMessage.KeyUp, VkLeftControl, Dictation, Pressed(VkControl, VkLeftControl, VkShift, VkLeftShift), injected: true);
        router.Route(HotkeyMessage.KeyUp, VkLeftShift, Dictation, Pressed(VkShift, VkLeftShift), injected: true);
        // The pasted Ctrl+V itself.
        router.Route(HotkeyMessage.KeyDown, VkV, Dictation, Pressed(), injected: true);
        router.Route(HotkeyMessage.KeyUp, VkV, Dictation, Pressed(), injected: true);
    }

    // A toggled dictation that failed ended by itself: the next press starts a new one rather than stopping nothing.
    [Fact]
    public void Toggle_mode_starts_again_on_the_next_press_after_a_dictation_ended_by_itself()
    {
        var router = new ShortcutKeyRouter { ToggleMode = true };
        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);
        router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift);

        Assert.True(router.EndToggle(router.Press));

        Assert.Equal(KeyRoute.StartDictation, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift));
    }

    // Every press that starts a dictation gets its own number, in both modes, so a late step can tell
    // whether it still belongs to the current press.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Each_press_that_starts_a_dictation_gets_a_new_number(bool toggleMode)
    {
        var router = new ShortcutKeyRouter { ToggleMode = toggleMode };
        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);
        var first = router.Press;
        router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift);
        if (toggleMode)
        {
            router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);
            router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift);
        }

        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);

        Assert.NotEqual(first, router.Press);
    }

    // Opening Settings or Teach suspends the shortcut; a dictation still held must then be released,
    // since its own release can no longer reach PrivateType.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Clearing_the_shortcut_while_a_dictation_is_held_says_so(bool toggleMode)
    {
        var router = new ShortcutKeyRouter { ToggleMode = toggleMode };
        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);

        Assert.True(router.Clear());
        Assert.False(router.Clear());
    }

    // A step of a press cleared by Settings must never match the first press after Settings closes.
    [Fact]
    public void A_press_after_clearing_gets_a_number_no_earlier_press_had()
    {
        var router = new ShortcutKeyRouter();
        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);
        var cleared = router.Press;
        router.Clear();

        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);

        Assert.True(router.Press > cleared);
    }

    [Fact]
    public void Clearing_the_shortcut_with_nothing_held_says_so()
    {
        var router = new ShortcutKeyRouter();
        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);
        router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift);

        Assert.False(router.Clear());
    }

    // In hold mode the key is still down; its own release ends the failed dictation.
    [Fact]
    public void Hold_mode_leaves_a_failed_dictation_to_the_key_release()
    {
        var router = new ShortcutKeyRouter();
        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);

        Assert.False(router.EndToggle(router.Press));

        Assert.Equal(KeyRoute.StopDictation, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift));
    }

    [Fact]
    public void Toggle_mode_passes_on_the_key_without_ctrl_shift()
    {
        var router = new ShortcutKeyRouter { ToggleMode = true };

        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, Pressed(VkControl)));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, Pressed(VkControl)));
    }

    [Fact]
    public void Switching_mode_forgets_a_held_shortcut_but_setting_the_same_mode_does_not()
    {
        var router = new ShortcutKeyRouter();
        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);

        router.ToggleMode = true;
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift));

        Assert.Equal(KeyRoute.StartDictation, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift));
        router.ToggleMode = true;
        Assert.Equal(KeyRoute.Swallow, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift));
        Assert.Equal(KeyRoute.StopDictation, router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift));
    }

    [Fact]
    public void Clearing_forgets_a_held_shortcut()
    {
        var router = new ShortcutKeyRouter();
        router.Route(HotkeyMessage.KeyDown, VkR, Dictation, CtrlShift);

        router.Clear();

        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkR, Dictation, CtrlShift));
    }

    [Fact]
    public void History_shortcut_opens_once_swallows_its_keys_and_replays_the_win_release()
    {
        var router = new ShortcutKeyRouter { HistoryShortcutEnabled = true };

        Assert.Equal(KeyRoute.OpenHistory, router.Route(HotkeyMessage.KeyDown, VkV, Dictation, WinShift));
        Assert.Equal(KeyRoute.Swallow, router.Route(HotkeyMessage.KeyDown, VkV, Dictation, WinShift));
        Assert.Equal(KeyRoute.Swallow, router.Route(HotkeyMessage.KeyUp, VkV, Dictation, WinShift));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkShift, Dictation, Pressed(VkLeftWindows)));
        Assert.Equal(KeyRoute.ReplayModifierRelease, router.Route(HotkeyMessage.KeyUp, VkLeftWindows, Dictation, Pressed()));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkLeftWindows, Dictation, Pressed()));
    }

    [Fact]
    public void History_shortcut_passes_on_while_history_is_off_or_the_shortcuts_are_suspended()
    {
        var off = new ShortcutKeyRouter();
        var suspended = new ShortcutKeyRouter { HistoryShortcutEnabled = true, Suspended = true };

        Assert.Equal(KeyRoute.PassThrough, off.Route(HotkeyMessage.KeyDown, VkV, Dictation, WinShift));
        Assert.Equal(KeyRoute.PassThrough, suspended.Route(HotkeyMessage.KeyDown, VkV, null, WinShift));
    }

    // Another program holding the dictation shortcut takes nothing from the picker shortcut.
    [Fact]
    public void History_shortcut_opens_while_another_program_holds_the_dictation_shortcut()
    {
        var router = new ShortcutKeyRouter { HistoryShortcutEnabled = true };

        Assert.Equal(KeyRoute.OpenHistory, router.Route(HotkeyMessage.KeyDown, VkV, null, WinShift));
    }

    [Fact]
    public void Turning_history_off_forgets_an_open_press_and_its_held_back_release()
    {
        var router = new ShortcutKeyRouter { HistoryShortcutEnabled = true };
        router.Route(HotkeyMessage.KeyDown, VkV, Dictation, WinShift);

        router.HistoryShortcutEnabled = false;

        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkV, Dictation, WinShift));
        Assert.Equal(KeyRoute.PassThrough, router.Route(HotkeyMessage.KeyUp, VkLeftWindows, Dictation, Pressed()));
    }

    [Fact]
    public void A_dictation_shortcut_on_the_history_key_still_works_with_ctrl_shift()
    {
        var onV = DictationHotkey.Dictation(VkV);
        var router = new ShortcutKeyRouter { HistoryShortcutEnabled = true };

        Assert.Equal(KeyRoute.StartDictation, router.Route(HotkeyMessage.KeyDown, VkV, onV, CtrlShift));
        Assert.Equal(KeyRoute.StopDictation, router.Route(HotkeyMessage.KeyUp, VkV, onV, CtrlShift));
    }

    private static Func<int, bool> Pressed(params int[] keys) => key => keys.Contains(key);
}
