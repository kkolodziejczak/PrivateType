using Xunit;
using PrivateType.Core.Model;
using PrivateType.Core.Settings;

namespace PrivateType.Core.Tests;

public sealed class SpeechModelTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"private-type-speech-model-tests-{Guid.NewGuid():N}");

    [Fact]
    public void Pins_Parakeet_to_NVIDIAs_official_Q8_0_GGUF_at_a_fixed_revision()
    {
        var manifest = SpeechModelCatalog.Parakeet.Manifest;

        Assert.Equal("https", SpeechModelCatalog.Parakeet.LicenseUri.Scheme);
        Assert.Equal("https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3/resolve/541d1f99c6b0c3cd0b11a95167540bb8edefd82b/parakeet-tdt-0.6b-v3.q8_0.gguf", manifest.DownloadUri.AbsoluteUri);
        Assert.Equal(713975456L, manifest.ExpectedBytes);
        Assert.Equal("e3880d0aaaaf2c308ea2c35016b2b895c423eb3fda924c1b463d1c19b7f4d32e", ModelArtifactVerifier.NormalizeSha256(manifest.Sha256));
    }

    [Fact]
    public void An_unparseable_file_restores_safe_defaults_with_a_warning()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "settings.json"), "{ not json");

        var loaded = new PortableSettingsStore(directory).Load();

        Assert.True(loaded.Unreadable);
        Assert.Equal(PortableSettings.Default, loaded.Settings);
        Assert.NotNull(loaded.Warning);
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }
}
