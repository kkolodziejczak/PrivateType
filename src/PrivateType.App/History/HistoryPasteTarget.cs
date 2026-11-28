using PrivateType.App.Insertion;
using PrivateType.App.Interop;
using PrivateType.Core.Dictation;

namespace PrivateType.App.History;

// Gets the window that was active when the history list opened ready to take a paste.
internal static class HistoryPasteTarget
{
    // Modifiers or the key still held from the history shortcut would turn the synthetic Ctrl+V into
    // another shortcut, so wait (briefly) until they are up.
    public static async Task WaitForModifierReleaseAsync(int historyKey)
    {
        int[] keys = [VirtualKeys.LeftWindows, VirtualKeys.RightWindows, VirtualKeys.Shift, VirtualKeys.Control, VirtualKeys.Menu, historyKey];
        for (var attempt = 0; attempt < 40 && keys.Any(NativeMethods.IsKeyDown); attempt++)
            await Task.Delay(25);
    }

    // False when that window closed, belongs to PrivateType, or can't take input now.
    public static async Task<bool> RestoreAsync(Win32ForegroundTarget foreground, DictationTarget target)
    {
        if (!Win32ForegroundTarget.TryGetHandle(target, out var handle) || !NativeMethods.IsWindow(handle) || IsOwnWindow(handle))
            return false;

        NativeMethods.SetForegroundWindow(handle);
        // The target restores focus to its own text field asynchronously after activation.
        for (var attempt = 0; attempt < 20 && NativeMethods.GetForegroundWindow() != handle; attempt++)
            await Task.Delay(25);
        await Task.Delay(60);
        return foreground.GetEligibility(target) == TargetEligibility.Eligible;
    }

    private static bool IsOwnWindow(nint handle) =>
        NativeMethods.GetWindowThreadProcessId(handle, out var processId) != 0 && processId == Environment.ProcessId;
}
