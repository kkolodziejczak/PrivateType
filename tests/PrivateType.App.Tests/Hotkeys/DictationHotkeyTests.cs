using Xunit;
using PrivateType.App.Hotkeys;

namespace PrivateType.App.Tests.Hotkeys;

public sealed class DictationHotkeyTests
{
    [Theory]
    [InlineData(0x52, "Ctrl+Shift+R")]
    [InlineData(0x31, "Ctrl+Shift+1")]
    [InlineData(0x72, "Ctrl+Shift+F3")]
    public void Builds_the_dictation_shortcut_as_ctrl_shift_plus_the_chosen_key(int virtualKey, string label)
    {
        var hotkey = DictationHotkey.Dictation(virtualKey);

        Assert.Equal(label, hotkey.Label);
        Assert.Equal(virtualKey, hotkey.VirtualKey);
        Assert.Equal(DictationHotkey.ModifierControl | DictationHotkey.ModifierShift, hotkey.Modifiers);
    }

    [Theory]
    [InlineData(0x20)]
    [InlineData(0x0D)]
    [InlineData(0xFF)]
    public void Rejects_a_key_the_shortcut_cannot_use(int virtualKey)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DictationHotkey.Dictation(virtualKey));
    }

    // Ctrl+Shift+F24 has no key on a normal keyboard, so no other program is likely to hold it.
    [Fact]
    public void Reports_a_shortcut_already_held_as_taken_until_it_is_released()
    {
        var hotkey = new HotkeyDefinition(0x7A11, 0x87, DictationHotkey.ModifierControl | DictationHotkey.ModifierShift, "Ctrl+Shift+F24");

        using (var first = HotkeyReservation.TryReserve(hotkey))
        {
            Assert.NotNull(first);
            Assert.Null(HotkeyReservation.TryReserve(hotkey));
        }

        using var again = HotkeyReservation.TryReserve(hotkey);
        Assert.NotNull(again);
    }
}
