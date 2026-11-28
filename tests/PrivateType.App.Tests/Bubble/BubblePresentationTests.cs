using Xunit;
using PrivateType.App.Bubble;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Tests.Bubble;

public sealed class BubblePresentationTests
{
    [Fact]
    public void Targets_tray_icons_at_the_current_application_assembly()
    {
        Assert.Equal(
            "/PrivateType;component/Assets/PrivateType.ready.ico",
            TrayIconSet.ResourceUri("PrivateType.ready.ico").OriginalString);
    }

    [Theory]
    [InlineData(false, 1.0)]
    [InlineData(true, 0.7)]
    public void Keeps_the_unloaded_ready_bubble_opaque_and_dims_only_the_loaded_key(bool modelLoaded, double expected)
    {
        Assert.Equal(expected, DictationBubble.OpacityForReadyState(modelLoaded));
    }

    [Fact]
    public void Uses_forty_four_frequency_bars_for_the_live_spectrum()
    {
        Assert.Equal(44, DictationBubble.SpectrumBarCount);
    }

    [Fact]
    public void Draws_the_live_spectrum_as_a_twenty_bar_meter()
    {
        Assert.Equal(20, DictationBubble.MeterBarCount);
    }

    [Fact]
    public void Uses_the_model_loading_copy_for_a_cold_start()
    {
        Assert.Contains("Loading the model", DictationBubble.ModelLoadingTitle);
        Assert.Contains("Keep holding", DictationBubble.ModelLoadingHint);
    }

    [Fact]
    public void Coalesces_audio_meter_updates_to_the_latest_value()
    {
        var queue = new LatestValueQueue<AudioMeter>();
        Assert.True(queue.Enqueue(new AudioMeter(0.2, [0.2])));
        Assert.False(queue.Enqueue(new AudioMeter(0.8, [0.8])));

        Assert.True(queue.TryTake(out var meter));
        Assert.Equal(0.8, meter!.Level);
    }

    [Fact]
    public void Has_nothing_to_render_once_the_latest_value_was_taken()
    {
        var queue = new LatestValueQueue<AudioMeter>();
        Assert.False(queue.TryTake(out _));

        queue.Enqueue(new AudioMeter(0.5, [0.5]));
        Assert.True(queue.TryTake(out _));

        Assert.False(queue.TryTake(out var none));
        Assert.Null(none);
        // Taking ends the scheduled render, so the next value asks for a new one.
        Assert.True(queue.Enqueue(new AudioMeter(0.6, [0.6])));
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
    public void Maps_recording_audio_level_to_the_bubble()
    {
        var presentation = new DictationPresentation(DictationState.Recording, "tekst", null, 0.75);

        var bubble = BubblePresentationMapper.Map(presentation);

        Assert.Equal(BubblePresentationKind.Recording, bubble.Kind);
        Assert.Equal(0.75, bubble.AudioLevel);
    }

    [Fact]
    public void Maps_recording_state_even_when_the_ready_panel_is_already_visible()
    {
        var presentation = new DictationPresentation(DictationState.Recording, "live text", null, 0.25);

        var bubble = BubblePresentationMapper.Map(presentation);

        Assert.Equal(BubblePresentationKind.Recording, bubble.Kind);
        Assert.Equal("live text", bubble.Text);
    }

    [Fact]
    public void Coalesces_audio_frame_presentations_to_the_latest_pending_render()
    {
        var queue = new LatestValueQueue<DictationPresentation>();
        var first = new DictationPresentation(DictationState.Recording, "first", null, 0.25);
        var latest = new DictationPresentation(DictationState.Recording, "latest", null, 0.75);

        Assert.True(queue.Enqueue(first));
        Assert.False(queue.Enqueue(latest));
        Assert.True(queue.TryTake(out var rendered));
        Assert.Equal("latest", rendered!.ProvisionalText);
        Assert.Equal(0.75, rendered.AudioLevel);
        Assert.True(queue.Enqueue(first));
    }

    [Fact]
    public void Loading_hint_matches_the_shortcut_behavior()
    {
        Assert.Contains("Keep holding", DictationBubble.ModelLoadingHint);
        Assert.DoesNotContain("holding", DictationBubble.ModelLoadingToggleHint);
    }
}
