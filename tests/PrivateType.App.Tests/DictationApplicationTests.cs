using Microsoft.Win32;
using Xunit;
using PrivateType.Core.Settings;

namespace PrivateType.App.Tests;

public sealed class DictationApplicationTests
{
    [Fact]
    public void A_notice_far_from_closing_is_checked_again_after_one_poll() =>
        Assert.Equal(DictationApplication.NoticeHoverPoll, DictationApplication.NextNoticeCheck(TimeSpan.FromSeconds(5)));

    [Fact]
    public void A_notice_closing_within_one_poll_is_checked_when_it_closes() =>
        Assert.Equal(TimeSpan.FromMilliseconds(100), DictationApplication.NextNoticeCheck(TimeSpan.FromMilliseconds(100)));

    [Fact]
    public void A_notice_past_its_close_time_is_still_checked_after_one_poll()
    {
        Assert.Equal(DictationApplication.NoticeHoverPoll, DictationApplication.NextNoticeCheck(TimeSpan.Zero));
        Assert.Equal(DictationApplication.NoticeHoverPoll, DictationApplication.NextNoticeCheck(TimeSpan.FromMilliseconds(-40)));
    }

    [Fact]
    public void A_shortcut_another_program_holds_keeps_the_old_one_and_saves_every_other_change()
    {
        var current = PortableSettings.Default with { DictationKey = 0x52 };
        var chosen = current with { DictationKey = 0x45, MicrophoneId = "wasapi:chosen", Vocabulary = [new("Kubernetes")] };

        var (saved, notice) = DictationApplication.WithoutTakenShortcut(current, chosen);

        Assert.Equal(chosen with { DictationKey = 0x52 }, saved);
        Assert.Equal(DictationApplication.ChosenShortcutTakenNotice, notice);
    }

    // The bubble can be dragged and the update check can run while Settings is open.
    [Fact]
    public void Saving_settings_keeps_what_changed_elsewhere_while_they_were_open()
    {
        var opened = PortableSettings.Default with { PanelDisplayDeviceName = "old", PanelLeftFraction = 0.1, PanelTopFraction = 0.1 };
        var current = opened with { PanelDisplayDeviceName = "new", PanelLeftFraction = 0.9, PanelTopFraction = 0.8, SkippedUpdate = "9.9.9" };
        var saved = opened with { MicrophoneId = "wasapi:chosen" };

        var kept = DictationApplication.KeepChangesMadeMeanwhile(saved, opened, current);

        Assert.Equal(current with { MicrophoneId = "wasapi:chosen" }, kept);
    }

    [Fact]
    public void An_imported_bubble_position_is_used_when_the_bubble_was_not_moved_meanwhile()
    {
        var opened = PortableSettings.Default with { PanelLeftFraction = 0.1 };
        var imported = opened with { PanelLeftFraction = 0.5 };

        Assert.Equal(0.5, DictationApplication.KeepChangesMadeMeanwhile(imported, opened, opened).PanelLeftFraction);
    }

    [Theory]
    [InlineData(true, true, "Dictation ready")]
    [InlineData(true, false, "Dictation ready")]
    [InlineData(false, true, "Dictation ready — model loads with each dictation")]
    [InlineData(false, false, "Dictation ready — model unloaded")]
    public void The_resting_status_says_whether_the_model_is_loaded(bool loaded, bool unloadsAfterEachDictation, string status) =>
        Assert.Equal(status, DictationApplication.RestingStatus(loaded, unloadsAfterEachDictation));

    // The tray shows no status while dictation is ready, loaded or not; it still shows starting, setup and problems.
    [Theory]
    [InlineData("Dictation ready", null)]
    [InlineData("Dictation ready — model loads with each dictation", null)]
    [InlineData("Dictation ready — model unloaded", null)]
    [InlineData("Dictation ready — loading local model", null)]
    [InlineData("Starting…", "Starting…")]
    [InlineData("Model could not load", "Model could not load")]
    [InlineData(DictationApplication.ShortcutUnavailableStatus, DictationApplication.ShortcutUnavailableStatus)]
    public void The_tray_shows_a_status_only_when_dictation_is_not_simply_ready(string status, string? shown) =>
        Assert.Equal(shown, DictationApplication.TrayStatus(status));

    // Started with one press, a dictation would go on recording a room the user has left.
    [Theory]
    [InlineData(SessionSwitchReason.SessionLock, true)]
    [InlineData(SessionSwitchReason.ConsoleDisconnect, true)]
    [InlineData(SessionSwitchReason.RemoteDisconnect, true)]
    [InlineData(SessionSwitchReason.SessionUnlock, false)]
    [InlineData(SessionSwitchReason.ConsoleConnect, false)]
    public void Locking_or_leaving_the_session_ends_a_dictation(SessionSwitchReason reason, bool ends) =>
        Assert.Equal(ends, DictationApplication.EndsDictation(reason));

    // The shortcut was already taken when Settings opened; the changes made there are still saved.
    [Fact]
    public void An_unchanged_shortcut_that_is_still_taken_saves_every_other_change_without_a_notice()
    {
        var current = PortableSettings.Default;
        var chosen = current with { MicrophoneId = "wasapi:chosen" };

        Assert.Equal((chosen, (string?)null), DictationApplication.WithoutTakenShortcut(current, chosen));
    }
}
