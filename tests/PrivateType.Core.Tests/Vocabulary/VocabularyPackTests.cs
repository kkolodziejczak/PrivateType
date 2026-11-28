using System.Text;
using Xunit;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;

namespace PrivateType.Core.Tests.Vocabulary;

public sealed class VocabularyPackTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"vocabulary-pack-tests-{Guid.NewGuid():N}");

    [Fact]
    public void Parses_a_string_array_with_or_without_a_byte_order_mark()
    {
        var json = """["MVVM", " dependency injection ", "Zólw"]""";

        var plain = VocabularyPackCodec.Parse(Encoding.UTF8.GetBytes(json));
        var withBom = VocabularyPackCodec.Parse([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(json)]);

        Assert.Equal(["MVVM", "dependency injection", "Zólw"], plain);
        Assert.Equal(plain, withBom);
    }

    [Theory]
    [InlineData("""{"phrases": ["a"]}""")]
    [InlineData("""[{"phrase": "MVVM", "weight": "strong"}]""")]
    [InlineData("""["ok", 5]""")]
    [InlineData("""["ok", null]""")]
    [InlineData("""[["nested"]]""")]
    [InlineData("""["unterminated""")]
    [InlineData("""["a", ]""")]
    [InlineData("""["a"] // comment""")]
    [InlineData("""["", "b"]""")]
    [InlineData("""["two\nlines"]""")]
    [InlineData("""["Same", " Same "]""")]
    public void Rejects_anything_but_valid_unique_phrase_strings(string json)
    {
        Assert.Throws<VocabularyPackFormatException>(() => VocabularyPackCodec.Parse(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void Errors_never_quote_file_content()
    {
        var secret = "confidential-codename";
        var exception = Assert.Throws<VocabularyPackFormatException>(() =>
            VocabularyPackCodec.Parse(Encoding.UTF8.GetBytes($$"""["{{secret}}", "{{secret}}"]""")));

        Assert.DoesNotContain(secret, exception.Message);
    }

    [Fact]
    public void Rejects_invalid_utf8_and_oversized_files()
    {
        Assert.Throws<VocabularyPackFormatException>(() => VocabularyPackCodec.Parse([(byte)'[', (byte)'"', 0xC3, 0x28, (byte)'"', (byte)']']));

        // A valid pack padded with JSON whitespace: 512 KB is accepted, one byte more is refused for its size.
        static byte[] PaddedTo(int length) => Encoding.UTF8.GetBytes("[\"MVVM\"]".PadRight(length));
        Assert.Equal(["MVVM"], VocabularyPackCodec.Parse(PaddedTo(512 * 1024)));
        var tooBig = Assert.Throws<VocabularyPackFormatException>(() => VocabularyPackCodec.Parse(PaddedTo((512 * 1024) + 1)));
        Assert.Equal("Vocabulary pack files can be at most 512 KB.", tooBig.Message);

        static byte[] PackOf(int count) => Encoding.UTF8.GetBytes("[" + string.Join(",", Enumerable.Range(0, count).Select(index => $"\"p{index}\"")) + "]");
        Assert.Equal(VocabularyRules.MaximumStoredPhrases, VocabularyPackCodec.Parse(PackOf(VocabularyRules.MaximumStoredPhrases)).Count);
        Assert.Throws<VocabularyPackFormatException>(() => VocabularyPackCodec.Parse(PackOf(VocabularyRules.MaximumStoredPhrases + 1)));
    }

    // Three UTF-8 bytes per character is the most a phrase can take, so this is the largest pack an export writes.
    [Fact]
    public void Reads_back_the_largest_pack_it_can_write()
    {
        var phrases = Enumerable.Range(0, VocabularyRules.MaximumStoredPhrases)
            .Select(index => string.Concat(Enumerable.Range(0, VocabularyRules.MaximumPhraseLength).Select(position => (char)(0x4E00 + (index * 7 + position) % 20000))))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(VocabularyRules.MaximumStoredPhrases, phrases.Length);

        var bytes = Encoding.UTF8.GetBytes(VocabularyPackCodec.Serialize(phrases));

        Assert.Equal(phrases.Order(StringComparer.Ordinal), VocabularyPackCodec.Parse(bytes));
    }

    [Fact]
    public void Serializes_a_canonical_sorted_indented_array_that_parses_back()
    {
        var json = VocabularyPackCodec.Serialize(["zeta", "Alpha", "Żółw"]);

        Assert.Equal("[\n  \"Alpha\",\n  \"zeta\",\n  \"Żółw\"\n]\n", json);
        Assert.Equal(["Alpha", "zeta", "Żółw"], VocabularyPackCodec.Parse(Encoding.UTF8.GetBytes(json)));
    }

    [Fact]
    public void Writes_atomically_and_leaves_an_existing_file_on_failure()
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "pack.privatetype-vocabulary.json");
        File.WriteAllText(path, "old");

        VocabularyPackCodec.WriteAtomic(path, ["New"]);
        Assert.Equal(["New"], VocabularyPackCodec.Read(path));

        Assert.Throws<ArgumentException>(() => VocabularyPackCodec.WriteAtomic(path, ["two\nlines"]));
        Assert.Equal(["New"], VocabularyPackCodec.Read(path));
        Assert.Single(Directory.GetFiles(directory));

        // The replacement itself fails: another program has the file open and does not allow it to be replaced.
        var before = File.ReadAllBytes(path);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<UnauthorizedAccessException>(() => VocabularyPackCodec.WriteAtomic(path, ["Newer"]));
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal([path], Directory.GetFiles(directory));
    }

    [Fact]
    public void Enforces_stored_totals_pack_names_and_in_pack_duplicates()
    {
        // Disabled packs count too: the limit is on what is stored, not on what one dictation uses.
        var packs = Enumerable.Range(0, 5)
            .Select(index => new VocabularyPack($"Pack {index}", false, Enumerable.Range(0, 200).Select(phrase => $"p{index}-{phrase}").ToArray()))
            .ToArray();
        Assert.Null(VocabularyRules.Validate([], packs));
        Assert.Equal("PrivateType can store at most 1,000 phrases across your vocabulary and packs.", VocabularyRules.Validate([new("one more")], packs));

        Assert.NotNull(VocabularyRules.Validate([], [new("Same", true, ["a"]), new("Same", true, ["b"])]));
        Assert.NotNull(VocabularyRules.Validate([], [new("  ", true, ["a"])]));
        Assert.NotNull(VocabularyRules.Validate([], [new("Dup", true, ["a", "a"])]));
        Assert.Null(VocabularyRules.Validate([], Enumerable.Range(0, 50).Select(index => new VocabularyPack($"P{index}", false, ["a"])).ToArray()));
        Assert.NotNull(VocabularyRules.Validate([], Enumerable.Range(0, 51).Select(index => new VocabularyPack($"P{index}", false, ["a"])).ToArray()));
    }

    [Fact]
    public void Round_trips_packs_and_loads_legacy_settings_without_packs()
    {
        var store = new PortableSettingsStore(directory);
        var settings = PortableSettings.Default with { VocabularyPacks = [new("Dev", false, ["Kubernetes", "Nginx"])] };
        store.Save(settings);

        var loaded = store.Load();
        Assert.Null(loaded.Warning);
        var pack = Assert.Single(loaded.Settings.VocabularyPacks);
        Assert.Equal(("Dev", false), (pack.Name, pack.IsEnabled));
        Assert.Equal(["Kubernetes", "Nginx"], pack.Phrases);

        File.WriteAllText(store.SettingsPath, """{ "MicrophoneId": "default", "Shortcuts": [{ "Language": 0, "VirtualKey": 82 }] }""");
        Assert.Empty(store.Load().Settings.VocabularyPacks);
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
