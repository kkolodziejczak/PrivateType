using System.Text.Json;
using System.Text.Json.Serialization;
using PrivateType.Core.Dictation;
using PrivateType.Core.Vocabulary;

namespace PrivateType.Core.Settings;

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
    public string ReadySound { get; init; } = ReadySounds.Ping;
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
    // Automatic, the processor, or one graphics adapter by name. Saved apart from 1.x's ModelDevice,
    // which 1.x resets when it holds an adapter.
    [JsonPropertyName("Device")]
    public string ModelDevice { get; init; } = ModelDevices.Automatic;
    // How long recent dictations stay in memory for the history shortcut. The text itself is never saved.
    public string DictationHistory { get; init; } = DictationHistoryRetentions.UntilExit;
    // Opt-in: lets pasted dictations appear in Windows clipboard history (Win+V).
    public bool IncludeInClipboardHistory { get; init; }
    public KeyChord HistoryShortcut { get; init; } = KeyChord.DefaultHistory;
    // When it starts, at most once a day, PrivateType asks GitHub for its latest release; nothing about the person
    // is sent. Off until the person turns it on, in the walkthrough or in Settings.
    public bool CheckForUpdates { get; init; }
    // The version the person chose not to be reminded about, such as "2.1.0"; a newer one is offered again.
    public string? SkippedUpdate { get; init; }
    public DateTimeOffset? LastUpdateCheck { get; init; }
    // A file saved before this choice existed had the bubble always on screen, so that is what it keeps;
    // new settings show it only while dictating.
    public string ShowBubble { get; init; } = BubbleVisibilities.Always;
    // The getting-started walkthrough is shown once, to everyone, until it is skipped or finished.
    public bool SeenGettingStarted { get; init; }

    // Settings written by a newer version that this one does not know. Every copy shares one file,
    // so they are written back unchanged instead of being dropped on save.
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? UnknownSettings { get; init; }

    public static PortableSettings Default { get; } = new("default") { ShowBubble = BubbleVisibilities.WhileDictating };
}

public static class BubbleVisibilities
{
    // The round bubble stays where it was dragged, ready to click.
    public const string Always = "always";
    // Nothing is on screen at rest; the bubble appears at the bottom centre while dictating.
    public const string WhileDictating = "while-dictating";

    public static bool IsSupported(string? value) => value is Always or WhileDictating;
}

public static class DictationKeys
{
    // E, so dictation starts with Ctrl+Shift+E. A saved shortcut is kept; this applies to new settings.
    public const int Default = 0x45;

    public static bool IsSupported(int virtualKey) => virtualKey is >= 0x30 and <= 0xFE;
}

public static class DictationShortcutModes
{
    public const string Hold = "hold";
    public const string Toggle = "toggle";
}

public static class ReadySounds
{
    public const string Ping = "ping";
    public const string Chime = "chime";
    public const string Bell = "bell";
    public const string Custom = "custom";

    public static bool IsSupported(string? value) => value is Ping or Chime or Bell or Custom;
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
