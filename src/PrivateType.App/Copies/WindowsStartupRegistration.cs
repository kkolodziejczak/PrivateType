using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace PrivateType.App.Copies;

internal sealed record StartupRegistrationTarget(string? ExecutablePath, Version? Version);

internal sealed class WindowsStartupRegistration : IStartupRegistrationWriter
{
    private const string RunKeyPath = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
    private const string ValueName = "PrivateType";
    private const string LegacyValueName = "LiveDictation";

    public StartupRegistrationSnapshot Capture()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        return new StartupRegistrationSnapshot(
            key?.GetValue(ValueName) as string,
            key?.GetValue(LegacyValueName) as string);
    }

    public void RemoveLegacy()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException("Windows Startup settings are unavailable for this user.");

        key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
    }

    public StartupRegistrationTarget ReadTarget(StartupRegistrationSnapshot snapshot)
    {
        var command = snapshot.PrivateTypeCommand ?? snapshot.LegacyCommand;
        var executablePath = ExecutablePathFrom(command);
        return new StartupRegistrationTarget(executablePath, VersionOf(executablePath));
    }

    public void Claim(string executablePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException("Windows Startup settings are unavailable for this user.");

        key.SetValue(ValueName, Quote(executablePath), RegistryValueKind.String);
        key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
    }

    public void Disable()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException("Windows Startup settings are unavailable for this user.");

        key.DeleteValue(ValueName, throwOnMissingValue: false);
        key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
    }

    public void Restore(StartupRegistrationSnapshot snapshot)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new InvalidOperationException("Windows Startup settings are unavailable for this user.");

        RestoreValue(key, ValueName, snapshot.PrivateTypeCommand);
        RestoreValue(key, LegacyValueName, snapshot.LegacyCommand);
    }

    internal static string Quote(string executablePath) => $"\"{executablePath}\"";

    internal static string? ExecutablePathFrom(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
            return null;

        var trimmed = command.Trim();
        if (!trimmed.StartsWith('"'))
            return File.Exists(trimmed) ? trimmed : null;

        var closingQuote = trimmed.IndexOf('"', 1);
        return closingQuote > 1 ? trimmed[1..closingQuote] : null;
    }

    internal static Version? VersionOf(string? executablePath)
    {
        if (executablePath is null || !File.Exists(executablePath))
            return null;

        return Version.TryParse(FileVersionInfo.GetVersionInfo(executablePath).FileVersion, out var version)
            ? version
            : null;
    }

    private static void RestoreValue(RegistryKey key, string name, string? command)
    {
        if (command is null)
            key.DeleteValue(name, throwOnMissingValue: false);
        else
            key.SetValue(name, command, RegistryValueKind.String);
    }
}
