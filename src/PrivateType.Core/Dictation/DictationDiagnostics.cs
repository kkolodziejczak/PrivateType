namespace PrivateType.Core.Dictation;

public sealed record DictationDiagnostic(
    string SessionId,
    DateTimeOffset Timestamp,
    string EventName,
    IReadOnlyDictionary<string, string> Details,
    Exception? Error = null)
{
    // Stamped now, with each detail written the same way on every machine.
    public static DictationDiagnostic Create(string sessionId, string eventName, Exception? error = null, params (string Name, object? Value)[] details)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in details)
            values[name] = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        return new(sessionId, DateTimeOffset.UtcNow, eventName, values.AsReadOnly(), error);
    }
}

public interface IDictationDiagnostics
{
    void Record(DictationDiagnostic diagnostic);
}

internal sealed class NullDictationDiagnostics : IDictationDiagnostics
{
    public static NullDictationDiagnostics Instance { get; } = new();

    public void Record(DictationDiagnostic diagnostic)
    {
    }
}
