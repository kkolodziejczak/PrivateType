using Xunit;
using PrivateType.App.Vocabulary;
using PrivateType.Core.Vocabulary;

namespace PrivateType.App.Tests.Vocabulary;

public sealed class VocabularyEditorTests
{
    [Fact]
    public void New_rows_are_listed_and_blank_rows_are_not_saved()
    {
        var editor = new VocabularyEditor([]);
        Assert.True(editor.IsEmpty);

        var typed = editor.Add();
        typed.Phrase = "  Kubernetes ";
        editor.Add();

        Assert.False(editor.IsEmpty);
        Assert.Equal(2, editor.Rows.Count);
        Assert.Equal([new VocabularyEntry("Kubernetes")], editor.Entries);
        Assert.Equal("1 of 1,000 phrases stored.", editor.StoredText);
    }

    [Fact]
    public void Removing_a_row_only_affects_that_row()
    {
        var editor = new VocabularyEditor([new("Keep"), new("Drop")]);

        editor.Remove(editor.Rows.Single(row => row.Phrase == "Drop"));

        Assert.Equal([new VocabularyEntry("Keep")], editor.Entries);
        Assert.True(editor.HasPhrases);
        Assert.Equal(["Keep"], editor.Phrases);
    }

    [Fact]
    public void Lists_every_pack_by_name_with_its_phrase_count()
    {
        var editor = new VocabularyEditor([], [new("Names", false, ["PrivateType"]), new("Dev", true, ["Kubernetes", "Nginx"])]);

        Assert.Equal(["Dev", "Names"], editor.PackItems.Select(pack => pack.Name));
        Assert.Equal(["2 phrases", "1 phrase"], editor.PackItems.Select(pack => pack.Summary));
        Assert.False(editor.HasNoPacks);
    }

    [Fact]
    public void Counts_every_stored_phrase_including_disabled_packs()
    {
        var editor = new VocabularyEditor([new("MVVM")], [new("Names", false, ["PrivateType", "Parakeet"])]);
        Assert.Equal("3 of 1,000 phrases stored.", editor.StoredText);

        editor.PackItems.Single().IsEnabled = true;

        Assert.Equal("3 of 1,000 phrases stored.", editor.StoredText);
        Assert.True(editor.Packs.Single().IsEnabled);
    }

    [Fact]
    public void Suggests_unique_names_from_file_names()
    {
        var editor = new VocabularyEditor([], [new("Software development", true, ["a"])]);

        Assert.Equal("Software development", VocabularyEditor.NameFromFile(@"C:\packs\software-development.privatetype-vocabulary.json"));
        Assert.Equal("Product names", VocabularyEditor.NameFromFile("product_names.json"));
        Assert.Equal("Software development (2)", editor.SuggestName("Software development"));
        Assert.True(editor.IsNameTaken(" Software development "));
    }

    // The import dialog checks the pack with ValidateAdding and stays open with the error; once it closes, Settings adds the pack.
    [Fact]
    public void Importing_refuses_a_pack_beyond_the_stored_phrase_limit_and_adds_one_that_fits()
    {
        var stored = Enumerable.Range(0, 990).Select(index => $"phrase {index}").ToArray();
        var editor = new VocabularyEditor([], [new("Large", false, stored)]);
        var overflowing = new VocabularyPack("More", true, Enumerable.Range(0, 11).Select(index => $"more {index}").ToArray());
        var fitting = new VocabularyPack("Fits", true, Enumerable.Range(0, 10).Select(index => $"fits {index}").ToArray());

        Assert.Equal("PrivateType can store at most 1,000 phrases across your vocabulary and packs.", editor.ValidateAdding(overflowing));
        Assert.Equal(["Large"], editor.PackItems.Select(pack => pack.Name));
        Assert.Equal("990 of 1,000 phrases stored.", editor.StoredText);

        Assert.Null(editor.ValidateAdding(fitting));
        editor.AddPack(fitting);
        Assert.Equal(["Fits", "Large"], editor.PackItems.Select(pack => pack.Name));
        Assert.Equal(fitting, editor.Packs[0]);
        Assert.Equal("1,000 of 1,000 phrases stored.", editor.StoredText);
    }

    [Fact]
    public void Pack_edits_and_removal_change_only_the_local_copy()
    {
        string[] phrases = ["Kubernetes"];
        var source = new VocabularyPack("Dev", true, phrases);
        var editor = new VocabularyEditor([], [source]);
        var item = editor.PackItems.Single();

        editor.ReplacePack(item, new("Development", true, ["Kubernetes", "Nginx"]));
        Assert.Equal(("Development", 2), (editor.Packs.Single().Name, editor.Packs.Single().Phrases.Count));

        editor.RemovePack(item);
        Assert.Empty(editor.Packs);
        Assert.True(editor.HasNoPacks);
        Assert.Equal(new VocabularyPack("Dev", true, phrases), source);
        Assert.Equal(["Kubernetes"], source.Phrases);
        Assert.Equal(["Kubernetes"], phrases);
    }

    [Fact]
    public void Keeps_corrections_and_drops_blank_correction_rows()
    {
        var editor = new VocabularyEditor([], corrections: [new("three d", "3D")]);
        var added = editor.AddCorrection();
        editor.AddCorrection();
        added.Heard = "fusion";
        added.Phrase = " Fusion 360 ";

        Assert.Equal([new VocabularyCorrection("three d", "3D"), new VocabularyCorrection("fusion", "Fusion 360")], editor.Corrections);
        Assert.True(editor.HasCorrections);
    }
}
