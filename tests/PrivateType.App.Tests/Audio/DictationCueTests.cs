using Xunit;
using PrivateType.App.Audio;
using PrivateType.Core.Settings;

namespace PrivateType.App.Tests.Audio;

public sealed class DictationCueTests
{
    [Fact]
    public void Each_voice_says_each_bundled_phrase_with_its_own_recording()
    {
        string[] voices = [SpokenCueVoices.Female, SpokenCueVoices.Male];
        string[] phrases = [SpokenCue.LoadingModel, SpokenCue.Transcribing];

        var cues = voices.SelectMany(voice => phrases.Select(phrase => Cue(voice, phrase, volume: 100).Samples)).ToArray();

        Assert.Equal(4, cues.Length);
        for (var first = 0; first < cues.Length; first++)
            for (var second = first + 1; second < cues.Length; second++)
                Assert.False(cues[first].SequenceEqual(cues[second]), $"Cues {first} and {second} are the same recording.");
    }

    [Theory]
    [InlineData(SpokenCueVoices.Female, SpokenCue.LoadingModel)]
    [InlineData(SpokenCueVoices.Female, SpokenCue.Transcribing)]
    [InlineData(SpokenCueVoices.Male, SpokenCue.LoadingModel)]
    [InlineData(SpokenCueVoices.Male, SpokenCue.Transcribing)]
    public void Bundled_spoken_cues_play_at_the_chosen_volume(string voice, string phrase)
    {
        var loud = Cue(voice, phrase, volume: 100);
        var half = Cue(voice, phrase, volume: 50);
        var muted = Cue(voice, phrase, volume: 0);

        Assert.InRange(loud.Samples.Max(Math.Abs), 0.5f, 1f);
        Assert.Equal(loud.Samples.Length, half.Samples.Length);
        Assert.All(loud.Samples.Zip(half.Samples), pair => Assert.Equal(pair.First / 2, pair.Second, 1e-6f));
        Assert.All(muted.Samples, sample => Assert.Equal(0, sample));
    }

    private static CueClip Cue(string voice, string phrase, int volume) =>
        SpokenCue.Load(phrase, PortableSettings.Default with { SpokenCueVoice = voice, ReadySoundVolume = volume })!;

    [Fact]
    public void Spoken_cues_stay_silent_when_turned_off()
    {
        Assert.Null(SpokenCue.Load(SpokenCue.LoadingModel, PortableSettings.Default with { SpokenCueVoice = SpokenCueVoices.Off }));
    }

    // The blip waits for the person's last word, stays short, and is quieter than the ready sound.
    [Fact]
    public void Release_plays_a_short_soft_blip_after_the_last_word()
    {
        var settings = PortableSettings.Default with { ReadySoundVolume = 100 };
        var blip = ReleaseCue.Load(settings, sayTranscribing: false);
        var ready = ReadySoundAudio.Load(settings, fallbackToPing: false);

        var rate = (double)(blip.WaveFormat.SampleRate * blip.WaveFormat.Channels);
        var first = Array.FindIndex(blip.Samples, IsAudible);
        var last = Array.FindLastIndex(blip.Samples, IsAudible);
        Assert.True(first >= 0, "The blip is silent.");
        Assert.InRange(first / rate, 0.2, 0.5);
        Assert.InRange((last - first) / rate, 0.02, 0.15);
        Assert.InRange(blip.Samples.Max(Math.Abs), 0.1f * ready.Samples.Max(Math.Abs), 0.75f * ready.Samples.Max(Math.Abs));
    }

    private static bool IsAudible(float sample) => Math.Abs(sample) > 0.01f;

    [Fact]
    public void A_long_dictation_hears_only_transcribing_after_the_same_delay()
    {
        var settings = PortableSettings.Default with { ReadySoundVolume = 100 };
        var voice = SpokenCue.Load(SpokenCue.Transcribing, settings)!;

        var cue = ReleaseCue.Load(settings, sayTranscribing: true);

        var delay = (int)(voice.WaveFormat.SampleRate * voice.WaveFormat.Channels * ReleaseCue.DelayAfterRelease.TotalSeconds);
        Assert.Equal(voice.WaveFormat, cue.WaveFormat);
        Assert.Equal(delay + voice.Samples.Length, cue.Samples.Length);
        Assert.All(cue.Samples[..delay], sample => Assert.Equal(0, sample));
        Assert.Equal(voice.Samples, cue.Samples[delay..]);
    }

    [Theory]
    [InlineData(SpokenCueVoices.Off, 100, false)]
    [InlineData(SpokenCueVoices.Female, 0, true)]
    public void Release_stays_a_blip_without_a_voice_and_silent_when_muted(string voice, int volume, bool silent)
    {
        var cue = ReleaseCue.Load(PortableSettings.Default with { SpokenCueVoice = voice, ReadySoundVolume = volume }, sayTranscribing: true);

        Assert.True(cue.Samples.Length / (double)cue.WaveFormat.SampleRate < ReleaseCue.DelayAfterRelease.TotalSeconds + 0.1 || silent);
        Assert.Equal(silent, cue.Samples.All(sample => sample == 0));
    }
}
