using System.Diagnostics;
using System.Windows.Threading;
using PrivateType.App.Audio;
using PrivateType.App.Bubble;
using PrivateType.App.Speech;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;

namespace PrivateType.App.Hotkeys;

// The shortcut as a dictation uses it.
internal interface IDictationShortcut
{
    bool ToggleMode { get; }
    // True when this press's toggled-on dictation was ended, so the next press starts a new one.
    bool EndToggle(long press);
    // True when the held key turned out to be up already, so its dictation was released.
    bool ReleaseIfKeyIsUp();
}

// The sounds around a dictation.
internal interface IDictationCues
{
    void KeepOutputAwake();
    void LetOutputSleep();
    void PlayReady(PortableSettings settings);
    void PlayReleased(PortableSettings settings, bool sayTranscribing);
    void Announce(string phrase, PortableSettings settings);
    void Stop();
}

// What a press and a release of the dictation shortcut do: open the microphone, before or after the model is loaded, play
// the sounds, and end the dictation. Used on the UI thread, except the release sound, which follows the microphone.
internal sealed class DictationPresses : IDisposable
{
    private static readonly TimeSpan CueTail = TimeSpan.FromSeconds(3);

    private readonly IDictationShortcut shortcut;
    private readonly DictationSessionCoordinator sessions;
    private readonly ModelInMemory model;
    private readonly BubbleDisplay display;
    private readonly IDictationCues cues;
    private readonly Func<PortableSettings> settings;
    private readonly Action<string, Exception?, (string Name, object? Value)[]?> record;
    private readonly Func<TimeSpan, Task> wait;
    private readonly TranscriptionTimeForecast transcriptionForecast = new();
    private readonly DispatcherTimer heldKeyWatchdog = new() { Interval = TimeSpan.FromMilliseconds(250) };
    // Makes "is a new dictation held?" and "start the release cue" one step, so a cue is either
    // stopped by the next hold before its microphone starts or never started at all.
    private readonly object releaseCueGate = new();
    // Moves on with every press and release; the release cue and the output-sleep cue compare it.
    private long heldGeneration;
    // The hook's number for the latest press. A late step of an older press compares its own number with it.
    private long latestPress;
    // When the current hold began, so the diagnostics show how long the microphone took to listen.
    private long pressedAt;

    public DictationPresses(
        IDictationShortcut shortcut,
        DictationSessionCoordinator sessions,
        ModelInMemory model,
        BubbleDisplay display,
        IDictationCues cues,
        Func<PortableSettings> settings,
        Action<string, Exception?, (string Name, object? Value)[]?> record,
        Func<TimeSpan, Task>? wait = null)
    {
        this.shortcut = shortcut;
        this.sessions = sessions;
        this.model = model;
        this.display = display;
        this.cues = cues;
        this.settings = settings;
        this.record = record;
        this.wait = wait ?? Task.Delay;
        display.DictationFailed += EndToggleAfterFailure;
        heldKeyWatchdog.Tick += ReleaseIfKeyIsUp;
    }

    // A new dictation begins; nothing of it has happened yet.
    public event Action? Pressed;

    // The model could not be loaded for a dictation.
    public event Action<Exception>? ModelLoadFailed;

    public bool IsHeld { get; private set; }

    // The model load the current hold started while its microphone was already listening; null when
    // the hold began with the model loaded or behind the loading card.
    public Task? LoadingWhileListening { get; private set; }

    // This press is still the one held down.
    public bool IsCurrentHold(long press) => IsHeld && press == latestPress;

    // No newer press began after this one, held or released; a late failure may still be shown for it.
    private bool IsLatestPress(long press) => press == latestPress;

    public double SecondsSincePress() => Math.Round(Stopwatch.GetElapsedTime(Interlocked.Read(ref pressedAt)).TotalSeconds, 2);

    // press is the hook's number for this press. Every later step of the press carries it, so a step that
    // resumes after a newer press began changes nothing that belongs to the newer one.
    public async Task BeginAsync(long press)
    {
        StartHold(press);
        // The engine only needs the model to transcribe, and the recording is held in memory until then, so
        // the microphone opens while the model loads.
        if (model.CanListenWhileLoading)
        {
            await ListenWhileLoadingAsync(press);
            return;
        }

        await ListenAfterLoadingAsync(press);
    }

    private void StartHold(long press)
    {
        Interlocked.Exchange(ref pressedAt, Stopwatch.GetTimestamp());
        // Discards the previous sentence before anything else happens for the new dictation.
        Pressed?.Invoke();
        lock (releaseCueGate)
            IsHeld = true;
        Interlocked.Increment(ref heldGeneration);
        latestPress = press;
        model.KeepLoaded();
        // In toggle mode the key is up while dictating, so only hold mode needs the watchdog.
        if (!shortcut.ToggleMode)
            heldKeyWatchdog.Start();
        LoadingWhileListening = null;
    }

    private async Task ListenWhileLoadingAsync(long press)
    {
        var load = model.LoadOnceAsync();
        // The session created for this hold waits for this load before each transcription.
        LoadingWhileListening = load;
        Play(cues.KeepOutputAwake);
        // The microphone must not record the end of an earlier cue.
        Play(cues.Stop);
        // If the hold fails, the load goes on and is unloaded below like any other.
        if (await TryHoldAsync(press))
            PlayReadyIfListening(press, modelLoading: true);

        try
        {
            await load;
        }
        catch (Exception exception)
        {
            // Shown here too, because a hold released before its recording started has no session to fail.
            ShowModelLoadFailure(press, exception);
            // Nothing can transcribe the recording: end it now; its failure shows the same card.
            if (IsCurrentHold(press))
                _ = sessions.ReleaseAsync();
            return;
        }

        // A release during the load left no loaded model to unload yet.
        if (!IsCurrentHold(press))
            model.ScheduleUnload();
    }

    private async Task ListenAfterLoadingAsync(long press)
    {
        Play(cues.KeepOutputAwake);
        if (!model.IsLoaded)
            ShowModelLoading(press);
        try
        {
            await model.EnsureLoadedAsync();
        }
        catch (Exception exception)
        {
            ShowModelLoadFailure(press, exception);
            return;
        }
        finally
        {
            display.ModelLoadEnded(press);
        }

        if (!IsCurrentHold(press))
        {
            EndLoadWithoutDictation(press);
            return;
        }

        // The microphone must not record the end of "Loading model".
        Play(cues.Stop);
        // The ping means the microphone is listening, whether or not the model had to load.
        if (await TryHoldAsync(press))
            PlayReadyIfListening(press, modelLoading: false);
    }

    private void ShowModelLoading(long press)
    {
        display.ShowModelLoading(press);
        Play(() => cues.Announce(SpokenCue.LoadingModel, settings()));
    }

    // The load is reported either way; its card would cover a newer press, which shows its own result.
    private void ShowModelLoadFailure(long press, Exception exception)
    {
        model.ReportLoadFailure(exception);
        ModelLoadFailed?.Invoke(exception);
        if (IsLatestPress(press))
            display.ShowModelLoadFailure(press);
        EndToggleAfterFailure(press);
    }

    // The hold ended, or a newer one began, while the model loaded: only this press's own loading card
    // comes down; anything newer stays.
    private void EndLoadWithoutDictation(long press)
    {
        display.EndModelLoading(press);
        model.ScheduleUnload();
    }

    // A dictation reports its own failures, naming the part that failed. A hold fails here only when
    // no dictation could be made at all, which names no part.
    private async Task<bool> TryHoldAsync(long press)
    {
        try
        {
            await sessions.HoldAsync(press);
            return true;
        }
        catch (Exception exception)
        {
            record("dictation.start.failed", exception, null);
            if (IsLatestPress(press))
                display.ShowFailure(FailureCard.Unknown);
            EndToggleAfterFailure(press);
            return false;
        }
    }

    // In toggle mode nothing else releases a dictation that ended by itself, so the next press would only
    // stop it; end the toggle as that press would have. The hook ends it only while this press is still
    // the one toggled on, so a newer press is never ended. Hold mode waits for the key's own release.
    private void EndToggleAfterFailure(long press)
    {
        if (shortcut.EndToggle(press))
            _ = EndAsync();
    }

    // The ping means the microphone is listening. The diagnostics keep how long that took from the press.
    private void PlayReadyIfListening(long press, bool modelLoading)
    {
        if (!IsCurrentHold(press) || !sessions.IsRecording)
            return;

        Play(() => cues.PlayReady(settings()));
        record("app.listening", null, [("afterPressSeconds", SecondsSincePress()), ("modelLoading", modelLoading)]);
    }

    public async Task EndAsync()
    {
        // The release belongs to the latest press: releases are queued behind their presses.
        var press = latestPress;
        IsHeld = false;
        var generation = Interlocked.Increment(ref heldGeneration);
        heldKeyWatchdog.Stop();
        await sessions.ReleaseAsync();
        // The card can outlive the load when the release came before recording.
        display.EndModelLoading(press);
        // The model may have loaded while the shortcut was held, when the resting bubble was not redrawn.
        display.RefreshResting();
        model.ScheduleUnload();
        // The released dictation is inserted by now; leave time for its cue to finish playing.
        await wait(CueTail);
        if (!IsHeld && generation == heldGeneration)
            Play(cues.LetOutputSleep);
    }

    private void ReleaseIfKeyIsUp(object? sender, EventArgs e)
    {
        if (shortcut.ReleaseIfKeyIsUp())
            record("shortcut.release.recovered", null, null);
    }

    // Plays the release cue of this dictation and learns how long its transcription took.
    public void Follow(DictationSession session)
    {
        // Building and starting the cue takes tens of milliseconds; the final pass must not wait for it.
        session.FinalizingStarted += recorded =>
        {
            var releasedGeneration = Interlocked.Read(ref heldGeneration);
            _ = Task.Run(() => PlayReleaseCue(recorded, releasedGeneration));
        };
        session.FinalizingCompleted += LearnTranscriptionTime;
    }

    // Runs on a pool thread as soon as the microphone stops after release.
    // Every release says "microphone off"; only a dictation long enough to wait for adds "Transcribing".
    private void PlayReleaseCue(TimeSpan recorded, long releasedGeneration)
    {
        var announced = false;
        // Never play into the microphone of a dictation that started meanwhile. A hold that begins
        // after this check stops the cue before its own microphone starts.
        lock (releaseCueGate)
        {
            // Running late on the pool, it must also skip a dictation that started and was released meanwhile.
            if (!IsHeld && releasedGeneration == Interlocked.Read(ref heldGeneration))
            {
                announced = transcriptionForecast.IsWorthAnnouncing(recorded);
                Play(() => cues.PlayReleased(settings(), announced));
            }
        }
        record("cue.transcribing", null,
        [
            ("recordedSeconds", Math.Round(recorded.TotalSeconds, 1)),
            ("predictedSeconds", Math.Round(transcriptionForecast.Predict(recorded).TotalSeconds, 1)),
            ("announced", announced)
        ]);
    }

    private void LearnTranscriptionTime(TimeSpan recorded, TimeSpan took)
    {
        transcriptionForecast.Learn(recorded, took);
        record("transcription.timed", null,
        [
            ("recordedSeconds", Math.Round(recorded.TotalSeconds, 1)),
            ("tookSeconds", Math.Round(took.TotalSeconds, 2))
        ]);
    }

    // A sound that fails never stops a dictation.
    private void Play(Action play)
    {
        try
        {
            play();
        }
        catch (Exception exception)
        {
            record("cue.failed", exception, null);
        }
    }

    public void Dispose() => heldKeyWatchdog.Stop();
}
