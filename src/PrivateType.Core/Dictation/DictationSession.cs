using System.Diagnostics;
using System.Threading.Channels;

namespace PrivateType.Core.Dictation;

public sealed class DictationSession : IAsyncDisposable
{
    private static readonly TimeSpan DefaultFinalizationTimeout = TimeSpan.FromSeconds(15);
    private readonly IAudioCapture capture;
    private readonly ISpeechRecognizer recognizer;
    private readonly ForegroundTargetGuard targetGuard;
    private readonly ITextInjector injector;
    private readonly IDictationDiagnostics diagnostics;
    private readonly TimeSpan finalizationTimeout;
    private readonly Func<string, string>? correctText;
    private readonly string? keptTextHint;
    private readonly string sessionId = Guid.NewGuid().ToString("N");
    private readonly Channel<ReadOnlyMemory<byte>> pcmFrames = Channel.CreateBounded<ReadOnlyMemory<byte>>(new BoundedChannelOptions(32)
    {
        FullMode = BoundedChannelFullMode.Wait,
        SingleReader = true,
        SingleWriter = false
    });
    private readonly CancellationTokenSource cancellation = new();
    private readonly SemaphoreSlim operationGate = new(1, 1);
    // The latest preview, shown while recording, and the final text the recognizer sends once.
    private string previewText = string.Empty;
    private string finalText = string.Empty;
    private Task? pcmPump;
    private Task? updatePump;
    private Failed? failure;
    private double audioLevel;
    private long recordedBytes;
    // True from the moment the microphone starts until it has stopped, so audio still in flight
    // when the shortcut is released belongs to the dictation.
    private volatile bool capturing;
    private bool started;
    private bool cleanedUp;
    private string phase = "created";

    public DictationSession(
        IAudioCapture capture,
        ISpeechRecognizer recognizer,
        ForegroundTargetGuard targetGuard,
        ITextInjector injector,
        TimeSpan? finalizationTimeout = null,
        IDictationDiagnostics? diagnostics = null,
        Func<string, string>? correctText = null,
        string? keptTextHint = null)
    {
        this.correctText = correctText;
        this.keptTextHint = keptTextHint;
        this.capture = capture;
        this.recognizer = recognizer;
        this.targetGuard = targetGuard;
        this.injector = injector;
        this.finalizationTimeout = finalizationTimeout ?? DefaultFinalizationTimeout;
        this.diagnostics = diagnostics ?? NullDictationDiagnostics.Instance;
    }

    public DictationState State { get; private set; } = DictationState.Ready;

    public event Action<DictationPresentation>? PresentationChanged;
    public event Action<AudioMeter>? AudioMeterChanged;
    public event Action<Exception>? Faulted;

    // Raised once with the recognized text, whether or not insertion succeeds. The quick-teach
    // buffer and the in-memory dictation history consume it; the session itself keeps no transcript.
    public event Action<FinalizedDictation>? Finalized;

    // Raised once after release, as soon as the microphone has stopped, so a sound played from here
    // cannot reach the dictation. Carries how long the user spoke.
    public event Action<TimeSpan>? FinalizingStarted;

    // Raised after a successful finalization with how long the user spoke and how long the text took.
    public event Action<TimeSpan, TimeSpan>? FinalizingCompleted;

    internal const int PcmBytesPerSecond = 16_000 * sizeof(short);

    public TimeSpan RecordedDuration => TimeSpan.FromSeconds(Interlocked.Read(ref recordedBytes) / (double)PcmBytesPerSecond);

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        return RunSerializedAsync(() => StartCoreAsync(cancellationToken));
    }

    private async Task StartCoreAsync(CancellationToken cancellationToken)
    {
        if (started)
            throw new InvalidOperationException("A dictation session can be started only once.");

        started = true;
        Diagnose("session.started");
        targetGuard.Capture();
        capture.PcmAvailable += QueuePcmAsync;
        capture.Faulted += ReportMicrophoneFailure;

        try
        {
            await recognizer.StartAsync(cancellationToken);
            pcmPump = PumpPcmAsync();
            updatePump = PumpUpdatesAsync();
            phase = "capture.start";
            capturing = true;
            await capture.StartAsync(cancellationToken);
            phase = "recording";
            Publish(DictationState.Recording);
        }
        catch (Exception exception)
        {
            ReportFailure(exception, FailureAt(phase));
            throw;
        }
    }

    public Task StopAsync()
    {
        return RunSerializedAsync(StopCoreAsync);
    }

    private async Task StopCoreAsync()
    {
        if (!started || cleanedUp)
            return;

        var finalizing = State == DictationState.Recording;
        if (finalizing)
            Publish(DictationState.Finalizing);

        var finalizingSince = Stopwatch.GetTimestamp();
        try
        {
            await FinishDictationAsync(finalizing);
        }
        catch (Exception exception)
        {
            ReportFailure(exception, FailureAt(phase));
        }
        finally
        {
            await CleanupAsync();
            PublishStopped(finalizing, finalizingSince);
        }
    }

    private async Task FinishDictationAsync(bool finalizing)
    {
        // Transcribing takes longer the longer the user spoke, so each recorded second adds a second to the limit.
        var timeout = finalizationTimeout + RecordedDuration;
        var deadline = DateTimeOffset.UtcNow + timeout;
        Diagnose("session.finalizing", ("timeoutMilliseconds", timeout.TotalMilliseconds));
        phase = "capture.stop";
        await capture.StopAsync(CancellationToken.None);
        capturing = false;
        pcmFrames.Writer.TryComplete();
        if (finalizing && failure is null)
            FinalizingStarted?.Invoke(RecordedDuration);
        phase = "pcm.drain";
        await AwaitPumpBeforeDeadlineAsync(pcmPump, deadline);

        if (failure is null)
            await CompleteRecognitionAsync(deadline);
    }

    private async Task CompleteRecognitionAsync(DateTimeOffset deadline)
    {
        phase = "recognizer.complete";
        await recognizer.CompleteAsync(cancellation.Token).WaitAsync(GetRemainingTime(deadline));
        phase = "recognizer.updates";
        await AwaitPumpBeforeDeadlineAsync(updatePump, deadline);
        phase = "text.inject";
        InjectFinalText();
        Diagnose("session.completed");
    }

    private void PublishStopped(bool finalizing, long finalizingSince)
    {
        if (finalizing && failure is null)
            FinalizingCompleted?.Invoke(RecordedDuration, Stopwatch.GetElapsedTime(finalizingSince));
        Publish(failure is null ? DictationState.Ready : DictationState.Error, failure?.Error.Message);
    }

    private void InjectFinalText()
    {
        var text = finalText;
        finalText = string.Empty;
        previewText = string.Empty;
        if (text.Length == 0)
        {
            Diagnose("injection.skipped", ("reason", "empty-transcript"));
            return;
        }

        text = Correct(text);
        var inserted = false;
        try
        {
            var eligibility = targetGuard.GetEligibility();
            if (eligibility != TargetEligibility.Eligible)
            {
                Diagnose("injection.skipped", ("reason", "target-ineligible"), ("targetEligibility", eligibility), ("characters", text.Length));
                Publish(DictationState.Finalizing, provisionalText: text, message: TargetCancellationMessage(eligibility, keptTextHint), notInserted: eligibility);
                return;
            }

            Diagnose("injection.started", ("characters", text.Length));
            injector.Inject(text);
            inserted = true;
            Diagnose("injection.completed", ("characters", text.Length));
        }
        finally
        {
            Finalized?.Invoke(new FinalizedDictation(text) { Inserted = inserted });
        }
    }

    // A failed correction must never lose the dictation, so the recognized text is kept.
    private string Correct(string text)
    {
        if (correctText is null)
            return text;

        try
        {
            var corrected = correctText(text);
            if (!string.Equals(corrected, text, StringComparison.Ordinal))
                Diagnose("text.corrected");
            return corrected.Length == 0 ? text : corrected;
        }
        catch (Exception exception)
        {
            Diagnose("text.correction.failed", exception);
            return text;
        }
    }

    internal static string TargetCancellationMessage(TargetEligibility eligibility, string? keptTextHint = null)
    {
        var message = eligibility switch
        {
            TargetEligibility.Changed => "Text not inserted: the active window changed.",
            TargetEligibility.Ineligible => "Text not inserted: the window does not accept input from PrivateType.",
            _ => "Text not inserted: the original window is no longer available."
        };
        return keptTextHint is null ? message : $"{message} {keptTextHint}";
    }

    public async ValueTask DisposeAsync()
    {
        await RunSerializedAsync(CleanupAsync);
        cancellation.Dispose();
        operationGate.Dispose();
    }

    private Task RunSerializedAsync(Func<Task> operation)
    {
        return RunAsync();

        async Task RunAsync()
        {
            await operationGate.WaitAsync();
            try
            {
                await operation();
            }
            finally
            {
                operationGate.Release();
            }
        }
    }

    private async ValueTask QueuePcmAsync(ReadOnlyMemory<byte> pcm)
    {
        if (!capturing)
            return;

        Interlocked.Add(ref recordedBytes, pcm.Length);
        var meter = AudioSpectrumAnalyzer.Analyze(pcm.Span);
        Volatile.Write(ref audioLevel, meter.Level);
        AudioMeterChanged?.Invoke(meter);
        try
        {
            await pcmFrames.Writer.WriteAsync(pcm, cancellation.Token);
        }
        catch (ChannelClosedException) when (!capturing || cancellation.IsCancellationRequested)
        {
        }
    }

    private async Task PumpPcmAsync()
    {
        try
        {
            await foreach (var pcm in pcmFrames.Reader.ReadAllAsync(cancellation.Token))
                await recognizer.PushPcmAsync(pcm, cancellation.Token);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            ReportFailure(exception, DictationFailure.Transcription);
            throw;
        }
    }

    private async Task PumpUpdatesAsync()
    {
        try
        {
            await foreach (var update in recognizer.ReadUpdatesAsync(cancellation.Token))
            {
                if (update.IsFinal)
                {
                    finalText = update.Text;
                    previewText = string.Empty;
                }
                else
                {
                    previewText = update.Text;
                }
                Publish(State, previewText);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            ReportFailure(exception, DictationFailure.Transcription);
            throw;
        }
    }

    private static TimeSpan GetRemainingTime(DateTimeOffset deadline)
    {
        var remaining = deadline - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
            throw new TimeoutException("Dictation finalization exceeded its deadline.");

        return remaining;
    }

    private static async Task AwaitPumpBeforeDeadlineAsync(Task? pump, DateTimeOffset deadline)
    {
        if (pump is null)
            return;

        await pump.WaitAsync(GetRemainingTime(deadline));
    }

    private async Task AwaitPumpDuringCleanupAsync(Task? pump)
    {
        if (pump is null)
            return;

        try
        {
            await pump;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            ReportFailure(exception, DictationFailure.Transcription);
        }
    }

    private void ReportMicrophoneFailure(Exception exception) => ReportFailure(exception, DictationFailure.Microphone);

    // The step the dictation was in decides what failed: every step but the microphone's and the
    // insertion belongs to the speech engine.
    private static DictationFailure FailureAt(string phase) => phase switch
    {
        "capture.start" or "capture.stop" => DictationFailure.Microphone,
        "text.inject" => DictationFailure.Insertion,
        _ => DictationFailure.Transcription
    };

    // Only the first failure counts; what follows from it is not reported again.
    private void ReportFailure(Exception exception, DictationFailure part)
    {
        if (Interlocked.CompareExchange(ref failure, new Failed(exception, part), null) is not null)
            return;

        Diagnose("session.failed", exception, ("phase", phase), ("state", State));
        capturing = false;
        cancellation.Cancel();
        pcmFrames.Writer.TryComplete(exception);
        Publish(DictationState.Error, message: exception.Message);
        Faulted?.Invoke(exception);
        _ = StopAsync();
    }

    private async Task CleanupAsync()
    {
        if (cleanedUp)
            return;

        cleanedUp = true;
        capturing = false;
        capture.PcmAvailable -= QueuePcmAsync;
        capture.Faulted -= ReportMicrophoneFailure;
        pcmFrames.Writer.TryComplete();
        cancellation.Cancel();

        try
        {
            await capture.StopAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            ReportFailure(exception, DictationFailure.Microphone);
        }

        await AwaitPumpDuringCleanupAsync(pcmPump);
        await AwaitPumpDuringCleanupAsync(updatePump);
        await capture.DisposeAsync();
        await recognizer.DisposeAsync();
    }

    private void Publish(DictationState state, string? provisionalText = null, string? message = null, TargetEligibility? notInserted = null)
    {
        State = state;
        if (state != DictationState.Recording)
            Diagnose("session.state", ("state", state));
        var failed = state == DictationState.Error ? Volatile.Read(ref failure)?.Part : null;
        PresentationChanged?.Invoke(new DictationPresentation(state, provisionalText ?? previewText, message, Volatile.Read(ref audioLevel), notInserted, failed));
    }

    private sealed record Failed(Exception Error, DictationFailure Part);

    private void Diagnose(string eventName, params (string Name, object? Value)[] properties) =>
        Diagnose(eventName, null, properties);

    private void Diagnose(string eventName, Exception? error, params (string Name, object? Value)[] properties)
    {
        try
        {
            diagnostics.Record(DictationDiagnostic.Create(sessionId, eventName, error, properties));
        }
        catch
        {
        }
    }
}
