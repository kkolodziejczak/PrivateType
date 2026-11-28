using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PrivateType.Core;

// Settings are shared by every copy for a Windows user, older ones included. Fields whose shape
// changed in 2.0 are saved under new names, so a 1.x copy still finds its own fields as it left them.
public sealed record PortableSettings(
    string MicrophoneId,
    double? PanelLeftFraction = null,
    double? PanelTopFraction = null,
    string? PanelDisplayDeviceName = null,
    bool StartWithWindows = false,
    int ModelIdleTimeoutMinutes = ModelIdleTimeouts.EachDictation)
{
    // Dictation is Ctrl+Shift plus this key.
    public int DictationKey { get; init; } = DictationKeys.Default;
    public int SchemaVersion { get; init; } = PortableSettingsMigration.CurrentSchemaVersion;
    public string ReadySound { get; init; } = "ping";
    public int ReadySoundVolume { get; init; } = 80;
    public string? CustomReadySoundPath { get; init; }
    // Says "Loading model" and "Transcribing" so the state is audible without looking at the bubble.
    public string SpokenCueVoice { get; init; } = SpokenCueVoices.Female;
    public string ShortcutMode { get; init; } = DictationShortcutModes.Hold;
    // Pasting is atomic, so an early Enter cannot send half-typed text.
    public string InsertionMode { get; init; } = TextInsertionModes.Paste;
    [JsonPropertyName("Phrases")]
    public IReadOnlyList<VocabularyEntry> Vocabulary { get; init; } = [];
    [JsonPropertyName("PhrasePacks")]
    public IReadOnlyList<VocabularyPack> VocabularyPacks { get; init; } = [];
    [JsonPropertyName("Corrections")]
    public IReadOnlyList<VocabularyCorrection> VocabularyCorrections { get; init; } = [];
    // Rewrites spoken forms and taught wordings in the finished sentence before it is inserted.
    public bool CorrectAfterDictation { get; init; } = true;
    // Automatic, the processor, or one graphics adapter by name.
    public string ModelDevice { get; init; } = ModelDevices.Automatic;
    // How long recent dictations stay in memory for the history shortcut. The text itself is never saved.
    public string DictationHistory { get; init; } = DictationHistoryRetentions.UntilExit;
    // Opt-in: lets pasted dictations appear in Windows clipboard history (Win+V).
    public bool IncludeInClipboardHistory { get; init; }
    public KeyChord HistoryShortcut { get; init; } = KeyChord.DefaultHistory;

    // Settings written by a newer version that this one does not know. Every copy shares one file,
    // so they are written back unchanged instead of being dropped on save.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownSettings { get; init; }

    public static PortableSettings Default { get; } = new("default");
}

public static class DictationKeys
{
    // R, so dictation starts with Ctrl+Shift+R.
    public const int Default = 0x52;

    public static bool IsSupported(int virtualKey) => virtualKey is >= 0x30 and <= 0xFE;
}

public static class DictationShortcutModes
{
    public const string Hold = "hold";
    public const string Toggle = "toggle";
}

public static class SpokenCueVoices
{
    public const string Off = "off";
    public const string Female = "female";
    public const string Male = "male";

    public static bool IsSupported(string? value) => value is Off or Female or Male;
}

public static class ModelIdleTimeouts
{
    // Frees the model as soon as each dictation's text is typed; the next shortcut loads it again.
    public const int EachDictation = 0;

    public static bool IsSupported(int minutes) => minutes is EachDictation or 5 or 10 or 15 or 30;
}

// A graphics adapter is saved by its name, so the choice survives driver updates that reorder adapters.
public static class ModelDevices
{
    public const string Automatic = "automatic";
    public const string Processor = "processor";
    private const string AdapterPrefix = "gpu:";

    public static string Adapter(string name) => AdapterPrefix + name;

    // The adapter name a device choice names, or null for Automatic and the processor.
    public static string? AdapterName(string device) =>
        device.StartsWith(AdapterPrefix, StringComparison.Ordinal) ? device[AdapterPrefix.Length..] : null;

    public static bool IsSupported(string? value) =>
        value is Automatic or Processor || (value is not null && AdapterName(value) is { Length: > 0 and <= 128 } name && !name.Any(char.IsControl));
}

public static class TextInsertionModes
{
    public const string Type = "type";
    public const string Paste = "paste";
}

// Unreadable means the settings are safe defaults rather than what the file holds.
public sealed record SettingsLoadResult(PortableSettings Settings, string? Warning = null, bool Unreadable = false);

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
        if (settings.ReadySound is not ("ping" or "chime" or "bell" or "custom"))
            return "Choose a supported ready sound.";

        if (settings.ReadySound == "custom" && string.IsNullOrWhiteSpace(settings.CustomReadySoundPath))
            return "Choose a custom ready sound file.";

        return null;
    }
}

public sealed class PortableSettingsStore(string dataDirectory)
{
    private const string SettingsFileName = "settings.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string SettingsPath => Path.Combine(dataDirectory, SettingsFileName);

    public SettingsLoadResult Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return new SettingsLoadResult(PortableSettings.Default);

            var root = JsonNode.Parse(File.ReadAllText(SettingsPath));
            var migrated = root is null ? null : PortableSettingsMigration.MigrateToCurrent(root);
            var shortcutUnreadable = migrated is not null && DropUnreadableHistoryShortcut(migrated);
            var settings = migrated?.Deserialize<PortableSettings>(JsonOptions);
            if (settings is null)
                return new SettingsLoadResult(PortableSettings.Default, "Saved settings were ignored: Settings file is empty.", Unreadable: true);

            var (repaired, repairedNames) = PortableSettingsValidator.Repair(settings);
            IReadOnlyList<string> resetNames = shortcutUnreadable ? ["recent dictations shortcut", .. repairedNames] : repairedNames;
            return resetNames.Count == 0
                ? new SettingsLoadResult(settings)
                : new SettingsLoadResult(repaired, $"Some saved settings were invalid and have been reset: {string.Join(", ", resetNames)}.");
        }
        catch (Exception exception) when (exception is JsonException or IOException)
        {
            return new SettingsLoadResult(PortableSettings.Default, "Saved settings could not be read; safe defaults were restored.", Unreadable: true);
        }
    }

    // Every copy shares one file, and the settings being saved may come from elsewhere (an import) or
    // from an older version. Settings this version does not write are kept from the file on disk, and
    // a newer schema version is never lowered, or that version would migrate its own file again.
    private JsonObject MergeWithSavedFile(PortableSettings settings)
    {
        var saved = ReadSavedFile();
        var savedSchema = saved?[nameof(PortableSettings.SchemaVersion)] is JsonValue value && value.TryGetValue<int>(out var number) ? number : 0;
        var schemaVersion = Math.Max(Math.Max(settings.SchemaVersion, savedSchema), PortableSettingsMigration.CurrentSchemaVersion);
        var merged = JsonSerializer.SerializeToNode(settings with { SchemaVersion = schemaVersion }, JsonOptions)!.AsObject();
        foreach (var (name, savedValue) in saved ?? [])
        {
            if (!merged.ContainsKey(name))
                merged[name] = savedValue?.DeepClone();
        }
        return merged;
    }

    private JsonObject? ReadSavedFile()
    {
        try
        {
            return File.Exists(SettingsPath) ? JsonNode.Parse(File.ReadAllText(SettingsPath)) as JsonObject : null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // A hand-edited shortcut of the wrong shape would otherwise fail the whole file and reset every setting.
    private static bool DropUnreadableHistoryShortcut(JsonNode root)
    {
        if (root is not JsonObject settings || settings[nameof(PortableSettings.HistoryShortcut)] is not { } shortcut)
            return false;
        try
        {
            shortcut.Deserialize<KeyChord>(JsonOptions);
            return false;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            settings.Remove(nameof(PortableSettings.HistoryShortcut));
            return true;
        }
    }

    public void Save(PortableSettings settings)
    {
        var validationError = PortableSettingsValidator.Validate(settings);
        if (validationError is not null)
            throw new ArgumentException(validationError, nameof(settings));

        Directory.CreateDirectory(dataDirectory);
        var temporaryPath = $"{SettingsPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temporaryPath, MergeWithSavedFile(settings).ToJsonString(JsonOptions));
            File.Move(temporaryPath, SettingsPath, true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }
}
