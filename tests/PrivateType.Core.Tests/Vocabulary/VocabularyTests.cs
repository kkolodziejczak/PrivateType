using Xunit;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;

namespace PrivateType.Core.Tests.Vocabulary;

public sealed class VocabularyTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"vocabulary-tests-{Guid.NewGuid():N}");

    [Fact]
    public void Normalizes_to_nfc_and_trims_but_keeps_case_and_inner_spacing()
    {
        var decomposed = " Zólw  API ";

        Assert.Equal("Zólw  API", VocabularyRules.Normalize(decomposed));
        Assert.Equal("MVVM", VocabularyRules.Normalize("  MVVM\t"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("two\nlines")]
    [InlineData("tab\u0007bell")]
    public void Rejects_blank_and_control_character_phrases(string phrase)
    {
        Assert.NotNull(VocabularyRules.Validate([new VocabularyEntry(phrase)]));
    }

    [Fact]
    public void Enforces_the_phrase_length_and_stored_count_limits_without_quoting_phrases()
    {
        var secret = new string('s', 121);
        var tooLong = VocabularyRules.Validate([new VocabularyEntry(secret)]);
        Assert.NotNull(tooLong);
        Assert.DoesNotContain(secret, tooLong);
        Assert.Null(VocabularyRules.Validate([new VocabularyEntry(new string('s', 120))]));

        var full = Enumerable.Range(0, VocabularyRules.MaximumStoredPhrases).Select(index => new VocabularyEntry($"term {index}")).ToList();
        Assert.Null(VocabularyRules.Validate(full));
        Assert.NotNull(VocabularyRules.Validate([.. full, new VocabularyEntry("one more")]));
    }

    [Fact]
    public void Rejects_exact_duplicates_but_allows_case_variants()
    {
        Assert.Equal("The same phrase appears twice in your vocabulary.", VocabularyRules.Validate([new("MVVM"), new(" MVVM ")]));
        Assert.Null(VocabularyRules.Validate([new("MVVM"), new("mvvm")]));
    }

    [Fact]
    public void Round_trips_vocabulary_and_defaults_to_empty()
    {
        Assert.Empty(PortableSettings.Default.Vocabulary);

        var store = new PortableSettingsStore(directory);
        var settings = PortableSettings.Default with { Vocabulary = [new("PrivateType"), new("Żółw")] };
        store.Save(settings);

        var loaded = store.Load();
        Assert.Null(loaded.Warning);
        Assert.Equal(settings.Vocabulary, loaded.Settings.Vocabulary);
    }

    [Fact]
    public void Legacy_settings_load_with_an_empty_vocabulary()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "settings.json"), """{ "MicrophoneId": "default", "Shortcuts": [{ "Language": 0, "VirtualKey": 82 }] }""");

        var result = new PortableSettingsStore(directory).Load();

        Assert.Null(result.Warning);
        Assert.Empty(result.Settings.Vocabulary);
    }

    [Fact]
    public void Drops_only_invalid_entries_when_repairing_a_damaged_file()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "settings.json"), """
            { "SchemaVersion": 3, "MicrophoneId": "default", "DictationKey": 82,
              "Phrases": [{ "Phrase": "Keep" }, { "Phrase": "" }, { "Phrase": "Keep" }, { "Phrase": "Other" }] }
            """);

        var result = new PortableSettingsStore(directory).Load();

        Assert.Equal([new VocabularyEntry("Keep"), new VocabularyEntry("Other")], result.Settings.Vocabulary);
        Assert.Equal("Some saved settings were invalid and have been reset: vocabulary.", result.Warning);
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
