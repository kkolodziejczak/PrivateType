using System.IO;

namespace PrivateType.App.Settings;

internal static class PortablePaths
{
    // The portable release runs from its app folder, started by the launcher one folder up; a build
    // from a checkout has neither. Only a release copy may register itself to start with Windows.
    internal static bool IsReleaseCopy => IsReleaseLayout(AppContext.BaseDirectory);

    internal static bool IsReleaseLayout(string baseDirectory)
    {
        var applicationDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDirectory));
        return EarlierCopy.IsAppFolder(applicationDirectory)
            && Path.GetDirectoryName(applicationDirectory) is { } release
            && File.Exists(Path.Combine(release, "PrivateType.exe"));
    }

    // This copy's own data folder. Copies up to 1.3 kept their settings here.
    internal static string DataDirectory => DataDirectoryFor(AppContext.BaseDirectory);

    // Where settings and custom sounds live: one place shared by every copy for this Windows user, so an
    // update starts with your settings. A portable copy (one with app\models) keeps them in its own folder.
    internal static string SettingsDirectory => SettingsDirectoryFor(
        AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    internal static string SettingsDirectoryFor(string baseDirectory, string? localAppData)
    {
        var applicationDirectory = Path.GetFullPath(baseDirectory);
        if (Directory.Exists(Path.Combine(applicationDirectory, "models")) || string.IsNullOrWhiteSpace(localAppData) || !Path.IsPathRooted(localAppData))
            return DataDirectoryFor(applicationDirectory);
        return Path.Combine(Path.GetFullPath(localAppData), "PrivateType");
    }

    internal static void EnsureWritable()
        => EnsureWritable(AppContext.BaseDirectory);

    internal static void EnsureWritable(string baseDirectory)
    {
        try
        {
            var dataDirectory = DataDirectoryFor(baseDirectory);
            Directory.CreateDirectory(dataDirectory);
            var probe = Path.Combine(dataDirectory, $".write-probe-{Guid.NewGuid():N}");
            try
            {
                File.WriteAllText(probe, string.Empty);
            }
            finally
            {
                if (File.Exists(probe))
                    File.Delete(probe);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new IOException("PrivateType needs a writable portable folder.", exception);
        }
    }

    private static string DataDirectoryFor(string baseDirectory)
        => Path.Combine(Path.GetFullPath(baseDirectory), "data");
}
