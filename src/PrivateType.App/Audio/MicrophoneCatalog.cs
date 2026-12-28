using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace PrivateType.App.Audio;

public sealed record MicrophoneOption(string Id, string DisplayName);

internal static class MicrophoneCatalog
{
    internal const string DefaultId = "default";
    private const string EndpointPrefix = "wasapi:";
    private const string LegacyWaveInPrefix = "wavein:";

    internal static IReadOnlyList<MicrophoneOption> Enumerate()
    {
        var microphones = new List<MicrophoneOption> { new(DefaultId, "System default") };
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            foreach (var device in enumerator.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
            {
                using (device)
                {
                    if (Describe(device) is { } microphone)
                        microphones.Add(microphone);
                }
            }
        }
        catch (Exception)
        {
            // Read at startup, where Windows' audio service may not be up yet: the list is then short, and a dictation
            // that finds no microphone says so itself.
        }
        return microphones;
    }

    // Null for a device that vanished while it was read, so the others are still listed.
    private static MicrophoneOption? Describe(MMDevice device)
    {
        try
        {
            return new(EndpointPrefix + device.ID, device.FriendlyName);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // Opens the saved endpoint, or the current Windows default when it is unavailable.
    internal static MMDevice Open(string microphoneId)
    {
        using var enumerator = new MMDeviceEnumerator();
        if (microphoneId.StartsWith(EndpointPrefix, StringComparison.Ordinal))
        {
            try
            {
                var device = enumerator.GetDevice(microphoneId[EndpointPrefix.Length..]);
                if (device.State == DeviceState.Active)
                    return device;
                device.Dispose();
            }
            catch (COMException)
            {
            }
        }

        try
        {
            return enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Console);
        }
        catch (COMException exception)
        {
            throw new InvalidOperationException("No microphone is available. Connect or enable a recording device.", exception);
        }
    }

    // Settings from v1.0.7 and earlier store an MME position ("wavein:N"), which shifts
    // whenever devices are added or removed. Map it to a stable endpoint once, by name.
    internal static string MigrateLegacyId(string microphoneId, IReadOnlyList<MicrophoneOption> microphones)
    {
        if (!microphoneId.StartsWith(LegacyWaveInPrefix, StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(microphoneId[LegacyWaveInPrefix.Length..], out var deviceNumber)
            || deviceNumber < 0
            || deviceNumber >= WaveIn.DeviceCount)
        {
            return microphoneId;
        }

        return MatchLegacyProductName(WaveIn.GetCapabilities(deviceNumber).ProductName, microphones) ?? microphoneId;
    }

    // MME truncates product names to 31 characters, so match by prefix and accept only one candidate.
    internal static string? MatchLegacyProductName(string productName, IReadOnlyList<MicrophoneOption> microphones)
    {
        if (string.IsNullOrWhiteSpace(productName))
            return null;

        var matches = microphones
            .Where(microphone => microphone.Id.StartsWith(EndpointPrefix, StringComparison.Ordinal)
                && microphone.DisplayName.StartsWith(productName, StringComparison.Ordinal))
            .ToList();
        return matches.Count == 1 ? matches[0].Id : null;
    }
}
