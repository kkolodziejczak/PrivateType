using PrivateType.Core.Dictation;

namespace PrivateType.App.Bubble;

internal enum BubblePresentationKind
{
    Recording,
    Finalizing,
    Cancellation,
    Error,
    Hide
}

// A not-inserted dictation also carries its cause and its whole text; a failed one, the part that failed.
internal sealed record BubblePresentation(
    BubblePresentationKind Kind,
    string Text,
    double AudioLevel,
    TargetEligibility? NotInserted = null,
    string HeldText = "",
    DictationFailure? Failure = null);

internal static class BubblePresentationMapper
{
    public static BubblePresentation Map(DictationPresentation presentation)
    {
        return presentation.State switch
        {
            DictationState.Recording => new(BubblePresentationKind.Recording, presentation.ProvisionalText, presentation.AudioLevel),
            DictationState.Finalizing when presentation.Message is not null => new(BubblePresentationKind.Cancellation, presentation.Message, presentation.AudioLevel, presentation.NotInserted, presentation.ProvisionalText),
            DictationState.Finalizing => new(BubblePresentationKind.Finalizing, string.Empty, presentation.AudioLevel),
            DictationState.Error => new(BubblePresentationKind.Error, presentation.Message ?? "Dictation was interrupted.", presentation.AudioLevel, Failure: presentation.Failure),
            _ => new(BubblePresentationKind.Hide, string.Empty, presentation.AudioLevel)
        };
    }
}
