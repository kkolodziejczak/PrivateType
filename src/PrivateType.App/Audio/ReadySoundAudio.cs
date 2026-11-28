using System.IO;
using NAudio.Wave;
using PrivateType.Core.Settings;

namespace PrivateType.App.Audio;

internal static class ReadySoundAudio
{
    internal static CueClip Load(PortableSettings settings, bool fallbackToPing)
    {
        CueClip clip;
        try
        {
            clip = settings.ReadySound switch
            {
                ReadySounds.Custom => ReadCustom(settings.CustomReadySoundPath),
                ReadySounds.Chime => Synthesize(false),
                ReadySounds.Bell => Synthesize(true),
                _ => ReadPing()
            };
        }
        catch (Exception exception) when (fallbackToPing && settings.ReadySound == ReadySounds.Custom && IsFileError(exception))
        {
            clip = ReadPing();
        }
        return Scale(clip, settings.ReadySoundVolume);
    }

    // Normalizes the clip's peak, then applies the chosen volume, so every cue sounds equally loud.
    internal static CueClip Scale(CueClip clip, int volume)
    {
        var peak = clip.Samples.Max(sample => Math.Abs(sample));
        var gain = peak > 0 ? 0.95f / peak * Math.Clamp(volume, 0, 100) / 100f : 0;
        for (var index = 0; index < clip.Samples.Length; index++)
            clip.Samples[index] *= gain;
        return clip;
    }

    internal static CueClip ReadCustom(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Choose a WAV or MP3 file first.");
        var extension = Path.GetExtension(path);
        if (!extension.Equals(".wav", StringComparison.OrdinalIgnoreCase) &&
            !extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a WAV or MP3 sound file.");
        using var reader = new AudioFileReader(path);
        return ReadClip(reader);
    }

    internal static CueClip ReadWave(Stream wave)
    {
        using var reader = new WaveFileReader(wave);
        return ReadClip(reader.ToSampleProvider());
    }

    private static CueClip ReadClip(ISampleProvider source)
    {
        var format = source.WaveFormat;
        if (format.SampleRate is < 8000 or > 192000 || format.Channels is < 1 or > 8)
            throw new InvalidDataException("The sound's audio format is not supported.");
        var samples = ReadFirstSeconds(source, 3);
        if (samples.Length == 0 || samples.Any(sample => !float.IsFinite(sample)))
            throw new InvalidDataException("The sound file contains no playable audio.");
        FadeOutEnd(samples, format);
        return new CueClip(format, samples);
    }

    private static float[] ReadFirstSeconds(ISampleProvider source, int seconds)
    {
        var format = source.WaveFormat;
        var samples = new float[format.SampleRate * format.Channels * seconds];
        var length = 0;
        while (length < samples.Length)
        {
            var count = source.Read(samples, length, samples.Length - length);
            if (count == 0)
                break;
            length += count;
        }
        Array.Resize(ref samples, length);
        return samples;
    }

    // The last hundredth of a second ramps down to silence.
    private static void FadeOutEnd(float[] samples, WaveFormat format)
    {
        var fadeFrames = Math.Min(format.SampleRate / 100, samples.Length / format.Channels);
        for (var frame = 0; frame < fadeFrames; frame++)
            for (var channel = 0; channel < format.Channels; channel++)
                samples[samples.Length - (frame + 1) * format.Channels + channel] *= (float)frame / fadeFrames;
    }

    private static CueClip ReadPing()
    {
        using var stream = typeof(DictationCues).Assembly.GetManifestResourceStream("PrivateType.ModelReady.wav")
            ?? throw new InvalidOperationException("The model-ready sound is missing.");
        return ReadWave(stream);
    }

    private static CueClip Synthesize(bool bell)
    {
        const int sampleRate = 44100;
        var samples = new float[(int)(sampleRate * (bell ? 1.1 : 0.85))];
        for (var index = 0; index < samples.Length; index++)
        {
            var time = (double)index / sampleRate;
            var attack = Math.Min(time / 0.008, 1);
            var tone = bell
                ? Math.Sin(2 * Math.PI * 880 * time) + 0.35 * Math.Sin(2 * Math.PI * 1763 * time)
                : Math.Sin(2 * Math.PI * 660 * time) * Math.Exp(-12 * time) +
                  (time < 0.2 ? 0 : Math.Sin(2 * Math.PI * 880 * (time - 0.2)) * Math.Min((time - 0.2) / 0.008, 1));
            samples[index] = (float)(tone * attack * Math.Exp(-5 * time));
        }
        return ReadClip(new CueClip(WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1), samples));
    }

    internal static bool IsFileError(Exception exception) => exception is IOException or UnauthorizedAccessException
        or ArgumentException or InvalidOperationException or NotSupportedException or FormatException
        or System.Runtime.InteropServices.COMException;
}

internal sealed class CueClip(WaveFormat waveFormat, float[] samples) : ISampleProvider
{
    private int position;
    public WaveFormat WaveFormat { get; } = waveFormat;
    internal float[] Samples { get; } = samples;

    // Each playback reads its own copy; the position cannot be rewound.
    internal CueClip Copy() => new(WaveFormat, (float[])Samples.Clone());

    public int Read(float[] buffer, int offset, int count)
    {
        var available = Math.Min(count, Samples.Length - position);
        // NAudio may expose a byte-backed WaveBuffer as float[]. Copy primitive
        // bytes rather than requiring both arrays to have the same runtime type.
        Buffer.BlockCopy(Samples, position * sizeof(float), buffer, offset * sizeof(float), available * sizeof(float));
        position += available;
        return available;
    }
}
