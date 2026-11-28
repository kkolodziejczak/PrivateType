using System.Text;

namespace PrivateType.Core.Vocabulary;

// A desired spelling of a word or phrase. It applies in every language the model hears.
public sealed record VocabularyEntry(string Phrase);

// A named, locally installed phrase collection.
public sealed record VocabularyPack(string Name, bool IsEnabled, IReadOnlyList<string> Phrases);

public static class VocabularyRules
{
    public const int MaximumPhraseLength = 120;
    // Stored across personal vocabulary and every installed pack, enabled or not.
    public const int MaximumStoredPhrases = 1000;
    public const int MaximumPacks = 50;
    public const int MaximumPackNameLength = 80;

    public static string Normalize(string phrase) => phrase.Normalize(NormalizationForm.FormC).Trim();

    // Returns a content-free error for one normalized phrase, or null when it is valid.
    public static string? ValidatePhrase(string phrase)
    {
        if (phrase.Length == 0)
            return "Vocabulary phrases cannot be empty.";
        if (phrase.Any(char.IsControl))
            return "Vocabulary phrases must be on one line without control characters.";
        if (phrase.Length > MaximumPhraseLength)
            return $"Vocabulary phrases can be at most {MaximumPhraseLength} characters long.";
        return null;
    }

    // Messages never include phrase text, because vocabulary is private settings data.
    public static string? Validate(IReadOnlyList<VocabularyEntry> entries, IReadOnlyList<VocabularyPack>? packs = null)
    {
        packs ??= [];
        if (ValidateUniquePhrases(entries.Select(entry => entry?.Phrase), "The same phrase appears twice in your vocabulary.") is { } entryError)
            return entryError;

        if (packs.Count > MaximumPacks)
            return $"PrivateType can keep at most {MaximumPacks} vocabulary packs.";

        if (ValidatePacks(packs) is { } packError)
            return packError;

        return ValidateStoredTotal(entries, packs);
    }

    private static string? ValidateUniquePhrases(IEnumerable<string?> phrases, string duplicateError)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in phrases)
        {
            var phrase = Normalize(raw ?? string.Empty);
            if (ValidatePhrase(phrase) is { } error)
                return error;
            if (!seen.Add(phrase))
                return duplicateError;
        }

        return null;
    }

    private static string? ValidatePacks(IReadOnlyList<VocabularyPack> packs)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pack in packs)
        {
            if (ValidatePackName(pack?.Name, names) is { } nameError)
                return nameError;
            if (ValidateUniquePhrases(pack!.Phrases ?? [], "A vocabulary pack contains the same phrase twice.") is { } phraseError)
                return phraseError;
        }

        return null;
    }

    // Adds the trimmed name to the names already seen.
    private static string? ValidatePackName(string? raw, HashSet<string> names)
    {
        var name = (raw ?? string.Empty).Trim();
        if (name.Length == 0)
            return "Every vocabulary pack needs a name.";
        if (name.Length > MaximumPackNameLength || name.Any(char.IsControl))
            return $"Pack names must be one line of at most {MaximumPackNameLength} characters.";
        if (!names.Add(name))
            return "Two vocabulary packs have the same name.";
        return null;
    }

    private static string? ValidateStoredTotal(IReadOnlyList<VocabularyEntry> entries, IReadOnlyList<VocabularyPack> packs) =>
        entries.Count + packs.Sum(pack => pack.Phrases?.Count ?? 0) > MaximumStoredPhrases
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"PrivateType can store at most {MaximumStoredPhrases:N0} phrases across your vocabulary and packs.")
            : null;

    // Keeps individually valid entries and packs within the limits; used only to repair a damaged file.
    public static IReadOnlyList<VocabularyEntry> KeepValid(IReadOnlyList<VocabularyEntry>? entries)
    {
        var kept = new List<VocabularyEntry>();
        foreach (var entry in entries ?? [])
        {
            if (entry is null)
                continue;
            var candidate = new VocabularyEntry(Normalize(entry.Phrase ?? string.Empty));
            if (Validate([.. kept, candidate]) is null)
                kept.Add(candidate);
        }

        return kept;
    }

    public static IReadOnlyList<VocabularyPack> KeepValidPacks(IReadOnlyList<VocabularyEntry> personal, IReadOnlyList<VocabularyPack>? packs)
    {
        var kept = new List<VocabularyPack>();
        foreach (var pack in packs ?? [])
        {
            if (pack is null)
                continue;
            var candidate = Normalized(pack);
            if (Validate(personal, [.. kept, candidate]) is null)
                kept.Add(candidate);
        }

        return kept;
    }

    private static VocabularyPack Normalized(VocabularyPack pack) =>
        pack with { Name = (pack.Name ?? string.Empty).Trim(), Phrases = (pack.Phrases ?? []).Select(phrase => Normalize(phrase ?? string.Empty)).ToArray() };
}
