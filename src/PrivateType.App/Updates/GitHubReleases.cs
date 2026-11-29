using System.Net.Http;
using System.Net.Http.Headers;

namespace PrivateType.App.Updates;

// Asks GitHub for PrivateType's latest release. The request carries only a product name as its user agent,
// which GitHub requires; nothing about the person or their dictations. LatestRelease decides what to make
// of the answer.
internal sealed class GitHubReleases(HttpMessageHandler? handler = null) : IDisposable
{
    internal static readonly Uri LatestReleaseApi = new("https://api.github.com/repos/kkolodziejczak/privatetype/releases/latest");

    private readonly HttpClient client = new(handler ?? new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) })
    {
        Timeout = TimeSpan.FromSeconds(30),
        // A release answer is a few kilobytes; a larger one is refused instead of read into memory.
        MaxResponseContentBufferSize = 1024 * 1024
    };

    public async Task<string> FetchLatestAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestReleaseApi);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("PrivateType", null));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await client.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }

    public void Dispose() => client.Dispose();
}
