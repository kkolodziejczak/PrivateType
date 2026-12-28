using Xunit;
using PrivateType.Core.Settings;

namespace PrivateType.Core.Tests.Settings;

public sealed class SettingsInUseTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"private-type-settings-in-use-tests-{Guid.NewGuid():N}");
    private readonly PortableSettingsStore store;
    private readonly List<Exception> reported = [];

    public SettingsInUseTests() => store = new PortableSettingsStore(directory);

    // A sync tool or a virus scanner holds the file as Settings closes; what was typed there must not be lost.
    [Fact]
    public async Task Settings_saved_while_the_file_is_held_are_used_at_once_and_written_when_it_is_free()
    {
        store.Save(PortableSettings.Default);
        var freed = new TaskCompletionSource();
        var settings = InUse(_ => freed.Task);

        using (Hold())
        {
            settings.Save(PortableSettings.Default with { Vocabulary = [new("Kubernetes")] });
            Assert.Equal("Kubernetes", Assert.Single(settings.Current.Vocabulary).Phrase);
        }
        Assert.Empty(store.Load().Settings.Vocabulary);
        freed.SetResult();

        await Until(() => store.Load().Settings.Vocabulary.Count == 1);
        Assert.Empty(reported);
    }

    [Fact]
    public async Task A_later_save_is_never_undone_by_the_one_that_was_waiting()
    {
        store.Save(PortableSettings.Default);
        var freed = new TaskCompletionSource();
        var waits = 0;
        var settings = InUse(_ => { waits++; return freed.Task; });
        using (Hold())
            settings.Save(PortableSettings.Default with { ReadySoundVolume = 10 });

        settings.Save(PortableSettings.Default with { ReadySoundVolume = 20 });
        freed.SetResult();
        await Task.Delay(50);

        Assert.Equal(20, store.Load().Settings.ReadySoundVolume);
        Assert.Equal(1, waits);
    }

    [Fact]
    public void A_file_that_stays_held_is_reported_once_and_the_settings_stay_in_use()
    {
        store.Save(PortableSettings.Default);
        var settings = InUse(_ => Task.CompletedTask);

        using (Hold())
            settings.Save(PortableSettings.Default with { ReadySoundVolume = 10 });

        Assert.Single(reported);
        Assert.Equal(10, settings.Current.ReadySoundVolume);

        settings.SaveBeforeClosing();

        Assert.Equal(10, store.Load().Settings.ReadySoundVolume);
    }

    [Fact]
    public async Task Closing_waits_a_moment_for_a_held_file()
    {
        store.Save(PortableSettings.Default);
        var settings = InUse(_ => new TaskCompletionSource().Task);
        var held = Hold();
        settings.Save(PortableSettings.Default with { ReadySoundVolume = 10 });

        var closing = Task.Run(settings.SaveBeforeClosing);
        await Task.Delay(100);
        held.Dispose();
        await closing;

        Assert.Equal(10, store.Load().Settings.ReadySoundVolume);
    }

    // The old file is kept once, however often the save is tried.
    [Fact]
    public void Retrying_over_a_file_that_was_reset_keeps_one_copy_of_it()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(store.SettingsPath, "not json");
        store.Load();
        var settings = InUse(_ => Task.CompletedTask);
        var stamps = new HashSet<string>();

        using (new FileStream(store.SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            settings.Save(PortableSettings.Default);
            stamps.UnionWith(Directory.GetFiles(directory, "settings.before-reset-*.json"));
            // Copies are named by the second.
            Thread.Sleep(1100);
            settings.Save(PortableSettings.Default);
            stamps.UnionWith(Directory.GetFiles(directory, "settings.before-reset-*.json"));
        }

        Assert.Single(stamps);
    }

    [Fact]
    public void Closing_with_everything_saved_writes_nothing()
    {
        var settings = InUse(_ => Task.CompletedTask);
        settings.Use(PortableSettings.Default with { ReadySoundVolume = 10 });

        settings.SaveBeforeClosing();

        Assert.False(File.Exists(store.SettingsPath));
    }

    // Teach says itself that saving failed and keeps its window open, so nothing may change behind it.
    [Fact]
    public void Saving_now_or_not_at_all_changes_nothing_when_the_file_is_held()
    {
        store.Save(PortableSettings.Default);
        var settings = InUse(_ => Task.CompletedTask);

        using (Hold())
            Assert.NotNull(Record.Exception(() => settings.SaveNow(PortableSettings.Default with { ReadySoundVolume = 10 })));

        Assert.Equal(PortableSettings.Default.ReadySoundVolume, settings.Current.ReadySoundVolume);
        settings.SaveBeforeClosing();
        Assert.Equal(PortableSettings.Default.ReadySoundVolume, store.Load().Settings.ReadySoundVolume);
    }

    [Fact]
    public void Invalid_settings_are_refused_and_never_used()
    {
        var settings = InUse(_ => Task.CompletedTask);

        Assert.Throws<ArgumentException>(() => settings.Save(PortableSettings.Default with { ReadySoundVolume = 900 }));

        Assert.Equal(PortableSettings.Default.ReadySoundVolume, settings.Current.ReadySoundVolume);
    }

    private SettingsInUse InUse(Func<TimeSpan, Task> wait)
    {
        var settings = new SettingsInUse(store, wait);
        settings.NotSaved += reported.Add;
        return settings;
    }

    private FileStream Hold() => new(store.SettingsPath, FileMode.Open, FileAccess.Read, FileShare.None);

    private static async Task Until(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100 && !condition(); attempt++)
            await Task.Delay(20);
        Assert.True(condition());
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
