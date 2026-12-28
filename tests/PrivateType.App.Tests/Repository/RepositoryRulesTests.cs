using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace PrivateType.App.Tests.Repository;

public sealed partial class RepositoryRulesTests
{
    // Speech models, recordings, settings, crash files, logs and credentials stay out of the repository.
    [Fact]
    public void No_private_or_downloaded_file_is_in_the_repository()
    {
        var unwanted = RepositoryFiles.Tracked()
            .Where(path => PrivateFile().IsMatch(path) || (Recording().IsMatch(path) && !path.StartsWith("src/PrivateType.App/Assets/", StringComparison.Ordinal)));

        Assert.Empty(unwanted);
    }

    // Recognition is local. The app goes online for the model and for the update check, and never listens.
    [Fact]
    public void Only_the_model_download_and_the_update_check_use_the_network()
    {
        var online = RepositoryFiles.Tracked()
            .Where(path => path.StartsWith("src/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal))
            .Where(path => NetworkType().IsMatch(RepositoryFiles.Read(path)));

        Assert.Equal(["src/PrivateType.App/Speech/HttpModelDownloadClient.cs", "src/PrivateType.App/Updates/GitHubReleases.cs"], online.Order(StringComparer.Ordinal));
    }

    // Test-PortableRelease.ps1 checks the same on the built ZIP, but only once a release is being made.
    [Fact]
    public void Every_package_the_app_uses_is_credited_at_its_version()
    {
        using var credits = JsonDocument.Parse(RepositoryFiles.Read("src/PrivateType.App/Credits.json"));
        var releases = credits.RootElement.GetProperty("components").EnumerateArray()
            .Select(component => (Name: component.GetProperty("name").GetString()!, Release: component.GetProperty("release").GetString()!))
            .ToArray();

        var uncredited = AppPackages().Where(package => !releases.Any(credit =>
            (package.Id == credit.Name || package.Id.StartsWith($"{credit.Name}.", StringComparison.Ordinal) || credit.Release.Contains(package.Id, StringComparison.Ordinal))
            && Regex.IsMatch(credit.Release, $@"(?<![\d.]){Regex.Escape(package.Version)}(?![\d.])")));

        Assert.Empty(uncredited);
    }

    // Every agent reads AGENTS.md in full, whatever its task. On 2026-12-28 eighteen blinded runs on two tasks showed no
    // clear gain from longer instructions or from separate engine, model and release documents. A rule a check can hold belongs in a check.
    [Fact]
    public void Agent_instructions_are_one_short_file()
    {
        var instructions = RepositoryFiles.Tracked().Where(path => AgentInstructions().IsMatch(path));

        Assert.Equal(["AGENTS.md"], instructions);
        Assert.InRange(new FileInfo(RepositoryFiles.FullPath("AGENTS.md")).Length, 1, 1000);
    }

    private static (string Id, string Version)[] AppPackages()
    {
        using var locked = JsonDocument.Parse(RepositoryFiles.Read("src/PrivateType.App/packages.lock.json"));
        return [.. locked.RootElement.GetProperty("dependencies").EnumerateObject()
            .SelectMany(framework => framework.Value.EnumerateObject())
            .Where(package => package.Value.TryGetProperty("resolved", out _))
            .Select(package => (package.Name, package.Value.GetProperty("resolved").GetString()!))
            .Distinct()];
    }

    [GeneratedRegex(@"\.(gguf|onnx|nemo|safetensors|log|dmp|pfx|p12|pem|snk|env|zip)$|(^|/)(settings(\.before-reset-.*)?\.json|last-crash\.txt)$", RegexOptions.IgnoreCase)]
    private static partial Regex PrivateFile();

    [GeneratedRegex(@"(^|/)((AGENTS|CLAUDE|GEMINI|SKILL|copilot-instructions)(\.local)?\.md|\.cursorrules|\.windsurfrules|\.(cursor|claude|codex|agents)/.*\.mdc?)$", RegexOptions.IgnoreCase)]
    private static partial Regex AgentInstructions();

    [GeneratedRegex(@"\.(wav|mp3|flac|m4a|ogg)$", RegexOptions.IgnoreCase)]
    private static partial Regex Recording();

    [GeneratedRegex(@"\b(HttpClient|HttpListener|TcpListener|TcpClient|UdpClient|Socket|ClientWebSocket|WebClient|WebRequest)\b")]
    private static partial Regex NetworkType();
}
