using Xunit;
using PrivateType.App.Bubble;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Tests.Bubble;

// A failed dictation's card names the part that failed; only the microphone's points at the microphone.
public sealed class FailureCardTests
{
    [Fact]
    public void A_microphone_failure_says_so_and_opens_the_microphone_settings()
    {
        var card = FailureCard.For(DictationFailure.Microphone);

        Assert.Equal("Microphone unavailable", card.Title);
        Assert.Equal(BubbleAction.MicrophoneSettings, card.Action);
    }

    [Fact]
    public void An_engine_failure_says_it_couldnt_transcribe_and_opens_diagnostics()
    {
        var card = FailureCard.For(DictationFailure.Transcription);

        Assert.Equal(("Couldn't transcribe", "Try again. If it keeps failing, Diagnostics shows why.", BubbleAction.Diagnostics), (card.Title, card.Text, card.Action));
    }

    [Fact]
    public void An_insertion_failure_says_it_couldnt_paste_and_opens_diagnostics()
    {
        var card = FailureCard.For(DictationFailure.Insertion);

        Assert.Equal(("Couldn't paste", "The dictation could not be pasted or copied.", BubbleAction.Diagnostics), (card.Title, card.Text, card.Action));
    }

    [Fact]
    public void A_failure_of_no_known_part_says_the_dictation_failed_and_opens_diagnostics()
    {
        var card = FailureCard.For(null);

        Assert.Equal(("Dictation failed", "Try again. If it keeps failing, Diagnostics shows why.", BubbleAction.Diagnostics), (card.Title, card.Text, card.Action));
    }

    [Theory]
    [InlineData(DictationFailure.Transcription)]
    [InlineData(DictationFailure.Insertion)]
    [InlineData(null)]
    public void Only_the_microphone_failure_mentions_the_microphone(DictationFailure? failure)
    {
        var card = FailureCard.For(failure);

        Assert.DoesNotContain("icrophone", card.Title + card.Text);
    }

    [Fact]
    public void A_failed_dictation_reaches_the_bubble_with_the_part_that_failed()
    {
        var bubble = BubblePresentationMapper.Map(new DictationPresentation(DictationState.Error, string.Empty, "engine failed", Failure: DictationFailure.Transcription));

        Assert.Equal(BubblePresentationKind.Error, bubble.Kind);
        Assert.Equal(DictationFailure.Transcription, bubble.Failure);
    }
}
