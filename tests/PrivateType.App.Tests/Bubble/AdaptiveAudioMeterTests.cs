using Xunit;
using PrivateType.App.Bubble;
using PrivateType.Core.Dictation;

namespace PrivateType.App.Tests.Bubble;

public sealed class AdaptiveAudioMeterTests
{
    [Fact]
    public void Lifts_quiet_speech_without_changing_the_spectrum_shape()
    {
        double[] quiet = [0.03, 0.08, 0.16, 0.04];

        var normalized = new AdaptiveAudioMeter().Normalize(new AudioMeter(0.05, quiet));

        Assert.True(normalized.Spectrum.Max() > 2 * quiet.Max(), "Quiet speech was not lifted.");
        Assert.True(normalized.Level > 0.05);
        Assert.All(normalized.Spectrum, value => Assert.InRange(value, 0, 1));
        AssertSameShape(quiet, normalized.Spectrum);
    }

    [Fact]
    public void Keeps_silence_flat()
    {
        double[] silence = [0.01, 0.01, 0.01];

        var normalized = new AdaptiveAudioMeter().Normalize(new AudioMeter(0.01, silence));

        Assert.Equal(0, normalized.Level);
        Assert.Equal(silence.Length, normalized.Spectrum.Count);
        Assert.All(normalized.Spectrum, value => Assert.Equal(0, value));
    }

    [Theory]
    [InlineData(0.8, new[] { 0.25, 0.6, 0.95 })]
    [InlineData(0.9, new[] { 0.9, 0.5, 0.3 })]
    [InlineData(0.6, new[] { 0.85, 0.85, 0.4 })]
    public void Does_not_overamplify_loud_speech(double level, double[] loud)
    {
        var normalized = new AdaptiveAudioMeter().Normalize(new AudioMeter(level, loud));

        Assert.All(normalized.Spectrum, value => Assert.True(value < 1, "A loud band was clipped."));
        Assert.InRange(normalized.Spectrum.Max() / loud.Max(), 0.9, 1.1);
        Assert.InRange(normalized.Level, level * 0.9, Math.Min(1, level * 1.1));
        AssertSameShape(loud, normalized.Spectrum);
    }

    private static void AssertSameShape(IReadOnlyList<double> input, IReadOnlyList<double> output)
    {
        Assert.Equal(input.Count, output.Count);
        var gain = output[0] / input[0];
        Assert.All(input.Zip(output), pair => Assert.Equal(pair.First * gain, pair.Second, 6));
    }

    [Fact]
    public void Bubble_bars_stay_lower_for_quiet_speech_than_for_normal_speech()
    {
        var silence = DictationBubble.MeterLoudness(0);
        var quiet = DictationBubble.MeterLoudness(0.05);
        var normal = DictationBubble.MeterLoudness(0.72);

        Assert.True(silence < quiet && quiet < normal, $"{silence} < {quiet} < {normal}");
        Assert.All([silence, quiet, normal], loudness => Assert.InRange(loudness, 0, 1));
    }
}
