using NAudio.Wave;
using Xunit;
using PrivateType.App.Audio;
using PrivateType.Core.Settings;

namespace PrivateType.App.Tests.Audio;

public sealed class ReadySoundAudioTests
{
    [Fact]
    public void Playback_adapter_reads_samples_into_its_byte_backed_buffer()
    {
        var clip = new CueClip(WaveFormat.CreateIeeeFloatWaveFormat(44100, 1), [0.25f, -0.5f, 1f]);
        var playback = clip.ToWaveProvider();
        var buffer = Enumerable.Repeat((byte)0x7F, 16).ToArray();

        Assert.Equal(8, playback.Read(buffer, 4, 8));
        Assert.Equal(0.25f, BitConverter.ToSingle(buffer, 4));
        Assert.Equal(-0.5f, BitConverter.ToSingle(buffer, 8));
        Assert.All(buffer.Take(4).Concat(buffer.Skip(12)), value => Assert.Equal((byte)0x7F, value));
        Assert.Equal(4, playback.Read(buffer, 0, 8));
        Assert.Equal(1f, BitConverter.ToSingle(buffer, 0));
        Assert.Equal(0, playback.Read(buffer, 0, 8));
    }

    // Ping is the bundled recording; chime and bell are synthesized.
    [Theory]
    [InlineData("ping")]
    [InlineData("chime")]
    [InlineData("bell")]
    public void Built_in_sounds_are_audible_bounded_and_use_selected_volume(string sound)
    {
        var clip = ReadySoundAudio.Load(PortableSettings.Default with { ReadySound = sound, ReadySoundVolume = 80 }, false);
        Assert.InRange(clip.Samples.Length / (double)(clip.WaveFormat.SampleRate * clip.WaveFormat.Channels), 0.1, 3);
        Assert.InRange(clip.Samples.Max(sample => Math.Abs(sample)), 0.1f, 1f);
        var halfVolume = ReadySoundAudio.Load(PortableSettings.Default with { ReadySound = sound, ReadySoundVolume = 40 }, false);
        Assert.Equal(clip.Samples.Select(sample => sample / 2).ToArray(), halfVolume.Samples);
    }

    [Fact]
    public void Zero_volume_produces_silence()
    {
        var clip = ReadySoundAudio.Load(PortableSettings.Default with { ReadySoundVolume = 0 }, false);
        Assert.All(clip.Samples, sample => Assert.Equal(0, sample));
    }

    [Fact]
    public void Missing_custom_file_falls_back_only_for_normal_playback()
    {
        var settings = PortableSettings.Default with { ReadySound = "custom", CustomReadySoundPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.wav") };
        var fallback = ReadySoundAudio.Load(settings, true);
        var ping = ReadySoundAudio.Load(PortableSettings.Default, false);
        Assert.Equal(ping.Samples, fallback.Samples);
        Assert.Throws<FileNotFoundException>(() => ReadySoundAudio.Load(settings, false));
    }

    [Fact]
    public void Long_custom_audio_is_trimmed_to_three_seconds_with_faded_end()
    {
        WithDirectory(directory =>
        {
            var path = WriteWave(directory, 5, channels: 2, constant: 0.5f);
            var clip = ReadySoundAudio.Load(PortableSettings.Default with { ReadySound = "custom", CustomReadySoundPath = path, ReadySoundVolume = 100 }, false);

            var channels = clip.WaveFormat.Channels;
            Assert.Equal(3 * clip.WaveFormat.SampleRate * channels, clip.Samples.Length);
            var envelope = Enumerable.Range(0, clip.Samples.Length / channels).Select(frame => Math.Abs(clip.Samples[frame * channels])).ToArray();
            var fadeStart = Array.FindIndex(envelope, level => level < envelope[0] - 1e-4f);
            Assert.InRange(envelope.Length - fadeStart, 2, clip.WaveFormat.SampleRate / 2);
            for (var frame = fadeStart + 1; frame < envelope.Length; frame++)
                Assert.True(envelope[frame] <= envelope[frame - 1], $"The fade rises at frame {frame}.");
            Assert.Equal(0, envelope[^1]);
        });
    }

    [Fact]
    public void Import_copies_audio_deduplicates_and_survives_original_removal()
    {
        WithDirectory(directory =>
        {
            var source = WriteWave(directory, 1);
            var dataDirectory = Path.Combine(directory, "app-data");
            var imported = ReadySoundStorage.Import(source, dataDirectory);
            Assert.Equal(Path.GetFileName(source), Path.GetFileName(imported));
            Assert.StartsWith(Path.GetFullPath(dataDirectory) + Path.DirectorySeparatorChar, imported);
            Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(imported));
            Assert.Equal(imported, ReadySoundStorage.Import(source, dataDirectory));
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(imported)!));
            File.Delete(source);
            ReadySoundStorage.Validate(imported);
        });
    }

    [Fact]
    public void Invalid_custom_file_is_rejected_without_an_imported_copy()
    {
        WithDirectory(directory =>
        {
            var path = Path.Combine(directory, "broken.wav");
            File.WriteAllText(path, "not audio");
            var dataDirectory = Path.Combine(directory, "app-data");
            var existing = Path.Combine(dataDirectory, "settings.json");
            Directory.CreateDirectory(dataDirectory);
            File.WriteAllText(existing, "{}");

            var error = Assert.ThrowsAny<Exception>(() => ReadySoundStorage.Import(path, dataDirectory));

            // Settings and earlier-copy import treat this as an unreadable sound and fall back to Ping.
            Assert.True(ReadySoundAudio.IsFileError(error), error.GetType().Name);
            Assert.False(string.IsNullOrWhiteSpace(error.Message));
            Assert.Equal([existing], Directory.GetFiles(dataDirectory, "*", SearchOption.AllDirectories));
            Assert.Equal("{}", File.ReadAllText(existing));
            Assert.Equal(ReadySoundAudio.Load(PortableSettings.Default, false).Samples,
                ReadySoundAudio.Load(PortableSettings.Default with { ReadySound = "custom", CustomReadySoundPath = path }, true).Samples);
        });
    }

    [Fact]
    public void Unsupported_file_extension_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => ReadySoundStorage.Validate("sound.flac"));
    }

    private static string WriteWave(string directory, int seconds, int channels = 1, float? constant = null)
    {
        var path = Path.Combine(directory, "source.wav");
        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(16000, channels));
        var samples = Enumerable.Range(0, 16000 * seconds * channels)
            .Select(index => constant ?? (float)(0.25 * Math.Sin(2 * Math.PI * 440 * (index / channels) / 16000))).ToArray();
        writer.WriteSamples(samples, 0, samples.Length);
        return path;
    }

    private static void WithDirectory(Action<string> test)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"PrivateType-ready-sound-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try { test(directory); }
        finally { Directory.Delete(directory, true); }
    }
}
