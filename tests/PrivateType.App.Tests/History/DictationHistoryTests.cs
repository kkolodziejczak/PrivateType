using Xunit;
using PrivateType.App.History;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Tests.History;

public sealed class DictationHistoryTests
{
    [Fact]
    public void Describes_age_and_insertion_outcome()
    {
        var now = new DateTimeOffset(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);
        var entry = new DictationHistoryEntry(1, "  Ala\nma   kota ", now.AddMinutes(-3), Inserted: false);

        var item = DictationHistoryItem.From(entry, now, TimeZoneInfo.Utc);

        Assert.Equal("Ala ma kota", item.Preview);
        Assert.Equal("3 min ago", item.Details);
        Assert.True(item.ShowNotInserted);
    }

    [Theory]
    [InlineData(0, "Just now")]
    [InlineData(59, "Just now")]
    [InlineData(60, "1 min ago")]
    [InlineData(59 * 60, "59 min ago")]
    [InlineData(2 * 60 * 60, "10:00")]
    [InlineData(13 * 60 * 60, "1 Oct, 23:00")]
    public void Ages_read_as_relative_minutes_then_clock_time(int secondsAgo, string expected)
    {
        var now = new DateTimeOffset(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);

        Assert.Equal(expected, DictationHistoryItem.Age(now.AddSeconds(-secondsAgo), now, TimeZoneInfo.Utc));
    }

    private const nint PreviousApp = 100, List = 200, OtherApp = 300;

    [Fact]
    public void List_that_never_got_the_foreground_stays_open_while_the_previous_app_keeps_it()
    {
        var dismissal = new HistoryDismissal(PreviousApp);

        Assert.False(dismissal.ShouldClose(PreviousApp, List));
        Assert.False(dismissal.ShouldClose(nint.Zero, List));
    }

    [Fact]
    public void List_closes_when_it_loses_the_foreground_it_held()
    {
        var dismissal = new HistoryDismissal(PreviousApp);

        Assert.False(dismissal.ShouldClose(List, List));
        Assert.False(dismissal.ShouldClose(nint.Zero, List));
        Assert.True(dismissal.ShouldClose(PreviousApp, List));
    }

    [Fact]
    public void List_closes_when_another_app_takes_the_foreground_even_if_it_never_held_it()
    {
        var dismissal = new HistoryDismissal(PreviousApp);

        Assert.True(dismissal.ShouldClose(OtherApp, List));
    }

    [Fact]
    public void List_opened_without_a_foreground_window_waits_on_the_first_app_that_takes_it()
    {
        var dismissal = new HistoryDismissal(nint.Zero);

        Assert.False(dismissal.ShouldClose(PreviousApp, List));
        Assert.False(dismissal.ShouldClose(PreviousApp, List));
        Assert.True(dismissal.ShouldClose(OtherApp, List));
    }
}
