using System.Text.Json;

namespace PrivateType.Core.Updates;

// The newest published release, as GitHub describes it. Page is where the person downloads it; Notes are
// its release notes in Markdown.
public sealed record LatestRelease(Version Version, string Number, Uri Page, DateTimeOffset Published, string Notes)
{
    // Offered when it is newer than the running copy and is not the version the person chose to skip. A tag
    // has three parts and the running copy four; 2.1.0 counts as older than 2.1.0.0, so a copy is never
    // offered its own version.
    public bool IsOfferedTo(Version running, string? skippedNumber) =>
        Version > running && !string.Equals(Number, skippedNumber, StringComparison.OrdinalIgnoreCase);

    // GitHub's "latest release" answer, or null when it is not a usable release: no version tag, a draft or
    // pre-release, or a page that is not an https page on github.com. It is checked here, once, where it enters.
    public static LatestRelease? FromGitHubJson(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return FromGitHub(document.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static LatestRelease? FromGitHub(JsonElement root) =>
        IsPublished(root)
        && VersionOf(Text(root, "tag_name")) is { } version
        && GitHubPage(Text(root, "html_url")) is { } page
        && PublishedAt(root) is { } published
            ? new LatestRelease(version, version.ToString(3), page, published, Text(root, "body") ?? string.Empty)
            : null;

    // Neither a draft nor a pre-release.
    private static bool IsPublished(JsonElement root) => !IsTrue(root, "draft") && !IsTrue(root, "prerelease");

    private static bool IsTrue(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static DateTimeOffset? PublishedAt(JsonElement root) =>
        DateTimeOffset.TryParse(Text(root, "published_at"), out var published) ? published : null;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // "v2.1.0" or "2.1.0".
    private static Version? VersionOf(string? tag) =>
        tag is not null && Version.TryParse(tag.TrimStart('v', 'V'), out var version) && version.Build >= 0 ? version : null;

    private static Uri? GitHubPage(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var page) && page.Scheme == Uri.UriSchemeHttps && page.Host == "github.com" ? page : null;
}

public static class UpdateSchedule
{
    public static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    // Due on the first start, a day after the last check, and whenever the clock went back past it.
    public static bool IsDue(DateTimeOffset? lastChecked, DateTimeOffset now) =>
        lastChecked is not { } last || now - last >= Interval || last > now;
}
