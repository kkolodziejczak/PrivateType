using PrivateType.App.Interop;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Insertion;

internal sealed class UnicodeTextInjector : ITextInjector
{
    public void Inject(string text)
    {
        var inputs = TypingInputs(text, NativeMethods.IsKeyDown);
        if (inputs.Length > 0 && NativeMethods.SendInput((uint)inputs.Length, inputs, System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.Input>()) != (uint)inputs.Length)
            throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error(), "Windows rejected part of the dictated text.");
    }

    // The dictation shortcut's Ctrl+Shift can still be down when the text arrives, and many apps take a character typed
    // with Ctrl held for a shortcut, so held modifiers are released first. Each side is released by its own key: Windows
    // takes a plain Ctrl, Shift or Alt for the left one, and tells right Ctrl and Alt apart by the extended flag.
    internal static NativeMethods.Input[] TypingInputs(string text, Func<int, bool> isKeyDown)
    {
        if (text.Length == 0)
            return [];

        (ushort Key, uint Side)[] modifiers =
        [
            (VirtualKeys.LeftControl, 0), (VirtualKeys.RightControl, NativeMethods.KeyEventExtended),
            (VirtualKeys.LeftShift, 0), (VirtualKeys.RightShift, 0),
            (VirtualKeys.LeftMenu, 0), (VirtualKeys.RightMenu, NativeMethods.KeyEventExtended)
        ];
        return
        [
            .. modifiers.Where(modifier => isKeyDown(modifier.Key)).Select(modifier => Keyboard(new() { Vk = modifier.Key, Flags = NativeMethods.KeyEventKeyUp | modifier.Side })),
            .. text.SelectMany(character => new[]
            {
                Keyboard(new() { Scan = character, Flags = NativeMethods.KeyEventUnicode }),
                Keyboard(new() { Scan = character, Flags = NativeMethods.KeyEventUnicode | NativeMethods.KeyEventKeyUp })
            })
        ];
    }

    private static NativeMethods.Input Keyboard(NativeMethods.KeybdInput key) =>
        new() { Type = NativeMethods.InputKeyboard, Data = new NativeMethods.InputUnion { Keyboard = key } };
}
