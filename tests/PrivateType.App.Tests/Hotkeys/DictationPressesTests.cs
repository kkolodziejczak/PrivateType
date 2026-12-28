using ParakeetRuntime.Net.Testing;
using Xunit;
using PrivateType.App.Audio;
using PrivateType.App.Bubble;
using PrivateType.App.Hotkeys;
using PrivateType.App.Speech;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;

namespace PrivateType.App.Tests.Hotkeys;

// A press and a release of the shortcut, through real dictations with a fake microphone, model and sounds.
public sealed class DictationPressesTests : IAsyncDisposable
{
    private readonly string modelPath = Path.Combine(Directory.CreateTempSubdirectory("privatetype-presses-").FullName, "model.bin");
    private readonly ParakeetEngine engine;
    private readonly ModelInMemory model;
    private readonly DictationSessionCoordinator sessions;
    private readonly BubbleDisplay display;
    private readonly DictationPresses presses;
    private readonly Shortcut shortcut = new();
    private readonly Bubble bubble = new();
    private readonly Cues cues = new();
    private readonly List<Exception> modelFailures = [];
    private PortableSettings settings = PortableSettings.Default with { ModelIdleTimeoutMinutes = 10, ModelDevice = ModelDevices.Processor };
    private Func<Exception?> microphoneFailure = () => null;

    public DictationPressesTests()
    {
        File.WriteAllBytes(modelPath, []);
        engine = new ParakeetEngine((_, _, _) => { }, _ => new FakeSpeechModel { Otherwise = "Hello there." });
        sessions = new DictationSessionCoordinator(CreateSession);
        model = new ModelInMemory(engine, sessions, () => settings, () => presses!.IsHeld, (_, _, _) => { });
        display = new BubbleDisplay(
            bubble,
            new BubbleSurroundings(() => settings, () => model.IsLoaded, () => presses!.IsHeld, press => presses!.IsCurrentHold(press), () => shortcut.ToggleMode, () => true),
            action => action(), TimeProvider.System, _ => new TaskCompletionSource().Task);
        presses = new DictationPresses(shortcut, sessions, model, display, cues, () => settings, (_, _, _) => { }, _ => Task.CompletedTask);
        presses.ModelLoadFailed += modelFailures.Add;
        model.UseFile(modelPath);
    }

    private DictationSession CreateSession(long press)
    {
        var session = new DictationSession(
            new Microphone(microphoneFailure()),
            new HeldAudioRecognizer(model.TranscribeAfter(presses.LoadingWhileListening)),
            new ForegroundTargetGuard(new SameWindow()),
            new NoInsertion(),
            finalizationTimeout: TimeSpan.FromSeconds(5));
        var load = presses.LoadingWhileListening;
        session.PresentationChanged += presentation => display.Present(presentation, load, press);
        presses.Follow(session);
        return session;
    }

    public async ValueTask DisposeAsync()
    {
        presses.Dispose();
        await sessions.DisposeAsync();
        model.Dispose();
        engine.Dispose();
        Directory.Delete(Path.GetDirectoryName(modelPath)!, recursive: true);
    }

    [Fact]
    public async Task The_ping_says_that_the_microphone_listens()
    {
        await model.EnsureLoadedAsync();

        await presses.BeginAsync(1);

        Assert.True(sessions.IsRecording);
        // Any earlier sound ends before the microphone opens, so it is never recorded.
        Assert.Equal(["awake", "stop", "ready"], cues.Played);
    }

    // The first dictation after a start must not wait for the model.
    [Fact]
    public async Task The_microphone_opens_while_the_model_still_loads()
    {
        await presses.BeginAsync(1);

        Assert.True(sessions.IsRecording);
        Assert.NotNull(presses.LoadingWhileListening);
        Assert.Contains("ready", cues.Played);
    }

    [Fact]
    public async Task A_release_ends_the_dictation_and_lets_the_output_sleep()
    {
        await model.EnsureLoadedAsync();
        await presses.BeginAsync(1);

        await presses.EndAsync();

        Assert.True(sessions.IsIdle);
        Assert.False(presses.IsHeld);
        Assert.Contains("sleep", cues.Played);
    }

    [Fact]
    public async Task A_press_released_before_its_turn_records_nothing()
    {
        await model.EnsureLoadedAsync();
        settings = settings with { ModelDevice = ModelDevices.Automatic };

        var begin = presses.BeginAsync(1);
        await presses.EndAsync();
        await begin;

        Assert.False(sessions.IsRecording);
        Assert.DoesNotContain("ready", cues.Played);
    }

    [Fact]
    public async Task A_model_that_does_not_load_is_shown_and_ends_the_dictation()
    {
        File.Delete(modelPath);

        await presses.BeginAsync(1);
        await sessions.WhenIdleAsync();

        Assert.IsType<FileNotFoundException>(Assert.Single(modelFailures));
        Assert.Equal(FailureCard.ModelLoad.Title, bubble.Error);
    }

    // Otherwise the next press would only stop a dictation that is already over.
    [Fact]
    public async Task A_toggled_dictation_that_fails_is_ended_so_the_next_press_starts_one()
    {
        await model.EnsureLoadedAsync();
        shortcut.ToggleMode = true;
        microphoneFailure = () => new InvalidOperationException("No microphone.");

        await presses.BeginAsync(1);
        await sessions.WhenIdleAsync();

        Assert.Equal(1, shortcut.EndedToggle);
        Assert.False(presses.IsHeld);
        Assert.Equal(FailureCard.Microphone.Title, bubble.Error);
    }

    [Fact]
    public async Task A_sound_that_fails_never_stops_a_dictation()
    {
        await model.EnsureLoadedAsync();
        cues.Failure = new InvalidOperationException("No speakers.");

        await presses.BeginAsync(1);

        Assert.True(sessions.IsRecording);
    }

    private sealed class Shortcut : IDictationShortcut
    {
        public bool ToggleMode { get; set; }
        public long? EndedToggle { get; private set; }

        public bool EndToggle(long press)
        {
            if (!ToggleMode || EndedToggle is not null)
                return false;
            EndedToggle = press;
            return true;
        }

        public bool ReleaseIfKeyIsUp() => false;
    }

    private sealed class Cues : IDictationCues
    {
        private readonly List<string> played = [];
        public Exception? Failure { get; set; }

        public IReadOnlyList<string> Played
        {
            get { lock (played) return played.ToList(); }
        }

        public void KeepOutputAwake() => Play("awake");
        public void LetOutputSleep() => Play("sleep");
        public void PlayReady(PortableSettings settings) => Play("ready");
        public void PlayReleased(PortableSettings settings, bool sayTranscribing) => Play("released");
        public void Announce(string phrase, PortableSettings settings) => Play(phrase);
        public void Stop() => Play("stop");

        private void Play(string cue)
        {
            if (Failure is not null)
                throw Failure;
            lock (played)
                played.Add(cue);
        }
    }

    private sealed class Bubble : IBubble
    {
        public string? Error { get; private set; }

        public void ShowError(FailureCard card) => Error = card.Title;
        public void ShowReady(PortableSettings settings, bool modelLoaded) { }
        public void ShowModelLoading(bool toggleMode) { }
        public void ShowRecording() { }
        public void ShowTranscript(string transcript) { }
        public void ShowAudioMeter(AudioMeter meter) { }
        public void ShowFinalizing() { }
        public void ShowNotInserted(TargetEligibility cause, string text, bool savedToHistory) { }
        public void ShowNotice(bool succeeded, string title, string message) { }
        public void ShowCopyResult(bool copied) { }
        public bool IsNoticeUnderPointer() => false;
    }

    private sealed class Microphone(Exception? failure) : IAudioCapture
    {
        public event Func<ReadOnlyMemory<byte>, ValueTask>? PcmAvailable { add { } remove { } }
        public event Action<Exception>? Faulted { add { } remove { } }

        public Task StartAsync(CancellationToken cancellationToken) => failure is null ? Task.CompletedTask : Task.FromException(failure);
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class SameWindow : IForegroundTarget
    {
        public DictationTarget Capture() => new("editor");
        public TargetEligibility GetEligibility(DictationTarget target) => TargetEligibility.Eligible;
    }

    private sealed class NoInsertion : ITextInjector
    {
        public void Inject(string text) { }
    }
}
