using System.Net;
using Xunit;
using PrivateType.App.Speech;

namespace PrivateType.App.Tests.Speech;

public sealed class HttpModelDownloadClientTests
{
    private static readonly Uri Source = new("https://example.test/model");

    [Fact]
    public async Task Writes_the_whole_body_and_reports_how_much_arrived()
    {
        using var client = new HttpModelDownloadClient(new Server(new MemoryStream([1, 2, 3])));
        using var destination = new MemoryStream();
        var progress = new LastReport();

        await client.DownloadAsync(Source, destination, progress, CancellationToken.None);

        Assert.Equal([1, 2, 3], destination.ToArray());
        Assert.Equal(3, progress.Value);
    }

    // A connection can die without either side being told; the setup window would then wait for ever.
    [Fact]
    public async Task A_download_that_stops_arriving_fails_as_a_dropped_connection()
    {
        using var client = new HttpModelDownloadClient(new Server(new SilentStream()), stallTimeout: TimeSpan.FromMilliseconds(100));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            client.DownloadAsync(Source, new MemoryStream(), null, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5)));

        Assert.Equal(SetupFailure.ConnectionDropped, ModelSetupWindow.Classify(error));
    }

    [Fact]
    public async Task Cancelling_is_not_reported_as_a_dropped_connection()
    {
        using var client = new HttpModelDownloadClient(new Server(new SilentStream()), stallTimeout: TimeSpan.FromSeconds(30));
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            client.DownloadAsync(Source, new MemoryStream(), null, cancellation.Token).WaitAsync(TimeSpan.FromSeconds(5)));
    }

    private sealed class LastReport : IProgress<long>
    {
        public long Value { get; private set; }

        public void Report(long value) => Value = value;
    }

    private sealed class Server(Stream body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) });
    }

    // Open, but nothing ever arrives.
    private sealed class SilentStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }
}
