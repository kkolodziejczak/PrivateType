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
    public void A_failed_dictation_shows_the_card_for_the_part_that_failed()
    {
        var bubble = BubblePresentationMapper.Map(new DictationPresentation(DictationState.Error, string.Empty, "engine failed", Failure: DictationFailure.Transcription));

        Assert.Equal(BubblePresentationKind.Error, bubble.Kind);
        Assert.Same(FailureCard.Transcription, bubble.Card);
    }

    // A dictation that listened while its model loaded can't be transcribed once that load failed:
    // the engine's failure is the model's.
    [Fact]
    public void A_dictation_whose_model_failed_to_load_shows_the_model_card()
    {
        var bubble = BubblePresentationMapper.Map(new DictationPresentation(DictationState.Error, string.Empty, "no model", Failure: DictationFailure.Transcription), modelFailed: true);

        Assert.Same(FailureCard.ModelLoad, bubble.Card);
    }

    // Releasing it finalizes nothing, so "Transcribing" must not cover "Model didn't load".
    [Fact]
    public void A_dictation_whose_model_failed_to_load_does_not_say_it_is_transcribing()
    {
        var bubble = BubblePresentationMapper.Map(new DictationPresentation(DictationState.Finalizing, string.Empty), modelFailed: true);

        Assert.Equal(BubblePresentationKind.Unchanged, bubble.Kind);
    }

    // Its last audio frames can arrive after the card; "Listening" must not cover it either.
    [Fact]
    public void A_dictation_whose_model_failed_to_load_does_not_say_it_is_listening()
    {
        var bubble = BubblePresentationMapper.Map(new DictationPresentation(DictationState.Recording, string.Empty, AudioLevel: 0.5), modelFailed: true);

        Assert.Equal(BubblePresentationKind.Unchanged, bubble.Kind);
    }

    [Fact]
    public void A_dictation_whose_model_failed_to_load_still_ends_and_lets_the_card_rest()
    {
        var bubble = BubblePresentationMapper.Map(new DictationPresentation(DictationState.Ready, string.Empty), modelFailed: true);

        Assert.Equal(BubblePresentationKind.Hide, bubble.Kind);
    }

    [Fact]
    public void A_dictation_whose_model_loaded_says_it_is_transcribing()
    {
        var bubble = BubblePresentationMapper.Map(new DictationPresentation(DictationState.Finalizing, string.Empty));

        Assert.Equal(BubblePresentationKind.Finalizing, bubble.Kind);
    }
}
