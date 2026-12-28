using System.Globalization;
using System.Text.RegularExpressions;
using Xunit;
using PrivateType.App.Settings;
using PrivateType.Core.Model;
using PrivateType.Core.Vocabulary;

namespace PrivateType.App.Tests.Repository;

// What the user guides say about the app is checked against the app, so a change that leaves them behind fails here.
public sealed partial class DocumentationTests
{
    public static TheoryData<string, string> OfferedChoices()
    {
        var choices = new TheoryData<string, string>();
        Add("Shortcut behavior", ChoiceOption.ShortcutModes.Select(choice => choice.Label));
        Add("Insert text by", ChoiceOption.InsertionModes.Select(choice => choice.Label));
        Add("Keep dictations", ChoiceOption.HistoryRetentions.Select(choice => choice.Label));
        Add("Show bubble", ChoiceOption.BubbleVisibilities.Select(choice => choice.Label));
        Add("Unload model after", IdleTimeoutOption.Supported.Select(choice => choice.Label));
        Add("Ready sound", ReadySoundOption.Supported.Select(choice => choice.Label));
        Add("Spoken cues", ChoiceOption.SpokenCueVoices.Select(choice => choice.Label));
        return choices;

        void Add(string setting, IEnumerable<string> labels)
        {
            foreach (var label in labels)
                choices.Add(setting, label);
        }
    }

    [Theory]
    [MemberData(nameof(OfferedChoices))]
    public void The_settings_guide_explains_every_choice_a_setting_offers(string setting, string label)
    {
        var paragraph = RepositoryFiles.Read("docs/SETTINGS.md").Split('\n').SingleOrDefault(line => line.StartsWith($"**{setting}**", StringComparison.Ordinal));

        Assert.True(paragraph is not null, $"docs/SETTINGS.md has no paragraph that starts with **{setting}**.");
        Assert.True(paragraph.Contains($"**{label}**", StringComparison.Ordinal), $"docs/SETTINGS.md does not mention **{label}** under **{setting}**.");
    }

    [Theory]
    [InlineData("docs/SETTINGS.md", "Up to **{0} phrases** stored", VocabularyRules.MaximumStoredPhrases)]
    [InlineData("docs/SETTINGS.md", "Up to **{0} packs**", VocabularyRules.MaximumPacks)]
    [InlineData("docs/SETTINGS.md", "Up to **{0} characters** per phrase", VocabularyRules.MaximumPhraseLength)]
    [InlineData("docs/SETTINGS.md", "**{0} KB** per pack file", VocabularyPackCodec.MaximumFileBytes / 1024)]
    [InlineData("vocabulary-packs/README.md", "{0} characters each", VocabularyRules.MaximumPhraseLength)]
    [InlineData("vocabulary-packs/README.md", "{0} KB per file", VocabularyPackCodec.MaximumFileBytes / 1024)]
    public void The_guides_state_the_vocabulary_limits_the_app_applies(string document, string statement, int limit) =>
        Assert.Contains(string.Format(CultureInfo.InvariantCulture, statement, limit.ToString("N0", CultureInfo.InvariantCulture)), RepositoryFiles.Read(document));

    [Theory]
    [InlineData("README.md")]
    [InlineData("docs/SETTINGS.md")]
    public void The_guides_state_the_size_of_the_model_that_is_downloaded(string document) =>
        Assert.Contains($"about {Math.Round(ParakeetModel.Manifest.ExpectedBytes / 1048576d)} MiB", RepositoryFiles.Read(document));

    // Speeds change with the engine. When its version changes, either measure again or say which version the README's
    // figures came from: "Measured with ParakeetRuntime.Net <measured> (PrivateType now uses <current>)".
    [Fact]
    public void The_README_says_which_engine_its_speeds_were_measured_with()
    {
        var engine = Regex.Escape(EngineVersion().Match(RepositoryFiles.Read("src/PrivateType.App/PrivateType.App.csproj")).Groups[1].Value);

        Assert.Matches($"Measured with ParakeetRuntime.Net ({engine} |[0-9.]+ .PrivateType now uses {engine}.)", RepositoryFiles.Read("README.md"));
    }

    [Fact]
    public void Every_relative_link_in_a_document_leads_somewhere()
    {
        var broken =
            from document in RepositoryFiles.Tracked().Where(path => path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            from Match link in RelativeLink().Matches(RepositoryFiles.Read(document))
            where !Leads(document, link.Groups["path"].Value, link.Groups["heading"].Value)
            select $"{document}: {link.Value}";

        Assert.Empty(broken);
    }

    private static bool Leads(string document, string path, string heading)
    {
        var target = path.Length == 0 ? document : Path.Combine(Path.GetDirectoryName(document)!, path);
        var fullPath = RepositoryFiles.FullPath(target);
        if (!File.Exists(fullPath) && !Directory.Exists(fullPath))
            return false;
        return heading.Length == 0 || Heading().Matches(RepositoryFiles.Read(target)).Any(match => Anchor(match.Groups[1].Value) == heading);
    }

    // As GitHub names a heading: lower case, punctuation dropped, spaces to hyphens.
    private static string Anchor(string heading) =>
        NotInAnchors().Replace(heading.Trim().ToLowerInvariant(), string.Empty).Replace(' ', '-');

    [GeneratedRegex(@"Include=""ParakeetRuntime\.Net"" Version=""([^""]+)""")]
    private static partial Regex EngineVersion();

    [GeneratedRegex(@"\]\((?!https?:|mailto:)(?<path>[^)#\s]*)(#(?<heading>[^)\s]+))?\)")]
    private static partial Regex RelativeLink();

    [GeneratedRegex(@"^#+ +(.+?)\r?$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex(@"[^\p{L}\p{N} _-]")]
    private static partial Regex NotInAnchors();
}
