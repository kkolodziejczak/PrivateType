using Xunit;
using PrivateType.Core.Updates;

namespace PrivateType.Core.Tests.Updates;

// PrivateType asks GitHub for its latest release at most once a day and offers it only when it is newer
// than the running copy and the person has not skipped that version.
public sealed class LatestReleaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);

    private const string GitHubJson = """
        {
          "tag_name": "v2.1.0",
          "html_url": "https://github.com/kkolodziejczak/privatetype/releases/tag/v2.1.0",
          "published_at": "2026-12-02T10:15:00Z",
          "draft": false,
          "prerelease": false,
          "body": "## Fixes\n\n- Settings remembers the window size."
        }
        """;

    [Fact]
    public void Reads_the_version_page_date_and_notes_of_a_github_release()
    {
        var release = LatestRelease.FromGitHubJson(GitHubJson);

        Assert.NotNull(release);
        Assert.Equal(new Version(2, 1, 0), release.Version);
        Assert.Equal("2.1.0", release.Number);
        Assert.Equal(new Uri("https://github.com/kkolodziejczak/privatetype/releases/tag/v2.1.0"), release.Page);
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 10, 15, 0, TimeSpan.Zero), release.Published);
        Assert.Equal("## Fixes\n\n- Settings remembers the window size.", release.Notes);
    }

    [Theory]
    [InlineData("""{ "tag_name": "nightly", "html_url": "https://github.com/x/y", "published_at": "2026-12-02T10:15:00Z" }""")]
    [InlineData("""{ "tag_name": "v2.1.0", "html_url": "https://github.com/x/y", "published_at": "2026-12-02T10:15:00Z", "draft": true }""")]
    [InlineData("""{ "tag_name": "v2.1.0", "html_url": "https://github.com/x/y", "published_at": "2026-12-02T10:15:00Z", "prerelease": true }""")]
    [InlineData("""{ "tag_name": "v2.1.0", "published_at": "2026-12-02T10:15:00Z" }""")]
    [InlineData("""{ "tag_name": "v2.1.0", "html_url": "http://github.com/x/y", "published_at": "2026-12-02T10:15:00Z" }""")]
    [InlineData("""{ "tag_name": "v2.1.0", "html_url": "https://example.com/release", "published_at": "2026-12-02T10:15:00Z" }""")]
    // Only this project's own release pages, on the standard port and without a user name.
    [InlineData("""{ "tag_name": "v2.1.0", "html_url": "https://github.com/someone/else/releases/tag/v2.1.0", "published_at": "2026-12-02T10:15:00Z" }""")]
    [InlineData("""{ "tag_name": "v2.1.0", "html_url": "https://github.com:8443/kkolodziejczak/privatetype/releases/tag/v2.1.0", "published_at": "2026-12-02T10:15:00Z" }""")]
    [InlineData("""{ "tag_name": "v2.1.0", "html_url": "https://user@github.com/kkolodziejczak/privatetype/releases/tag/v2.1.0", "published_at": "2026-12-02T10:15:00Z" }""")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("123")]
    public void Offers_nothing_for_a_release_it_cannot_use(string json)
    {
        Assert.Null(LatestRelease.FromGitHubJson(json));
    }

    // GitHub writes the owner and project with capitals; the page is the same.
    [Fact]
    public void Accepts_the_project_page_however_it_is_capitalized()
    {
        var release = LatestRelease.FromGitHubJson(GitHubJson.Replace("kkolodziejczak/privatetype", "kkolodziejczak/PrivateType"));

        Assert.NotNull(release);
    }

    // Notes far longer than any release needs are cut, so an odd answer cannot fill the window or memory.
    [Fact]
    public void Keeps_at_most_the_first_twenty_thousand_characters_of_the_notes()
    {
        var json = GitHubJson.Replace("## Fixes\\n\\n- Settings remembers the window size.", new string('a', 50_000));

        Assert.Equal(new string('a', LatestRelease.MaxNotesLength), LatestRelease.FromGitHubJson(json)!.Notes);
    }

    [Theory]
    [InlineData("2.0.0.0", null, true)]
    [InlineData("2.0.0.0", "2.0.5", true)]
    [InlineData("2.0.0.0", "2.1.0", false)]
    [InlineData("2.1.0.0", null, false)]
    [InlineData("2.2.0.0", null, false)]
    public void Offers_only_a_newer_version_that_was_not_skipped(string running, string? skipped, bool offered)
    {
        var release = LatestRelease.FromGitHubJson(GitHubJson)!;

        Assert.Equal(offered, release.IsOfferedTo(Version.Parse(running), skipped));
    }

    [Fact]
    public void Checks_on_the_first_start_ever()
    {
        Assert.True(UpdateSchedule.IsDue(lastChecked: null, Now));
    }

    // Once per calendar day on the person's clock: a check late last night does not hold back this morning's start.
    [Fact]
    public void Checks_on_the_first_start_of_each_local_day()
    {
        var warsaw = TimeSpan.FromHours(1);
        var thisMorning = new DateTimeOffset(2026, 12, 3, 8, 0, 0, warsaw);

        Assert.True(UpdateSchedule.IsDue(new DateTimeOffset(2026, 12, 2, 23, 0, 0, warsaw), thisMorning));
        Assert.False(UpdateSchedule.IsDue(new DateTimeOffset(2026, 12, 3, 0, 30, 0, warsaw), thisMorning));
    }

    // The saved time is in UTC; the day it fell on is judged by the person's clock.
    [Fact]
    public void Judges_the_day_of_the_last_check_by_the_local_clock()
    {
        var thisMorning = new DateTimeOffset(2026, 12, 3, 8, 0, 0, TimeSpan.FromHours(1));
        var justAfterLocalMidnight = new DateTimeOffset(2026, 12, 2, 23, 30, 0, TimeSpan.Zero);

        Assert.False(UpdateSchedule.IsDue(justAfterLocalMidnight, thisMorning));
    }

    // A clock set back would otherwise postpone the next check until it catches up again.
    [Fact]
    public void Checks_again_when_the_last_check_is_in_the_future()
    {
        Assert.True(UpdateSchedule.IsDue(Now + TimeSpan.FromHours(2), Now));
    }
}
