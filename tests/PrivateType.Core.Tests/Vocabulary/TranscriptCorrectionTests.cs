using Xunit;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;

namespace PrivateType.Core.Tests.Vocabulary;

// Synthetic sentences only; never real dictated content.
public sealed class TranscriptCorrectionTests
{
    private static TranscriptCorrector Corrector(IReadOnlyList<VocabularyEntry>? entries = null,
        IReadOnlyList<VocabularyCorrection>? corrections = null, IReadOnlyList<VocabularyPack>? packs = null) =>
        TranscriptCorrector.Create(entries ?? [], packs ?? [], corrections ?? []);

    [Theory]
    [InlineData("I like three d printing a lot.", "I like 3D printing a lot.")]
    [InlineData("Three-D printing is fun", "3D printing is fun")]
    [InlineData("about 3 D printing", "about 3D printing")]
    [InlineData("about 3d printing", "about 3D printing")]
    [InlineData("lubię trzy de printing", "lubię 3D printing")]
    [InlineData("lubię trzy D printing", "lubię 3D printing")]
    public void Spoken_forms_of_a_phrase_with_digits_and_letters_become_the_phrase(string heard, string expected)
    {
        var corrector = Corrector([new("3D printing")]);

        Assert.Equal(expected, corrector.Correct(heard));
    }

    [Theory]
    [InlineData("Fusion 360", "open fusion three sixty now", "open Fusion 360 now")]
    [InlineData("Fusion 360", "open Fusion three hundred sixty.", "open Fusion 360.")]
    [InlineData("Fusion 360", "open fusion three hundred and sixty", "open Fusion 360")]
    [InlineData("Fusion 360", "open fusion three six zero", "open Fusion 360")]
    [InlineData("Fusion 360", "otwórz fusion trzysta sześćdziesiąt", "otwórz Fusion 360")]
    [InlineData("Office 2024", "open office twenty twenty four", "open Office 2024")]
    [InlineData("Office 2024", "open office two thousand twenty four", "open Office 2024")]
    [InlineData("Office 2024", "otwórz office dwa tysiące dwadzieścia cztery", "otwórz Office 2024")]
    [InlineData("Route 305", "take route three oh five", "take Route 305")]
    [InlineData("Paris 1900", "paris nineteen hundred", "Paris 1900")]
    [InlineData("Agent 007", "agent zero zero seven", "Agent 007")]
    [InlineData("Model 1000", "model tysiąc", "Model 1000")]
    [InlineData("Kod 5015", "kod pięć tysięcy piętnaście", "Kod 5015")]
    [InlineData("Fiat 200", "fiat dwieście", "Fiat 200")]
    public void Numbers_are_matched_in_every_common_reading_in_english_and_polish(string phrase, string heard, string expected)
    {
        Assert.Equal(expected, Corrector([new(phrase)]).Correct(heard));
    }

    [Theory]
    [InlineData("Fusion 360", "open fusion three six oh", "open Fusion 360")]
    [InlineData("Model 1005", "model one thousand five", "Model 1005")]
    [InlineData("Model 1005", "model one thousand and five", "Model 1005")]
    [InlineData("Model 1905", "model nineteen oh five", "Model 1905")]
    [InlineData("Model 1950", "model nineteen fifty", "Model 1950")]
    [InlineData("Year 2000", "year two thousand", "Year 2000")]
    [InlineData("Route 300", "route three hundred", "Route 300")]
    [InlineData("Kanał 0", "kanał zero", "Kanał 0")]
    [InlineData("Kod 4040", "kod cztery tysiące czterdzieści", "Kod 4040")]
    [InlineData("Kod 12", "kod dwanaście", "Kod 12")]
    [InlineData("Mazda 6", "mazda six", "Mazda 6")]
    public void More_number_readings_in_english_and_polish(string phrase, string heard, string expected)
    {
        Assert.Equal(expected, Corrector([new(phrase)]).Correct(heard));
    }

    [Theory]
    [InlineData(1, "one")]
    [InlineData(2, "two")]
    [InlineData(3, "three")]
    [InlineData(4, "four")]
    [InlineData(5, "five")]
    [InlineData(6, "six")]
    [InlineData(7, "seven")]
    [InlineData(8, "eight")]
    [InlineData(9, "nine")]
    [InlineData(10, "ten")]
    [InlineData(10, "one zero")]
    [InlineData(11, "eleven")]
    [InlineData(12, "twelve")]
    [InlineData(13, "thirteen")]
    [InlineData(14, "fourteen")]
    [InlineData(15, "fifteen")]
    [InlineData(16, "sixteen")]
    [InlineData(17, "seventeen")]
    [InlineData(18, "eighteen")]
    [InlineData(19, "nineteen")]
    [InlineData(20, "twenty")]
    [InlineData(30, "thirty")]
    [InlineData(40, "forty")]
    [InlineData(50, "fifty")]
    [InlineData(60, "sixty")]
    [InlineData(70, "seventy")]
    [InlineData(80, "eighty")]
    [InlineData(90, "ninety")]
    [InlineData(100, "one hundred")]
    [InlineData(310, "three ten")]
    [InlineData(1000, "one thousand")]
    [InlineData(1100, "one thousand one hundred")]
    [InlineData(1984, "nineteen eighty four")]
    [InlineData(2005, "twenty oh five")]
    public void Every_english_number_word_becomes_the_number(int number, string spoken)
    {
        Assert.Equal($"take Route {number}", Corrector([new($"Route {number}")]).Correct($"take route {spoken}"));
    }

    [Theory]
    [InlineData(1, "jeden")]
    [InlineData(2, "dwa")]
    [InlineData(3, "trzy")]
    [InlineData(4, "cztery")]
    [InlineData(5, "pięć")]
    [InlineData(6, "sześć")]
    [InlineData(7, "siedem")]
    [InlineData(8, "osiem")]
    [InlineData(9, "dziewięć")]
    [InlineData(10, "dziesięć")]
    [InlineData(10, "jeden zero")]
    [InlineData(11, "jedenaście")]
    [InlineData(12, "dwanaście")]
    [InlineData(13, "trzynaście")]
    [InlineData(14, "czternaście")]
    [InlineData(15, "piętnaście")]
    [InlineData(16, "szesnaście")]
    [InlineData(17, "siedemnaście")]
    [InlineData(18, "osiemnaście")]
    [InlineData(19, "dziewiętnaście")]
    [InlineData(20, "dwadzieścia")]
    [InlineData(30, "trzydzieści")]
    [InlineData(40, "czterdzieści")]
    [InlineData(50, "pięćdziesiąt")]
    [InlineData(60, "sześćdziesiąt")]
    [InlineData(70, "siedemdziesiąt")]
    [InlineData(80, "osiemdziesiąt")]
    [InlineData(90, "dziewięćdziesiąt")]
    [InlineData(100, "sto")]
    [InlineData(200, "dwieście")]
    [InlineData(300, "trzysta")]
    [InlineData(400, "czterysta")]
    [InlineData(500, "pięćset")]
    [InlineData(600, "sześćset")]
    [InlineData(700, "siedemset")]
    [InlineData(800, "osiemset")]
    [InlineData(900, "dziewięćset")]
    public void Every_polish_number_word_becomes_the_number(int number, string spoken)
    {
        Assert.Equal($"wpisz Kod {number}", Corrector([new($"Kod {number}")]).Correct($"wpisz kod {spoken}"));
    }

    [Theory]
    [InlineData("ABCDE", "a be ce de e")]
    [InlineData("FGHIJ", "ef gie ha i jot")]
    [InlineData("KLMNO", "ka el em en o")]
    [InlineData("PQRST", "pe ku er es te")]
    [InlineData("UVWXY", "u fau wu iks igrek")]
    [InlineData("Plan Z", "plan zet")]
    public void Every_letter_spelled_out_in_polish_becomes_the_acronym(string phrase, string spoken)
    {
        Assert.Equal($"to {phrase}", Corrector([new(phrase)]).Correct($"to {spoken}"));
    }

    // A leading zero is read digit by digit, round thousands have no paired reading, numbers of five
    // digits or more are read digit by digit only, and "oh" for zero is English only.
    [Theory]
    [InlineData("Agent 007", "agent seven")]
    [InlineData("Year 2000", "year twenty hundred")]
    [InlineData("Model 1000", "model ten hundred")]
    [InlineData("Kod 10", "kod jeden oh")]
    [InlineData("Zip 12345", "zip twelve thousand three hundred forty five")]
    public void Readings_that_numbers_never_have_are_left_alone(string phrase, string heard)
    {
        Assert.Equal(heard, Corrector([new(phrase)]).Correct(heard));
    }

    [Fact]
    public void Acronyms_are_spelled_out_only_when_two_to_five_letters_long()
    {
        var corrector = Corrector([new("ABCDEF"), new("X")]);

        Assert.Equal("a b c d e f and x", corrector.Correct("a b c d e f and x"));
        Assert.Equal("say ABCDE", Corrector([new("ABCDE")]).Correct("say a b c d e"));
        Assert.Equal("say API", Corrector([new("API")]).Correct("say a pe i"));
    }

    [Fact]
    public void The_longest_match_wins_and_the_first_phrase_wins_a_tie()
    {
        Assert.Equal("open Visual Studio Code", Corrector([new("Visual Studio"), new("Visual Studio Code")]).Correct("open visual studio code"));
        Assert.Equal("3D printing", Corrector([new("3D printing"), new("3-D printing")]).Correct("three d printing"));
        Assert.Equal("3-D printing", Corrector([new("3-D printing"), new("3D printing")]).Correct("three d printing"));
        // A phrase written as its own spoken form does not beat an earlier phrase it reads like.
        Assert.Equal("3D printing", Corrector([new("3D printing"), new("Three D Printing")]).Correct("three d printing"));
    }

    // Prepared at every press, before the microphone opens. Phrases that share a first word, each with numbers and an
    // acronym, have the most spoken forms to compare.
    [Fact]
    public void A_large_vocabulary_is_ready_at_once()
    {
        var entries = Enumerable.Range(1000, 400).Select(number => new VocabularyEntry($"Model {number} ABCD {number - 1000}")).ToArray();

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var corrector = Corrector(entries);

        Assert.InRange(System.Diagnostics.Stopwatch.GetElapsedTime(started), TimeSpan.Zero, TimeSpan.FromSeconds(1));
        Assert.Equal("a Model 1005 ABCD 5", corrector.Correct("a model ten oh five a b c d five"));
    }

    [Fact]
    public void A_phrase_without_letters_or_digits_rewrites_nothing()
    {
        Assert.Equal("c ++ code", Corrector([new("++")]).Correct("c ++ code"));
    }

    [Fact]
    public void Text_already_in_its_corrected_form_and_taught_wordings_without_words_are_left_alone()
    {
        Assert.Equal("open Fusion 360.", Corrector([new("Fusion 360")]).Correct("open Fusion 360."));
        Assert.Equal("?! ok", Corrector(corrections: [new("?!", "x")]).Correct("?! ok"));
        Assert.Equal("", Corrector([new("Fusion 360")]).Correct(""));
    }

    [Fact]
    public void Validation_names_each_problem_without_quoting_the_wording()
    {
        Assert.Equal("Vocabulary corrections are missing.", VocabularyCorrectionRules.Validate(null));
        Assert.Equal("PrivateType can keep at most 500 corrections.",
            VocabularyCorrectionRules.Validate(Enumerable.Range(0, 501).Select(index => new VocabularyCorrection($"heard {index}", "x")).ToArray()));
        Assert.Null(VocabularyCorrectionRules.Validate(Enumerable.Range(0, 500).Select(index => new VocabularyCorrection($"heard {index}", "x")).ToArray()));
        Assert.Equal("A correction is empty.", VocabularyCorrectionRules.Validate([null!]));
        Assert.Equal("Heard wording: Vocabulary phrases cannot be empty.", VocabularyCorrectionRules.Validate([new(" ", " ")]));
        Assert.Equal("Heard wording: Vocabulary phrases cannot be empty.", VocabularyCorrectionRules.Validate([new(null!, "x")]));
        Assert.Equal("Correction: Vocabulary phrases must be on one line without control characters.", VocabularyCorrectionRules.Validate([new("a", "b\nc")]));
        Assert.Equal("Heard wording needs at least one letter or digit.", VocabularyCorrectionRules.Validate([new("?!", "3D")]));
    }

    [Theory]
    [InlineData("three. D printing")]
    [InlineData("three, d printing")]
    [InlineData("threefold d printing")]
    [InlineData("I have three")]
    public void Matches_never_cross_punctuation_or_split_words(string heard)
    {
        var corrector = Corrector([new("3D printing"), new("3")]);

        Assert.Equal(heard, corrector.Correct(heard));
    }

    // Punctuation the phrase itself has is part of it, not the end of a sentence.
    [Theory]
    [InlineData("Let's Encrypt", "renew let's encrypt today", "renew Let's Encrypt today")]
    [InlineData("Let's Encrypt", "renew let\u2019s encrypt today", "renew Let's Encrypt today")]
    [InlineData("Node.js", "run node.js here.", "run Node.js here.")]
    [InlineData("Node.js", "run node js here", "run Node.js here")]
    [InlineData("AT&T", "call at&t now", "call AT&T now")]
    [InlineData("Node.js", "the last node. js is next", "the last node. js is next")]
    [InlineData("Node.js", "one node, js", "one node, js")]
    public void A_phrase_with_punctuation_inside_matches_the_same_punctuation(string phrase, string heard, string expected)
    {
        Assert.Equal(expected, Corrector([new(phrase)]).Correct(heard));
    }

    [Fact]
    public void A_taught_wording_with_punctuation_inside_is_rewritten()
    {
        var corrector = Corrector(corrections: [new("cloud's code", "Claude Code")]);

        Assert.Equal("open Claude Code now", corrector.Correct("open cloud's code now"));
        Assert.Equal("the cloud. S code", corrector.Correct("the cloud. S code"));
    }

    // Teach adds the phrase together with the wording, and the phrase's own letter-by-letter form has the same words.
    [Theory]
    [InlineData("USA", "U.S.A", "the U.S.A team", "the USA team")]
    [InlineData("API", "A.P.I", "call the A.P.I now", "call the API now")]
    public void A_taught_wording_with_punctuation_inside_is_rewritten_beside_its_phrase(string phrase, string heard, string text, string expected)
    {
        Assert.Equal(expected, Corrector([new(phrase)], corrections: [new(heard, phrase)]).Correct(text));
    }

    [Fact]
    public void Capitalization_is_fixed_only_for_multi_word_or_mixed_case_phrases()
    {
        var corrector = Corrector([new("Visual studio"), new("PostgreSQL"), new("Kubernetes")]);

        Assert.Equal("open Visual studio with PostgreSQL on kubernetes", corrector.Correct("open visual studio with postgresql on kubernetes"));
    }

    [Fact]
    public void Acronyms_heard_letter_by_letter_are_joined()
    {
        var corrector = Corrector([new("REST API")]);

        Assert.Equal("call the REST API.", corrector.Correct("call the rest a p i."));
    }

    [Fact]
    public void Taught_wordings_are_rewritten_and_win_over_generated_forms()
    {
        var corrector = Corrector(
            [new("3D printing")],
            [new("free the printing", "3D printing"), new("three d printing", "3-D printing")]);

        Assert.Equal("I love 3D printing and 3-D printing", corrector.Correct("I love free the printing and three d printing"));
    }

    [Fact]
    public void Enabled_packs_contribute_and_disabled_packs_do_not()
    {
        var corrector = Corrector(packs:
        [
            new VocabularyPack("On", true, ["Fusion 360"]),
            new VocabularyPack("Off", false, ["3D printing"])
        ]);

        Assert.Equal("Fusion 360 and three d printing", corrector.Correct("fusion three sixty and three d printing"));
    }

    [Fact]
    public void An_empty_corrector_returns_the_text_unchanged()
    {
        Assert.Equal(" anything at all ", TranscriptCorrector.Empty.Correct(" anything at all "));
    }

    [Fact]
    public void Validation_rejects_duplicate_wordings_regardless_of_case_and_punctuation()
    {
        Assert.Null(VocabularyCorrectionRules.Validate([new("free the", "3D"), new("sea sharp", "C#")]));
        Assert.Equal("The same heard wording appears twice.", VocabularyCorrectionRules.Validate([new("free the", "3D"), new("free the", "3D")]));
        var error = VocabularyCorrectionRules.Validate([new("free the", "3D"), new("Free, the!", "3-D")]);
        Assert.Equal("The same heard wording appears twice.", error);
        Assert.DoesNotContain("free", error, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(VocabularyCorrectionRules.Validate([new("?!", "3D")]));
        Assert.NotNull(VocabularyCorrectionRules.Validate([new("free the", " ")]));
        Assert.NotNull(VocabularyCorrectionRules.Validate(null));
    }

    [Fact]
    public void Repair_keeps_valid_corrections_and_merge_replaces_the_same_wording()
    {
        var kept = VocabularyCorrectionRules.KeepValid([new(" free the ", "3D"), new("?!", "x"), new("Free the", "3-D")]);
        Assert.Equal([new VocabularyCorrection("free the", "3D")], kept);

        var merged = VocabularyCorrectionRules.Merge([new("free the", "3D"), new("sea sharp", "C#")], [new("FREE THE", "3-D")]);
        Assert.Equal([new VocabularyCorrection("sea sharp", "C#"), new VocabularyCorrection("FREE THE", "3-D")], merged);
    }

    [Fact]
    public void Settings_default_to_correcting_with_no_taught_wordings()
    {
        Assert.True(PortableSettings.Default.CorrectAfterDictation);
        Assert.Empty(PortableSettings.Default.VocabularyCorrections);
        Assert.NotNull(PortableSettingsValidator.Validate(PortableSettings.Default with { VocabularyCorrections = [new("a", " ")] }));
    }

    [Fact]
    public void A_teach_fix_remembers_the_heard_wording_only_when_it_differs()
    {
        Assert.Equal(new VocabularyCorrection("free the printing", "3D printing"),
            new TeachFix(0, 2, new VocabularyEntry("3D printing"), "free the printing").Correction);
        Assert.Null(new TeachFix(0, 1, new VocabularyEntry("Visual Studio"), "visual studio,").Correction);
        Assert.Null(new TeachFix(0, 0, new VocabularyEntry("MVVM")).Correction);

        var fixes = new TeachFixList();
        fixes.TryAdd(new TeachFix(0, 2, new VocabularyEntry("3D printing"), "free the printing"));
        fixes.TryAdd(new TeachFix(4, 4, new VocabularyEntry("MVVM"), "MVVM"));
        var taught = fixes.ToTaughtTerms();
        Assert.Equal(2, taught.Entries.Count);
        Assert.Equal([new VocabularyCorrection("free the printing", "3D printing")], taught.Corrections);
    }

    [Fact]
    public async Task Session_inserts_and_reports_the_corrected_text()
    {
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("three d printing", IsFinal: true));
        var injector = new FakeInjector();
        var results = new List<FinalizedDictation>();
        await using var session = new DictationSession(new FakeCapture(), recognizer, new ForegroundTargetGuard(new FakeForegroundTarget()),
            injector, TimeSpan.FromSeconds(1),
            correctText: Corrector([new("3D printing")]).Correct);
        session.Finalized += results.Add;

        await session.StartAsync();
        await session.StopAsync();

        Assert.Equal(["3D printing"], injector.Texts);
        Assert.Equal("3D printing", results.Single().Text);
    }

    [Fact]
    public async Task Session_keeps_the_recognized_text_when_correction_fails()
    {
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("synthetic sentence", IsFinal: true));
        var injector = new FakeInjector();
        await using var session = new DictationSession(new FakeCapture(), recognizer, new ForegroundTargetGuard(new FakeForegroundTarget()),
            injector, TimeSpan.FromSeconds(1),
            correctText: _ => throw new InvalidOperationException("boom"));

        await session.StartAsync();
        await session.StopAsync();

        Assert.Equal(["synthetic sentence"], injector.Texts);
        Assert.Equal(DictationState.Ready, session.State);
    }
}
