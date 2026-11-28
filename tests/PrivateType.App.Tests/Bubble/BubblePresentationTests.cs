using Xunit;
using PrivateType.App.Bubble;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Tests.Bubble;

public sealed class BubblePresentationTests
{
    [Fact]
    public void Loads_both_tray_icons_from_the_application_resources()
    {
        // Registers the pack:// scheme, as a running WPF application does.
        _ = System.IO.Packaging.PackUriHelper.UriSchemePack;

        using var icons = new TrayIconSet();

        Assert.True(icons.Ready.Width > 0 && icons.Ready.Height > 0);
        Assert.True(icons.Listening.Width > 0 && icons.Listening.Height > 0);
        using var ready = icons.Ready.ToBitmap();
        using var listening = icons.Listening.ToBitmap();
        Assert.True(ready.Width > 0 && listening.Width > 0);
    }

    // The render loop asks for one render per burst of frames and draws only the latest one.
    [Fact]
    public void Coalesces_frames_to_the_latest_and_asks_again_after_each_render()
    {
        var queue = new LatestValueQueue<DictationPresentation>();
        var first = new DictationPresentation(DictationState.Recording, "first", null, 0.25);
        var latest = new DictationPresentation(DictationState.Recording, "latest", null, 0.75);
        Assert.False(queue.TryTake(out _));

        Assert.True(queue.Enqueue(first));
        Assert.False(queue.Enqueue(latest));
        Assert.True(queue.TryTake(out var rendered));
        Assert.Equal("latest", rendered!.ProvisionalText);
        Assert.Equal(0.75, rendered.AudioLevel);

        Assert.False(queue.TryTake(out var none));
        Assert.Null(none);
        Assert.True(queue.Enqueue(first));
    }

    [Fact]
    public void Maps_target_cancellation_to_a_visible_bubble_notice()
    {
        var presentation = new DictationPresentation(DictationState.Finalizing, string.Empty, "Text not inserted", 0.25);

        var bubble = BubblePresentationMapper.Map(presentation);

        Assert.Equal(BubblePresentationKind.Cancellation, bubble.Kind);
        Assert.Equal("Text not inserted", bubble.Text);
    }

    [Fact]
    public void Hands_the_bubble_the_whole_text_and_cause_of_a_dictation_that_was_not_inserted()
    {
        var presentation = new DictationPresentation(DictationState.Finalizing, "the whole dictation", "Text not inserted", 0, TargetEligibility.Ineligible);

        var bubble = BubblePresentationMapper.Map(presentation);

        Assert.Equal(TargetEligibility.Ineligible, bubble.NotInserted);
        Assert.Equal("the whole dictation", bubble.HeldText);
    }

    [Fact]
    public void Maps_recording_audio_level_and_preview_to_the_bubble()
    {
        var presentation = new DictationPresentation(DictationState.Recording, "tekst", null, 0.75);

        var bubble = BubblePresentationMapper.Map(presentation);

        Assert.Equal(BubblePresentationKind.Recording, bubble.Kind);
        Assert.Equal("tekst", bubble.Text);
        Assert.Equal(0.75, bubble.AudioLevel);
    }
}
