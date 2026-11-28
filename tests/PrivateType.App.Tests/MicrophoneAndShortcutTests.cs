using Xunit;
using PrivateType.App.Audio;
using PrivateType.App.Hotkeys;

namespace PrivateType.App.Tests;

public sealed class MicrophoneAndShortcutTests
{
    private static readonly HotkeyDefinition Dictation = HotkeyCatalog.Dictation(0x52);

    private static readonly IReadOnlyList<MicrophoneOption> Microphones =
    [
        new("default", "System default"),
        new("wasapi:headset", "Headset Microphone (USB Audio Device With Long Name)"),
        new("wasapi:array-1", "Microphone Array (Realtek Audio)"),
        new("wasapi:array-2", "Microphone Array (Intel Smart Sound)")
    ];

    [Fact]
    public void Maps_a_truncated_legacy_device_name_to_its_unique_endpoint()
    {
        Assert.Equal("wasapi:headset", MicrophoneCatalog.MatchLegacyProductName("Headset Microphone (USB Audio D", Microphones));
    }

    [Fact]
    public void Leaves_ambiguous_or_unknown_legacy_device_names_unmapped()
    {
        Assert.Null(MicrophoneCatalog.MatchLegacyProductName("Microphone Array", Microphones));
        Assert.Null(MicrophoneCatalog.MatchLegacyProductName("Studio Microphone", Microphones));
        Assert.Null(MicrophoneCatalog.MatchLegacyProductName("System", Microphones));
        Assert.Null(MicrophoneCatalog.MatchLegacyProductName("", Microphones));
    }

    [Fact]
    public void Keeps_non_legacy_microphone_ids_unchanged()
    {
        Assert.Equal("wasapi:headset", MicrophoneCatalog.MigrateLegacyId("wasapi:headset", Microphones));
        Assert.Equal("default", MicrophoneCatalog.MigrateLegacyId("default", Microphones));
    }

    [Fact]
    public void Releases_a_held_shortcut_on_its_key_up()
    {
        var tracker = new HeldShortcutTracker();

        Assert.True(tracker.TryPress(Dictation));
        Assert.False(tracker.TryPress(Dictation));
        Assert.Equal(HeldKeyUpResult.PassThrough, tracker.KeyUp(0x45));
        Assert.Equal(HeldKeyUpResult.Released, tracker.KeyUp(0x52));
        Assert.Null(tracker.Held);
    }

    [Fact]
    public void Watchdog_keeps_a_shortcut_held_while_its_key_is_down()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);

        Assert.False(tracker.ReleaseIfPhysicallyUp(_ => true));
        Assert.Same(Dictation, tracker.Held);
    }

    [Fact]
    public void Watchdog_ignores_the_key_reading_up_before_auto_repeat_shows_it_down()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);

        // The hook swallowed the key-down, so the async key state still reads up.
        Assert.False(tracker.ReleaseIfPhysicallyUp(_ => false));
        Assert.Same(Dictation, tracker.Held);
        Assert.False(tracker.TryPress(Dictation));
    }

    [Fact]
    public void Watchdog_needs_the_key_seen_down_again_for_every_press()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);
        tracker.ReleaseIfPhysicallyUp(_ => true);
        tracker.KeyUp(0x52);
        tracker.TryPress(Dictation);

        Assert.False(tracker.ReleaseIfPhysicallyUp(_ => false));
        Assert.Same(Dictation, tracker.Held);
    }

    [Fact]
    public void Watchdog_releases_a_missed_key_up_and_swallows_the_late_one()
    {
        var tracker = new HeldShortcutTracker();
        tracker.TryPress(Dictation);
        tracker.ReleaseIfPhysicallyUp(_ => true);

        Assert.True(tracker.ReleaseIfPhysicallyUp(_ => false));
        Assert.Null(tracker.Held);
        Assert.False(tracker.ReleaseIfPhysicallyUp(_ => false));
        Assert.Equal(HeldKeyUpResult.Swallowed, tracker.KeyUp(0x52));
        Assert.Equal(HeldKeyUpResult.PassThrough, tracker.KeyUp(0x52));
    }
}
