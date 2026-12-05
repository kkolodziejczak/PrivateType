using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;

namespace PrivateType.App.Settings;

public sealed record ChoiceOption(string Id, string Label)
{
    public static IReadOnlyList<ChoiceOption> ShortcutModes { get; } =
    [
        new(DictationShortcutModes.Hold, "Hold to talk"),
        new(DictationShortcutModes.Toggle, "Press to start and stop")
    ];

    public static IReadOnlyList<ChoiceOption> InsertionModes { get; } =
    [
        new(TextInsertionModes.Paste, "Pasting"),
        new(TextInsertionModes.Type, "Typing characters")
    ];

    public static IReadOnlyList<ChoiceOption> SpokenCueVoices { get; } =
    [
        new(PrivateType.Core.Settings.SpokenCueVoices.Female, "Female voice"),
        new(PrivateType.Core.Settings.SpokenCueVoices.Male, "Male voice"),
        new(PrivateType.Core.Settings.SpokenCueVoices.Off, "Off")
    ];

    public static IReadOnlyList<ChoiceOption> HistoryRetentions { get; } =
    [
        new(DictationHistoryRetentions.UntilExit, "Until PrivateType exits"),
        new(DictationHistoryRetentions.OneHour, "For 1 hour"),
        new(DictationHistoryRetentions.FifteenMinutes, "For 15 minutes"),
        new(DictationHistoryRetentions.Off, "Don't keep")
    ];

    public static IReadOnlyList<ChoiceOption> BubbleVisibilities { get; } =
    [
        new(PrivateType.Core.Settings.BubbleVisibilities.Always, "Always"),
        new(PrivateType.Core.Settings.BubbleVisibilities.WhileDictating, "Only while dictating")
    ];

    // Says what the chosen way of showing the bubble means; the walkthrough says the same.
    public static string BubbleHint(string? choice) => choice == PrivateType.Core.Settings.BubbleVisibilities.WhileDictating
        ? "The bubble appears at the bottom of the screen when you dictate, and hides again after."
        : "The bubble stays where you drag it. Right-click it for Recent dictations, Vocabulary and Teach.";
}

public sealed record ReadySoundOption(string Id, string Label)
{
    public static IReadOnlyList<ReadySoundOption> Supported { get; } =
    [
        new(ReadySounds.Ping, "Ping"),
        new(ReadySounds.Chime, "Chime"),
        new(ReadySounds.Bell, "Bell"),
        new(ReadySounds.Custom, "Custom file")
    ];
}

public sealed record IdleTimeoutOption(int Minutes, string Label)
{
    public static IReadOnlyList<IdleTimeoutOption> Supported { get; } =
    [
        new(ModelIdleTimeouts.EachDictation, "Each dictation"),
        new(5, "5 minutes"),
        new(10, "10 minutes"),
        new(15, "15 minutes"),
        new(30, "30 minutes")
    ];
}
