namespace PrivateType.Core.Dictation;

public enum DictationState
{
    Ready,
    Recording,
    Finalizing,
    Error
}

// A recognizer sends previews of the held audio while it is recorded, then one final text.
public sealed record TranscriptUpdate(string Text, bool IsFinal);

// The part of a dictation that failed, so the bubble names it and offers the step that fixes it.
public enum DictationFailure
{
    Microphone,
    Transcription,
    Insertion
}

// A dictation that wasn't inserted carries why (NotInserted) and its whole text (ProvisionalText), so the bubble can show and copy it.
// A failed one (State Error) carries the part that failed.
public sealed record DictationPresentation(
    DictationState State,
    string ProvisionalText,
    string? Message = null,
    double AudioLevel = 0,
    TargetEligibility? NotInserted = null,
    DictationFailure? Failure = null);

public sealed record AudioMeter(double Level, IReadOnlyList<double> Spectrum);

public sealed record DictationTarget(string Value)
{
    public static readonly DictationTarget None = new(string.Empty);
}

public enum TargetEligibility
{
    Eligible,
    Changed,
    Invalid,
    Ineligible
}

public interface ISpeechRecognizer : IAsyncDisposable
{
    Task StartAsync(CancellationToken cancellationToken);
    Task PushPcmAsync(ReadOnlyMemory<byte> pcm16KhzMono, CancellationToken cancellationToken);
    Task CompleteAsync(CancellationToken cancellationToken);
    IAsyncEnumerable<TranscriptUpdate> ReadUpdatesAsync(CancellationToken cancellationToken);
}

// Delivers 16 kHz, 16-bit mono PCM.
public interface IAudioCapture : IAsyncDisposable
{
    event Func<ReadOnlyMemory<byte>, ValueTask>? PcmAvailable;
    event Action<Exception>? Faulted;

    Task StartAsync(CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken);
}

public interface IForegroundTarget
{
    DictationTarget Capture();
    TargetEligibility GetEligibility(DictationTarget target);
}

public interface ITextInjector
{
    void Inject(string text);
}

public sealed record FinalizedDictation(string Text)
{
    // False when the text could not be put into the original window.
    public bool Inserted { get; init; } = true;
}
