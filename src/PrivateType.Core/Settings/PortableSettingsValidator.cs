using PrivateType.Core.Dictation;
using PrivateType.Core.Vocabulary;

namespace PrivateType.Core.Settings;

public static class PortableSettingsValidator
{
    // Each check owns one group of fields, so an invalid group can be reset on load
    // without discarding the user's other settings.
    private sealed record Check(string Name, Func<PortableSettings, string?> Validate, Func<PortableSettings, PortableSettings> Reset);

    private static readonly Check[] Checks =
    [
        new("microphone",
            settings => string.IsNullOrWhiteSpace(settings.MicrophoneId) ? "Choose a microphone before saving settings." : null,
            settings => settings with { MicrophoneId = PortableSettings.Default.MicrophoneId }),
        new("dictation shortcut",
            settings => DictationKeys.IsSupported(settings.DictationKey) ? null : "The dictation shortcut must use a letter, number, or function key with Ctrl+Shift.",
            settings => settings with { DictationKey = DictationKeys.Default }),
        new("recent dictations shortcut",
            settings => HistoryShortcutRules.Validate(settings.HistoryShortcut, settings.DictationKey),
            settings => settings with { HistoryShortcut = KeyChord.DefaultHistory }),
        new("bubble position",
            settings => settings.PanelLeftFraction is < 0 or > 1 || settings.PanelTopFraction is < 0 or > 1
                ? "The saved panel position is outside the screen."
                : null,
            settings => settings with { PanelLeftFraction = null, PanelTopFraction = null, PanelDisplayDeviceName = null }),
        new("model idle timeout",
            settings => !ModelIdleTimeouts.IsSupported(settings.ModelIdleTimeoutMinutes) ? "Choose a supported model idle timeout." : null,
            settings => settings with { ModelIdleTimeoutMinutes = PortableSettings.Default.ModelIdleTimeoutMinutes }),
        new("ready sound",
            ValidateReadySound,
            settings => settings with { ReadySound = PortableSettings.Default.ReadySound, CustomReadySoundPath = null }),
        new("shortcut behavior",
            settings => settings.ShortcutMode is not (DictationShortcutModes.Hold or DictationShortcutModes.Toggle) ? "Choose how the shortcut starts and stops dictation." : null,
            settings => settings with { ShortcutMode = DictationShortcutModes.Hold }),
        new("text insertion",
            settings => settings.InsertionMode is not (TextInsertionModes.Type or TextInsertionModes.Paste) ? "Choose how dictated text is inserted." : null,
            settings => settings with { InsertionMode = PortableSettings.Default.InsertionMode }),
        new("vocabulary",
            settings => settings.Vocabulary is null || settings.VocabularyPacks is null
                ? "Vocabulary is missing."
                : VocabularyRules.Validate(settings.Vocabulary, settings.VocabularyPacks),
            settings =>
            {
                var personal = VocabularyRules.KeepValid(settings.Vocabulary);
                return settings with { Vocabulary = personal, VocabularyPacks = VocabularyRules.KeepValidPacks(personal, settings.VocabularyPacks) };
            }),
        new("vocabulary corrections",
            settings => VocabularyCorrectionRules.Validate(settings.VocabularyCorrections),
            settings => settings with { VocabularyCorrections = VocabularyCorrectionRules.KeepValid(settings.VocabularyCorrections) }),
        new("dictation history",
            settings => DictationHistoryRetentions.IsSupported(settings.DictationHistory) ? null : "Choose how long recent dictations are kept.",
            settings => settings with { DictationHistory = PortableSettings.Default.DictationHistory }),
        new("model device",
            settings => ModelDevices.IsSupported(settings.ModelDevice) ? null : "Choose where the speech model runs.",
            settings => settings with { ModelDevice = PortableSettings.Default.ModelDevice }),
        new("spoken cue voice",
            settings => SpokenCueVoices.IsSupported(settings.SpokenCueVoice) ? null : "Choose a supported spoken cue voice.",
            settings => settings with { SpokenCueVoice = PortableSettings.Default.SpokenCueVoice }),
        // A damaged value falls back to what files had before the choice existed: always on screen.
        new("bubble",
            settings => BubbleVisibilities.IsSupported(settings.ShowBubble) ? null : "Choose when the bubble is shown.",
            settings => settings with { ShowBubble = BubbleVisibilities.Always }),
        new("ready sound volume",
            settings => settings.ReadySoundVolume is < 0 or > 100 ? "Choose a ready sound volume between 0 and 100%." : null,
            settings => settings with { ReadySoundVolume = PortableSettings.Default.ReadySoundVolume })
    ];

    public static string? Validate(PortableSettings settings)
    {
        foreach (var check in Checks)
        {
            if (check.Validate(settings) is { } error)
                return error;
        }

        return null;
    }

    public static (PortableSettings Settings, IReadOnlyList<string> ResetNames) Repair(PortableSettings settings)
    {
        var resetNames = new List<string>();
        foreach (var check in Checks)
        {
            if (check.Validate(settings) is null)
                continue;

            settings = check.Reset(settings);
            resetNames.Add(check.Name);
        }

        return (settings, resetNames);
    }

    private static string? ValidateReadySound(PortableSettings settings)
    {
        if (!ReadySounds.IsSupported(settings.ReadySound))
            return "Choose a supported ready sound.";

        if (settings.ReadySound == ReadySounds.Custom && string.IsNullOrWhiteSpace(settings.CustomReadySoundPath))
            return "Choose a custom ready sound file.";

        return null;
    }
}
