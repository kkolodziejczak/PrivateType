using PrivateType.Core.Dictation;

namespace PrivateType.App.Diagnostics;

internal enum DiagnosticSeverity { Information, Warning, Error }

internal sealed record DiagnosticEntry(DateTimeOffset Timestamp, DiagnosticSeverity Severity, string EventName, string SessionId, IReadOnlyDictionary<string, string> Details, string? ErrorType, string? ErrorCode);

public sealed class InMemoryDiagnostics : IDictationDiagnostics
{
    internal const int Capacity = 200;
    private readonly object gate = new();
    private readonly Queue<DiagnosticEntry> entries = new();

    public void Record(DictationDiagnostic diagnostic)
    {
        lock (gate)
        {
            if (entries.Count == Capacity)
                entries.Dequeue();
            entries.Enqueue(CreateEntry(diagnostic));
        }
    }

    internal IReadOnlyList<DiagnosticEntry> Snapshot()
    {
        lock (gate)
            return entries.Reverse().ToArray();
    }

    internal void Clear()
    {
        lock (gate)
            entries.Clear();
    }

    // Only details known to hold states, counts, timings, versions or type names are kept, never dictated text or paths.
    private static readonly HashSet<string> KeptDetails = new(StringComparer.Ordinal)
    {
        "phase", "state", "targetEligibility", "characters", "timeoutMilliseconds", "minutes", "source", "foreground", "reason", "heldForeground",
        "recordedSeconds", "predictedSeconds", "tookSeconds", "announced", "backend", "usingGpu",
        "attempt", "afterPressSeconds", "modelLoading", "audioSeconds", "error", "latest", "version", "closed"
    };

    private static DiagnosticEntry CreateEntry(DictationDiagnostic diagnostic)
    {
        var details = diagnostic.Details
            .Where(pair => KeptDetails.Contains(pair.Key))
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        var severity = diagnostic.Error is not null ? DiagnosticSeverity.Error
            : diagnostic.EventName.Contains("skipped", StringComparison.Ordinal) || diagnostic.EventName.Contains("failed", StringComparison.Ordinal) ? DiagnosticSeverity.Warning
            : DiagnosticSeverity.Information;
        return new(diagnostic.Timestamp, severity, diagnostic.EventName, diagnostic.SessionId, details,
            diagnostic.Error?.GetType().Name, diagnostic.Error is null ? null : $"0x{diagnostic.Error.HResult:X8}");
    }
}
