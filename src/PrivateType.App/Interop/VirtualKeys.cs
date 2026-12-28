namespace PrivateType.App.Interop;

// The Windows virtual-key codes PrivateType reads or sends. Menu is Alt.
internal static class VirtualKeys
{
    internal const ushort Shift = 0x10;
    internal const ushort Control = 0x11;
    internal const ushort Menu = 0x12;
    internal const ushort V = 0x56;
    internal const ushort LeftWindows = 0x5B;
    internal const ushort RightWindows = 0x5C;
    internal const ushort LeftShift = 0xA0;
    internal const ushort RightShift = 0xA1;
    internal const ushort LeftControl = 0xA2;
    internal const ushort RightControl = 0xA3;
    internal const ushort LeftMenu = 0xA4;
    internal const ushort RightMenu = 0xA5;
    // Assigned to nothing, so pressing it only turns a modifier's lone release into a combination.
    internal const ushort Unassigned = 0xE8;
}
