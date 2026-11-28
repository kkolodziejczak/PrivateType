using System.Security.Cryptography;
using Xunit;
using PrivateType.Core.Model;

namespace PrivateType.Core.Tests.Model;

public sealed class ModelProvisionerTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"private-type-model-provisioner-tests-{Guid.NewGuid():N}");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rejects_corrupt_download_and_leaves_no_active_or_partial_model(bool corruptModelAlreadyThere)
    {
        // Same length as the expected model, one byte different, so only the hash can tell them apart.
        var manifest = CreateManifest("expected model"u8.ToArray());
        var provisioner = new ModelProvisioner(directory, manifest, new FakeDownloader("expected modem"u8.ToArray()));
        if (corruptModelAlreadyThere)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(provisioner.ModelPath, "corrupt"u8.ToArray());
        }

        var error = await Assert.ThrowsAsync<InvalidDataException>(() => provisioner.EnsureAvailableAsync(null, CancellationToken.None));

        Assert.Equal("Downloaded model did not match the pinned size and SHA-256 hash.", error.Message);

        Assert.False(provisioner.IsAvailable());
        Assert.False(File.Exists(provisioner.ModelPath));
        Assert.Empty(Directory.EnumerateFiles(directory, "*.partial", SearchOption.TopDirectoryOnly));
    }

    [Fact]
    public async Task Cancelling_download_leaves_no_active_or_partial_model_and_retry_can_succeed()
    {
        var payload = "expected model"u8.ToArray();
        var manifest = CreateManifest(payload);
        var downloader = new StallingDownloader(payload[..5]);
        var provisioner = new ModelProvisioner(directory, manifest, downloader);
        using var cancellation = new CancellationTokenSource();

        var download = provisioner.EnsureAvailableAsync(null, cancellation.Token);
        await downloader.WrotePartialBytes.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.NotEmpty(Directory.EnumerateFiles(directory, "*.partial", SearchOption.TopDirectoryOnly));
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.False(provisioner.IsAvailable());
        Assert.False(File.Exists(provisioner.ModelPath));
        Assert.Empty(Directory.EnumerateFiles(directory, "*.partial", SearchOption.TopDirectoryOnly));

        var retry = new ModelProvisioner(directory, manifest, new FakeDownloader(payload));
        Assert.Equal(retry.ModelPath, await retry.EnsureAvailableAsync(null, CancellationToken.None));
        Assert.Equal(payload, File.ReadAllBytes(retry.ModelPath));
        Assert.Empty(Directory.EnumerateFiles(directory, "*.partial", SearchOption.TopDirectoryOnly));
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

    // Writes the start of the model, then waits for the caller to cancel, as a slow connection would.
    private sealed class StallingDownloader(byte[] partialBytes) : IModelDownloadClient
    {
        private readonly TaskCompletionSource wrotePartialBytes = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task WrotePartialBytes => wrotePartialBytes.Task;

        public async Task DownloadAsync(Uri source, Stream destination, IProgress<long>? progress, CancellationToken cancellationToken)
        {
            await destination.WriteAsync(partialBytes, cancellationToken);
            await destination.FlushAsync(cancellationToken);
            wrotePartialBytes.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }
    }
}
