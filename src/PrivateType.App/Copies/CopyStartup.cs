using System.IO;
using PrivateType.App.Settings;
using Wpf = System.Windows;

namespace PrivateType.App.Copies;

// At launch, one copy runs at a time, and the copy that runs owns Windows startup.
// record writes a diagnostic; warn shows a tray warning.
internal sealed class CopyStartup(
    WindowsStartupRegistration windowsStartup,
    Action<string, Exception?, (string Name, object? Value)[]?> record,
    Action<string> warn)
{
    internal const string AlreadyRunningMessage = "PrivateType is already running. Its icon is in the notification area.";

    // Another running copy, or a different copy that Windows starts, means asking which to use; using this
    // one closes the others and then takes Windows startup. False means this copy closes instead.
    // startWithWindows is whether any copy starts with Windows, or null when that couldn't be read.
    public bool Settle(string currentExecutablePath, out bool? startWithWindows)
    {
        var currentVersion = WindowsStartupRegistration.VersionOf(currentExecutablePath);
        var (startup, registeredVersion) = ReadStartupOwnership(currentExecutablePath, out startWithWindows);
        var others = RunningCopies.FindStartedEarlier();
        switch (CopyStartPolicy.Decide(currentExecutablePath, others.Select(copy => copy.ExecutablePath).ToArray(), startup))
        {
            case CopyStartDecision.AlreadyRunning:
                record("copy.already.running", null, null);
                Wpf.MessageBox.Show(AlreadyRunningMessage, "PrivateType", Wpf.MessageBoxButton.OK, Wpf.MessageBoxImage.Information);
                return false;

            case CopyStartDecision.Ask:
                return AskWhichCopy(currentExecutablePath, currentVersion, registeredVersion, startup, others);

            default:
                if (startup == StartupOwnershipDecision.ClaimCurrent)
                    ClaimStartup(currentExecutablePath);
                return true;
        }
    }

    private bool AskWhichCopy(string currentExecutablePath, Version? currentVersion, Version? registeredVersion, StartupOwnershipDecision startup, IReadOnlyList<RunningCopy> others)
    {
        // The copy the choice names: one that can only be ended, if any, so its warning names the right copy.
        var running = others.FirstOrDefault(copy => !CopyQuitSignal.IsListening(copy.ProcessId)) ?? others.FirstOrDefault();
        var claimsStartup = startup is StartupOwnershipDecision.ClaimCurrent or StartupOwnershipDecision.ConfirmCurrent;
        var quitsCleanly = others.All(copy => CopyQuitSignal.IsListening(copy.ProcessId));
        if (new ChooseVersionWindow(running, registeredVersion, claimsStartup, currentVersion, quitsCleanly).ShowDialog() != true)
        {
            record("copy.kept.other", null, null);
            // The other copy may have quit while the choice was open; then this one runs.
            return !others.Any(RunningCopies.IsRunning);
        }

        UseThisCopy(currentExecutablePath, others, claimsStartup);
        return true;
    }

    private void UseThisCopy(string currentExecutablePath, IReadOnlyList<RunningCopy> others, bool claimsStartup)
    {
        foreach (var other in others)
            RunningCopies.Close(other);
        record("copy.used.this", null, [("closed", others.Count)]);
        if (claimsStartup)
            ClaimStartup(currentExecutablePath);
    }

    // Reading the Windows startup entries can fail; this copy then starts without changing them.
    private (StartupOwnershipDecision Decision, Version? RegisteredVersion) ReadStartupOwnership(string currentExecutablePath, out bool? startWithWindows)
    {
        startWithWindows = null;
        try
        {
            var registration = windowsStartup.Capture();
            startWithWindows = registration.HasPrivateTypeRegistration || registration.HasLegacyRegistration;
            if (StartupOwnershipPolicy.RemovesLegacy(registration.HasPrivateTypeRegistration, registration.HasLegacyRegistration, PortablePaths.IsReleaseCopy))
            {
                windowsStartup.RemoveLegacy();
                registration = registration with { LegacyCommand = null };
            }

            var registeredTarget = windowsStartup.ReadTarget(registration);
            var decision = StartupOwnershipPolicy.Decide(
                registration.HasPrivateTypeRegistration,
                registration.HasLegacyRegistration,
                registeredTarget.ExecutablePath,
                PortablePaths.IsReleaseCopy,
                currentExecutablePath);
            return (decision, registeredTarget.Version);
        }
        catch (Exception exception)
        {
            ReportStartupFailure(exception);
            return (StartupOwnershipDecision.KeepRegistered, null);
        }
    }

    private void ClaimStartup(string currentExecutablePath)
    {
        try
        {
            windowsStartup.Claim(currentExecutablePath);
            record("startup.claimed", null, null);
        }
        catch (Exception exception)
        {
            ReportStartupFailure(exception);
        }
    }

    private void ReportStartupFailure(Exception exception)
    {
        record("startup.failed", exception, null);
        warn($"Windows startup setting could not be updated: {exception.Message}");
    }

    // Copies up to 1.3 kept settings in their own folder; the one registered to start with Windows is findable.
    public string? RegisteredStartupDirectory()
    {
        try
        {
            return Path.GetDirectoryName(windowsStartup.ReadTarget(windowsStartup.Capture()).ExecutablePath);
        }
        catch (Exception exception)
        {
            record("copies.startup.unreadable", exception, null);
            return null;
        }
    }
}
