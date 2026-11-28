using Xunit;
using PrivateType.App.Speech;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Tests.Speech;

// After release a dictation waits for the final pass, which the engine's single worker runs only after a
// preview it is still busy with; a pass that never finishes ends the dictation at its deadline.
public sealed class HeldDictationFinalizationTests
{
    [Fact]
    public async Task Inserts_the_text_when_the_final_pass_finishes_behind_a_preview_still_running_at_release()
    {
        var engine = new SingleWorkerEngine();
        var microphone = new FakeMicrophone();
        var injector = new RecordingInjector();
        await using var session = new DictationSession(
            microphone,
            new HeldAudioRecognizer(engine.TranscribeAsync, TimeSpan.FromMilliseconds(10)),
            new ForegroundTargetGuard(new SameWindow()),
            injector,
            finalizationTimeout: TimeSpan.FromSeconds(5));

        await session.StartAsync();
        await microphone.SpeakAsync(new byte[32_000]);
        await engine.PreviewRunning.WaitAsync(TimeSpan.FromSeconds(5));
        var release = session.StopAsync();
        await engine.FinalPassQueued.WaitAsync(TimeSpan.FromSeconds(5));
        // The preview keeps the worker for a while after release.
        await Task.Delay(300);
        engine.FinishPreview();
        await release.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(["Final text."], injector.Inserted);
        Assert.Equal(DictationState.Ready, session.State);
    }

    [Fact]
    public async Task Ends_the_dictation_without_inserting_when_the_final_pass_stalls_past_the_deadline()
    {
        var stalled = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var microphone = new FakeMicrophone();
        var injector = new RecordingInjector();
        await using var session = new DictationSession(
            microphone,
            new HeldAudioRecognizer((_, _) => stalled.Task),
            new ForegroundTargetGuard(new SameWindow()),
            injector,
            finalizationTimeout: TimeSpan.FromMilliseconds(200));
        try
        {
            await session.StartAsync();
            await microphone.SpeakAsync(new byte[32_000]);
            await session.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(DictationState.Error, session.State);
            Assert.Empty(injector.Inserted);
        }
        finally
        {
            stalled.TrySetResult("Too late.");
        }
    }

    // One transcription at a time, as in the real engine: the first call is a preview that runs until FinishPreview.
    private sealed class SingleWorkerEngine
    {
        private readonly SemaphoreSlim worker = new(1, 1);
        private readonly TaskCompletionSource previewRunning = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource previewMayFinish = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource finalPassQueued = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int calls;

        public Task PreviewRunning => previewRunning.Task;

        public Task FinalPassQueued => finalPassQueued.Task;

        public void FinishPreview() => previewMayFinish.SetResult();

        public async Task<string> TranscribeAsync(float[] samples, CancellationToken cancellationToken)
        {
            var call = Interlocked.Increment(ref calls);
            if (call > 1)
                finalPassQueued.TrySetResult();
            await worker.WaitAsync(CancellationToken.None);
            try
            {
                if (call > 1)
                    return "Final text.";
                previewRunning.SetResult();
                await previewMayFinish.Task;
                return "Preview.";
            }
            finally
            {
                worker.Release();
            }
        }
    }

    private sealed class FakeMicrophone : IAudioCapture
    {
        public event Func<ReadOnlyMemory<byte>, ValueTask>? PcmAvailable;
        public event Action<Exception>? Faulted { add { } remove { } }

        public ValueTask SpeakAsync(byte[] pcm) => PcmAvailable!.Invoke(pcm);

        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SameWindow : IForegroundTarget
    {
        private static readonly DictationTarget Window = new("editor");

        public DictationTarget Capture() => Window;

        public TargetEligibility GetEligibility(DictationTarget target) => TargetEligibility.Eligible;
    }

    private sealed class RecordingInjector : ITextInjector
    {
        private readonly List<string> inserted = [];

        public IReadOnlyList<string> Inserted
        {
            get
            {
                lock (inserted)
                    return inserted.ToList();
            }
        }

        public void Inject(string text)
        {
            lock (inserted)
                inserted.Add(text);
        }
    }
}
