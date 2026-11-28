using System.Runtime.InteropServices;
using PrivateType.Core.Settings;

namespace PrivateType.App.Hotkeys;

internal sealed record HotkeyDefinition(int Id, int VirtualKey, uint Modifiers, string Label);

internal static class DictationHotkey
{
    internal const uint ModifierControl = 0x0002;
    internal const uint ModifierShift = 0x0004;
    private const uint ModifierNoRepeat = 0x4000;

    // The dictation shortcut: Ctrl+Shift plus the chosen key.
    internal static HotkeyDefinition Dictation(int virtualKey)
    {
        if (!DictationKeys.IsSupported(virtualKey))
            throw new ArgumentOutOfRangeException(nameof(virtualKey), virtualKey, "The dictation shortcut must use a letter, number, or function key with Ctrl+Shift.");

        return new HotkeyDefinition(1, virtualKey, ModifierControl | ModifierShift, $"Ctrl+Shift+{KeyNames.Label(virtualKey)}");
    }

    internal static uint ToRegistrationModifiers(HotkeyDefinition hotkey) => hotkey.Modifiers | ModifierNoRepeat;
}

// Holds the dictation shortcut for this process, so Windows gives it to no other program.
internal sealed class HotkeyReservation : IDisposable
{
    private bool disposed;

    private HotkeyReservation(HotkeyDefinition hotkey) => Hotkey = hotkey;

    public HotkeyDefinition Hotkey { get; }

    // Null when another program (often another PrivateType copy) already holds the shortcut.
    public static HotkeyReservation? TryReserve(HotkeyDefinition hotkey) =>
        RegisterHotKey(nint.Zero, hotkey.Id, DictationHotkey.ToRegistrationModifiers(hotkey), (uint)hotkey.VirtualKey)
            ? new HotkeyReservation(hotkey)
            : null;

    public void Dispose()
    {
        if (disposed)
            return;

        disposed = true;
        UnregisterHotKey(nint.Zero, Hotkey.Id);
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(nint window, int id);
}
