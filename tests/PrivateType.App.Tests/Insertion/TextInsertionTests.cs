using System.Runtime.InteropServices;
using Xunit;
using PrivateType.App.Insertion;
using PrivateType.App.Interop;

namespace PrivateType.App.Tests.Insertion;

public sealed class TextInsertionTests
{
    [Theory]
    [InlineData(0x3000u, 0x2000u, true)]
    [InlineData(0x2000u, 0x2000u, false)]
    [InlineData(0x1000u, 0x2000u, false)]
    public void Detects_only_higher_integrity_targets_as_blocked(uint targetLevel, uint currentLevel, bool expected)
    {
        Assert.Equal(expected, WindowsProcessIntegrity.IsHigher(targetLevel, currentLevel));
    }

    [Fact]
    public void Uses_the_x64_input_layout_required_by_SendInput()
    {
        Assert.Equal(40, Marshal.SizeOf<NativeMethods.Input>());
    }

    [Fact]
    public void Paste_sends_ctrl_v_after_releasing_held_shift_and_alt()
    {
        var inputs = ClipboardPasteInjector.PasteInputs(shiftDown: true, altDown: true);

        Assert.Equal(
            [(0x10, true), (0x12, true), (0x11, false), (0x56, false), (0x56, true), (0x11, true)],
            inputs.Select(input => ((int)input.Data.Keyboard.Vk, (input.Data.Keyboard.Flags & 0x0002) != 0)));
        Assert.All(inputs, input => Assert.Equal(NativeMethods.InputKeyboard, input.Type));
        Assert.Equal(4, ClipboardPasteInjector.PasteInputs(shiftDown: false, altDown: false).Length);
    }

    // The shortcut's Ctrl+Shift is often still down when a short dictation arrives.
    [Fact]
    public void Typing_releases_held_modifiers_before_the_first_character()
    {
        // The left Shift and the right Ctrl: releasing plain Ctrl would only release the left one.
        var inputs = UnicodeTextInjector.TypingInputs("ą", key => key is 0x10 or 0xA0 or 0x11 or 0xA3);

        Assert.Equal(
            [(0xA3, 0, 0x0003u), (0xA0, 0, 0x0002u), (0, 'ą', 0x0004u), (0, 'ą', 0x0006u)],
            inputs.Select(input => ((int)input.Data.Keyboard.Vk, (int)input.Data.Keyboard.Scan, input.Data.Keyboard.Flags)));
        Assert.All(inputs, input => Assert.Equal(NativeMethods.InputKeyboard, input.Type));
        Assert.Equal(2, UnicodeTextInjector.TypingInputs("ą", _ => false).Length);
        Assert.Empty(UnicodeTextInjector.TypingInputs("", _ => true));
    }

    [Fact]
    public void Pasted_text_is_excluded_from_clipboard_history_and_cloud_sync()
    {
        var data = ClipboardPasteInjector.CreatePasteData("przykładowy tekst");

        Assert.True(data.TryGetData<string>(System.Windows.Forms.DataFormats.UnicodeText, out var text));
        Assert.Equal("przykładowy tekst", text);
        Assert.True(data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing"));
        Assert.True(data.TryGetData<MemoryStream>("CanIncludeInClipboardHistory", out var history));
        Assert.Equal(new byte[4], history!.ToArray());
        Assert.True(data.TryGetData<MemoryStream>("CanUploadToCloudClipboard", out var cloud));
        Assert.Equal(new byte[4], cloud!.ToArray());
    }

    [Fact]
    public void Opting_in_lets_pasted_text_into_clipboard_history_but_never_cloud_clipboard()
    {
        var data = ClipboardPasteInjector.CreatePasteData("przykładowy tekst", includeInClipboardHistory: true);

        Assert.True(data.TryGetData<string>(System.Windows.Forms.DataFormats.UnicodeText, out var text));
        Assert.Equal("przykładowy tekst", text);
        Assert.False(data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing"));
        Assert.False(data.GetDataPresent("CanIncludeInClipboardHistory"));
        Assert.True(data.TryGetData<MemoryStream>("CanUploadToCloudClipboard", out var cloud));
        Assert.Equal(new byte[4], cloud!.ToArray());
    }
}
