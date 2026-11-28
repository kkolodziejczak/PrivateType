namespace PrivateType.App.Copies;

internal enum StartupOwnershipDecision
{
    LeaveDisabled,
    KeepRegistered,
    ClaimCurrent,
    ConfirmCurrent
}

internal enum StartupPreferenceUpdate
{
    NoChange,
    ClaimCurrent,
    Disable
}

internal static class StartupOwnershipPolicy
{
    internal static StartupOwnershipDecision Decide(
        bool hasPrivateTypeRegistration,
        bool hasLegacyRegistration,
        string? registeredExecutablePath,
        bool currentIsRelease,
        string currentExecutablePath)
    {
        if (!hasPrivateTypeRegistration && !hasLegacyRegistration)
            return StartupOwnershipDecision.LeaveDisabled;

        // A build from a checkout is temporary, so it never replaces the copy Windows starts.
        if (!currentIsRelease)
            return StartupOwnershipDecision.KeepRegistered;

        // Only the legacy entry is left.
        if (!hasPrivateTypeRegistration)
            return StartupOwnershipDecision.ClaimCurrent;

        return DecideForRegisteredCopy(hasLegacyRegistration, registeredExecutablePath, currentExecutablePath);
    }

    private static StartupOwnershipDecision DecideForRegisteredCopy(bool hasLegacyRegistration, string? registeredExecutablePath, string currentExecutablePath)
    {
        if (string.Equals(registeredExecutablePath, currentExecutablePath, StringComparison.OrdinalIgnoreCase))
        {
            return hasLegacyRegistration
                ? StartupOwnershipDecision.ClaimCurrent
                : StartupOwnershipDecision.KeepRegistered;
        }

        // Another PrivateType copy, older or newer: the user chooses which one Windows starts.
        return StartupOwnershipDecision.ConfirmCurrent;
    }

    internal static bool RemovesLegacy(bool hasPrivateTypeRegistration, bool hasLegacyRegistration, bool currentIsRelease) =>
        hasPrivateTypeRegistration && hasLegacyRegistration && currentIsRelease;
}

internal static class StartupPreferencePolicy
{
    internal static StartupPreferenceUpdate DecideUpdate(bool wasEnabled, bool requestedEnabled)
    {
        if (wasEnabled == requestedEnabled)
            return StartupPreferenceUpdate.NoChange;

        return requestedEnabled
            ? StartupPreferenceUpdate.ClaimCurrent
            : StartupPreferenceUpdate.Disable;
    }
}

internal interface IStartupRegistrationWriter
{
    StartupRegistrationSnapshot Capture();
    void Claim(string executablePath);
    void Disable();
    void Restore(StartupRegistrationSnapshot snapshot);
}

internal sealed class StartupRegistrationRestoreException(Exception saveFailure, Exception restoreFailure)
    : Exception(
        "Settings were not saved, and the previous Windows startup version could not be restored.",
        new AggregateException(saveFailure, restoreFailure));

internal static class StartupPreferenceTransaction
{
    internal static void Apply(
        StartupPreferenceUpdate update,
        IStartupRegistrationWriter registration,
        string currentExecutablePath,
        Action saveSettings)
    {
        StartupRegistrationSnapshot? snapshot = null;
        try
        {
            if (update != StartupPreferenceUpdate.NoChange)
            {
                snapshot = registration.Capture();
                if (update == StartupPreferenceUpdate.ClaimCurrent)
                    registration.Claim(currentExecutablePath);
                else
                    registration.Disable();
            }

            saveSettings();
        }
        catch (Exception saveFailure)
        {
            if (snapshot is null)
                throw;

            try
            {
                registration.Restore(snapshot);
            }
            catch (Exception restoreFailure)
            {
                throw new StartupRegistrationRestoreException(saveFailure, restoreFailure);
            }

            throw;
        }
    }
}

internal sealed record StartupRegistrationSnapshot(string? PrivateTypeCommand, string? LegacyCommand)
{
    internal bool HasPrivateTypeRegistration => PrivateTypeCommand is not null;
    internal bool HasLegacyRegistration => LegacyCommand is not null;
}
