using System.Text.Json;

namespace PrivateType.Core.Updates;

// The newest published release, as GitHub describes it. Page is where the person downloads it; Notes are
// its release notes in Markdown, at most MaxNotesLength characters.
public sealed record LatestRelease(Version Version, string Number, Uri Page, DateTimeOffset Published, string Notes)
{
    // Far more than any release's notes, so an odd answer cannot fill the window or memory.
    public const int MaxNotesLength = 20_000;

    // Releases are published on this project's own pages only.
    private const string ReleasesPath = "/kkolodziejczak/privatetype/releases/";

    // Offered when it is newer than the running copy and is not the version the person chose to skip. A tag
    // has three parts and the running copy four; 2.1.0 counts as older than 2.1.0.0, so a copy is never
    // offered its own version.
    public bool IsOfferedTo(Version running, string? skippedNumber) =>
        Version > running && !string.Equals(Number, skippedNumber, StringComparison.OrdinalIgnoreCase);

    // GitHub's "latest release" answer, or null when it is not a usable release: not a JSON object, no version
    // tag, a draft or pre-release, or a page other than this project's release pages on github.com. It is
    // checked here, once, where it enters.
    public static LatestRelease? FromGitHubJson(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object ? FromGitHub(document.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static LatestRelease? FromGitHub(JsonElement root) =>
        IsPublished(root)
        && VersionOf(Text(root, "tag_name")) is { } version
        && ProjectReleasePage(Text(root, "html_url")) is { } page
        && PublishedAt(root) is { } published
            ? new LatestRelease(version, version.ToString(3), page, published, NotesOf(root))
            : null;

    // Neither a draft nor a pre-release.
    private static bool IsPublished(JsonElement root) => !IsTrue(root, "draft") && !IsTrue(root, "prerelease");

    private static bool IsTrue(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static DateTimeOffset? PublishedAt(JsonElement root) =>
        DateTimeOffset.TryParse(Text(root, "published_at"), out var published) ? published : null;

    private static string NotesOf(JsonElement root) => Text(root, "body") is { } notes
        ? notes[..Math.Min(notes.Length, MaxNotesLength)]
        : string.Empty;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // "v2.1.0" or "2.1.0".
    private static Version? VersionOf(string? tag) =>
        tag is not null && Version.TryParse(tag.TrimStart('v', 'V'), out var version) && version.Build >= 0 ? version : null;

    // https on github.com's standard port, no user name, under this project's releases.
    private static Uri? ProjectReleasePage(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var page) && IsPlainGitHub(page)
        && page.AbsolutePath.StartsWith(ReleasesPath, StringComparison.OrdinalIgnoreCase)
            ? page
            : null;

    private static bool IsPlainGitHub(Uri page) =>
        page.Scheme == Uri.UriSchemeHttps && page.Host == "github.com" && page.IsDefaultPort && page.UserInfo.Length == 0;
}

public static class UpdateSchedule
{
    // Due on the first start, on the first start of each calendar day in the person's time zone, and whenever the
    // clock went back past the last check. Each time is converted with the offset it had, so a clock change at
    // night moves no check to another day; a day or more apart is always a new day, which also keeps an extreme
    // saved time from reaching the conversion.
    public static bool IsDue(DateTimeOffset? lastChecked, DateTimeOffset now, TimeZoneInfo zone) =>
        lastChecked is not { } last || last > now || now - last >= TimeSpan.FromDays(1)
        || TimeZoneInfo.ConvertTime(last, zone).Date < TimeZoneInfo.ConvertTime(now, zone).Date;
}
