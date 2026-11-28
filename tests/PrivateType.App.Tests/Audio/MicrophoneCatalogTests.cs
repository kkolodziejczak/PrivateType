using Xunit;
using PrivateType.App.Audio;

namespace PrivateType.App.Tests.Audio;

public sealed class MicrophoneCatalogTests
{
    private static readonly IReadOnlyList<MicrophoneOption> Microphones =
    [
        new("default", "System default"),
        new("wasapi:headset", "Headset Microphone (USB Audio Device With Long Name)"),
        new("wasapi:array-1", "Microphone Array (Realtek Audio)"),
        new("wasapi:array-2", "Microphone Array (Intel Smart Sound)")
    ];

    [Fact]
    public void Maps_a_truncated_legacy_device_name_to_its_unique_endpoint()
    {
        Assert.Equal("wasapi:headset", MicrophoneCatalog.MatchLegacyProductName("Headset Microphone (USB Audio D", Microphones));
    }

    [Fact]
    public void Leaves_ambiguous_or_unknown_legacy_device_names_unmapped()
    {
        Assert.Null(MicrophoneCatalog.MatchLegacyProductName("Microphone Array", Microphones));
        Assert.Null(MicrophoneCatalog.MatchLegacyProductName("Studio Microphone", Microphones));
        Assert.Null(MicrophoneCatalog.MatchLegacyProductName("System", Microphones));
        Assert.Null(MicrophoneCatalog.MatchLegacyProductName("", Microphones));
    }

    [Fact]
    public void Keeps_non_legacy_microphone_ids_unchanged()
    {
        Assert.Equal("wasapi:headset", MicrophoneCatalog.MigrateLegacyId("wasapi:headset", Microphones));
        Assert.Equal("default", MicrophoneCatalog.MigrateLegacyId("default", Microphones));
    }
}
