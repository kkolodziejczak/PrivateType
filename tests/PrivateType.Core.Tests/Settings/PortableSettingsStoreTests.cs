using Xunit;
using PrivateType.Core.Settings;

namespace PrivateType.Core.Tests.Settings;

public sealed class PortableSettingsStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"private-type-settings-store-tests-{Guid.NewGuid():N}");

    [Fact]
    public void Retains_the_selected_microphone_id_without_enumerating_or_replacing_it()
    {
        var store = new PortableSettingsStore(directory);
        var settings = new PortableSettings("wavein:retained-device-id") { DictationKey = 0x45 };

        store.Save(settings);

        var loaded = store.Load().Settings;
        Assert.Equal(settings.MicrophoneId, loaded.MicrophoneId);
        Assert.Equal(0x45, loaded.DictationKey);
    }

    [Fact]
    public void Retains_a_scale_independent_panel_position()
    {
        var store = new PortableSettingsStore(directory);
        var settings = PortableSettings.Default with { PanelDisplayDeviceName = "\\\\.\\DISPLAY2", PanelLeftFraction = 0.42, PanelTopFraction = 0.31, StartWithWindows = true, ModelIdleTimeoutMinutes = 15 };

        store.Save(settings);

        var loaded = store.Load().Settings;
        Assert.Equal(0.42, loaded.PanelLeftFraction);
        Assert.Equal(0.31, loaded.PanelTopFraction);
        Assert.Equal("\\\\.\\DISPLAY2", loaded.PanelDisplayDeviceName);
        Assert.True(loaded.StartWithWindows);
        Assert.Equal(15, loaded.ModelIdleTimeoutMinutes);
    }

    [Fact]
    public void Keeps_unloading_the_model_after_each_dictation()
    {
        var store = new PortableSettingsStore(directory);

        store.Save(PortableSettings.Default with { ModelIdleTimeoutMinutes = ModelIdleTimeouts.EachDictation });

        var loaded = store.Load();
        Assert.Null(loaded.Warning);
        Assert.Equal(0, loaded.Settings.ModelIdleTimeoutMinutes);
    }

    [Fact]
    public void An_unparseable_file_restores_safe_defaults_with_a_warning()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "settings.json"), "{ not json");

        var loaded = new PortableSettingsStore(directory).Load();

        Assert.True(loaded.Unreadable);
        Assert.Equal(PortableSettings.Default, loaded.Settings);
        Assert.Equal("Saved settings could not be read; safe defaults were restored.", loaded.Warning);
    }

    [Fact]
    public void A_file_holding_only_null_restores_safe_defaults_with_a_warning()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "settings.json"), "null");

        var loaded = new PortableSettingsStore(directory).Load();

        Assert.True(loaded.Unreadable);
        Assert.Equal(PortableSettings.Default, loaded.Settings);
        Assert.Equal("Saved settings were ignored: Settings file is empty.", loaded.Warning);
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
