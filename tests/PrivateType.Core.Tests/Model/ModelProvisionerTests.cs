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

    // Checking 681 MiB takes seconds, and the setup window runs on the caller's thread meanwhile.
    [Fact]
    public async Task Nothing_runs_on_the_callers_thread_context()
    {
        var payload = "expected model"u8.ToArray();
        var downloader = new ContextRecordingDownloader(payload);
        var provisioner = new ModelProvisioner(directory, CreateManifest(payload), downloader);
        var context = new CountingContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        Task<string> provisioning;
        try
        {
            provisioning = provisioner.EnsureAvailableAsync(null, CancellationToken.None);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await provisioning;

        Assert.Null(downloader.Context);
        Assert.Equal(0, context.Posts);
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

    private sealed class CountingContext : SynchronizationContext
    {
        public int Posts;

        public override void Post(SendOrPostCallback d, object? state)
        {
            Interlocked.Increment(ref Posts);
            base.Post(d, state);
        }
    }

    private sealed class ContextRecordingDownloader(byte[] bytes) : IModelDownloadClient
    {
        public SynchronizationContext? Context { get; private set; }

        public async Task DownloadAsync(Uri source, Stream destination, IProgress<long>? progress, CancellationToken cancellationToken)
        {
            Context = SynchronizationContext.Current;
            await Task.Yield();
            await destination.WriteAsync(bytes, cancellationToken);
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
