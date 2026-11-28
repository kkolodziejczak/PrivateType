using System.Security.Cryptography;
using Xunit;
using PrivateType.Core.Model;

namespace PrivateType.Core.Tests.Model;

public sealed class ModelProvisionerTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"private-type-model-provisioner-tests-{Guid.NewGuid():N}");

    [Fact]
    public async Task Rejects_corrupt_download_and_leaves_no_active_or_partial_model()
    {
        var manifest = CreateManifest("expected model"u8.ToArray());
        var provisioner = new ModelProvisioner(directory, manifest, new FakeDownloader("wrong bytes"u8.ToArray()));

        await Assert.ThrowsAsync<InvalidDataException>(() => provisioner.EnsureAvailableAsync(null, CancellationToken.None));

        Assert.False(provisioner.IsAvailable());
        Assert.False(File.Exists(provisioner.ModelPath));
        Assert.Empty(Directory.EnumerateFiles(directory, "*.partial", SearchOption.TopDirectoryOnly));
    }

    [Fact]
    public async Task Cancelling_download_leaves_no_active_or_partial_model_and_retry_can_succeed()
    {
        var payload = "expected model"u8.ToArray();
        var manifest = CreateManifest(payload);
        var provisioner = new ModelProvisioner(directory, manifest, new CancellingDownloader());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provisioner.EnsureAvailableAsync(null, new CancellationTokenSource().Token));
        Assert.False(provisioner.IsAvailable());
        Assert.False(File.Exists(provisioner.ModelPath));
        Assert.Empty(Directory.EnumerateFiles(directory, "*.partial", SearchOption.TopDirectoryOnly));

        var retry = new ModelProvisioner(directory, manifest, new FakeDownloader(payload));
        Assert.Equal(retry.ModelPath, await retry.EnsureAvailableAsync(null, CancellationToken.None));
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
            Directory.Delete(directory, true);
    }

    private static ModelManifest CreateManifest(byte[] payload) => new(
        "test", new Uri("https://example.test/model"), "model.gguf", payload.Length, Convert.ToHexString(SHA256.HashData(payload)));

    private sealed class FakeDownloader(byte[] bytes) : IModelDownloadClient
    {
        public Task DownloadAsync(Uri source, Stream destination, IProgress<long>? progress, CancellationToken cancellationToken)
        {
            destination.Write(bytes);
            progress?.Report(bytes.Length);
            return Task.CompletedTask;
        }
    }

    private sealed class CancellingDownloader : IModelDownloadClient
    {
        public Task DownloadAsync(Uri source, Stream destination, IProgress<long>? progress, CancellationToken cancellationToken)
            => Task.FromCanceled(new CancellationToken(true));
    }
}
