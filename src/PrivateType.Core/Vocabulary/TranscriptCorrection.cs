namespace PrivateType.Core.Vocabulary;

// A taught rewrite: when a dictation contains Heard, write Phrase instead. Heard is what the
// model produced, which the user chose to keep through Teach or Settings.
public sealed record VocabularyCorrection(string Heard, string Phrase);

public static class VocabularyCorrectionRules
{
    public const int MaximumCorrections = 500;

    // Case and punctuation do not matter when matching, so they do not make wordings distinct.
    public static string Key(string heard) => string.Join(' ', MatchText.Tokens(VocabularyRules.Normalize(heard)).Select(token => token.Key));

    // Messages never include the wording, because corrections are private settings data.
    public static string? Validate(IReadOnlyList<VocabularyCorrection>? corrections)
    {
        if (corrections is null)
            return "Vocabulary corrections are missing.";
        if (corrections.Count > MaximumCorrections)
            return $"PrivateType can keep at most {MaximumCorrections} corrections.";

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var correction in corrections)
        {
            if (ValidateCorrection(correction, seen) is { } error)
                return error;
        }

        return null;
    }

    // Adds the heard wording's key to the keys already seen.
    private static string? ValidateCorrection(VocabularyCorrection? correction, HashSet<string> seen)
    {
        if (correction is null)
            return "A correction is empty.";
        if (ValidateWordings(correction) is { } wordingError)
            return wordingError;

        var key = Key(correction.Heard);
        if (key.Length == 0)
            return "Heard wording needs at least one letter or digit.";
        if (!seen.Add(key))
            return "The same heard wording appears twice.";
        return null;
    }

    private static string? ValidateWordings(VocabularyCorrection correction)
    {
        if (VocabularyRules.ValidatePhrase(VocabularyRules.Normalize(correction.Heard ?? string.Empty)) is { } heardError)
            return $"Heard wording: {heardError}";
        return VocabularyRules.ValidatePhrase(VocabularyRules.Normalize(correction.Phrase ?? string.Empty)) is { } phraseError
            ? $"Correction: {phraseError}"
            : null;
    }

    // Keeps individually valid corrections; used only to repair a damaged file.
    public static IReadOnlyList<VocabularyCorrection> KeepValid(IReadOnlyList<VocabularyCorrection>? corrections)
    {
        var kept = new List<VocabularyCorrection>();
        foreach (var correction in corrections ?? [])
        {
            if (correction is null)
                continue;
            var candidate = Normalized(correction);
            if (Validate([.. kept, candidate]) is null)
                kept.Add(candidate);
        }

        return kept;
    }

    private static VocabularyCorrection Normalized(VocabularyCorrection correction) =>
        correction with { Heard = VocabularyRules.Normalize(correction.Heard ?? string.Empty), Phrase = VocabularyRules.Normalize(correction.Phrase ?? string.Empty) };

    // A newly taught wording replaces an older rule for the same wording.
    public static IReadOnlyList<VocabularyCorrection> Merge(IReadOnlyList<VocabularyCorrection> existing, IEnumerable<VocabularyCorrection> taught)
    {
        var merged = existing.ToList();
        foreach (var correction in taught)
        {
            var key = Key(correction.Heard);
            merged.RemoveAll(item => Key(item.Heard) == key);
            merged.Add(correction);
        }

        return merged;
    }
}

// Words for matching: runs of letters or digits, split where letters meet digits, so
// "3D", "3-D", and "3 D" all read as "3" "d".
internal static class MatchText
{
    public readonly record struct Token(int Start, int End, string Key);

    public static IReadOnlyList<Token> Tokens(string text)
    {
        var tokens = new List<Token>();
        var index = 0;
        while (index < text.Length)
        {
            if (!char.IsLetterOrDigit(text[index]))
            {
                index++;
                continue;
            }

            var start = index;
            var digit = char.IsDigit(text[index]);
            while (index < text.Length && char.IsLetterOrDigit(text[index]) && char.IsDigit(text[index]) == digit)
                index++;
            tokens.Add(new Token(start, index, text[start..index].ToLowerInvariant()));
        }

        return tokens;
    }

    // Words in one match may be separated by spaces or hyphens, never by sentence punctuation.
    public static bool IsJoiner(ReadOnlySpan<char> between)
    {
        foreach (var character in between)
        {
            if (!char.IsWhiteSpace(character) && character is not ('-' or '‐' or '‑'))
                return false;
        }

        return true;
    }

    // What stands between each word and the one before it: "Node.js" has "" and ".".
    public static string[] Gaps(string text, IReadOnlyList<Token> tokens) =>
        tokens.Select((token, index) => index == 0 ? string.Empty : text[tokens[index - 1].End..token.Start]).ToArray();

    // The model writes either apostrophe.
    public static bool IsSameGap(ReadOnlySpan<char> heard, string written)
    {
        if (heard.Length != written.Length)
            return false;
        for (var index = 0; index < heard.Length; index++)
        {
            if (PlainApostrophe(heard[index]) != PlainApostrophe(written[index]))
                return false;
        }

        return true;
    }

    private static char PlainApostrophe(char character) => character == '’' ? '\'' : character;
}

// How numbers and letters are read aloud, as the model writes them.
internal static class SpokenForms
{
    private const int MaximumVariants = 64;

    private static readonly string[] EnglishOnes =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve",
        "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"
    ];
    private static readonly string[] EnglishTens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    private static readonly string[] PolishOnes =
    [
        "zero", "jeden", "dwa", "trzy", "cztery", "pięć", "sześć", "siedem", "osiem", "dziewięć", "dziesięć", "jedenaście", "dwanaście",
        "trzynaście", "czternaście", "piętnaście", "szesnaście", "siedemnaście", "osiemnaście", "dziewiętnaście"
    ];
    private static readonly string[] PolishTens = ["", "", "dwadzieścia", "trzydzieści", "czterdzieści", "pięćdziesiąt", "sześćdziesiąt", "siedemdziesiąt", "osiemdziesiąt", "dziewięćdziesiąt"];
    private static readonly string[] PolishHundreds = ["", "sto", "dwieście", "trzysta", "czterysta", "pięćset", "sześćset", "siedemset", "osiemset", "dziewięćset"];
    private static readonly Dictionary<char, string> PolishLetters = new()
    {
        ['a'] = "a", ['b'] = "be", ['c'] = "ce", ['d'] = "de", ['e'] = "e", ['f'] = "ef", ['g'] = "gie", ['h'] = "ha", ['i'] = "i",
        ['j'] = "jot", ['k'] = "ka", ['l'] = "el", ['m'] = "em", ['n'] = "en", ['o'] = "o", ['p'] = "pe", ['q'] = "ku", ['r'] = "er",
        ['s'] = "es", ['t'] = "te", ['u'] = "u", ['v'] = "fau", ['w'] = "wu", ['x'] = "iks", ['y'] = "igrek", ['z'] = "zet"
    };

    // Every way the phrase may come out of the model, as word keys. The first is the phrase itself.
    public static IReadOnlyList<string[]> Variants(string phrase, IReadOnlyCollection<string> languages)
    {
        var tokens = MatchText.Tokens(phrase);
        var options = tokens.Select(token => TokenReadings(phrase[token.Start..token.End], token.Key, languages)).ToList();

        var variants = new List<string[]> { tokens.Select(token => token.Key).ToArray() };
        IEnumerable<IEnumerable<string>> product = [[]];
        foreach (var option in options)
            product = product.SelectMany(prefix => option.Select(reading => prefix.Concat(reading)));
        foreach (var variant in product.Take(MaximumVariants))
        {
            var words = variant.ToArray();
            if (!variants.Any(existing => existing.SequenceEqual(words)))
                variants.Add(words);
        }

        return variants;
    }

    private static List<string[]> TokenReadings(string original, string key, IReadOnlyCollection<string> languages)
    {
        List<string[]> readings = [[key]];
        if (key.All(char.IsAsciiDigit))
            readings.AddRange(languages.SelectMany(language => NumberReadings(key, language)).Select(reading => reading.Split(' ')));
        else if (original.Length <= 5 && original.All(character => char.IsAsciiLetterUpper(character)))
            readings.AddRange(LetterReadings(key, languages));

        return readings.DistinctBy(reading => string.Join(' ', reading)).ToList();
    }

    public static IEnumerable<string> NumberReadings(string digits, string language)
    {
        var readings = DigitReadings(digits, language).ToList();
        if (HasNumberReading(digits))
            readings.AddRange(NumberWords(int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture), language));

        return readings.Distinct();
    }

    private static IEnumerable<string> DigitReadings(string digits, string language)
    {
        var ones = language == "pl" ? PolishOnes : EnglishOnes;
        yield return string.Join(' ', digits.Select(digit => ones[digit - '0']));
        if (language == "en" && digits.Contains('0'))
            yield return string.Join(' ', digits.Select(digit => digit == '0' ? "oh" : ones[digit - '0']));
    }

    // "007" and numbers of five digits or more are read digit by digit only.
    private static bool HasNumberReading(string digits) => digits.Length <= 4 && (digits.Length == 1 || digits[0] != '0');

    private static IEnumerable<string> NumberWords(int number, string language) =>
        language == "pl" ? [PolishCardinal(number)] : EnglishCardinal(number).Concat(EnglishPaired(number));

    private static string EnglishBelowHundred(int number) =>
        number < 20 ? EnglishOnes[number] : EnglishTens[number / 10] + (number % 10 > 0 ? " " + EnglishOnes[number % 10] : string.Empty);

    // 360 -> "three hundred sixty" and "three hundred and sixty".
    private static IEnumerable<string> EnglishCardinal(int number)
    {
        if (number < 100)
            return [EnglishBelowHundred(number)];
        if (number < 1000)
        {
            var hundreds = EnglishOnes[number / 100] + " hundred";
            var rest = number % 100;
            return rest == 0 ? [hundreds] : [$"{hundreds} {EnglishBelowHundred(rest)}", $"{hundreds} and {EnglishBelowHundred(rest)}"];
        }

        var thousands = EnglishOnes[number / 1000] + " thousand";
        var remainder = number % 1000;
        if (remainder == 0)
            return [thousands];
        var tails = EnglishCardinal(remainder).ToList();
        if (remainder < 100)
            tails.Add("and " + EnglishBelowHundred(remainder));
        return tails.Select(tail => $"{thousands} {tail}");
    }

    // 360 -> "three sixty", 305 -> "three oh five", 2024 -> "twenty twenty four".
    private static IEnumerable<string> EnglishPaired(int number)
    {
        if (number is >= 100 and < 1000 && number % 100 != 0)
            yield return $"{EnglishOnes[number / 100]} {SecondPair(number % 100)}";
        // Round thousands have no paired reading: 2000 is not "twenty hundred".
        else if (number >= 1000 && number % 1000 != 0)
            yield return $"{EnglishBelowHundred(number / 100)} {SecondPair(number % 100)}";
    }

    // 1900 -> "hundred", 305 -> "oh five", 360 -> "sixty".
    private static string SecondPair(int rest) => rest switch
    {
        0 => "hundred",
        < 10 => "oh " + EnglishOnes[rest],
        _ => EnglishBelowHundred(rest)
    };

    // 360 -> "trzysta sześćdziesiąt", 2024 -> "dwa tysiące dwadzieścia cztery".
    private static string PolishCardinal(int number)
    {
        if (number == 0)
            return PolishOnes[0];

        string[] words = [PolishThousands(number / 1000), PolishHundreds[number % 1000 / 100], PolishBelowHundred(number % 100)];
        return string.Join(' ', words.Where(word => word.Length > 0));
    }

    private static string PolishThousands(int thousands) => thousands switch
    {
        0 => string.Empty,
        1 => "tysiąc",
        <= 4 => $"{PolishOnes[thousands]} tysiące",
        _ => $"{PolishOnes[thousands]} tysięcy"
    };

    private static string PolishBelowHundred(int number) => number switch
    {
        0 => string.Empty,
        < 20 => PolishOnes[number],
        _ => PolishTens[number / 10] + (number % 10 > 0 ? " " + PolishOnes[number % 10] : string.Empty)
    };

    // Acronyms may be heard letter by letter: "API" as "a p i", "3D" in Polish as "trzy de".
    private static IEnumerable<string[]> LetterReadings(string key, IReadOnlyCollection<string> languages)
    {
        var letters = key.Select(letter => letter.ToString()).ToArray();
        if (letters.Length > 1)
            yield return letters;
        if (languages.Contains("pl"))
            yield return key.Select(letter => PolishLetters[letter]).ToArray();
    }
}

// Rewrites a finished dictation before it is inserted: spoken forms of vocabulary phrases
// ("three d printing") become the phrase ("3D printing"), and taught wordings become their
// correction. Only whole words are replaced, and a match never crosses punctuation that the phrase or
// wording does not have itself.
public sealed class TranscriptCorrector
{
    // Gaps is the punctuation written between the words, or null for a spoken form, which has none.
    private sealed record Rule(string[] Words, string[]? Gaps, string Replacement, bool Taught);

    private readonly Dictionary<string, List<Rule>> rulesByFirstWord = new(StringComparer.Ordinal);
    // Two phrases can have a spoken form in common; it is kept once for each replacement.
    private readonly HashSet<(string Words, string? Gaps, string Replacement)> known = [];

    private TranscriptCorrector()
    {
    }

    public static TranscriptCorrector Empty { get; } = new();

    public static TranscriptCorrector Create(
        IReadOnlyList<VocabularyEntry> entries,
        IReadOnlyList<VocabularyPack> packs,
        IReadOnlyList<VocabularyCorrection> corrections)
    {
        var corrector = new TranscriptCorrector();
        var phrases = entries.Select(entry => entry.Phrase)
            .Concat(packs.Where(pack => pack.IsEnabled).SelectMany(pack => pack.Phrases));
        foreach (var phrase in phrases)
            corrector.AddPhrase(VocabularyRules.Normalize(phrase));
        foreach (var correction in corrections)
            corrector.AddTaught(correction);

        return corrector;
    }

    private void AddPhrase(string phrase)
    {
        var variants = SpokenForms.Variants(phrase, SpokenLanguages);
        if (variants[0].Length > 0 && ChangesCaseOnlySafely(phrase, variants[0]))
            Add(new Rule(variants[0], MatchText.Gaps(phrase, MatchText.Tokens(phrase)), phrase, Taught: false));
        // A single spoken word ("de", "three") is too common to rewrite on its own.
        foreach (var variant in variants.Skip(1).Where(variant => variant.Length > 1))
            Add(new Rule(variant, Gaps: null, phrase, Taught: false));
    }

    private void AddTaught(VocabularyCorrection correction)
    {
        var heard = VocabularyRules.Normalize(correction.Heard);
        var tokens = MatchText.Tokens(heard);
        if (tokens.Count > 0)
            Add(new Rule(tokens.Select(token => token.Key).ToArray(), MatchText.Gaps(heard, tokens), VocabularyRules.Normalize(correction.Phrase), Taught: true));
    }

    public string Correct(string text)
    {
        if (rulesByFirstWord.Count == 0 || text.Length == 0)
            return text;

        text = VocabularyRules.Normalize(text);
        var output = new System.Text.StringBuilder(text.Length);
        var copied = 0;
        foreach (var (start, end, replacement) in Matches(text))
        {
            if (string.Equals(text[start..end], replacement, StringComparison.Ordinal))
                continue;
            output.Append(text, copied, start - copied).Append(replacement);
            copied = end;
        }

        return copied == 0 ? text : output.Append(text, copied, text.Length - copied).ToString();
    }

    // Matches from left to right; a match never overlaps the one before it.
    private IEnumerable<(int Start, int End, string Replacement)> Matches(string text)
    {
        var tokens = MatchText.Tokens(text);
        var index = 0;
        while (index < tokens.Count)
        {
            if (BestMatch(text, tokens, index) is { } best)
            {
                yield return (tokens[index].Start, tokens[index + best.Words.Length - 1].End, best.Replacement);
                index += best.Words.Length;
            }
            else
            {
                index++;
            }
        }
    }

    private Rule? BestMatch(string text, IReadOnlyList<MatchText.Token> tokens, int index)
    {
        if (!rulesByFirstWord.TryGetValue(tokens[index].Key, out var rules))
            return null;

        Rule? best = null;
        foreach (var rule in rules)
        {
            if (Beats(rule, best) && MatchesAt(rule, text, tokens, index))
                best = rule;
        }

        return best;
    }

    // The longest match wins; on a tie a taught wording beats a generated one.
    private static bool Beats(Rule rule, Rule? best) =>
        best is null
        || rule.Words.Length > best.Words.Length
        || (rule.Words.Length == best.Words.Length && rule.Taught && !best.Taught);

    private static bool MatchesAt(Rule rule, string text, IReadOnlyList<MatchText.Token> tokens, int index)
    {
        if (index + rule.Words.Length > tokens.Count)
            return false;

        for (var offset = 0; offset < rule.Words.Length; offset++)
        {
            if (tokens[index + offset].Key != rule.Words[offset])
                return false;
            if (offset > 0 && !Joins(rule, offset, text.AsSpan()[tokens[index + offset - 1].End..tokens[index + offset].Start]))
                return false;
        }

        return true;
    }

    private static bool Joins(Rule rule, int offset, ReadOnlySpan<char> between) =>
        MatchText.IsJoiner(between) || (rule.Gaps is { } gaps && MatchText.IsSameGap(between, gaps[offset]));

    private void Add(Rule rule)
    {
        if (!known.Add((string.Join(' ', rule.Words), rule.Gaps is null ? null : string.Join('\0', rule.Gaps), rule.Replacement)))
            return;
        if (!rulesByFirstWord.TryGetValue(rule.Words[0], out var rules))
            rulesByFirstWord[rule.Words[0]] = rules = [];
        rules.Add(rule);
    }

    // Number and letter words exist for English and Polish only. Both are used, because English
    // terms are often read aloud inside Polish dictation and the other way round.
    private static readonly IReadOnlyCollection<string> SpokenLanguages = ["en", "pl"];

    // Fixing only capitalization is safe for several words or unusual casing ("visual studio",
    // "postgresql"), but a lone ordinary word may just be that word, so it is left alone.
    private static bool ChangesCaseOnlySafely(string phrase, string[] words) =>
        words.Length > 1 || phrase.Skip(1).Any(char.IsUpper);
}
