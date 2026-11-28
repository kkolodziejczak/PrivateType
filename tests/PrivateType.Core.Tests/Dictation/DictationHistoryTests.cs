using Xunit;
using PrivateType.Core.Dictation;

namespace PrivateType.Core.Tests.Dictation;

public sealed class DictationHistoryTests
{
    private readonly ManualClock clock = new(new DateTimeOffset(2026, 10, 2, 12, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Keeps_dictations_newest_first_with_their_insertion_outcome()
    {
        var history = new DictationHistory(clock);

        history.Add(new FinalizedDictation("first"));
        clock.Advance(TimeSpan.FromMinutes(1));
        history.Add(new FinalizedDictation("second") { Inserted = false });

        var entries = history.Snapshot();
        Assert.Equal(["second", "first"], entries.Select(entry => entry.Text));
        Assert.False(entries[0].Inserted);
        Assert.True(entries[1].Inserted);
        Assert.Equal(clock.GetUtcNow(), entries[0].FinishedAt);
    }

    [Fact]
    public void Ignores_blank_text()
    {
        var history = new DictationHistory(clock);

        history.Add(new FinalizedDictation("   "));

        Assert.Empty(history.Snapshot());
    }

    [Fact]
    public void Keeps_entries_until_exit_regardless_of_age()
    {
        var history = new DictationHistory(clock);
        history.Add(new FinalizedDictation("old"));

        clock.Advance(TimeSpan.FromDays(3));

        Assert.Single(history.Snapshot());
    }

    [Theory]
    [InlineData(DictationHistoryRetentions.OneHour, 60)]
    [InlineData(DictationHistoryRetentions.FifteenMinutes, 15)]
    public void Drops_entries_older_than_the_retention(string retention, int minutes)
    {
        var history = new DictationHistory(clock) { Retention = retention };
        history.Add(new FinalizedDictation("expires"));
        clock.Advance(TimeSpan.FromMinutes(minutes - 1));
        history.Add(new FinalizedDictation("stays"));

        clock.Advance(TimeSpan.FromMinutes(2));

        Assert.Equal(["stays"], history.Snapshot().Select(entry => entry.Text));
    }

    [Fact]
    public void Shortening_the_retention_drops_expired_entries_immediately()
    {
        var history = new DictationHistory(clock);
        history.Add(new FinalizedDictation("two hours old"));
        clock.Advance(TimeSpan.FromHours(2));
        history.Add(new FinalizedDictation("fresh"));

        history.Retention = DictationHistoryRetentions.OneHour;
        // Going back to keeping everything must not bring back what the shorter retention dropped.
        history.Retention = DictationHistoryRetentions.UntilExit;

        Assert.Equal(["fresh"], history.Snapshot().Select(entry => entry.Text));
    }

    [Fact]
    public void Turning_history_off_clears_it_and_stops_recording()
    {
        var history = new DictationHistory(clock);
        history.Add(new FinalizedDictation("kept"));

        history.Retention = DictationHistoryRetentions.Off;
        history.Add(new FinalizedDictation("ignored"));
        Assert.False(history.IsEnabled);

        history.Retention = DictationHistoryRetentions.UntilExit;
        Assert.Empty(history.Snapshot());
    }

    [Fact]
    public void Keeps_at_most_the_newest_fifty_entries()
    {
        var history = new DictationHistory(clock);

        for (var index = 0; index < 55; index++)
            history.Add(new FinalizedDictation($"entry {index}"));

        var newestFifty = Enumerable.Range(5, 50).Reverse().Select(index => $"entry {index}");
        Assert.Equal(newestFifty, history.Snapshot().Select(entry => entry.Text));
    }

    [Fact]
    public void Removes_one_entry_or_clears_all_and_reports_changes()
    {
        var history = new DictationHistory(clock);
        history.Add(new FinalizedDictation("first"));
        history.Add(new FinalizedDictation("second"));
        var changes = 0;
        history.Changed += () => changes++;

        Assert.True(history.Remove(history.Snapshot()[1].Id));
        Assert.False(history.Remove(12345));
        Assert.Equal(["second"], history.Snapshot().Select(entry => entry.Text));

        history.Clear();
        history.Clear();

        Assert.Empty(history.Snapshot());
        Assert.Equal(2, changes);
    }

    [Fact]
    public void Keeps_an_entry_exactly_as_old_as_the_retention()
    {
        var history = new DictationHistory(clock) { Retention = DictationHistoryRetentions.OneHour };
        history.Add(new FinalizedDictation("an hour old"));

        clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(["an hour old"], history.Snapshot().Select(entry => entry.Text));
    }

    // The history window refreshes on Changed, so it must hear about every addition and expiry.
    [Fact]
    public void Reports_an_addition_and_an_expiry_but_not_a_prune_that_drops_nothing()
    {
        var history = new DictationHistory(clock) { Retention = DictationHistoryRetentions.FifteenMinutes };
        var changes = 0;
        history.Changed += () => changes++;

        history.Add(new FinalizedDictation("expires"));
        Assert.Equal(1, changes);

        history.Prune();
        Assert.Equal(1, changes);

        clock.Advance(TimeSpan.FromMinutes(16));
        history.Prune();
        Assert.Equal(2, changes);
        Assert.Empty(history.Snapshot());
    }

    [Fact]
    public void Rejects_an_unknown_retention()
    {
        var history = new DictationHistory(clock);

        Assert.Throws<ArgumentOutOfRangeException>(() => history.Retention = "forever");
    }

    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset now = now;

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan by) => now += by;
    }
}
