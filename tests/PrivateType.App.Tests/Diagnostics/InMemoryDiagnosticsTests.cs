using Xunit;
using PrivateType.App.Diagnostics;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Tests.Diagnostics;

public sealed class InMemoryDiagnosticsTests
{
    [Fact]
    public void Keeps_dictated_text_and_paths_out_of_a_recorded_failure()
    {
        var log = new InMemoryDiagnostics();
        log.Record(new DictationDiagnostic("session-1", DateTimeOffset.UtcNow, "session.failed",
            new Dictionary<string, string> { ["phase"] = "text.inject", ["secret"] = "dictated secret" },
            new InvalidOperationException("C:\\Users\\secret")));

        var entry = Assert.Single(log.Snapshot());
        var row = DiagnosticRow.From(entry, TimeZoneInfo.Utc);

        Assert.Equal(new Dictionary<string, string> { ["phase"] = "text.inject" }, entry.Details);
        Assert.Equal("InvalidOperationException", entry.ErrorType);
        Assert.Equal("session.failed phase=text.inject InvalidOperationException 0x80131509", row.Raw);
        Assert.DoesNotContain("secret", row.SpokenName, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("C:\\Users", row.SpokenName, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Keeps_the_newest_two_hundred_entries_until_cleared()
    {
        var log = new InMemoryDiagnostics();
        for (var index = 0; index < 205; index++)
            log.Record(new DictationDiagnostic("session-1", DateTimeOffset.UtcNow, $"session.state.{index}", new Dictionary<string, string>()));

        var entries = log.Snapshot();

        Assert.Equal(Enumerable.Range(5, 200).Reverse().Select(index => $"session.state.{index}"), entries.Select(entry => entry.EventName));
        log.Clear();
        Assert.Empty(log.Snapshot());
    }

    [Fact]
    public void Keeps_the_timings_behind_the_transcribing_cue()
    {
        var log = new InMemoryDiagnostics();
        log.Record(new DictationDiagnostic("application", DateTimeOffset.UtcNow, "cue.transcribing", new Dictionary<string, string>
        {
            ["recordedSeconds"] = "21.4",
            ["predictedSeconds"] = "1.7",
            ["announced"] = "True"
        }));
        log.Record(new DictationDiagnostic("application", DateTimeOffset.UtcNow, "transcription.timed", new Dictionary<string, string>
        {
            ["recordedSeconds"] = "21.4",
            ["tookSeconds"] = "1.78"
        }));

        var entries = log.Snapshot().ToDictionary(entry => entry.EventName, entry => entry.Details);

        Assert.Equal(new Dictionary<string, string> { ["recordedSeconds"] = "21.4", ["predictedSeconds"] = "1.7", ["announced"] = "True" }, entries["cue.transcribing"]);
        Assert.Equal(new Dictionary<string, string> { ["recordedSeconds"] = "21.4", ["tookSeconds"] = "1.78" }, entries["transcription.timed"]);
    }

    // Counts, timings, versions and error type names: what the app records, and nothing a person said.
    [Theory]
    [InlineData("attempt", "2")]
    [InlineData("afterPressSeconds", "0.42")]
    [InlineData("modelLoading", "True")]
    [InlineData("audioSeconds", "12.3")]
    [InlineData("error", "InvalidOperationException")]
    [InlineData("latest", "2.1.0")]
    [InlineData("version", "2.1.0")]
    [InlineData("closed", "1")]
    public void Keeps_every_detail_the_app_records(string key, string value)
    {
        var log = new InMemoryDiagnostics();
        log.Record(new DictationDiagnostic("application", DateTimeOffset.UtcNow, "detail.kept", new Dictionary<string, string> { [key] = value }));

        Assert.Equal(new Dictionary<string, string> { [key] = value }, log.Snapshot().Single().Details);
    }

    [Fact]
    public void Shows_an_entry_on_the_persons_clock_and_names_it_for_a_screen_reader()
    {
        var log = new InMemoryDiagnostics();
        log.Record(new DictationDiagnostic("session-1", new DateTimeOffset(2026, 10, 2, 11, 58, 7, TimeSpan.Zero), "injection.skipped", new Dictionary<string, string>
        {
            ["reason"] = "empty-transcript"
        }));
        var twoHoursAhead = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(2), "test", "test");

        var row = DiagnosticRow.From(log.Snapshot().Single(), twoHoursAhead);

        Assert.Equal("13:58:07", row.Time);
        Assert.Equal(DiagnosticSeverity.Warning, row.Severity);
        Assert.Equal("No words were recognized, so nothing was typed", row.Title);
        Assert.Equal("injection.skipped reason=empty-transcript", row.Raw);
        Assert.Equal("Warning, 13:58, No words were recognized, so nothing was typed, injection.skipped reason=empty-transcript", row.SpokenName);
    }

    [Fact]
    public void Titles_an_unknown_event_by_its_name_and_keeps_an_errors_type_and_code_in_the_raw_line()
    {
        var log = new InMemoryDiagnostics();
        log.Record(new DictationDiagnostic("application", DateTimeOffset.UtcNow, "cue.skipped", new Dictionary<string, string> { ["source"] = "ready" }));
        log.Record(new DictationDiagnostic("e8802c", DateTimeOffset.UtcNow, "session.failed", new Dictionary<string, string> { ["phase"] = "capture.start" }, new InvalidOperationException("synthetic")));

        var rows = log.Snapshot().Select(entry => DiagnosticRow.From(entry, TimeZoneInfo.Utc)).ToArray();

        Assert.Equal("The microphone couldn't start recording", rows[0].Title);
        Assert.Equal(DiagnosticSeverity.Error, rows[0].Severity);
        Assert.Equal("session.failed phase=capture.start InvalidOperationException 0x80131509", rows[0].Raw);
        Assert.Equal("cue skipped", rows[1].Title);
        Assert.Null(rows[1].NextStep);
    }
}
