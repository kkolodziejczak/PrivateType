using System.Security.Cryptography;
using PrivateType.Core;
using Xunit;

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

    [Fact]
    public async Task Reports_presence_by_size_and_deletes_only_its_own_model()
    {
        var payload = "synthetic model"u8.ToArray();
        var manifest = new ModelManifest("test", new Uri("https://example.test/model"), "model.gguf", payload.Length, Convert.ToHexString(SHA256.HashData(payload)));
        var provisioner = new ModelProvisioner(directory, manifest, new ThrowingDownloader());
        Directory.CreateDirectory(directory);
        var neighbour = Path.Combine(directory, "other.gguf");
        File.WriteAllBytes(neighbour, payload);
        Assert.False(provisioner.IsPresent());

        File.WriteAllBytes(provisioner.ModelPath, payload);
        File.WriteAllBytes($"{provisioner.ModelPath}.{ModelArtifactVerifier.NormalizeSha256(manifest.Sha256)}.abc.partial", [1]);
        Assert.True(provisioner.IsPresent());

        await provisioner.DeleteAsync(CancellationToken.None);

        Assert.False(provisioner.IsPresent());
        Assert.False(File.Exists(provisioner.ModelPath));
        Assert.Empty(Directory.EnumerateFiles(directory, "*.partial"));
        Assert.True(File.Exists(neighbour));
        Assert.True(Directory.Exists(directory));
    }

    [Fact]
    public async Task Treats_deleting_a_model_that_was_never_downloaded_as_done()
    {
        var provisioner = new ModelProvisioner(Path.Combine(directory, "missing"), SpeechModelCatalog.Parakeet.Manifest, new ThrowingDownloader());

        await provisioner.DeleteAsync(CancellationToken.None);

        Assert.False(Directory.Exists(Path.Combine(directory, "missing")));
    }

    [Fact]
    public async Task Refuses_to_delete_a_model_that_is_open_elsewhere()
    {
        var payload = "synthetic model"u8.ToArray();
        var manifest = new ModelManifest("test", new Uri("https://example.test/model"), "model.gguf", payload.Length, Convert.ToHexString(SHA256.HashData(payload)));
        var provisioner = new ModelProvisioner(directory, manifest, new ThrowingDownloader());
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(provisioner.ModelPath, payload);

        using (new FileStream(provisioner.ModelPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            await Assert.ThrowsAsync<IOException>(() => provisioner.DeleteAsync(CancellationToken.None));

        Assert.True(provisioner.IsPresent());
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, recursive: true);
    }

    private sealed class ThrowingDownloader : IModelDownloadClient
    {
        public Task DownloadAsync(Uri source, Stream destination, IProgress<long>? progress, CancellationToken cancellationToken)
            => throw new InvalidOperationException("No download expected.");
    }
}
