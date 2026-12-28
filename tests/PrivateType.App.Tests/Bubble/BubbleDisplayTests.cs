using Xunit;
using PrivateType.App.Bubble;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;

namespace PrivateType.App.Tests.Bubble;

// What the person sees in the bubble, by press, and when it goes back to rest.
public sealed class BubbleDisplayTests
{
    private readonly ShownBubble bubble = new();
    private readonly Clock clock = new();
    private readonly List<long> failedPresses = [];
    private readonly BubbleDisplay display;
    private long? heldPress;

    public BubbleDisplayTests()
    {
        var surroundings = new BubbleSurroundings(() => PortableSettings.Default, () => true, () => heldPress is not null, press => heldPress == press, () => false, () => true);
        display = new BubbleDisplay(bubble, surroundings, action => action(), clock, clock.Wait);
        display.DictationFailed += failedPresses.Add;
    }

    [Fact]
    public void A_dictation_shows_its_words_then_the_wait_then_rest()
    {
        Present(DictationState.Recording, "hello");
        Assert.Equal("Recording: hello", bubble.Shown);

        Present(DictationState.Finalizing);
        Assert.Equal("Finalizing", bubble.Shown);

        Present(DictationState.Ready);
        Assert.Equal("Finalizing", bubble.Shown);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("Ready", bubble.Shown);
    }

    [Fact]
    public void A_failure_stays_long_enough_to_read_even_though_rest_follows_at_once()
    {
        Present(DictationState.Error, failure: DictationFailure.Microphone);
        Present(DictationState.Ready);

        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal($"Error: {FailureCard.Microphone.Title}", bubble.Shown);

        clock.Advance(TimeSpan.FromSeconds(1.5));
        Assert.Equal("Ready", bubble.Shown);
        Assert.Equal([1], failedPresses);
    }

    [Fact]
    public void A_failure_reported_again_after_cleanup_is_shown_once()
    {
        Present(DictationState.Error);
        display.ShowReady();

        Present(DictationState.Error);

        Assert.Equal("Ready", bubble.Shown);
        Assert.Equal([1], failedPresses);
    }

    [Fact]
    public void A_notice_waits_while_the_pointer_rests_on_it()
    {
        display.ShowCopied();
        bubble.PointerOver = true;
        clock.Advance(TimeSpan.FromSeconds(20));
        Assert.Equal("Notice: Copied", bubble.Shown);

        bubble.PointerOver = false;
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Equal("Notice: Copied", bubble.Shown);
        clock.Advance(TimeSpan.FromSeconds(1.5));
        Assert.Equal("Ready", bubble.Shown);
    }

    [Fact]
    public void A_finished_notice_never_takes_down_a_newer_dictation()
    {
        display.ShowCopied();
        Present(DictationState.Recording, "newer", press: 2);

        clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal("Recording: newer", bubble.Shown);
    }

    [Fact]
    public void Nothing_from_recent_dictations_covers_a_dictation_that_started_meanwhile()
    {
        Present(DictationState.Recording, "hello");
        heldPress = 1;

        display.ShowCopied();
        display.ShowHistoryFailure();

        Assert.Equal("Recording: hello", bubble.Shown);
    }

    [Fact]
    public void An_older_dictation_finishing_leaves_a_newer_press_its_loading_card()
    {
        display.ShowModelLoading(2);

        Present(DictationState.Finalizing, press: 1);
        Present(DictationState.Ready, press: 1);
        clock.Advance(TimeSpan.FromSeconds(1));
        display.EndModelLoading(1);

        Assert.Equal("Loading", bubble.Shown);
        display.EndModelLoading(2);
        Assert.Equal("Ready", bubble.Shown);
    }

    [Fact]
    public void A_press_still_waiting_for_the_model_gets_its_loading_card_back_after_a_notice()
    {
        heldPress = 2;
        display.ShowModelLoading(2);
        Present(DictationState.Error, press: 1);

        clock.Advance(TimeSpan.FromSeconds(6));

        Assert.Equal("Loading", bubble.Shown);
    }

    [Fact]
    public void A_model_that_did_not_load_is_named_once_for_the_dictation_that_waited_for_it()
    {
        var load = Task.FromException(new TimeoutException());
        display.ShowModelLoadFailure(1);

        display.Present(new(DictationState.Finalizing, string.Empty), load, 1);
        display.Present(new(DictationState.Error, string.Empty), load, 1);

        Assert.Equal($"Error: {FailureCard.ModelLoad.Title}", bubble.Shown);
        Assert.Equal(1, bubble.Errors);
    }

    [Fact]
    public void A_notice_far_from_closing_is_checked_again_after_one_poll() =>
        Assert.Equal(BubbleDisplay.NoticeHoverPoll, BubbleDisplay.NextNoticeCheck(TimeSpan.FromSeconds(5)));

    [Fact]
    public void A_notice_closing_within_one_poll_is_checked_when_it_closes() =>
        Assert.Equal(TimeSpan.FromMilliseconds(100), BubbleDisplay.NextNoticeCheck(TimeSpan.FromMilliseconds(100)));

    [Fact]
    public void A_notice_past_its_close_time_is_still_checked_after_one_poll()
    {
        Assert.Equal(BubbleDisplay.NoticeHoverPoll, BubbleDisplay.NextNoticeCheck(TimeSpan.Zero));
        Assert.Equal(BubbleDisplay.NoticeHoverPoll, BubbleDisplay.NextNoticeCheck(TimeSpan.FromMilliseconds(-40)));
    }

    private void Present(DictationState state, string words = "", long press = 1, DictationFailure? failure = null) =>
        display.Present(new(state, words, Failure: failure), null, press);

    private sealed class ShownBubble : IBubble
    {
        public string Shown { get; private set; } = "Nothing";
        public int Errors { get; private set; }
        public bool PointerOver { get; set; }

        public void ShowReady(PortableSettings settings, bool modelLoaded) => Shown = "Ready";
        public void ShowModelLoading(bool toggleMode) => Shown = "Loading";
        public void ShowRecording() => Shown = "Recording";
        public void ShowTranscript(string transcript) => Shown = $"Recording: {transcript}";
        public void ShowAudioMeter(AudioMeter meter) { }
        public void ShowFinalizing() => Shown = "Finalizing";
        public void ShowNotInserted(TargetEligibility cause, string text, bool savedToHistory) => Shown = $"Not inserted: {text}";
        public void ShowNotice(bool succeeded, string title, string message) => Shown = $"Notice: {title}";
        public void ShowCopyResult(bool copied) => Shown = copied ? "Copied" : "Not copied";
        public bool IsNoticeUnderPointer() => PointerOver;

        public void ShowError(FailureCard card)
        {
            Errors++;
            Shown = $"Error: {card.Title}";
        }
    }

    // Time moves only when a test says so; whoever waits goes on, in order, as its time comes.
    private sealed class Clock : TimeProvider
    {
        private readonly List<(DateTimeOffset Due, TaskCompletionSource Waiting)> waits = [];
        private DateTimeOffset now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => now;

        public Task Wait(TimeSpan delay)
        {
            var waiting = new TaskCompletionSource();
            waits.Add((now + delay, waiting));
            return waiting.Task;
        }

        public void Advance(TimeSpan time)
        {
            var end = now + time;
            while (waits.Where(wait => wait.Due <= end).OrderBy(wait => wait.Due).FirstOrDefault() is { Waiting: not null } next)
            {
                waits.Remove(next);
                now = next.Due;
                next.Waiting.SetResult();
            }
            now = end;
        }
    }
}
