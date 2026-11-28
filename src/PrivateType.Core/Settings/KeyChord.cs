using System.Text.Json.Serialization;

namespace PrivateType.Core.Settings;

// A global shortcut with any modifiers, such as Win+Shift+V for recent dictations.
public sealed record KeyChord(bool Control, bool Shift, bool Alt, bool Windows, int VirtualKey)
{
    public static KeyChord DefaultHistory { get; } = new(Control: false, Shift: true, Alt: false, Windows: true, VirtualKey: 0x56);

    [JsonIgnore]
    public string Label => string.Join("+", LabelParts());

    private IEnumerable<string> LabelParts()
    {
        if (Windows)
            yield return "Win";
        if (Control)
            yield return "Ctrl";
        if (Alt)
            yield return "Alt";
        if (Shift)
            yield return "Shift";
        yield return KeyNames.Label(VirtualKey);
    }
}

public static class KeyNames
{
    public static bool IsLetterNumberOrFunctionKey(int virtualKey) =>
        virtualKey is (>= 0x30 and <= 0x39) or (>= 0x41 and <= 0x5A) or (>= 0x70 and <= 0x87);

    public static string Label(int virtualKey) => virtualKey switch
    {
        >= 0x30 and <= 0x39 => ((char)virtualKey).ToString(),
        >= 0x41 and <= 0x5A => ((char)virtualKey).ToString(),
        >= 0x70 and <= 0x87 => $"F{virtualKey - 0x6F}",
        _ => $"VK-{virtualKey:X2}"
    };
}

public static class HistoryShortcutRules
{
    public static string? Validate(KeyChord? chord, int dictationKey)
    {
        if (chord is null || !KeyNames.IsLetterNumberOrFunctionKey(chord.VirtualKey))
            return "Use a letter, number, or function key for the recent dictations shortcut.";

        if (BlocksTyping(chord))
            return "Use Win, or two of Ctrl, Alt, and Shift, so the recent dictations shortcut doesn't block typing or pasting.";

        if (chord is { Control: true, Alt: true, Windows: false })
            return "Ctrl+Alt is AltGr on many keyboards and types letters such as ą. Choose another recent dictations shortcut.";

        if (IsDictationShortcut(chord, dictationKey))
            return $"{chord.Label} is already the dictation shortcut.";

        return null;
    }

    // One modifier would swallow ordinary typing, or the Ctrl+V that PrivateType itself sends to paste.
    private static bool BlocksTyping(KeyChord chord)
    {
        var modifiers = (chord.Control ? 1 : 0) + (chord.Shift ? 1 : 0) + (chord.Alt ? 1 : 0);
        return !chord.Windows && modifiers < 2;
    }

    // The dictation shortcut is Ctrl+Shift plus a key; the history shortcut wins only on an exact match.
    private static bool IsDictationShortcut(KeyChord chord, int dictationKey) =>
        chord is { Control: true, Shift: true, Alt: false, Windows: false } && chord.VirtualKey == dictationKey;
}
