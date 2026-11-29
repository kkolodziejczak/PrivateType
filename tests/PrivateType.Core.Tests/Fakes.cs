using System.Threading.Channels;
using PrivateType.Core.Dictation;

namespace PrivateType.Core.Tests;

internal sealed class FakeCapture : IAudioCapture
{
    public event Func<ReadOnlyMemory<byte>, ValueTask>? PcmAvailable;
    public event Action<Exception>? Faulted;

    public bool Started { get; private set; }
    public bool Stopped { get; private set; }
    public bool Disposed { get; private set; }
    public TaskCompletionSource DisposedSignal { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource StartEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource? StartGate { get; set; }
    public Exception? StartFailure { get; set; }
    public Exception? StopFailure { get; set; }
    // Runs as the microphone starts, to observe what else has happened by then.
    public Action? Starting { get; set; }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        Starting?.Invoke();
        StartEntered.TrySetResult();
        if (StartGate is not null)
            await StartGate.Task.WaitAsync(cancellationToken);
        if (StartFailure is not null)
            throw StartFailure;
        Started = true;
    }

    // Audio a real microphone still delivers while it stops.
    public byte[]? DeliveredWhileStopping { get; set; }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (!Stopped && DeliveredWhileStopping is { } pcm)
            await EmitAsync(pcm);
        Stopped = true;
        if (StopFailure is not null)
            throw StopFailure;
    }

    public async Task EmitAsync(params byte[] pcm)
    {
        var handler = PcmAvailable;
        if (handler is not null)
            await handler(pcm);
    }

    public void Fail(Exception exception)
    {
        Faulted?.Invoke(exception);
    }

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        DisposedSignal.TrySetResult();
        return ValueTask.CompletedTask;
    }
}

internal sealed class FakeRecognizer : ISpeechRecognizer
{
    private readonly Channel<TranscriptUpdate> updates = Channel.CreateUnbounded<TranscriptUpdate>();

    public List<TranscriptUpdate> CompletionUpdates { get; } = [];
    public bool BlockPushUntilCancellation { get; set; }
    public bool Disposed { get; private set; }
    public TaskCompletionSource DisposedSignal { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public long ReceivedPcmBytes => Interlocked.Read(ref receivedPcmBytes);
    private long receivedPcmBytes;
    public TaskCompletionSource PushStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    // When set, the first push waits for it, as a recognizer busy with earlier audio would.
    public TaskCompletionSource? FirstPushGate { get; set; }
    public TaskCompletionSource CompleteStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource? CompleteGate { get; set; }
    public TimeSpan CompletionDelay { get; set; }
    public Exception? StartFailure { get; set; }
    public Exception? PushFailure { get; set; }
    // Thrown by the final pass, as an engine that can't transcribe the held audio would.
    public Exception? CompleteFailure { get; set; }
    private readonly List<string> calls = [];

    // Pushes ("push 1,2,3"), "complete" and "dispose", in the order they began.
    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (calls)
                return calls.ToArray();
        }
    }

    public bool Started { get; private set; }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        Started = true;
        if (StartFailure is not null)
            throw StartFailure;
        return Task.CompletedTask;
    }

    public async Task PushPcmAsync(ReadOnlyMemory<byte> pcm16KhzMono, CancellationToken cancellationToken)
    {
        Interlocked.Add(ref receivedPcmBytes, pcm16KhzMono.Length);
        bool first;
        lock (calls)
        {
            first = !calls.Any(call => call.StartsWith("push", StringComparison.Ordinal));
            calls.Add($"push {string.Join(',', pcm16KhzMono.ToArray())}");
        }
        PushStarted.TrySetResult();
        if (PushFailure is not null)
            throw PushFailure;
        if (first && FirstPushGate is not null)
            await FirstPushGate.Task.WaitAsync(cancellationToken);
        if (BlockPushUntilCancellation)
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    public async Task CompleteAsync(CancellationToken cancellationToken)
    {
        Record("complete");
        CompleteStarted.TrySetResult();
        if (CompleteGate is not null)
            await CompleteGate.Task.WaitAsync(cancellationToken);
        if (CompletionDelay > TimeSpan.Zero)
            await Task.Delay(CompletionDelay, cancellationToken);
        if (CompleteFailure is not null)
            throw CompleteFailure;

        foreach (var update in CompletionUpdates)
            updates.Writer.TryWrite(update);
        updates.Writer.TryComplete();
    }

    public async IAsyncEnumerable<TranscriptUpdate> ReadUpdatesAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var update in updates.Reader.ReadAllAsync(cancellationToken))
            yield return update;
    }

    // A preview of the audio held so far, as a recognizer sends while the user is still speaking.
    public void Preview(string text)
    {
        updates.Writer.TryWrite(new TranscriptUpdate(text, IsFinal: false));
    }

    public void Fail(Exception exception)
    {
        updates.Writer.TryComplete(exception);
    }

    public ValueTask DisposeAsync()
    {
        Record("dispose");
        Disposed = true;
        DisposedSignal.TrySetResult();
        return ValueTask.CompletedTask;
    }

    private void Record(string call)
    {
        lock (calls)
            calls.Add(call);
    }
}

internal sealed class FakeForegroundTarget(TargetEligibility eligibility = TargetEligibility.Eligible) : IForegroundTarget
{
    public TargetEligibility Eligibility { get; set; } = eligibility;

    public DictationTarget Capture() => new("original-window");

    public TargetEligibility GetEligibility(DictationTarget target) => Eligibility;
}

internal sealed class FakeInjector : ITextInjector
{
    public List<string> Texts { get; } = [];
    public Exception? Failure { get; set; }

    public void Inject(string text)
    {
        if (Failure is not null)
            throw Failure;

        Texts.Add(text);
    }
}

internal static class TestAudio
{
    // 16 kHz mono 16-bit PCM, the format the microphone delivers.
    public static byte[] Tone(double frequency, int sampleCount = 1_024)
    {
        var pcm = new byte[sampleCount * 2];
        for (var index = 0; index < sampleCount; index++)
        {
            var sample = (short)(Math.Sin((2 * Math.PI * frequency * index) / 16_000) * short.MaxValue * 0.7);
            pcm[index * 2] = (byte)sample;
            pcm[(index * 2) + 1] = (byte)(sample >> 8);
        }

        return pcm;
    }
}

internal sealed class FakeDiagnostics : IDictationDiagnostics
{
    public List<DictationDiagnostic> Entries { get; } = [];

    public void Record(DictationDiagnostic diagnostic) => Entries.Add(diagnostic);
}
