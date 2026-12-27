using System.Net.Http;
using System.IO;
using PrivateType.Core.Model;

namespace PrivateType.App.Speech;

internal sealed class HttpModelDownloadClient(HttpMessageHandler? handler = null, TimeSpan? stallTimeout = null) : IModelDownloadClient, IDisposable
{
    // The whole download may take as long as it needs; this is how long it may go without receiving anything.
    private readonly TimeSpan stallTimeout = stallTimeout ?? TimeSpan.FromSeconds(60);
    private readonly HttpClient client = new(handler ?? new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    public async Task DownloadAsync(Uri source, Stream destination, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        using var response = await BeforeStallAsync(token => client.GetAsync(source, HttpCompletionOption.ResponseHeadersRead, token), cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var content = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[128 * 1024];
        long downloaded = 0;
        while (true)
        {
            var read = await BeforeStallAsync(token => content.ReadAsync(buffer, token).AsTask(), cancellationToken);
            if (read == 0)
                break;
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            downloaded += read;
            progress?.Report(downloaded);
        }
    }

    // A connection can die without either side being told. Reported as a network failure, so the setup window says the
    // connection dropped and offers the download again.
    private async Task<T> BeforeStallAsync<T>(Func<CancellationToken, Task<T>> receive, CancellationToken cancellationToken)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stall.CancelAfter(stallTimeout);
        try
        {
            return await receive(stall.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException($"Nothing arrived for {stallTimeout.TotalSeconds:0} seconds.", exception);
        }
    }

    public void Dispose() => client.Dispose();
}
