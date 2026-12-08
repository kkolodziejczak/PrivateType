using System.Net;
using System.Net.Http;
using Xunit;
using PrivateType.App.Updates;

namespace PrivateType.App.Tests.Updates;

// The update check sends GitHub one plain request for the latest release: a product name it requires, and
// nothing about the person, their settings or their dictations.
public sealed class GitHubReleasesTests
{
    [Fact]
    public async Task Asks_github_for_the_latest_release_with_only_a_product_name()
    {
        var github = new RecordingGitHub(HttpStatusCode.OK, """{ "tag_name": "v2.1.0" }""");
        using var releases = new GitHubReleases(github);

        var answer = await releases.FetchLatestAsync(CancellationToken.None);

        Assert.Equal("""{ "tag_name": "v2.1.0" }""", answer);
        var request = Assert.Single(github.Requests);
        Assert.Equal((HttpMethod.Get, new Uri("https://api.github.com/repos/kkolodziejczak/privatetype/releases/latest")), (request.Method, request.RequestUri));
        Assert.Equal("PrivateType", request.Headers.UserAgent.ToString());
        Assert.Null(request.Content);
        Assert.Equal(["Accept", "User-Agent"], request.Headers.Select(header => header.Key).Order());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task A_refused_answer_is_an_error_not_an_offer(HttpStatusCode status)
    {
        using var releases = new GitHubReleases(new RecordingGitHub(status, "{}"));

        await Assert.ThrowsAsync<HttpRequestException>(() => releases.FetchLatestAsync(CancellationToken.None));
    }

    private sealed class RecordingGitHub(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
