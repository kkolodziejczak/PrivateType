using PrivateType.Core;

namespace PrivateType.App;

internal enum BubblePresentationKind
{
    Recording,
    Finalizing,
    Cancellation,
    Error,
    Hide
}

// A not-inserted dictation also carries its cause and its whole text.
internal sealed record BubblePresentation(BubblePresentationKind Kind, string Text, double AudioLevel, TargetEligibility? NotInserted = null, string HeldText = "");

// Keeps only the newest value between renders, so a slow UI thread draws the latest state once
// instead of every state it missed. Enqueue says whether a render must be scheduled.
internal sealed class LatestValueQueue<T> where T : class
{
    private readonly object gate = new();
    private T? latest;
    private bool renderScheduled;

    public bool Enqueue(T value)
    {
        lock (gate)
        {
            latest = value;
            if (renderScheduled)
                return false;

            renderScheduled = true;
            return true;
        }
    }

    public bool TryTake(out T? value)
    {
        lock (gate)
        {
            value = latest;
            latest = null;
            renderScheduled = false;
            return value is not null;
        }
    }
}

internal static class BubblePresentationMapper
{
    public static BubblePresentation Map(DictationPresentation presentation)
    {
        return presentation.State switch
        {
            DictationState.Recording => new(BubblePresentationKind.Recording, presentation.ProvisionalText, presentation.AudioLevel),
            DictationState.Finalizing when presentation.Message is not null => new(BubblePresentationKind.Cancellation, presentation.Message, presentation.AudioLevel, presentation.NotInserted, presentation.ProvisionalText),
            DictationState.Finalizing => new(BubblePresentationKind.Finalizing, string.Empty, presentation.AudioLevel),
            DictationState.Error => new(BubblePresentationKind.Error, presentation.Message ?? "Dictation was interrupted.", presentation.AudioLevel),
            _ => new(BubblePresentationKind.Hide, string.Empty, presentation.AudioLevel)
        };
    }
}
