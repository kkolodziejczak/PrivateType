using PrivateType.Core.Dictation;

namespace PrivateType.App.Bubble;

internal enum BubblePresentationKind
{
    Recording,
    Finalizing,
    Cancellation,
    Error,
    Hide,
    // Leaves what the bubble shows as it is.
    Unchanged
}

// A not-inserted dictation also carries its cause and its whole text; a failed one, the card that names what failed.
internal sealed record BubblePresentation(
    BubblePresentationKind Kind,
    string Text,
    double AudioLevel,
    TargetEligibility? NotInserted = null,
    string HeldText = "",
    FailureCard? Card = null);

internal static class BubblePresentationMapper
{
    // modelFailed: the model this dictation waited for failed to load, so nothing can transcribe it and
    // "Model didn't load" stays up until the dictation ends: neither its last audio frames nor its
    // release may cover it.
    public static BubblePresentation Map(DictationPresentation presentation, bool modelFailed = false)
    {
        return presentation.State switch
        {
            DictationState.Recording => new(modelFailed ? BubblePresentationKind.Unchanged : BubblePresentationKind.Recording, presentation.ProvisionalText, presentation.AudioLevel),
            DictationState.Finalizing => MapFinalizing(presentation, modelFailed),
            DictationState.Error => new(BubblePresentationKind.Error, presentation.Message ?? "Dictation was interrupted.", presentation.AudioLevel,
                Card: modelFailed ? FailureCard.ModelLoad : FailureCard.For(presentation.Failure)),
            _ => new(BubblePresentationKind.Hide, string.Empty, presentation.AudioLevel)
        };
    }

    private static BubblePresentation MapFinalizing(DictationPresentation presentation, bool modelFailed) =>
        presentation.Message is not null
            ? new(BubblePresentationKind.Cancellation, presentation.Message, presentation.AudioLevel, presentation.NotInserted, presentation.ProvisionalText)
            : new(modelFailed ? BubblePresentationKind.Unchanged : BubblePresentationKind.Finalizing, string.Empty, presentation.AudioLevel);
}
