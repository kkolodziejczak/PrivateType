using Xunit;
using PrivateType.App.Copies;

namespace PrivateType.App.Tests.Copies;

public sealed class WindowsStartupTests
{
    [Fact]
    public void Uses_a_stable_explicit_identity_for_every_portable_version()
    {
        Assert.Equal("PrivateType.PrivateType", WindowsTaskbarIdentity.AppUserModelId);

        string? appliedIdentity = null;
        WindowsTaskbarIdentity.Apply(identity =>
        {
            appliedIdentity = identity;
            return 0;
        });

        Assert.Equal(WindowsTaskbarIdentity.AppUserModelId, appliedIdentity);
    }

    [Fact]
    public void Quotes_the_current_executable_for_the_per_user_Windows_startup_entry()
    {
        Assert.Equal("\"C:\\Program Files\\PrivateType\\PrivateType.exe\"", WindowsStartupRegistration.Quote("C:\\Program Files\\PrivateType\\PrivateType.exe"));
    }

    [Fact]
    public void Reads_the_executable_from_a_quoted_startup_command()
    {
        Assert.Equal(
            "C:\\Program Files\\PrivateType\\PrivateType.exe",
            WindowsStartupRegistration.ExecutablePathFrom("\"C:\\Program Files\\PrivateType\\PrivateType.exe\" --ignored"));
    }

    [Fact]
    public void Describes_known_and_unknown_versions_without_exposing_paths()
    {
        Assert.Equal("PrivateType 2.4.1", ChooseVersionWindow.VersionLabel(new Version(2, 4, 1)));
        Assert.Equal("PrivateType (version unknown)", ChooseVersionWindow.VersionLabel(null));
    }

    [Fact]
    public void Leaves_windows_startup_disabled_when_no_dictation_app_is_registered()
    {
        Assert.Equal(
            StartupOwnershipDecision.LeaveDisabled,
            StartupOwnershipPolicy.Decide(
                hasPrivateTypeRegistration: false,
                hasLegacyRegistration: false,
                registeredExecutablePath: null,
                currentIsRelease: true,
                currentExecutablePath: "C:\\Apps\\PrivateType\\PrivateType.exe"));
    }

    [Fact]
    public void Claims_windows_startup_from_the_legacy_application()
    {
        Assert.Equal(
            StartupOwnershipDecision.ClaimCurrent,
            StartupOwnershipPolicy.Decide(
                hasPrivateTypeRegistration: false,
                hasLegacyRegistration: true,
                registeredExecutablePath: "C:\\Apps\\LiveDictation\\LiveDictation.App.exe",
                currentIsRelease: true,
                currentExecutablePath: "C:\\Apps\\PrivateType\\PrivateType.exe"));
    }

    // Another copy asks whatever its version: the user chooses which copy Windows starts.
    [Fact]
    public void Asks_before_any_other_copy_takes_over_windows_startup()
    {
        Assert.Equal(
            StartupOwnershipDecision.ConfirmCurrent,
            StartupOwnershipPolicy.Decide(
                hasPrivateTypeRegistration: true,
                hasLegacyRegistration: false,
                registeredExecutablePath: @"C:\Apps\PrivateType 1.5.3\app\PrivateType.exe",
                currentIsRelease: true,
                currentExecutablePath: @"C:\Apps\PrivateType 1.6.1\app\PrivateType.exe"));
    }

    // A build in a worktree disappears with the worktree, and must not replace the copy Windows starts.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Never_lets_a_build_from_a_checkout_take_over_windows_startup(bool hasPrivateTypeRegistration, bool hasLegacyRegistration)
    {
        Assert.Equal(
            StartupOwnershipDecision.KeepRegistered,
            StartupOwnershipPolicy.Decide(
                hasPrivateTypeRegistration,
                hasLegacyRegistration,
                registeredExecutablePath: "C:\\Apps\\PrivateType-1.5.1\\app\\PrivateType.exe",
                currentIsRelease: false,
                currentExecutablePath: "C:\\worktree\\bin\\Debug\\PrivateType.exe"));
    }

    [Fact]
    public void Keeps_the_startup_entry_when_it_already_targets_the_running_copy()
    {
        Assert.Equal(
            StartupOwnershipDecision.KeepRegistered,
            StartupOwnershipPolicy.Decide(
                hasPrivateTypeRegistration: true,
                hasLegacyRegistration: false,
                registeredExecutablePath: "C:\\Apps\\PrivateType\\PrivateType.exe",
                currentIsRelease: true,
                currentExecutablePath: "c:\\apps\\privatetype\\PrivateType.exe"));
    }

    // With the old entry still beside the current one, the running copy takes over only when it is the one registered.
    [Theory]
    [InlineData("C:\\Apps\\PrivateType\\PrivateType.exe", true)]
    [InlineData("C:\\Apps\\PrivateType 1.5.3\\app\\PrivateType.exe", false)]
    [InlineData(null, false)]
    public void Weighs_the_registered_copy_when_both_startup_entries_remain(string? registeredExecutablePath, bool claims)
    {
        Assert.Equal(
            claims ? StartupOwnershipDecision.ClaimCurrent : StartupOwnershipDecision.ConfirmCurrent,
            StartupOwnershipPolicy.Decide(
                hasPrivateTypeRegistration: true,
                hasLegacyRegistration: true,
                registeredExecutablePath,
                currentIsRelease: true,
                currentExecutablePath: "C:\\Apps\\PrivateType\\PrivateType.exe"));
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, true, false)]
    public void Removes_the_old_startup_entry_only_from_a_release_copy_that_has_the_current_one(
        bool hasPrivateTypeRegistration,
        bool hasLegacyRegistration,
        bool currentIsRelease,
        bool expected)
    {
        Assert.Equal(expected, StartupOwnershipPolicy.RemovesLegacy(hasPrivateTypeRegistration, hasLegacyRegistration, currentIsRelease));
    }

    // Saving Settings applies the setting's change to the two Windows startup entries.
    [Theory]
    [InlineData(false, false, "private-before", "legacy-before")]
    [InlineData(true, true, "private-before", "legacy-before")]
    [InlineData(false, true, "\"C:\\Apps\\PrivateType\\PrivateType.exe\"", null)]
    [InlineData(true, false, null, null)]
    public void Changes_startup_entries_only_when_the_user_changes_the_setting(
        bool wasEnabled,
        bool requestedEnabled,
        string? expectedPrivateType,
        string? expectedLegacy)
    {
        var registration = new FakeStartupRegistration("private-before", "legacy-before");
        var saved = false;

        StartupPreferenceTransaction.Apply(
            StartupPreferencePolicy.DecideUpdate(wasEnabled, requestedEnabled),
            registration,
            "C:\\Apps\\PrivateType\\PrivateType.exe",
            () => saved = true);

        Assert.True(saved);
        Assert.Equal(expectedPrivateType, registration.PrivateTypeCommand);
        Assert.Equal(expectedLegacy, registration.LegacyCommand);
    }

    [Fact]
    public void Restores_both_startup_entries_exactly_when_settings_save_fails()
    {
        var registration = new FakeStartupRegistration("private-before", "legacy-before");
        (string? PrivateType, string? Legacy) duringSave = default;

        Assert.Throws<InvalidOperationException>(() => StartupPreferenceTransaction.Apply(
            StartupPreferenceUpdate.ClaimCurrent,
            registration,
            "C:\\Apps\\PrivateType-new\\PrivateType.exe",
            () =>
            {
                duringSave = (registration.PrivateTypeCommand, registration.LegacyCommand);
                throw new InvalidOperationException("save failed");
            }));

        Assert.Equal(("\"C:\\Apps\\PrivateType-new\\PrivateType.exe\"", (string?)null), duringSave);

        Assert.Equal("private-before", registration.PrivateTypeCommand);
        Assert.Equal("legacy-before", registration.LegacyCommand);
    }

    [Fact]
    public void Reports_when_the_previous_startup_entries_cannot_be_restored()
    {
        var registration = new FakeStartupRegistration("private-before", "legacy-before") { FailRestore = true };

        var exception = Assert.Throws<StartupRegistrationRestoreException>(() => StartupPreferenceTransaction.Apply(
            StartupPreferenceUpdate.Disable,
            registration,
            "C:\\Apps\\PrivateType-old\\PrivateType.exe",
            () => throw new InvalidOperationException("save failed")));

        Assert.Contains("could not be restored", exception.Message);
    }

    private sealed class FakeStartupRegistration(string? privateTypeCommand, string? legacyCommand) : IStartupRegistrationWriter
    {
        public string? PrivateTypeCommand { get; private set; } = privateTypeCommand;
        public string? LegacyCommand { get; private set; } = legacyCommand;
        public bool FailRestore { get; init; }

        public StartupRegistrationSnapshot Capture() => new(PrivateTypeCommand, LegacyCommand);

        public void Claim(string executablePath)
        {
            PrivateTypeCommand = WindowsStartupRegistration.Quote(executablePath);
            LegacyCommand = null;
        }

        public void Disable()
        {
            PrivateTypeCommand = null;
            LegacyCommand = null;
        }

        public void Restore(StartupRegistrationSnapshot snapshot)
        {
            if (FailRestore)
                throw new InvalidOperationException("restore failed");

            PrivateTypeCommand = snapshot.PrivateTypeCommand;
            LegacyCommand = snapshot.LegacyCommand;
        }
    }
}
