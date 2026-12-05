using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;

namespace PrivateType.Core.Tests.Settings;

public sealed class SettingsRepairTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"settings-repair-tests-{Guid.NewGuid():N}");

    [Fact]
    public void Resets_only_the_invalid_setting_and_keeps_the_rest()
    {
        var result = Load("""
            {
              "SchemaVersion": 3,
              "MicrophoneId": "wasapi:test-endpoint",
              "DictationKey": 69,
              "StartWithWindows": true,
              "ModelIdleTimeoutMinutes": 7,
              "ReadySound": "chime",
              "ReadySoundVolume": 40
            }
            """);

        Assert.Equal("wasapi:test-endpoint", result.Settings.MicrophoneId);
        Assert.Equal(69, result.Settings.DictationKey);
        Assert.True(result.Settings.StartWithWindows);
        Assert.Equal(ModelIdleTimeouts.EachDictation, result.Settings.ModelIdleTimeoutMinutes);
        Assert.Equal("chime", result.Settings.ReadySound);
        Assert.Equal(40, result.Settings.ReadySoundVolume);
        Assert.Equal("Some saved settings were invalid and have been reset: model idle timeout.", result.Warning);
    }

    // Before this setting existed the bubble was always on screen, so a saved file without it keeps that.
    // New settings show the bubble only while dictating, and nobody has seen the walkthrough yet.
    [Fact]
    public void Settings_saved_before_the_bubble_choice_keep_the_bubble_on_screen()
    {
        var result = Load("""{ "SchemaVersion": 3, "MicrophoneId": "default", "DictationKey": 82 }""");

        Assert.Null(result.Warning);
        Assert.Equal(BubbleVisibilities.Always, result.Settings.ShowBubble);
        Assert.False(result.Settings.SeenGettingStarted);
        Assert.Equal(BubbleVisibilities.WhileDictating, PortableSettings.Default.ShowBubble);
        Assert.False(PortableSettings.Default.SeenGettingStarted);
    }

    [Fact]
    public void Uses_the_default_dictation_key_when_it_is_missing()
    {
        var result = Load("""
            {
              "SchemaVersion": 3,
              "MicrophoneId": "wasapi:test-endpoint",
              "ModelIdleTimeoutMinutes": 15
            }
            """);

        Assert.Null(result.Warning);
        Assert.Equal(DictationKeys.Default, result.Settings.DictationKey);
        Assert.Equal("wasapi:test-endpoint", result.Settings.MicrophoneId);
        Assert.Equal(15, result.Settings.ModelIdleTimeoutMinutes);
    }

    [Fact]
    public void Lists_every_reset_setting_and_leaves_a_valid_result()
    {
        var settings = PortableSettings.Default with
        {
            MicrophoneId = " ",
            PanelLeftFraction = 3,
            PanelTopFraction = 0.5,
            PanelDisplayDeviceName = "display",
            ReadySound = "custom",
            ReadySoundVolume = 150
        };

        var (repaired, resetNames) = PortableSettingsValidator.Repair(settings);

        Assert.Equal(["microphone", "bubble position", "ready sound", "ready sound volume"], resetNames);
        Assert.Null(PortableSettingsValidator.Validate(repaired));
        Assert.Null(repaired.PanelDisplayDeviceName);
        Assert.Equal("ping", repaired.ReadySound);
    }

    [Fact]
    public void Defaults_to_hold_and_pasting_and_resets_unknown_modes()
    {
        Assert.Equal("hold", PortableSettings.Default.ShortcutMode);
        Assert.Equal("paste", PortableSettings.Default.InsertionMode);

        var result = Load("""{ "SchemaVersion": 3, "MicrophoneId": "default", "DictationKey": 82, "ShortcutMode": "tap", "InsertionMode": "type" }""");

        Assert.Equal("hold", result.Settings.ShortcutMode);
        Assert.Equal("type", result.Settings.InsertionMode);
        Assert.Equal("Some saved settings were invalid and have been reset: shortcut behavior.", result.Warning);
    }

    [Fact]
    public void Round_trips_toggle_and_paste_modes()
    {
        var store = new PortableSettingsStore(directory);
        store.Save(PortableSettings.Default with { ShortcutMode = "toggle", InsertionMode = "paste" });

        var result = store.Load();

        Assert.Null(result.Warning);
        Assert.Equal("toggle", result.Settings.ShortcutMode);
        Assert.Equal("paste", result.Settings.InsertionMode);
    }

    [Fact]
    public void Keeps_history_until_exit_and_clipboard_history_off_by_default_and_resets_unknown_retention()
    {
        Assert.Equal(DictationHistoryRetentions.UntilExit, PortableSettings.Default.DictationHistory);
        Assert.False(PortableSettings.Default.IncludeInClipboardHistory);

        var result = Load("""{ "SchemaVersion": 3, "MicrophoneId": "default", "DictationKey": 82, "DictationHistory": "forever", "IncludeInClipboardHistory": true }""");

        Assert.Equal(DictationHistoryRetentions.UntilExit, result.Settings.DictationHistory);
        Assert.True(result.Settings.IncludeInClipboardHistory);
        Assert.Equal("Some saved settings were invalid and have been reset: dictation history.", result.Warning);
    }

    [Fact]
    public void Round_trips_history_choices()
    {
        var store = new PortableSettingsStore(directory);
        store.Save(PortableSettings.Default with { DictationHistory = DictationHistoryRetentions.OneHour, IncludeInClipboardHistory = true });

        var result = store.Load();

        Assert.Null(result.Warning);
        Assert.Equal(DictationHistoryRetentions.OneHour, result.Settings.DictationHistory);
        Assert.True(result.Settings.IncludeInClipboardHistory);
    }

    [Fact]
    public void Leaves_valid_settings_unchanged_without_a_warning()
    {
        var store = new PortableSettingsStore(directory);
        var settings = PortableSettings.Default with { ReadySound = "bell", ModelIdleTimeoutMinutes = 30 };
        store.Save(settings);

        var result = store.Load();

        Assert.Null(result.Warning);
        Assert.Equal("bell", result.Settings.ReadySound);
        Assert.Equal(30, result.Settings.ModelIdleTimeoutMinutes);
    }

    // Every setting holds a valid value other than its default, so a reset group is visible.
    private const string ValidFile = """
        {
          "SchemaVersion": 3,
          "MicrophoneId": "wasapi:kept",
          "DictationKey": 69,
          "PanelLeftFraction": 0.25,
          "PanelTopFraction": 0.75,
          "PanelDisplayDeviceName": "display",
          "StartWithWindows": true,
          "ModelIdleTimeoutMinutes": 15,
          "ReadySound": "chime",
          "ReadySoundVolume": 40,
          "SpokenCueVoice": "male",
          "ShortcutMode": "toggle",
          "InsertionMode": "type",
          "Phrases": [{ "Phrase": "Kubernetes" }],
          "PhrasePacks": [{ "Name": "Work", "IsEnabled": true, "Phrases": ["GitHub"] }],
          "Corrections": [{ "Heard": "free the", "Phrase": "3D" }],
          "Device": "processor",
          "DictationHistory": "1h"
        }
        """;

    [Theory]
    [InlineData("""{ "MicrophoneId": " " }""", """{ "MicrophoneId": "default" }""", "microphone")]
    [InlineData("""{ "DictationKey": 47 }""", """{ "DictationKey": 69 }""", "dictation shortcut")]
    [InlineData("""{ "DictationKey": 255 }""", """{ "DictationKey": 69 }""", "dictation shortcut")]
    [InlineData("""{ "PanelLeftFraction": -0.001 }""", """{ "PanelLeftFraction": null, "PanelTopFraction": null, "PanelDisplayDeviceName": null }""", "bubble position")]
    [InlineData("""{ "PanelLeftFraction": 1.001 }""", """{ "PanelLeftFraction": null, "PanelTopFraction": null, "PanelDisplayDeviceName": null }""", "bubble position")]
    [InlineData("""{ "PanelTopFraction": -0.001 }""", """{ "PanelLeftFraction": null, "PanelTopFraction": null, "PanelDisplayDeviceName": null }""", "bubble position")]
    [InlineData("""{ "PanelTopFraction": 1.001 }""", """{ "PanelLeftFraction": null, "PanelTopFraction": null, "PanelDisplayDeviceName": null }""", "bubble position")]
    [InlineData("""{ "ModelIdleTimeoutMinutes": 7 }""", """{ "ModelIdleTimeoutMinutes": 0 }""", "model idle timeout")]
    [InlineData("""{ "ReadySound": "gong" }""", """{ "ReadySound": "ping" }""", "ready sound")]
    [InlineData("""{ "ReadySound": "custom" }""", """{ "ReadySound": "ping" }""", "ready sound")]
    [InlineData("""{ "ShortcutMode": "tap" }""", """{ "ShortcutMode": "hold" }""", "shortcut behavior")]
    [InlineData("""{ "InsertionMode": "typewriter" }""", """{ "InsertionMode": "paste" }""", "text insertion")]
    [InlineData("""{ "Phrases": null }""", """{ "Phrases": [] }""", "vocabulary")]
    [InlineData("""{ "PhrasePacks": null }""", """{ "PhrasePacks": [] }""", "vocabulary")]
    [InlineData("""{ "Corrections": [{ "Heard": "free the", "Phrase": "3D" }, { "Heard": "Free, the!", "Phrase": "3-D" }] }""", """{ "Corrections": [{ "Heard": "free the", "Phrase": "3D" }] }""", "vocabulary corrections")]
    [InlineData("""{ "DictationHistory": "forever" }""", """{ "DictationHistory": "until-exit" }""", "dictation history")]
    [InlineData("""{ "Device": "gpu:" }""", """{ "Device": "automatic" }""", "model device")]
    [InlineData("""{ "SpokenCueVoice": "whisper" }""", """{ "SpokenCueVoice": "female" }""", "spoken cue voice")]
    [InlineData("""{ "ReadySoundVolume": -1 }""", """{ "ReadySoundVolume": 80 }""", "ready sound volume")]
    [InlineData("""{ "ReadySoundVolume": 101 }""", """{ "ReadySoundVolume": 80 }""", "ready sound volume")]
    [InlineData("""{ "ShowBubble": "sometimes" }""", """{ "ShowBubble": "always" }""", "bubble")]
    public void One_invalid_setting_resets_only_its_group_to_the_default(string invalid, string defaults, string group)
    {
        var expected = Load(With(ValidFile, defaults));
        Assert.Null(expected.Warning);

        var result = Load(With(ValidFile, invalid));

        Assert.Equal($"Some saved settings were invalid and have been reset: {group}.", result.Warning);
        Assert.Equal(JsonSerializer.Serialize(expected.Settings), JsonSerializer.Serialize(result.Settings));
    }

    [Theory]
    [InlineData("""{ "DictationKey": 48 }""")]
    [InlineData("""{ "DictationKey": 254 }""")]
    [InlineData("""{ "PanelLeftFraction": 0, "PanelTopFraction": 0 }""")]
    [InlineData("""{ "PanelLeftFraction": 1, "PanelTopFraction": 1 }""")]
    [InlineData("""{ "ReadySoundVolume": 0 }""")]
    [InlineData("""{ "ReadySoundVolume": 100 }""")]
    [InlineData("""{ "ReadySound": "custom", "CustomReadySoundPath": "C:\\sounds\\ready.wav" }""")]
    public void Values_at_the_edge_of_their_range_are_kept(string edge)
    {
        var result = Load(With(ValidFile, edge));

        Assert.Null(result.Warning);
        var saved = JsonNode.Parse(edge)!.AsObject();
        var loaded = JsonSerializer.SerializeToNode(result.Settings)!.AsObject();
        Assert.All(saved, property => Assert.Equal(property.Value!.ToJsonString(), loaded[property.Key]!.ToJsonString()));
    }

    [Theory]
    [InlineData("""{ "MicrophoneId": " " }""", "Choose a microphone before saving settings.")]
    [InlineData("""{ "DictationKey": 47 }""", "The dictation shortcut must use a letter, number, or function key with Ctrl+Shift.")]
    [InlineData("""{ "PanelTopFraction": 2 }""", "The saved panel position is outside the screen.")]
    [InlineData("""{ "ModelIdleTimeoutMinutes": 7 }""", "Choose a supported model idle timeout.")]
    [InlineData("""{ "ReadySound": "gong" }""", "Choose a supported ready sound.")]
    [InlineData("""{ "ReadySound": "custom" }""", "Choose a custom ready sound file.")]
    [InlineData("""{ "ShortcutMode": "tap" }""", "Choose how the shortcut starts and stops dictation.")]
    [InlineData("""{ "InsertionMode": "typewriter" }""", "Choose how dictated text is inserted.")]
    [InlineData("""{ "Phrases": null }""", "Vocabulary is missing.")]
    [InlineData("""{ "DictationHistory": "forever" }""", "Choose how long recent dictations are kept.")]
    [InlineData("""{ "Device": "gpu:" }""", "Choose where the speech model runs.")]
    [InlineData("""{ "SpokenCueVoice": "whisper" }""", "Choose a supported spoken cue voice.")]
    [InlineData("""{ "ReadySoundVolume": 101 }""", "Choose a ready sound volume between 0 and 100%.")]
    public void Saving_an_invalid_setting_is_refused_with_what_to_fix(string invalid, string message)
    {
        var settings = JsonNode.Parse(With(ValidFile, invalid))!.Deserialize<PortableSettings>()!;

        Assert.Equal(message, PortableSettingsValidator.Validate(settings));
    }

    [Theory]
    [InlineData("automatic", null)]
    [InlineData("processor", null)]
    [InlineData("gpu:Contoso Graphics", "Contoso Graphics")]
    public void A_device_choice_names_an_adapter_only_for_a_graphics_adapter(string device, string? adapter)
    {
        Assert.Equal(adapter, ModelDevices.AdapterName(device));
    }

    [Theory]
    [InlineData("Contoso Graphics", true)]
    [InlineData("", false)]
    [InlineData("Contoso\u0001Graphics", false)]
    public void An_adapter_needs_a_printable_name(string name, bool supported)
    {
        Assert.Equal(supported, ModelDevices.IsSupported(ModelDevices.Adapter(name)));
    }

    [Fact]
    public void An_adapter_name_can_be_at_most_128_characters()
    {
        Assert.True(ModelDevices.IsSupported(ModelDevices.Adapter(new string('a', 128))));
        Assert.False(ModelDevices.IsSupported(ModelDevices.Adapter(new string('a', 129))));
    }

    private static string With(string file, string overrides)
    {
        var settings = JsonNode.Parse(file)!.AsObject();
        foreach (var (name, value) in JsonNode.Parse(overrides)!.AsObject())
            settings[name] = value?.DeepClone();
        return settings.ToJsonString();
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }

    private SettingsLoadResult Load(string json)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "settings.json"), json);
        return new PortableSettingsStore(directory).Load();
    }
}
