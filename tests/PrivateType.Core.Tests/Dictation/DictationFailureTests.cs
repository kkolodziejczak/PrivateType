using Xunit;
using PrivateType.Core.Dictation;

namespace PrivateType.Core.Tests.Dictation;

// A failed dictation says which part failed, so the bubble blames the microphone only when it was the microphone.
public sealed class DictationFailureTests
{
    private static readonly InvalidOperationException Failure = new("failed");

    [Fact]
    public async Task A_microphone_that_will_not_start_is_the_microphone()
    {
        var shown = await FailureShownAsync(new FakeCapture { StartFailure = Failure }, new FakeRecognizer());

        Assert.Equal(DictationFailure.Microphone, shown);
    }

    [Fact]
    public async Task A_microphone_that_drops_out_while_recording_is_the_microphone()
    {
        var capture = new FakeCapture();

        var shown = await FailureShownAsync(capture, new FakeRecognizer(), whileRecording: () => capture.Fail(Failure));

        Assert.Equal(DictationFailure.Microphone, shown);
    }

    [Fact]
    public async Task A_microphone_that_will_not_stop_is_the_microphone()
    {
        var shown = await FailureShownAsync(new FakeCapture { StopFailure = Failure }, new FakeRecognizer());

        Assert.Equal(DictationFailure.Microphone, shown);
    }

    [Fact]
    public async Task An_engine_that_will_not_start_is_the_transcription()
    {
        var shown = await FailureShownAsync(new FakeCapture(), new FakeRecognizer { StartFailure = Failure });

        Assert.Equal(DictationFailure.Transcription, shown);
    }

    [Fact]
    public async Task An_engine_that_rejects_audio_while_recording_is_the_transcription()
    {
        var capture = new FakeCapture();

        var shown = await FailureShownAsync(capture, new FakeRecognizer { PushFailure = Failure }, whileRecording: () => capture.EmitAsync(1, 2));

        Assert.Equal(DictationFailure.Transcription, shown);
    }

    // What a very long dictation hit in 1.6: the microphone was fine, the final pass failed.
    [Fact]
    public async Task An_engine_that_fails_the_final_pass_is_the_transcription()
    {
        var shown = await FailureShownAsync(new FakeCapture(), new FakeRecognizer { CompleteFailure = Failure });

        Assert.Equal(DictationFailure.Transcription, shown);
    }

    [Fact]
    public async Task An_engine_whose_text_never_arrives_is_the_transcription()
    {
        var recognizer = new FakeRecognizer { CompleteGate = new TaskCompletionSource() };

        var shown = await FailureShownAsync(new FakeCapture(), recognizer, finalizationTimeout: TimeSpan.FromMilliseconds(100));

        Assert.Equal(DictationFailure.Transcription, shown);
    }

    [Fact]
    public async Task Text_that_cannot_be_inserted_is_the_insertion()
    {
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("tekst", IsFinal: true));

        var shown = await FailureShownAsync(new FakeCapture(), recognizer, new FakeInjector { Failure = Failure });

        Assert.Equal(DictationFailure.Insertion, shown);
    }

    [Fact]
    public async Task Only_a_failed_dictation_names_a_failure()
    {
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("tekst", IsFinal: true));
        var shown = new List<DictationPresentation>();
        await using var session = new DictationSession(new FakeCapture(), recognizer, new ForegroundTargetGuard(new FakeForegroundTarget()), new FakeInjector());
        session.PresentationChanged += presentation => { lock (shown) shown.Add(presentation); };

        await session.StartAsync();
        await session.StopAsync();

        lock (shown)
            Assert.All(shown, presentation => Assert.Null(presentation.Failure));
    }

    // Starts a dictation, runs whileRecording, releases, and returns the failure the error presentation names.
    private static async Task<DictationFailure?> FailureShownAsync(
        FakeCapture capture,
        FakeRecognizer recognizer,
        FakeInjector? injector = null,
        Func<Task>? whileRecording = null,
        TimeSpan? finalizationTimeout = null)
    {
        await using var session = new DictationSession(capture, recognizer, new ForegroundTargetGuard(new FakeForegroundTarget()),
            injector ?? new FakeInjector(), finalizationTimeout);
        var error = new TaskCompletionSource<DictationPresentation>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.PresentationChanged += presentation =>
        {
            if (presentation.State == DictationState.Error)
                error.TrySetResult(presentation);
        };

        try
        {
            await session.StartAsync();
            if (whileRecording is not null)
                await whileRecording();
            await session.StopAsync();
        }
        catch (InvalidOperationException)
        {
        }

        return (await error.Task.WaitAsync(TimeSpan.FromSeconds(5))).Failure;
    }

    private static Task<DictationFailure?> FailureShownAsync(FakeCapture capture, FakeRecognizer recognizer, Action whileRecording) =>
        FailureShownAsync(capture, recognizer, whileRecording: () => { whileRecording(); return Task.CompletedTask; });
}
