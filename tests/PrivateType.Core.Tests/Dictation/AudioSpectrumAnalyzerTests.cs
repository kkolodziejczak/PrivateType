using Xunit;
using PrivateType.Core.Dictation;

namespace PrivateType.Core.Tests.Dictation;

public sealed class AudioSpectrumAnalyzerTests
{
    [Fact]
    public void Places_low_middle_and_high_tones_in_distinct_ascending_bands()
    {
        var meters = new[] { 200d, 1_000, 4_000 }.Select(frequency => AudioSpectrumAnalyzer.Analyze(TestAudio.Tone(frequency))).ToArray();
        var peaks = meters.Select(meter => LoudestBand(meter.Spectrum)).ToArray();

        Assert.True(peaks[0] < peaks[1] && peaks[1] < peaks[2], $"Peaks were in bands {string.Join(", ", peaks)}.");
        for (var tone = 0; tone < meters.Length; tone++)
        {
            Assert.True(meters[tone].Level > 0);
            // Each tone stands out in its own band against the energy the other tones leave there.
            for (var other = 0; other < meters.Length; other++)
            {
                if (other != tone)
                    Assert.True(meters[tone].Spectrum[peaks[tone]] - meters[other].Spectrum[peaks[tone]] > 0.3,
                        $"Band {peaks[tone]}: {meters[tone].Spectrum[peaks[tone]]:F3} for its tone, {meters[other].Spectrum[peaks[tone]]:F3} for another.");
            }
        }
    }

    [Fact]
    public void Produces_a_silent_meter_for_silence()
    {
        var bandCount = AudioSpectrumAnalyzer.Analyze(TestAudio.Tone(1_000)).Spectrum.Count;

        var meter = AudioSpectrumAnalyzer.Analyze(new byte[2_048]);

        Assert.Equal(0, meter.Level);
        Assert.NotEmpty(meter.Spectrum);
        Assert.Equal(bandCount, meter.Spectrum.Count);
        Assert.All(meter.Spectrum, value => Assert.Equal(0, value));
    }

    private static int LoudestBand(IReadOnlyList<double> spectrum) =>
        spectrum.Select((value, index) => (value, index)).MaxBy(item => item.value).index;
}
