using PrivateType.App.Licenses;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Bubble;

// What the bubble says when a dictation fails: the title names the part that failed, one sentence says
// what to try, and one key takes the first step. Only a microphone failure points at the microphone;
// everything else sends the person to Diagnostics, which names the error.
internal sealed record FailureCard(string Title, string Text, BubbleAction Action)
{
    private const string TryAgain = "Try again. If it keeps failing, Diagnostics shows why.";

    public static FailureCard Microphone { get; } = new("Microphone unavailable", SystemLinks.MicrophoneFix, BubbleAction.MicrophoneSettings);
    public static FailureCard Transcription { get; } = new("Couldn't transcribe", TryAgain, BubbleAction.Diagnostics);
    public static FailureCard Insertion { get; } = new("Couldn't paste", "The dictation could not be pasted or copied.", BubbleAction.Diagnostics);
    public static FailureCard ModelLoad { get; } = new("Model didn't load", TryAgain, BubbleAction.Diagnostics);
    public static FailureCard Unknown { get; } = new("Dictation failed", TryAgain, BubbleAction.Diagnostics);

    public static FailureCard For(DictationFailure? failure) => failure switch
    {
        DictationFailure.Microphone => Microphone,
        DictationFailure.Transcription => Transcription,
        DictationFailure.Insertion => Insertion,
        _ => Unknown
    };
}
