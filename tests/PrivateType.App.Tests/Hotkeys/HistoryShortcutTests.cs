using Xunit;
using PrivateType.App.Hotkeys;
using PrivateType.Core.Settings;

namespace PrivateType.App.Tests.Hotkeys;

public sealed class HistoryShortcutTests
{
    private const int VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12, VkLeftWindows = 0x5B, VkRightWindows = 0x5C, VkV = 0x56, VkH = 0x48, VkLeftMenu = 0xA4, VkRightMenu = 0xA5;

    [Theory]
    [InlineData(VkLeftWindows)]
    [InlineData(VkRightWindows)]
    public void Win_shift_v_opens_once_and_swallows_repeats_and_the_key_up(int windowsKey)
    {
        var shortcut = new HistoryShortcut();
        var pressed = Pressed(windowsKey, VkShift);

        Assert.True(shortcut.Handle(HotkeyMessage.KeyDown, VkV, pressed, out var opened));
        Assert.True(opened);
        Assert.True(shortcut.Handle(HotkeyMessage.KeyDown, VkV, pressed, out var repeated));
        Assert.False(repeated);
        Assert.True(shortcut.Handle(HotkeyMessage.KeyUp, VkV, pressed, out _));
        Assert.False(shortcut.Handle(HotkeyMessage.KeyUp, VkV, pressed, out _));
    }

    [Theory]
    [InlineData(VkShift)]
    [InlineData(VkLeftWindows)]
    [InlineData(VkLeftWindows, VkShift, VkControl)]
    [InlineData(VkLeftWindows, VkShift, VkMenu)]
    [InlineData(VkControl, VkShift)]
    public void Other_combinations_with_v_pass_through(params int[] keys)
    {
        var shortcut = new HistoryShortcut();

        Assert.False(shortcut.Handle(HotkeyMessage.KeyDown, VkV, Pressed(keys), out var opened));
        Assert.False(opened);
        Assert.False(shortcut.Handle(HotkeyMessage.KeyUp, VkV, Pressed(keys), out _));
    }

    [Fact]
    public void Other_keys_pass_through_even_with_win_and_shift_held()
    {
        var shortcut = new HistoryShortcut();

        Assert.False(shortcut.Handle(HotkeyMessage.KeyDown, 0x43, Pressed(VkLeftWindows, VkShift), out _));
    }

    [Fact]
    public void Clearing_forgets_a_pressed_v_so_its_late_key_up_passes_through()
    {
        var shortcut = new HistoryShortcut();
        shortcut.Handle(HotkeyMessage.KeyDown, VkV, Pressed(VkLeftWindows, VkShift), out _);

        shortcut.Clear();

        Assert.False(shortcut.Handle(HotkeyMessage.KeyUp, VkV, Pressed(), out _));
    }

    [Theory]
    [InlineData(VkLeftWindows)]
    [InlineData(VkRightWindows)]
    public void Holds_back_only_the_first_win_release_after_opening(int windowsKey)
    {
        var shortcut = new HistoryShortcut();
        Assert.False(shortcut.TakeModifierRelease(HotkeyMessage.KeyUp, windowsKey));

        shortcut.Handle(HotkeyMessage.KeyDown, VkV, Pressed(windowsKey, VkShift), out _);

        Assert.False(shortcut.TakeModifierRelease(HotkeyMessage.KeyUp, VkShift));
        Assert.True(shortcut.TakeModifierRelease(HotkeyMessage.KeyUp, windowsKey));
        Assert.False(shortcut.TakeModifierRelease(HotkeyMessage.KeyUp, windowsKey));
    }

    [Fact]
    public void A_new_win_press_cancels_a_held_back_release_that_was_missed()
    {
        var shortcut = new HistoryShortcut();
        shortcut.Handle(HotkeyMessage.KeyDown, VkV, Pressed(VkLeftWindows, VkShift), out _);

        Assert.False(shortcut.TakeModifierRelease(HotkeyMessage.KeyDown, VkLeftWindows));
        Assert.False(shortcut.TakeModifierRelease(HotkeyMessage.KeyUp, VkLeftWindows));
    }

    [Fact]
    public void A_missed_key_up_does_not_swallow_later_ordinary_v_presses()
    {
        var shortcut = new HistoryShortcut();
        shortcut.Handle(HotkeyMessage.KeyDown, VkV, Pressed(VkLeftWindows, VkShift), out _);

        Assert.False(shortcut.Handle(HotkeyMessage.KeyDown, VkV, Pressed(), out _));
        Assert.False(shortcut.Handle(HotkeyMessage.KeyUp, VkV, Pressed(), out _));
        Assert.True(shortcut.Handle(HotkeyMessage.KeyDown, VkV, Pressed(VkLeftWindows, VkShift), out var reopened));
        Assert.True(reopened);
    }

    [Fact]
    public void A_custom_shortcut_opens_only_on_its_exact_combination()
    {
        var shortcut = new HistoryShortcut { Chord = new KeyChord(Control: false, Shift: true, Alt: true, Windows: false, VkH) };

        Assert.False(shortcut.Handle(HotkeyMessage.KeyDown, VkV, Pressed(VkLeftWindows, VkShift), out _));
        Assert.False(shortcut.Handle(HotkeyMessage.KeyDown, VkH, Pressed(VkMenu, VkShift, VkControl), out _));
        Assert.True(shortcut.Handle(HotkeyMessage.KeyDown, VkH, Pressed(VkMenu, VkShift), out var opened));
        Assert.True(opened);
    }

    [Theory]
    [InlineData(VkMenu)]
    [InlineData(VkLeftMenu)]
    [InlineData(VkRightMenu)]
    public void Holds_back_the_alt_release_so_the_menu_bar_does_not_open(int altKey)
    {
        var shortcut = new HistoryShortcut { Chord = new KeyChord(false, true, true, false, VkH) };
        shortcut.Handle(HotkeyMessage.KeyDown, VkH, Pressed(VkMenu, VkShift), out _);

        Assert.False(shortcut.TakeModifierRelease(HotkeyMessage.KeyUp, VkLeftWindows));
        Assert.True(shortcut.TakeModifierRelease(HotkeyMessage.KeyUp, altKey));
    }

    [Fact]
    public void Ctrl_shift_shortcuts_hold_back_no_release()
    {
        var shortcut = new HistoryShortcut { Chord = new KeyChord(true, true, false, false, VkH) };
        shortcut.Handle(HotkeyMessage.KeyDown, VkH, Pressed(VkControl, VkShift), out _);

        Assert.False(shortcut.TakeModifierRelease(HotkeyMessage.KeyUp, VkMenu));
        Assert.False(shortcut.TakeModifierRelease(HotkeyMessage.KeyUp, VkLeftWindows));
    }

    [Fact]
    public void Win_shift_v_does_not_hold_back_an_alt_release()
    {
        var shortcut = new HistoryShortcut();
        shortcut.Handle(HotkeyMessage.KeyDown, VkV, Pressed(VkLeftWindows, VkShift), out _);

        Assert.False(shortcut.TakeModifierRelease(HotkeyMessage.KeyUp, VkLeftMenu));
    }

    [Fact]
    public void Recorder_captures_a_win_combination_once_and_swallows_its_key()
    {
        var recorder = new KeyChordRecorder();
        var pressed = Pressed(VkLeftWindows, VkShift);

        Assert.False(recorder.Handle(HotkeyMessage.KeyDown, VkLeftWindows, pressed, out _));
        Assert.True(recorder.Handle(HotkeyMessage.KeyDown, VkV, pressed, out var recorded));
        Assert.Equal(KeyChord.DefaultHistory, recorded);
        Assert.True(recorder.Handle(HotkeyMessage.KeyDown, VkV, pressed, out var repeated));
        Assert.Null(repeated);
        Assert.True(recorder.Handle(HotkeyMessage.KeyUp, VkV, pressed, out _));
        Assert.True(recorder.TakeModifierRelease(HotkeyMessage.KeyUp, VkLeftWindows));
    }

    [Fact]
    public void Recorder_passes_other_key_ups_and_records_the_same_combination_again_after_its_release()
    {
        var recorder = new KeyChordRecorder();
        var pressed = Pressed(VkControl, VkShift);

        Assert.True(recorder.Handle(HotkeyMessage.KeyDown, VkH, pressed, out _));
        Assert.False(recorder.Handle(HotkeyMessage.KeyUp, VkShift, pressed, out _));
        Assert.False(recorder.Handle(HotkeyMessage.KeyUp, VkV, pressed, out _));
        Assert.True(recorder.Handle(HotkeyMessage.KeyUp, VkH, pressed, out _));
        Assert.False(recorder.Handle(HotkeyMessage.KeyUp, VkH, pressed, out _));
        Assert.True(recorder.Handle(HotkeyMessage.KeyDown, VkH, pressed, out var again));
        Assert.Equal(new KeyChord(true, true, false, false, VkH), again);
        Assert.False(recorder.Handle(HotkeyMessage.KeyDown, VkControl, pressed, out var modifier));
        Assert.Null(modifier);
    }

    [Theory]
    [InlineData(0x09)]
    [InlineData(0x1B)]
    [InlineData(VkH, VkShift)]
    public void Recorder_lets_plain_and_shift_keys_through_so_tab_and_esc_still_work(int key, params int[] held)
    {
        var recorder = new KeyChordRecorder();

        Assert.False(recorder.Handle(HotkeyMessage.KeyDown, key, Pressed(held), out var recorded));
        Assert.Null(recorded);
    }

    [Fact]
    public void Kept_text_hint_names_the_history_shortcut()
    {
        Assert.Equal("Press Win+Shift+V to paste it.", DictationApplication.KeptTextHint(KeyChord.DefaultHistory));
        Assert.Equal("Press Alt+Shift+H to paste it.", DictationApplication.KeptTextHint(new KeyChord(false, true, true, false, 0x48)));
    }

    private static Func<int, bool> Pressed(params int[] keys) => key => keys.Contains(key);
}
