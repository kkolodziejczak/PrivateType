using System.Text.Json.Nodes;
using PrivateType.Core.Vocabulary;

namespace PrivateType.Core.Settings;

// Upgrades settings JSON in memory. A readable older file is never rewritten on load; the current
// schema is written only by the next successful save, and that save leaves the older fields in place.
internal static class PortableSettingsMigration
{
    // 3 (2.0): one dictation key, and phrases, packs, and corrections without a language.
    public const int CurrentSchemaVersion = 3;

    public static JsonNode MigrateToCurrent(JsonNode root)
    {
        if (root is not JsonObject settings)
            return root;

        var version = settings["SchemaVersion"] is JsonValue value && value.TryGetValue<int>(out var number) ? number : 1;
        if (version >= CurrentSchemaVersion)
            return settings;

        // 1.x had a shortcut per language; the first one becomes the dictation shortcut.
        if (!settings.ContainsKey("DictationKey") && FirstShortcutKey(settings["Shortcuts"]) is { } key)
            settings["DictationKey"] = key;
        if (!settings.ContainsKey("Phrases"))
            settings["Phrases"] = new JsonArray([.. DistinctBy(Objects(settings["Vocabulary"]), "Phrase", VocabularyRules.Normalize)
                .Select(entry => new JsonObject { ["Phrase"] = entry["Phrase"]!.DeepClone() })]);
        if (!settings.ContainsKey("PhrasePacks"))
            settings["PhrasePacks"] = new JsonArray([.. Objects(settings["VocabularyPacks"]).Select(pack => new JsonObject
            {
                ["Name"] = pack["Name"]?.DeepClone(),
                // 1.x read a missing switch as off.
                ["IsEnabled"] = pack["IsEnabled"]?.DeepClone() ?? false,
                ["Phrases"] = pack["Phrases"]?.DeepClone()
            })]);
        // One rule per heard wording: the first one saved, whatever its language, is kept.
        if (!settings.ContainsKey("Corrections"))
            settings["Corrections"] = new JsonArray([.. DistinctBy(Objects(settings["VocabularyCorrections"]), "Heard", VocabularyCorrectionRules.Key)
                .Select(correction => new JsonObject { ["Heard"] = correction["Heard"]!.DeepClone(), ["Phrase"] = correction["Phrase"]?.DeepClone() })]);

        settings["SchemaVersion"] = CurrentSchemaVersion;
        return settings;
    }

    private static int? FirstShortcutKey(JsonNode? shortcuts) =>
        Objects(shortcuts).Select(shortcut => shortcut["VirtualKey"] is JsonValue key && key.TryGetValue<int>(out var virtualKey) ? virtualKey : (int?)null)
            .FirstOrDefault(key => key is not null);

    private static IEnumerable<JsonObject> Objects(JsonNode? list) => list is JsonArray array ? array.OfType<JsonObject>() : [];

    // Items whose text field is missing are left out; the validator would reject them anyway.
    private static IEnumerable<JsonObject> DistinctBy(IEnumerable<JsonObject> items, string field, Func<string, string> key)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (item[field] is JsonValue text && text.TryGetValue<string>(out var value) && seen.Add(key(value)))
                yield return item;
        }
    }
}
