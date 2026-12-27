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
    // with Ctrl held for a shortcut, so held modifiers are released first.
    internal static NativeMethods.Input[] TypingInputs(string text, Func<int, bool> isKeyDown)
    {
        if (text.Length == 0)
            return [];

        ushort[] modifiers = [VirtualKeys.Control, VirtualKeys.Shift, VirtualKeys.Menu];
        return
        [
            .. modifiers.Where(key => isKeyDown(key)).Select(key => Keyboard(new() { Vk = key, Flags = NativeMethods.KeyEventKeyUp })),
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
