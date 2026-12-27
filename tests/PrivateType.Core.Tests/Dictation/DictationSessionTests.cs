using Xunit;
using PrivateType.Core.Dictation;

namespace PrivateType.Core.Tests.Dictation;

public sealed class DictationSessionTests
{
    [Fact]
    public async Task Injects_only_the_final_text_when_the_original_target_is_still_eligible()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("Ala ma", IsFinal: false));
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("Ala ma kota", IsFinal: true));
        var injector = new FakeInjector();
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(), injector);

        await session.StartAsync();
        await session.StopAsync();

        Assert.Equal(["Ala ma kota"], injector.Texts);
        Assert.Equal(DictationState.Ready, session.State);
        Assert.True(capture.Disposed);
        Assert.True(recognizer.Disposed);
    }

    [Fact]
    public async Task Starts_the_recognizer_when_the_dictation_starts()
    {
        var recognizer = new FakeRecognizer();
        await using var session = CreateSession(new FakeCapture(), recognizer, new FakeForegroundTarget(), new FakeInjector());
        Assert.False(recognizer.Started);

        await session.StartAsync();

        Assert.True(recognizer.Started);
    }

    [Theory]
    [InlineData(TargetEligibility.Changed)]
    [InlineData(TargetEligibility.Invalid)]
    [InlineData(TargetEligibility.Ineligible)]
    public async Task Does_not_inject_when_the_captured_target_is_not_eligible(TargetEligibility eligibility)
    {
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("bezpieczny tekst", IsFinal: true));
        var injector = new FakeInjector();
        await using var session = CreateSession(new FakeCapture(), recognizer, new FakeForegroundTarget(eligibility), injector);

        await session.StartAsync();
        await session.StopAsync();

        Assert.Empty(injector.Texts);
        Assert.Equal(DictationState.Ready, session.State);
    }

    [Theory]
    [InlineData(TargetEligibility.Changed, "Text not inserted: the active window changed.")]
    [InlineData(TargetEligibility.Ineligible, "Text not inserted: the window does not accept input from PrivateType.")]
    [InlineData(TargetEligibility.Invalid, "Text not inserted: the original window is no longer available.")]
    public async Task Publishes_a_non_modal_cancellation_message_when_the_target_is_not_eligible(TargetEligibility eligibility, string message)
    {
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("bezpieczny tekst", IsFinal: true));
        var presentations = new List<DictationPresentation>();
        await using var session = CreateSession(new FakeCapture(), recognizer, new FakeForegroundTarget(eligibility), new FakeInjector());
        session.PresentationChanged += presentations.Add;

        await session.StartAsync();
        await session.StopAsync();

        // The notice carries the cause and the whole text, so the bubble can show and copy it.
        Assert.Contains(presentations, presentation =>
            presentation.Message == message && presentation.NotInserted == eligibility && presentation.ProvisionalText == "bezpieczny tekst");
    }

    [Fact]
    public async Task Inserts_the_recognized_text_when_the_correction_returns_nothing()
    {
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("synthetic sentence", IsFinal: true));
        var injector = new FakeInjector();
        await using var session = new DictationSession(new FakeCapture(), recognizer, new ForegroundTargetGuard(new FakeForegroundTarget()),
            injector, TimeSpan.FromSeconds(1), correctText: _ => string.Empty);

        await session.StartAsync();
        await session.StopAsync();

        Assert.Equal(["synthetic sentence"], injector.Texts);
    }

    [Fact]
    public async Task Shows_the_preview_while_recording_and_clears_it_once_the_final_text_arrives()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("Ala ma kota", IsFinal: true));
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(), new FakeInjector());
        var presentations = new System.Collections.Concurrent.ConcurrentQueue<DictationPresentation>();
        session.PresentationChanged += presentations.Enqueue;
        var preview = NextPresentation(session, presentation => presentation.ProvisionalText == "Ala ma");

        await session.StartAsync();
        await capture.EmitAsync(TestAudio.Tone(1_000));
        recognizer.Preview("Ala ma");

        var shown = await preview.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(DictationState.Recording, shown.State);
        Assert.True(shown.AudioLevel > 0);
        Assert.Equal("", presentations.First().ProvisionalText);

        await session.StopAsync();

        var afterPreview = presentations.Reverse().TakeWhile(presentation => presentation.ProvisionalText != "Ala ma").Reverse().ToArray();
        Assert.Equal([DictationState.Finalizing, DictationState.Ready], afterPreview.Select(presentation => presentation.State));
        Assert.All(afterPreview, presentation => Assert.Equal("", presentation.ProvisionalText));
    }

    [Fact]
    public async Task Cannot_be_started_twice()
    {
        await using var session = CreateSession(new FakeCapture(), new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector());
        await session.StartAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => session.StartAsync());

        Assert.Equal("A dictation session can be started only once.", error.Message);
    }

    [Fact]
    public async Task A_microphone_that_fails_to_start_fails_the_start_and_shows_why()
    {
        var failure = new InvalidOperationException("microphone unavailable");
        await using var session = CreateSession(new FakeCapture { StartFailure = failure }, new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector());
        var error = NextPresentation(session, presentation => presentation.State == DictationState.Error);

        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => session.StartAsync()));

        Assert.Equal("microphone unavailable", (await error.WaitAsync(TimeSpan.FromSeconds(1))).Message);
    }

    [Fact]
    public async Task Stopping_finishes_the_dictation_once_and_only_after_it_started()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer();
        var session = CreateSession(capture, recognizer, new FakeForegroundTarget(), new FakeInjector());

        await session.StopAsync();
        Assert.False(capture.Stopped);
        Assert.Empty(recognizer.Calls);

        await session.StartAsync();
        await session.StopAsync();
        await session.StopAsync();
        await session.DisposeAsync();

        Assert.Equal(["complete", "dispose"], recognizer.Calls);
    }

    [Fact]
    public async Task Disposing_a_dictation_still_recording_stops_the_microphone_and_inserts_nothing()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("never inserted", IsFinal: true));
        var injector = new FakeInjector();
        var session = CreateSession(capture, recognizer, new FakeForegroundTarget(), injector);
        await session.StartAsync();

        await session.DisposeAsync();

        Assert.True(capture.Stopped);
        Assert.True(capture.Disposed);
        Assert.True(recognizer.Disposed);
        Assert.Empty(injector.Texts);
    }

    [Fact]
    public async Task A_capture_fault_shows_the_error_at_once_frees_the_recognizer_and_takes_no_more_audio()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer { BlockPushUntilCancellation = true };
        // Long enough that only cancelling the stalled push, not the deadline, can free the recognizer in time.
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(), new FakeInjector(), TimeSpan.FromSeconds(30));
        bool? microphoneStoppedBeforeError = null;
        session.PresentationChanged += presentation =>
        {
            if (presentation.State == DictationState.Error)
                microphoneStoppedBeforeError ??= capture.Stopped;
        };
        var error = NextPresentation(session, presentation => presentation.State == DictationState.Error);

        await session.StartAsync();
        await capture.EmitAsync(TestAudio.Tone(1_000));
        await recognizer.PushStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));
        capture.Fail(new InvalidOperationException("microphone failed"));

        Assert.Equal("microphone failed", (await error.WaitAsync(TimeSpan.FromSeconds(1))).Message);
        Assert.False(microphoneStoppedBeforeError);
        await recognizer.DisposedSignal.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(capture.Stopped);

        var recorded = session.RecordedDuration;
        var meters = 0;
        session.AudioMeterChanged += _ => meters++;
        await capture.EmitAsync(TestAudio.Tone(1_000));
        Assert.Equal(recorded, session.RecordedDuration);
        Assert.Equal(0, meters);
    }

    [Fact]
    public async Task A_recognizer_that_rejects_audio_ends_the_dictation_with_its_error_without_a_release()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer { PushFailure = new InvalidOperationException("recognizer rejected audio") };
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(), new FakeInjector());
        var error = NextPresentation(session, presentation => presentation.State == DictationState.Error);

        await session.StartAsync();
        await capture.EmitAsync(1, 2, 3);

        Assert.Equal("recognizer rejected audio", (await error.WaitAsync(TimeSpan.FromSeconds(1))).Message);
        await capture.DisposedSignal.Task.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.True(capture.Stopped);
    }

    [Fact]
    public async Task A_microphone_failing_as_the_shortcut_is_released_plays_no_cue_and_teaches_no_timing()
    {
        var capture = new FakeCapture();
        await using var session = CreateSession(capture, new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector());
        session.PresentationChanged += presentation =>
        {
            if (presentation.State == DictationState.Finalizing)
                capture.Fail(new InvalidOperationException("microphone failed"));
        };
        var started = 0;
        var completed = 0;
        session.FinalizingStarted += _ => started++;
        session.FinalizingCompleted += (_, _) => completed++;

        await session.StartAsync();
        await session.StopAsync();

        Assert.Equal(DictationState.Error, session.State);
        Assert.Equal(0, started);
        Assert.Equal(0, completed);
    }

    [Fact]
    public async Task Adds_the_kept_text_hint_to_the_cancellation_message()
    {
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("bezpieczny tekst", IsFinal: true));
        var presentations = new List<DictationPresentation>();
        await using var session = new DictationSession(new FakeCapture(), recognizer, new ForegroundTargetGuard(new FakeForegroundTarget(TargetEligibility.Changed)),
            new FakeInjector(), TimeSpan.FromSeconds(1), keptTextHint: "Press Win+Shift+V to paste it.");
        session.PresentationChanged += presentations.Add;

        await session.StartAsync();
        await session.StopAsync();

        Assert.Contains(presentations, presentation => presentation.Message == "Text not inserted: the active window changed. Press Win+Shift+V to paste it.");
    }

    [Fact]
    public async Task Reports_inserted_text_as_inserted()
    {
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("wstawiony tekst", IsFinal: true));
        var results = new List<FinalizedDictation>();
        await using var session = CreateSession(new FakeCapture(), recognizer, new FakeForegroundTarget(), new FakeInjector());
        session.Finalized += results.Add;

        await session.StartAsync();
        await session.StopAsync();

        Assert.True(Assert.Single(results).Inserted);
    }

    [Fact]
    public async Task Delivers_audio_frames_one_at_a_time_in_order_and_all_before_completing()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer
        {
            FirstPushGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(), new FakeInjector());

        await session.StartAsync();
        await capture.EmitAsync(1, 2, 3);
        await recognizer.PushStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));
        await capture.EmitAsync(4, 5, 6);
        // The second frame waits while the recognizer is still taking the first.
        await Task.Delay(50);
        Assert.Equal(["push 1,2,3"], recognizer.Calls);

        var stop = session.StopAsync();
        await Task.Delay(50);
        recognizer.FirstPushGate.SetResult();
        await stop.WaitAsync(TimeSpan.FromSeconds(1));

        Assert.Equal(["push 1,2,3", "push 4,5,6", "complete", "dispose"], recognizer.Calls);
        Assert.True(capture.Disposed);
    }

    [Fact]
    public async Task Each_microphone_frame_updates_the_live_spectrum_without_republishing_the_recording_state()
    {
        var capture = new FakeCapture();
        var presentations = new List<DictationPresentation>();
        var meters = new List<AudioMeter>();
        await using var session = CreateSession(capture, new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector());
        session.PresentationChanged += presentations.Add;
        session.AudioMeterChanged += meters.Add;

        await session.StartAsync();
        var recording = Assert.Single(presentations);
        Assert.Equal(DictationState.Recording, recording.State);

        foreach (var frequency in new[] { 200d, 1_000, 4_000, 1_000, 200 })
        {
            var metersBefore = meters.Count;
            await capture.EmitAsync(TestAudio.Tone(frequency));

            var meter = Assert.Single(meters.Skip(metersBefore));
            Assert.True(meter.Level > 0);
            Assert.True(meter.Spectrum.Max() - meter.Spectrum.Min() > 0.3, "A tone should show as a peak in the spectrum, not a flat meter.");
        }

        Assert.Equal([recording], presentations);
        Assert.Equal(DictationState.Recording, session.State);
    }

    [Fact]
    public async Task Keeps_audio_the_microphone_delivers_while_it_stops_after_release()
    {
        var capture = new FakeCapture { DeliveredWhileStopping = new byte[DictationSession.PcmBytesPerSecond / 2] };
        var recognizer = new FakeRecognizer();
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(TargetEligibility.Eligible), new FakeInjector());
        var stoppedBeforeCue = false;
        session.FinalizingStarted += _ => stoppedBeforeCue = capture.Stopped;

        await session.StartAsync();
        await capture.EmitAsync(new byte[DictationSession.PcmBytesPerSecond]);
        await session.StopAsync();

        Assert.Equal(TimeSpan.FromSeconds(1.5), session.RecordedDuration);
        Assert.Equal(DictationSession.PcmBytesPerSecond * 3 / 2, recognizer.ReceivedPcmBytes);
        Assert.True(stoppedBeforeCue);
    }

    [Fact]
    public async Task Cancels_a_pending_pcm_send_and_disposes_all_resources_after_a_capture_fault()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer { BlockPushUntilCancellation = true };
        var faulted = new TaskCompletionSource<Exception>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(), new FakeInjector());
        session.Faulted += exception => faulted.TrySetResult(exception);

        await session.StartAsync();
        var pcm = capture.EmitAsync(1, 2, 3);
        await recognizer.PushStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));
        capture.Fail(new InvalidOperationException("microphone failed"));
        await faulted.Task.WaitAsync(TimeSpan.FromSeconds(1));
        await pcm;
        await session.StopAsync();

        Assert.Equal(DictationState.Error, session.State);
        Assert.True(capture.Disposed);
        Assert.True(recognizer.Disposed);
    }

    [Fact]
    public async Task Records_the_injection_phase_when_Windows_rejects_the_final_text()
    {
        var recognizer = new FakeRecognizer();
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("final text", IsFinal: true));
        var diagnostics = new FakeDiagnostics();
        var injector = new FakeInjector { Failure = new InvalidOperationException("SendInput failed") };
        await using var session = CreateSession(new FakeCapture(), recognizer, new FakeForegroundTarget(), injector, diagnostics: diagnostics);

        await session.StartAsync();
        await session.StopAsync();

        var failure = Assert.Single(diagnostics.Entries, entry => entry.EventName == "session.failed");
        Assert.Equal("text.inject", failure.Details["phase"]);
        Assert.Equal(typeof(InvalidOperationException), failure.Error!.GetType());
        Assert.DoesNotContain("final text", failure.Details.Values);
    }

    [Fact]
    public async Task Queues_a_new_hold_until_the_previous_session_is_disposed()
    {
        var firstRecognizer = new FakeRecognizer
        {
            CompleteGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var firstCapture = new FakeCapture();
        var nextCapture = new FakeCapture();
        var previousReleasedBeforeNextStart = false;
        nextCapture.Starting = () => previousReleasedBeforeNextStart = firstCapture.Disposed && firstRecognizer.Disposed;
        var sessions = new Queue<DictationSession>(
        [
            CreateSession(firstCapture, firstRecognizer, new FakeForegroundTarget(), new FakeInjector()),
            CreateSession(nextCapture, new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector())
        ]);
        await using var coordinator = new DictationSessionCoordinator(sessions.Dequeue);

        await coordinator.HoldAsync();
        var release = coordinator.ReleaseAsync();
        await firstRecognizer.CompleteStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));
        var nextHold = coordinator.HoldAsync();
        await Task.Delay(50);
        Assert.False(nextCapture.StartEntered.Task.IsCompleted);

        firstRecognizer.CompleteGate.SetResult();
        await release.WaitAsync(TimeSpan.FromSeconds(1));
        await nextHold.WaitAsync(TimeSpan.FromSeconds(1));

        Assert.True(previousReleasedBeforeNextStart);
        Assert.True(coordinator.IsRecording);
    }

    [Fact]
    public async Task Cleans_up_after_a_recognizer_fault_without_waiting_for_a_release()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer();
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(), new FakeInjector());

        await session.StartAsync();
        recognizer.Fail(new InvalidOperationException("recognizer stopped"));

        await capture.DisposedSignal.Task.WaitAsync(TimeSpan.FromSeconds(1));
        await recognizer.DisposedSignal.Task.WaitAsync(TimeSpan.FromSeconds(1));

        Assert.Equal(DictationState.Error, session.State);
    }

    [Fact]
    public async Task Times_out_a_stalled_pcm_push_on_release_and_disposes_resources()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer { BlockPushUntilCancellation = true };
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(), new FakeInjector(), TimeSpan.FromMilliseconds(100));

        await session.StartAsync();
        await capture.EmitAsync(1, 2, 3);
        await recognizer.PushStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));
        await session.StopAsync();

        Assert.Equal(DictationState.Error, session.State);
        Assert.True(capture.Disposed);
        Assert.True(recognizer.Disposed);
    }

    [Fact]
    public async Task Starts_the_next_held_session_after_a_stalled_previous_push_times_out()
    {
        var firstCapture = new FakeCapture();
        var firstRecognizer = new FakeRecognizer { BlockPushUntilCancellation = true };
        var nextCapture = new FakeCapture();
        var nextRecognizer = new FakeRecognizer();
        nextRecognizer.CompletionUpdates.Add(new TranscriptUpdate("second dictation", IsFinal: true));
        var nextInjector = new FakeInjector();
        var sessions = new Queue<DictationSession>(
        [
            CreateSession(firstCapture, firstRecognizer, new FakeForegroundTarget(), new FakeInjector(), TimeSpan.FromMilliseconds(100)),
            CreateSession(nextCapture, nextRecognizer, new FakeForegroundTarget(), nextInjector)
        ]);
        // Disposed only on success: a push that never times out would also hang the disposal.
        var coordinator = new DictationSessionCoordinator(sessions.Dequeue);

        await coordinator.HoldAsync();
        await firstCapture.EmitAsync(1, 2, 3);
        await firstRecognizer.PushStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));
        var release = coordinator.ReleaseAsync();
        var nextHold = coordinator.HoldAsync();
        await release.WaitAsync(TimeSpan.FromSeconds(5));
        await nextHold.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(nextCapture.Started);
        await coordinator.ReleaseAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["second dictation"], nextInjector.Texts);
        await coordinator.DisposeAsync();
    }

    [Fact]
    public async Task Reports_idle_only_after_a_released_dictation_finishes_finalizing()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer
        {
            CompleteGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        await using var coordinator = new DictationSessionCoordinator(() =>
            CreateSession(capture, recognizer, new FakeForegroundTarget(), new FakeInjector()));
        await coordinator.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(1));

        await coordinator.HoldAsync();
        var release = coordinator.ReleaseAsync();
        await recognizer.CompleteStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));
        var idle = coordinator.WhenIdleAsync();
        await Task.Delay(50);
        Assert.False(idle.IsCompleted);

        recognizer.CompleteGate.SetResult();
        await release;
        await idle.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.True(recognizer.Disposed);
    }

    [Fact]
    public async Task Reports_idle_only_after_a_dictation_still_held_is_released_and_finished()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer();
        await using var coordinator = new DictationSessionCoordinator(() =>
            CreateSession(capture, recognizer, new FakeForegroundTarget(), new FakeInjector()));
        Assert.True(coordinator.IsIdle);

        await coordinator.HoldAsync();
        var idle = coordinator.WhenIdleAsync();
        await Task.Delay(50);
        Assert.False(idle.IsCompleted);
        Assert.False(coordinator.IsIdle);

        await coordinator.ReleaseAsync();
        await idle.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.True(recognizer.Disposed);
        Assert.True(coordinator.IsIdle);
    }

    [Fact]
    public async Task Reports_recording_only_after_microphone_start_completes()
    {
        var capture = new FakeCapture
        {
            StartGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        await using var coordinator = new DictationSessionCoordinator(() =>
            CreateSession(capture, new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector()));

        Assert.False(coordinator.IsRecording);
        var hold = coordinator.HoldAsync();
        await capture.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(1));
        var recordingBeforeMicrophoneReady = coordinator.IsRecording;
        capture.StartGate.SetResult();
        await hold;

        Assert.False(recordingBeforeMicrophoneReady);
        Assert.True(coordinator.IsRecording);
        await coordinator.ReleaseAsync();
        Assert.False(coordinator.IsRecording);
    }

    [Fact]
    public async Task Does_not_report_recording_when_released_during_microphone_start()
    {
        var capture = new FakeCapture
        {
            StartGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var session = CreateSession(capture, new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector());
        var states = new List<DictationState>();
        session.PresentationChanged += presentation => states.Add(presentation.State);
        await using var coordinator = new DictationSessionCoordinator(() => session);

        var hold = coordinator.HoldAsync();
        await capture.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(1));
        var release = coordinator.ReleaseAsync();
        capture.StartGate.SetResult();
        await hold.WaitAsync(TimeSpan.FromSeconds(1));

        // The microphone did open, but the shortcut was already up, so the ready cue must not play.
        Assert.True(capture.Started);
        Assert.False(coordinator.IsRecording);
        await release.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.Equal(DictationState.Ready, states[^1]);
        Assert.True(capture.Disposed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Does_not_report_recording_after_a_startup_failure(bool microphoneFailure)
    {
        var failure = new InvalidOperationException("startup failed");
        var capture = new FakeCapture { StartFailure = microphoneFailure ? failure : null };
        var recognizer = new FakeRecognizer { StartFailure = microphoneFailure ? null : failure };
        await using var coordinator = new DictationSessionCoordinator(() =>
            CreateSession(capture, recognizer, new FakeForegroundTarget(), new FakeInjector()));

        await coordinator.HoldAsync();

        Assert.False(coordinator.IsRecording);
        Assert.True(capture.Disposed);
        Assert.True(recognizer.Disposed);
    }

    [Fact]
    public async Task Does_not_report_recording_after_a_capture_fault()
    {
        var capture = new FakeCapture();
        await using var coordinator = new DictationSessionCoordinator(() =>
            CreateSession(capture, new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector()));
        await coordinator.HoldAsync();

        capture.Fail(new InvalidOperationException("capture failed"));

        Assert.False(coordinator.IsRecording);
    }

    [Fact]
    public async Task Reports_how_long_the_user_spoke_once_when_released_and_again_when_finished()
    {
        var capture = new FakeCapture();
        var transcription = TimeSpan.FromMilliseconds(150);
        var recognizer = new FakeRecognizer { CompletionDelay = transcription };
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(TargetEligibility.Eligible), new FakeInjector());
        var started = new List<(TimeSpan Recorded, DictationState State)>();
        var completed = new List<(TimeSpan Recorded, TimeSpan Took)>();
        session.FinalizingStarted += recorded => started.Add((recorded, session.State));
        session.FinalizingCompleted += (recorded, took) => completed.Add((recorded, took));

        await session.StartAsync();
        await capture.EmitAsync(new byte[DictationSession.PcmBytesPerSecond]);
        await capture.EmitAsync(new byte[DictationSession.PcmBytesPerSecond / 2]);
        await session.StopAsync();
        await session.StopAsync();

        var release = Assert.Single(started);
        Assert.Equal(TimeSpan.FromSeconds(1.5), release.Recorded);
        Assert.Equal(DictationState.Finalizing, release.State);
        var finish = Assert.Single(completed);
        Assert.Equal(TimeSpan.FromSeconds(1.5), finish.Recorded);
        // Timers may fire a little early, so allow a few milliseconds below the simulated transcription.
        Assert.True(finish.Took >= transcription - TimeSpan.FromMilliseconds(10), $"Took {finish.Took.TotalMilliseconds:F0} ms.");
    }

    [Fact]
    public async Task Audio_captured_after_release_never_reaches_the_dictation()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer();
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(TargetEligibility.Eligible), new FakeInjector());
        // The release cue starts playing here; the session must not take any more audio.
        session.FinalizingStarted += _ => capture.EmitAsync(new byte[DictationSession.PcmBytesPerSecond]).GetAwaiter().GetResult();

        await session.StartAsync();
        await capture.EmitAsync(new byte[DictationSession.PcmBytesPerSecond]);
        await session.StopAsync();

        Assert.Equal(TimeSpan.FromSeconds(1), session.RecordedDuration);
        Assert.Equal(DictationSession.PcmBytesPerSecond, recognizer.ReceivedPcmBytes);
    }

    [Fact]
    public async Task A_session_fault_during_a_hold_frees_the_coordinator_and_the_next_hold_starts_afresh()
    {
        var firstCapture = new FakeCapture();
        var nextCapture = new FakeCapture();
        var sessions = new Queue<DictationSession>(
        [
            CreateSession(firstCapture, new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector()),
            CreateSession(nextCapture, new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector())
        ]);
        await using var coordinator = new DictationSessionCoordinator(sessions.Dequeue);
        await coordinator.HoldAsync();

        firstCapture.Fail(new InvalidOperationException("capture failed"));

        // Idle before the shortcut is released, so the model can be freed after a failure.
        await coordinator.WhenIdleAsync().WaitAsync(TimeSpan.FromSeconds(1));
        Assert.True(firstCapture.Disposed);
        await coordinator.ReleaseAsync();
        await coordinator.HoldAsync();
        Assert.True(nextCapture.Started);
        Assert.True(coordinator.IsRecording);
    }

    [Fact]
    public async Task Holding_again_while_already_holding_keeps_the_one_dictation()
    {
        var created = 0;
        await using var coordinator = new DictationSessionCoordinator(() =>
        {
            created++;
            return CreateSession(new FakeCapture(), new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector());
        });

        await coordinator.HoldAsync();
        await coordinator.HoldAsync();

        Assert.Equal(1, created);
    }

    [Fact]
    public async Task A_new_hold_reports_recording_only_once_its_own_dictation_records()
    {
        var firstRecognizer = new FakeRecognizer
        {
            CompleteGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
        };
        var sessions = new Queue<DictationSession>(
        [
            CreateSession(new FakeCapture(), firstRecognizer, new FakeForegroundTarget(), new FakeInjector()),
            CreateSession(new FakeCapture(), new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector())
        ]);
        await using var coordinator = new DictationSessionCoordinator(sessions.Dequeue);
        await coordinator.HoldAsync();

        var release = coordinator.ReleaseAsync();
        var nextHold = coordinator.HoldAsync();
        await firstRecognizer.CompleteStarted.Task.WaitAsync(TimeSpan.FromSeconds(1));

        // The shortcut is down again, but the earlier dictation is still finishing.
        Assert.False(coordinator.IsRecording);
        firstRecognizer.CompleteGate.SetResult();
        await release.WaitAsync(TimeSpan.FromSeconds(1));
        await nextHold.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.True(coordinator.IsRecording);
    }

    [Fact]
    public async Task Waiting_for_idle_while_a_hold_is_starting_ends_once_that_dictation_is_released()
    {
        var factoryEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var factoryGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var coordinator = new DictationSessionCoordinator(() =>
        {
            factoryEntered.SetResult();
            factoryGate.Task.Wait();
            return CreateSession(new FakeCapture(), new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector());
        });

        var hold = coordinator.HoldAsync();
        await factoryEntered.Task.WaitAsync(TimeSpan.FromSeconds(1));
        var idle = coordinator.WhenIdleAsync();
        factoryGate.SetResult();
        await hold.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.False(idle.IsCompleted);

        await coordinator.ReleaseAsync();
        await idle.WaitAsync(TimeSpan.FromSeconds(1));
    }

    [Fact]
    public async Task Disposing_ends_the_held_dictation_and_refuses_new_holds()
    {
        var capture = new FakeCapture();
        var coordinator = new DictationSessionCoordinator(() =>
            CreateSession(capture, new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector()));
        await coordinator.HoldAsync();

        await coordinator.DisposeAsync();

        Assert.True(capture.Disposed);
        Assert.False(coordinator.IsRecording);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => coordinator.HoldAsync());
        await coordinator.ReleaseAsync();
        await coordinator.DisposeAsync();
    }

    // The caller numbers its presses, so a failure can be traced to the press its dictation belongs to.
    [Fact]
    public async Task A_dictation_is_created_for_the_press_that_holds_it()
    {
        var pressesCreatedFor = new List<long>();
        await using var coordinator = new DictationSessionCoordinator(press =>
        {
            pressesCreatedFor.Add(press);
            return CreateSession(new FakeCapture(), new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector());
        });

        await coordinator.HoldAsync(7);
        await coordinator.ReleaseAsync();
        await coordinator.HoldAsync(8);

        Assert.Equal([7L, 8L], pressesCreatedFor);
    }

    // Stopping and starting again while the first dictation is still being created: the first one
    // belongs to its own press, so its failure must not cancel the second press.
    [Fact]
    public async Task A_dictation_failing_to_start_does_not_cancel_a_press_made_while_it_was_created()
    {
        var created = new List<long>();
        using var firstEntered = new ManualResetEventSlim();
        using var firstMayFinish = new ManualResetEventSlim();
        await using var coordinator = new DictationSessionCoordinator(press =>
        {
            int count;
            lock (created)
            {
                created.Add(press);
                count = created.Count;
            }
            if (count == 1)
            {
                firstEntered.Set();
                firstMayFinish.Wait(TimeSpan.FromSeconds(5));
            }
            var capture = new FakeCapture { StartFailure = count == 1 ? new InvalidOperationException("no microphone") : null };
            return CreateSession(capture, new FakeRecognizer(), new FakeForegroundTarget(), new FakeInjector());
        });

        var first = coordinator.HoldAsync(7);
        Assert.True(firstEntered.Wait(TimeSpan.FromSeconds(5)));
        var release = coordinator.ReleaseAsync();
        var second = coordinator.HoldAsync(8);
        firstMayFinish.Set();
        await Task.WhenAll(first, release, second).WaitAsync(TimeSpan.FromSeconds(5));

        lock (created)
            Assert.Equal([7L, 8L], created);
        Assert.True(coordinator.IsRecording);
    }

    // A press, its release and a new press all wait behind a dictation that is still finishing. The first
    // press was released before its turn came, so only the new press gets a dictation, and it keeps recording.
    [Fact]
    public async Task A_press_released_while_waiting_for_its_turn_starts_nothing()
    {
        var finishing = new FakeRecognizer { CompleteGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        var created = new List<long>();
        await using var coordinator = new DictationSessionCoordinator(press =>
        {
            lock (created)
                created.Add(press);
            var recognizer = press == 1 ? finishing : new FakeRecognizer();
            return CreateSession(new FakeCapture(), recognizer, new FakeForegroundTarget(), new FakeInjector());
        });
        await coordinator.HoldAsync(1);
        var finish = coordinator.ReleaseAsync();
        await finishing.CompleteStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var released = coordinator.HoldAsync(2);
        var releasedRelease = coordinator.ReleaseAsync();
        var current = coordinator.HoldAsync(3);
        finishing.CompleteGate.SetResult();
        await Task.WhenAll(finish, released, releasedRelease, current).WaitAsync(TimeSpan.FromSeconds(5));

        lock (created)
            Assert.Equal([1L, 3L], created);
        Assert.True(coordinator.IsRecording);
    }

    // On the processor a long dictation takes minutes to transcribe; a fixed limit would throw all of it away.
    [Fact]
    public async Task A_longer_recording_gets_longer_to_be_transcribed()
    {
        var capture = new FakeCapture();
        var recognizer = new FakeRecognizer { CompletionDelay = TimeSpan.FromMilliseconds(600) };
        recognizer.CompletionUpdates.Add(new TranscriptUpdate("synthetic sentence", IsFinal: true));
        var injector = new FakeInjector();
        await using var session = CreateSession(capture, recognizer, new FakeForegroundTarget(), injector, finalizationTimeout: TimeSpan.FromMilliseconds(200));

        await session.StartAsync();
        await capture.EmitAsync(new byte[10 * DictationSession.PcmBytesPerSecond]);
        await session.StopAsync();

        Assert.Equal(["synthetic sentence"], injector.Texts);
    }

    private static Task<DictationPresentation> NextPresentation(DictationSession session, Func<DictationPresentation, bool> match)
    {
        var shown = new TaskCompletionSource<DictationPresentation>(TaskCreationOptions.RunContinuationsAsynchronously);
        session.PresentationChanged += presentation =>
        {
            if (match(presentation))
                shown.TrySetResult(presentation);
        };
        return shown.Task;
    }

    private static DictationSession CreateSession(
        FakeCapture capture,
        FakeRecognizer recognizer,
        FakeForegroundTarget target,
        FakeInjector injector,
        TimeSpan? finalizationTimeout = null,
        IDictationDiagnostics? diagnostics = null)
    {
        return new DictationSession(
            capture,
            recognizer,
            new ForegroundTargetGuard(target),
            injector,
            finalizationTimeout ?? TimeSpan.FromSeconds(1),
            diagnostics);
    }
}
