using System.Text.Json.Nodes;
using Xunit;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;

namespace PrivateType.Core.Tests.Settings;

// 2.0 has one shortcut and one vocabulary for every language. Settings saved by 1.x are read once
// into the new shape, and the 1.x fields stay in the shared file for any older copy still in use.
public sealed class SettingsMigrationTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"language-free-settings-tests-{Guid.NewGuid():N}");

    private const string OneSixSettings = """
        {
          "SchemaVersion": 2,
          "MicrophoneId": "default",
          "Shortcuts": [{ "LocaleCode": "pl-PL", "VirtualKey": 84 }, { "LocaleCode": "en-US", "VirtualKey": 69 }],
          "Vocabulary": [
            { "Phrase": "Kubernetes", "Scope": "shared" },
            { "Phrase": "Wrocław", "Scope": "pl" },
            { "Phrase": "Kubernetes", "Scope": "en" }
          ],
          "VocabularyPacks": [{ "Name": "Work", "Scope": "en", "IsEnabled": true, "Phrases": ["GitHub"] }],
          "VocabularyCorrections": [
            { "Heard": "three d", "Phrase": "3D", "Scope": "en" },
            { "Heard": "Three D", "Phrase": "3-D", "Scope": "pl" },
            { "Heard": "fusion", "Phrase": "Fusion 360", "Scope": "shared" }
          ],
          "SpeechModel": "parakeet-tdt-0.6b-v3",
          "VocabularyStrength": "strong",
          "OfflinePreview": false
        }
        """;

    [Fact]
    public void Reads_one_six_settings_as_one_shortcut_and_one_vocabulary()
    {
        var result = Write(OneSixSettings).Load();

        Assert.Null(result.Warning);
        Assert.Equal(84, result.Settings.DictationKey);
        Assert.Equal(["Kubernetes", "Wrocław"], result.Settings.Vocabulary.Select(entry => entry.Phrase));
        var pack = Assert.Single(result.Settings.VocabularyPacks);
        Assert.Equal(("Work", true), (pack.Name, pack.IsEnabled));
        Assert.Equal(["GitHub"], pack.Phrases);
        // One rule per heard wording; the first one saved wins.
        Assert.Equal([new VocabularyCorrection("three d", "3D"), new VocabularyCorrection("fusion", "Fusion 360")], result.Settings.VocabularyCorrections);
    }

    [Fact]
    public void Saving_writes_the_new_fields_and_leaves_the_one_six_fields_for_older_copies()
    {
        var store = Write(OneSixSettings);

        store.Save(store.Load().Settings with { ReadySoundVolume = 30 });

        var saved = JsonNode.Parse(File.ReadAllText(store.SettingsPath))!.AsObject();
        Assert.Equal(84, saved["DictationKey"]!.GetValue<int>());
        Assert.Equal(2, saved["Phrases"]!.AsArray().Count);
        Assert.Single(saved["PhrasePacks"]!.AsArray());
        Assert.Equal(2, saved["Corrections"]!.AsArray().Count);
        // Untouched, so 1.6 started later still reads what it wrote.
        Assert.Equal(2, saved["Shortcuts"]!.AsArray().Count);
        Assert.Equal(3, saved["Vocabulary"]!.AsArray().Count);
        Assert.Equal("en", saved["VocabularyPacks"]![0]!["Scope"]!.GetValue<string>());
        Assert.Equal(3, saved["VocabularyCorrections"]!.AsArray().Count);
        Assert.Equal("strong", saved["VocabularyStrength"]!.GetValue<string>());
    }

    [Fact]
    public void Reads_its_own_saved_settings_back_unchanged()
    {
        var store = Write(OneSixSettings);
        var first = store.Load().Settings with { DictationKey = 0x70 };
        store.Save(first);

        var again = store.Load();

        Assert.Null(again.Warning);
        Assert.Equal(0x70, again.Settings.DictationKey);
        Assert.Equal(first.Vocabulary, again.Settings.Vocabulary);
        Assert.Equal(first.VocabularyCorrections, again.Settings.VocabularyCorrections);
    }

    [Fact]
    public void New_settings_use_ctrl_shift_e_and_unload_the_model_after_each_dictation()
    {
        Assert.Equal(0x45, PortableSettings.Default.DictationKey);
        Assert.Equal(ModelIdleTimeouts.EachDictation, PortableSettings.Default.ModelIdleTimeoutMinutes);
    }

    // The update check is off until the person turns it on, in the walkthrough or in Settings. A file without
    // the update fields also predates the walkthrough, so its owner is asked there too.
    [Fact]
    public void Leaves_updates_off_by_default_and_keeps_the_choice_a_skipped_version_and_the_last_check()
    {
        var store = Write("""{ "SchemaVersion": 3, "MicrophoneId": "default" }""");
        var loaded = store.Load().Settings;
        Assert.Equal((false, null, null), (loaded.CheckForUpdates, loaded.SkippedUpdate, loaded.LastUpdateCheck));
        var checkedAt = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

        store.Save(loaded with { CheckForUpdates = true, SkippedUpdate = "2.1.0", LastUpdateCheck = checkedAt });

        var again = store.Load().Settings;
        Assert.Equal((true, "2.1.0", checkedAt), (again.CheckForUpdates, again.SkippedUpdate, again.LastUpdateCheck));
    }

    [Fact]
    public void An_unusable_dictation_key_is_reset_with_a_warning()
    {
        var result = Write("""{ "SchemaVersion": 3, "MicrophoneId": "default", "DictationKey": 7 }""").Load();

        Assert.Equal(PortableSettings.Default.DictationKey, result.Settings.DictationKey);
        Assert.Equal("Some saved settings were invalid and have been reset: dictation shortcut.", result.Warning);
    }

    [Fact]
    public void A_one_six_pack_without_its_on_switch_reads_as_off_and_keeps_the_other_settings()
    {
        var result = Write("""{ "SchemaVersion": 2, "MicrophoneId": "wasapi:kept", "VocabularyPacks": [{ "Name": "Work", "Scope": "en", "Phrases": ["GitHub"] }] }""").Load();

        Assert.Equal("wasapi:kept", result.Settings.MicrophoneId);
        Assert.False(Assert.Single(result.Settings.VocabularyPacks).IsEnabled);
    }

    [Fact]
    public void A_one_six_file_without_shortcuts_gets_the_default_key_without_a_warning()
    {
        var result = Write("""{ "SchemaVersion": 2, "MicrophoneId": "default" }""").Load();

        Assert.Null(result.Warning);
        Assert.Equal(PortableSettings.Default.DictationKey, result.Settings.DictationKey);
    }

    // Schema 1 (1.0.7 and earlier) numbered the languages. Once 2.0 stamps schema 3, 1.6 skips its own
    // conversion, so the shortcuts must already be in the shape 1.6 reads.
    [Fact]
    public void Saving_a_schema_one_file_leaves_its_shortcuts_readable_by_one_six()
    {
        var store = Write("""
            { "MicrophoneId": "default", "Shortcuts": [
              { "Language": 1, "VirtualKey": 69 }, { "Language": 0, "VirtualKey": 84 }, { "Language": 2, "VirtualKey": 65 },
              { "Language": 3, "VirtualKey": 66 }, { "Language": 9, "VirtualKey": 67 }] }
            """);
        var loaded = store.Load();

        store.Save(loaded.Settings);

        Assert.Equal(69, loaded.Settings.DictationKey);
        var shortcuts = JsonNode.Parse(File.ReadAllText(store.SettingsPath))!["Shortcuts"]!.AsArray();
        Assert.Equal(["en-US", "pl-PL", "auto", "", ""], shortcuts.Select(shortcut => shortcut!["LocaleCode"]!.GetValue<string>()));
        Assert.All(shortcuts, shortcut => Assert.False(shortcut!.AsObject().ContainsKey("Language")));
        Assert.Equal([69, 84, 65, 66, 67], shortcuts.Select(shortcut => shortcut!["VirtualKey"]!.GetValue<int>()));
    }

    [Fact]
    public void Saving_a_one_six_file_leaves_its_shortcuts_exactly_as_they_were()
    {
        var shortcuts = """[{ "LocaleCode": "pl-PL", "VirtualKey": 84 }, { "LocaleCode": "en-US", "VirtualKey": 69 }]""";
        var store = Write($$"""{ "SchemaVersion": 2, "MicrophoneId": "default", "Shortcuts": {{shortcuts}} }""");

        store.Save(store.Load().Settings);

        var saved = JsonNode.Parse(File.ReadAllText(store.SettingsPath))!["Shortcuts"]!;
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(shortcuts), saved), saved.ToJsonString());
    }

    // A file already in the 2.0 shape is read as saved: the 1.x fields beside it are only for older copies.
    [Fact]
    public void A_current_file_is_not_converted_again_from_the_one_x_fields()
    {
        var result = Write("""
            {
              "SchemaVersion": 3,
              "MicrophoneId": "default",
              "Shortcuts": [{ "LocaleCode": "en-US", "VirtualKey": 69 }],
              "Vocabulary": [{ "Phrase": "Kubernetes", "Scope": "shared" }],
              "VocabularyPacks": [{ "Name": "Work", "Scope": "en", "IsEnabled": true, "Phrases": ["GitHub"] }],
              "VocabularyCorrections": [{ "Heard": "three d", "Phrase": "3D", "Scope": "en" }]
            }
            """).Load();

        Assert.Null(result.Warning);
        Assert.Equal(PortableSettings.Default.DictationKey, result.Settings.DictationKey);
        Assert.Empty(result.Settings.Vocabulary);
        Assert.Empty(result.Settings.VocabularyPacks);
        Assert.Empty(result.Settings.VocabularyCorrections);
    }

    [Fact]
    public void An_older_file_that_already_has_the_new_fields_keeps_them()
    {
        var result = Write("""
            {
              "SchemaVersion": 2,
              "MicrophoneId": "default",
              "Phrases": [{ "Phrase": "Wrocław" }],
              "Vocabulary": [{ "Phrase": "Kubernetes", "Scope": "shared" }],
              "PhrasePacks": [{ "Name": "Home", "IsEnabled": false, "Phrases": ["Fusion 360"] }],
              "VocabularyPacks": [{ "Name": "Work", "Scope": "en", "IsEnabled": true, "Phrases": ["GitHub"] }],
              "Corrections": [{ "Heard": "free the", "Phrase": "3-D" }],
              "VocabularyCorrections": [{ "Heard": "three d", "Phrase": "3D", "Scope": "en" }]
            }
            """).Load();

        Assert.Null(result.Warning);
        Assert.Equal(PortableSettingsMigration.CurrentSchemaVersion, result.Settings.SchemaVersion);
        Assert.Equal([new VocabularyEntry("Wrocław")], result.Settings.Vocabulary);
        Assert.Equal("Home", Assert.Single(result.Settings.VocabularyPacks).Name);
        Assert.Equal([new VocabularyCorrection("free the", "3-D")], result.Settings.VocabularyCorrections);
    }

    // 1.x accepts only its own device values and resets anything else, so a named graphics adapter is
    // saved under a 2.0 field and the 1.x field keeps what 1.x chose.
    [Fact]
    public void A_named_graphics_adapter_is_kept_apart_from_the_device_older_copies_read()
    {
        var store = Write("""{ "SchemaVersion": 2, "MicrophoneId": "default", "ModelDevice": "processor" }""");
        var loaded = store.Load();
        Assert.Equal(ModelDevices.Processor, loaded.Settings.ModelDevice);

        store.Save(loaded.Settings with { ModelDevice = ModelDevices.Adapter("Contoso Graphics") });
        var saved = JsonNode.Parse(File.ReadAllText(store.SettingsPath))!.AsObject();
        Assert.Equal("processor", saved["ModelDevice"]!.GetValue<string>());

        // An older copy resets the field it reads; the 2.0 choice stays.
        saved["ModelDevice"] = "automatic";
        File.WriteAllText(store.SettingsPath, saved.ToJsonString());
        Assert.Equal(ModelDevices.Adapter("Contoso Graphics"), store.Load().Settings.ModelDevice);
    }

    private PortableSettingsStore Write(string json)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "settings.json"), json);
        return new PortableSettingsStore(directory);
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
