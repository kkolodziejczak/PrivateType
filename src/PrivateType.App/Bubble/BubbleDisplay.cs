using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;

namespace PrivateType.App.Bubble;

// The states the bubble can be put in.
internal interface IBubble
{
    void ShowReady(PortableSettings settings, bool modelLoaded);
    void ShowModelLoading(bool toggleMode);
    void ShowRecording();
    void ShowTranscript(string transcript);
    void ShowAudioMeter(AudioMeter meter);
    void ShowFinalizing();
    void ShowNotInserted(TargetEligibility cause, string text, bool savedToHistory);
    void ShowNotice(bool succeeded, string title, string message);
    void ShowError(FailureCard card);
    void ShowCopyResult(bool copied);
    bool IsNoticeUnderPointer();
}

// What the bubble needs to know: the settings, whether the model is loaded, whether the shortcut is held (and still for
// the given press), whether it toggles, and whether Recent dictations keeps a text that was not inserted.
internal sealed record BubbleSurroundings(
    Func<PortableSettings> Settings,
    Func<bool> IsModelLoaded,
    Func<bool> IsShortcutHeld,
    Func<long, bool> IsCurrentHold,
    Func<bool> ToggleMode,
    Func<bool> KeepsDictations);

// Puts the bubble in the right state for the right press, and back to rest once a card has been read. Dictations report
// from their own threads through Present and PresentAudioMeter; everything else is used on the UI thread, where post
// runs an action.
internal sealed class BubbleDisplay(
    IBubble bubble,
    BubbleSurroundings surroundings,
    Action<Action> post,
    TimeProvider clock,
    Func<TimeSpan, Task> wait)
{
    internal const string CopiedTitle = "Copied";
    // What the bubble says after a recent dictation was handed back: its title names what happened.
    internal const string CopiedText = "Press Ctrl+V to paste it.";
    internal static readonly TimeSpan NoticeHoverPoll = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan HideDelay = TimeSpan.FromMilliseconds(700);
    // Three lines can't be read in two seconds.
    internal static readonly TimeSpan NoticeTime = TimeSpan.FromSeconds(5);

    // What a dictation shows, with the model load it waited for (null when the model was already loaded)
    // and the hook's number for the press it was created for.
    private sealed record PressPresentation(DictationPresentation Presentation, Task? Load, long Press);

    // Recording frames may be skipped; every other state is drawn in order.
    private readonly PresentationQueue<PressPresentation> presentations =
        new(presentation => presentation.Presentation.State == DictationState.Recording);
    private readonly LatestValueQueue<AudioMeter> audioMeters = new();
    // What the bubble shows and for which press; every change to the bubble goes through it.
    private readonly BubbleOwner owner = new();
    // The press whose failure the bubble last showed; a dictation reports its failure again after cleanup.
    private long errorShownForPress;

    // The bubble rests or shows how a dictation ended, so nothing listens any more.
    public event Action? ListeningEnded;

    // The dictation of this press failed and its card is up.
    public event Action<long>? DictationFailed;

    public bool IsResting => owner.IsResting;

    public void ShowReady()
    {
        owner.ShowReady();
        ListeningEnded?.Invoke();
        bubble.ShowReady(surroundings.Settings(), surroundings.IsModelLoaded());
    }

    // The resting bubble shows whether the model is loaded, so it is redrawn when that changes. A dictation
    // or a notice returns to the refreshed resting bubble by itself.
    public void RefreshResting()
    {
        if (!surroundings.IsShortcutHeld() && owner.IsResting)
            ShowReady();
    }

    // A pending return to rest from the previous dictation must not cover this load.
    public void ShowModelLoading(long press)
    {
        owner.ShowLoading(press);
        bubble.ShowModelLoading(surroundings.ToggleMode());
    }

    // The load is over; a notice drawn over its card no longer gives the card back.
    public void ModelLoadEnded(long press) => owner.LoadEnded(press);

    // Only this press's own loading card comes down: its dictation, a failure card, or a newer press shows its own state.
    public void EndModelLoading(long press)
    {
        if (owner.ShowsLoadingFor(press))
            ShowReady();
    }

    // The press's dictation then fails for the same reason; its report is not shown again.
    public void ShowModelLoadFailure(long press)
    {
        ShowFailure(FailureCard.ModelLoad);
        errorShownForPress = press;
    }

    public void ShowFailure(FailureCard card)
    {
        bubble.ShowError(card);
        ReturnToRestAfterNotice();
    }

    // A recent dictation could not be pasted; never over a dictation that started meanwhile.
    public void ShowHistoryFailure()
    {
        if (!surroundings.IsShortcutHeld())
            ShowFailure(FailureCard.Insertion);
    }

    public void ShowCopied()
    {
        // Never cover a dictation that started meanwhile.
        if (surroundings.IsShortcutHeld())
            return;

        bubble.ShowNotice(succeeded: true, CopiedTitle, CopiedText);
        ReturnToRestAfterNotice();
    }

    // The result shows on the held card, which gets a full reading time again.
    public void ShowCopyResult(bool copied)
    {
        bubble.ShowCopyResult(copied);
        ReturnToRestAfterNotice();
    }

    public void Present(DictationPresentation presentation, Task? load, long press)
    {
        if (presentations.Enqueue(new(presentation, load, press)))
            post(RenderPending);
    }

    public void PresentAudioMeter(AudioMeter meter)
    {
        if (audioMeters.Enqueue(meter))
            post(RenderLatestAudioMeter);
    }

    private void RenderLatestAudioMeter()
    {
        if (audioMeters.TryTake(out var meter))
            bubble.ShowAudioMeter(meter!);
    }

    private void RenderPending()
    {
        foreach (var presentation in presentations.TakeAll())
            Render(presentation);
    }

    private void Render(PressPresentation presentation)
    {
        // A load that failed or timed out leaves nothing to transcribe with.
        var modelFailed = presentation.Load is { IsCompleted: true, IsCompletedSuccessfully: false };
        var bubblePresentation = BubblePresentationMapper.Map(presentation.Presentation, modelFailed);
        if (!Changes(presentation.Press, bubblePresentation.Kind))
            return;

        Render(bubblePresentation);
        if (bubblePresentation.Kind != BubblePresentationKind.Error)
            return;
        errorShownForPress = presentation.Press;
        DictationFailed?.Invoke(presentation.Press);
    }

    // Leaves the bubble as it is when nothing changes for it: an unchanged state, the same press's failure
    // reported again, or an older dictation finishing behind a newer press's loading card.
    private bool Changes(long press, BubblePresentationKind kind) => kind switch
    {
        BubblePresentationKind.Unchanged => false,
        BubblePresentationKind.Error => errorShownForPress != press,
        BubblePresentationKind.Recording or BubblePresentationKind.Finalizing or BubblePresentationKind.Hide =>
            !owner.ShowsLoadingForAnotherPress(press),
        _ => true
    };

    private void Render(BubblePresentation presentation)
    {
        switch (presentation.Kind)
        {
            case BubblePresentationKind.Recording:
                owner.ShowDictation();
                bubble.ShowRecording();
                bubble.ShowTranscript(presentation.Text);
                break;
            case BubblePresentationKind.Finalizing:
                owner.ShowDictation();
                bubble.ShowFinalizing();
                break;
            case BubblePresentationKind.Cancellation:
                ShowCancellation(presentation);
                break;
            case BubblePresentationKind.Error:
                ShowDictationFailure(presentation.Card);
                break;
            case BubblePresentationKind.Hide:
                // A "Text not inserted" message stays readable even though Ready follows it at once.
                _ = ReturnToRestAsync(owner.Rest(), RestDelay());
                break;
        }
    }

    private void ShowDictationFailure(FailureCard? card)
    {
        ListeningEnded?.Invoke();
        ShowFailure(card ?? FailureCard.Unknown);
    }

    private void ShowCancellation(BubblePresentation presentation)
    {
        ListeningEnded?.Invoke();
        if (presentation.NotInserted is { } cause)
            bubble.ShowNotInserted(cause, presentation.HeldText, savedToHistory: surroundings.KeepsDictations());
        else
            bubble.ShowNotice(succeeded: false, DictationBubble.NotInsertedTitle, presentation.Text);
        // Returns to rest by itself, also when the dictation's own rest is left out behind a newer press.
        ReturnToRestAfterNotice();
    }

    private TimeSpan RestDelay()
    {
        var readable = owner.ReadableFor(clock.GetUtcNow());
        return readable > HideDelay ? readable : HideDelay;
    }

    // A failure or notice card stays up for its reading time, unless something newer is shown.
    private void ReturnToRestAfterNotice() =>
        _ = ReturnToRestAsync(owner.ShowNotice(clock.GetUtcNow() + NoticeTime), NoticeTime);

    // A notice stays up while the pointer rests on it, and closes a full reading time after the pointer leaves.
    private async Task ReturnToRestAsync(int version, TimeSpan delay)
    {
        var closeAt = clock.GetUtcNow() + delay;
        while (true)
        {
            await wait(NextNoticeCheck(closeAt - clock.GetUtcNow()));
            if (!owner.IsCurrent(version))
                return;
            if (bubble.IsNoticeUnderPointer())
                closeAt = clock.GetUtcNow() + NoticeTime;
            else if (clock.GetUtcNow() >= closeAt)
                break;
        }

        ShowRestingState();
    }

    // The wait before the next look at the pointer: a poll, or less when the notice closes sooner.
    internal static TimeSpan NextNoticeCheck(TimeSpan untilClose) =>
        untilClose < NoticeHoverPoll && untilClose > TimeSpan.Zero ? untilClose : NoticeHoverPoll;

    // After a notice: a press still held while its model loads gets its loading card back; otherwise the
    // bubble rests.
    private void ShowRestingState()
    {
        if (owner.LoadingOwedTo is { } press && surroundings.IsCurrentHold(press))
            ShowModelLoading(press);
        else
            ShowReady();
    }
}
