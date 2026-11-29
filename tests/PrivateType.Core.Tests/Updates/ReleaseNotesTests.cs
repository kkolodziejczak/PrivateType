using Xunit;
using PrivateType.Core.Updates;

namespace PrivateType.Core.Tests.Updates;

// The update window shows the release notes formatted: headings, paragraphs and lists, with bold and code.
public sealed class ReleaseNotesTests
{
    [Fact]
    public void Reads_headings_paragraphs_and_bullets_in_order()
    {
        var notes = ReleaseNotes.Parse("""
            ## Faster loading

            The model now loads
            in about half the time.

            ### Fixes
            - Recent dictations keeps the newest entry first.
            * The bubble no longer flickers.
            """);

        Assert.Equal(
            [
                (NotesBlockKind.Heading, "Faster loading"),
                (NotesBlockKind.Paragraph, "The model now loads in about half the time."),
                (NotesBlockKind.Heading, "Fixes"),
                (NotesBlockKind.Bullet, "Recent dictations keeps the newest entry first."),
                (NotesBlockKind.Bullet, "The bubble no longer flickers.")
            ],
            notes.Select(block => (block.Kind, Text(block))));
    }

    [Fact]
    public void Keeps_the_number_of_a_numbered_step()
    {
        var step = Assert.Single(ReleaseNotes.Parse("2. Verify the SHA-256 checksum."));

        Assert.Equal((NotesBlockKind.Numbered, "2.", "Verify the SHA-256 checksum."), (step.Kind, step.Marker, Text(step)));
    }

    [Fact]
    public void Marks_bold_and_code_and_shows_a_link_by_its_text()
    {
        var paragraph = Assert.Single(ReleaseNotes.Parse("Press **Use 2.0.0** to run `PrivateType.exe`, see [the guide](https://example.com)."));

        Assert.Equal("Press Use 2.0.0 to run PrivateType.exe, see the guide.", Text(paragraph));
        Assert.Equal(["Use 2.0.0"], paragraph.Runs.Where(run => run.Bold).Select(run => run.Text));
        Assert.Equal(["PrivateType.exe"], paragraph.Runs.Where(run => run.Code).Select(run => run.Text));
    }

    [Fact]
    public void Shows_an_unclosed_marker_as_written()
    {
        var paragraph = Assert.Single(ReleaseNotes.Parse("Costs 2 ** 3 and `x."));

        Assert.Equal("Costs 2 ** 3 and `x.", Text(paragraph));
    }

    [Fact]
    public void A_heading_ends_at_its_closing_hashes()
    {
        var heading = Assert.Single(ReleaseNotes.Parse("## Fixes ##"));

        Assert.Equal((NotesBlockKind.Heading, "Fixes"), (heading.Kind, Text(heading)));
    }

    // Lines built to make a pattern matcher retry endlessly still read in a moment, so the window never hangs.
    [Theory]
    [InlineData("# a", ' ', "b")]
    [InlineData("", "[a](", "")]
    [InlineData("", "**a", "")]
    public void Odd_lines_read_quickly(string start, object repeated, string end)
    {
        var line = start + string.Concat(Enumerable.Repeat(repeated.ToString(), 20_000)) + end;
        var clock = System.Diagnostics.Stopwatch.StartNew();

        ReleaseNotes.Parse(line);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"took {clock.Elapsed}");
    }

    [Fact]
    public void Empty_notes_show_nothing()
    {
        Assert.Empty(ReleaseNotes.Parse(" \n\n"));
    }

    private static string Text(NotesBlock block) => string.Concat(block.Runs.Select(run => run.Text));
}
