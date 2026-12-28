using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace PrivateType.App.Tests.Repository;

// The checkout this test was built from, wherever its binaries are.
internal static class RepositoryFiles
{
    private static readonly string root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", ".."));

    public static string FullPath(string path) => Path.GetFullPath(Path.Combine(root, path));

    public static string Read(string path) => File.ReadAllText(FullPath(path));

    // Committed files, and new ones git does not ignore, so a problem shows before it is committed.
    public static IReadOnlyList<string> Tracked()
    {
        var start = new ProcessStartInfo("git", "-c core.quotepath=off ls-files --cached --others --exclude-standard")
        {
            WorkingDirectory = root,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var git = Process.Start(start)!;
        var paths = git.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        git.WaitForExit();
        if (git.ExitCode != 0)
            throw new InvalidOperationException($"git ls-files failed with exit code {git.ExitCode}.");
        // A file deleted but not yet committed is still listed.
        return [.. paths.Where(path => File.Exists(FullPath(path)))];
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
