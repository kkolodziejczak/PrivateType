using System.Text;
using System.Text.RegularExpressions;

namespace PrivateType.Core.Updates;

public enum NotesBlockKind
{
    Heading,
    Paragraph,
    Bullet,
    Numbered
}

public sealed record NotesRun(string Text, bool Bold = false, bool Code = false);

// One heading, paragraph or list item. Marker is a numbered step's number, such as "2.".
public sealed record NotesBlock(NotesBlockKind Kind, IReadOnlyList<NotesRun> Runs, string Marker = "");

// The small part of Markdown that release notes use: headings, paragraphs, bullet and numbered lists, and
// bold, code and links inside them. A link shows as its text; anything else shows as written.
public static partial class ReleaseNotes
{
    public static IReadOnlyList<NotesBlock> Parse(string markdown)
    {
        var blocks = new List<NotesBlock>();
        var paragraph = new List<string>();
        foreach (var rawLine in markdown.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = rawLine.Trim();
            if (ListOrHeading(line) is { } block)
            {
                EndParagraph(blocks, paragraph);
                blocks.Add(block);
            }
            else if (line.Length == 0)
                EndParagraph(blocks, paragraph);
            else
                paragraph.Add(line);
        }
        EndParagraph(blocks, paragraph);
        return blocks;
    }

    private static NotesBlock? ListOrHeading(string line)
    {
        if (HeadingLine().Match(line) is { Success: true } heading)
            return new NotesBlock(NotesBlockKind.Heading, Runs(HeadingText(heading.Groups["text"].Value)));
        if (BulletLine().Match(line) is { Success: true } bullet)
            return new NotesBlock(NotesBlockKind.Bullet, Runs(bullet.Groups["text"].Value));
        if (NumberedLine().Match(line) is { Success: true } step)
            return new NotesBlock(NotesBlockKind.Numbered, Runs(step.Groups["text"].Value), step.Groups["number"].Value);
        return null;
    }

    // "Fixes ##" is "Fixes".
    private static string HeadingText(string text) => text.TrimEnd().TrimEnd('#').TrimEnd();

    private static void EndParagraph(List<NotesBlock> blocks, List<string> lines)
    {
        if (lines.Count == 0)
            return;
        blocks.Add(new NotesBlock(NotesBlockKind.Paragraph, Runs(string.Join(' ', lines))));
        lines.Clear();
    }

    // Splits a line into plain, bold and code runs; a link keeps only its text.
    private static IReadOnlyList<NotesRun> Runs(string text)
    {
        var runs = new List<NotesRun>();
        var plain = new StringBuilder();
        var position = 0;
        foreach (Match match in InlineMark().Matches(text))
        {
            plain.Append(text, position, match.Index - position);
            AddInline(runs, plain, match);
            position = match.Index + match.Length;
        }
        plain.Append(text, position, text.Length - position);
        AddPlain(runs, plain);
        return runs;
    }

    private static void AddInline(List<NotesRun> runs, StringBuilder plain, Match match)
    {
        if (match.Groups["link"].Success)
        {
            plain.Append(match.Groups["link"].Value);
            return;
        }
        AddPlain(runs, plain);
        runs.Add(match.Groups["bold"].Success
            ? new NotesRun(match.Groups["bold"].Value, Bold: true)
            : new NotesRun(match.Groups["code"].Value, Code: true));
    }

    private static void AddPlain(List<NotesRun> runs, StringBuilder plain)
    {
        if (plain.Length == 0)
            return;
        runs.Add(new NotesRun(plain.ToString()));
        plain.Clear();
    }

    // The notes come from the network, so every pattern runs in linear time: no line can make it retry endlessly.
    // A heading's closing hashes are trimmed in code (HeadingText), which a pattern could only do by backtracking.
    [GeneratedRegex(@"^#{1,6}\s+(?<text>.+)$", RegexOptions.NonBacktracking)]
    private static partial Regex HeadingLine();

    [GeneratedRegex(@"^[-*+]\s+(?<text>.+)$", RegexOptions.NonBacktracking)]
    private static partial Regex BulletLine();

    [GeneratedRegex(@"^(?<number>\d{1,3}\.)\s+(?<text>.+)$", RegexOptions.NonBacktracking)]
    private static partial Regex NumberedLine();

    [GeneratedRegex(@"\*\*(?<bold>[^*\s][^*]*)\*\*|`(?<code>[^`]+)`|\[(?<link>[^\]]+)\]\([^)\s]+\)", RegexOptions.NonBacktracking)]
    private static partial Regex InlineMark();
}
