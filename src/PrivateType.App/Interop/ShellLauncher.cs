using System.Diagnostics;

namespace PrivateType.App.Interop;

// Opens a web page, a Windows settings page or a file with whatever Windows associates with it.
// Every link the app opens goes through here.
internal static class ShellLauncher
{
    // Replaceable, so a test can see what a click would open without opening it.
    internal static Func<ProcessStartInfo, Process?> Start { get; set; } = Process.Start;

    public static void Open(string target) => Start(new ProcessStartInfo(target) { UseShellExecute = true });
}
