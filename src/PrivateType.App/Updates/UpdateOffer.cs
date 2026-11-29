using System.Windows.Threading;
using PrivateType.App.Interop;
using PrivateType.Core.Settings;
using PrivateType.Core.Updates;

namespace PrivateType.App.Updates;

// What the update check needs from the app: the current settings (null before they are loaded), a way to
// save them, whether the person is busy with PrivateType, and the diagnostics log.
internal sealed record UpdateHost(
    Func<PortableSettings?> Settings,
    Action<PortableSettings> Save,
    Func<bool> IsBusy,
    Action<string, Exception?, (string Name, object? Value)[]?> Record);

// With the setting on, asks GitHub for the latest release once a day and offers a newer one when the person
// is not busy with PrivateType: no dictation held and no other PrivateType window open. Skip remembers the
// version, so only a newer one is offered again; Later and closing wait for the next day's check.
internal sealed class UpdateOffer(UpdateHost host, GitHubReleases releases) : IDisposable
{
    // Soon after startup, then often enough that an offer held back while the person was busy follows soon.
    private static readonly TimeSpan FirstCheckAfter = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Poll = TimeSpan.FromMinutes(10);

    private readonly DispatcherTimer timer = new() { Interval = FirstCheckAfter };
    private LatestRelease? pending;
    private UpdateAvailableWindow? openWindow;
    private bool checking;

    public void Start()
    {
        timer.Tick += (_, _) => _ = TickAsync();
        timer.Start();
    }

    private async Task TickAsync()
    {
        timer.Interval = Poll;
        if (!checking && host.Settings() is { CheckForUpdates: true } settings)
            await CheckAndOfferAsync(settings);
    }

    // No new check while an offer waits or is open: its answer decides when the next check is due.
    private async Task CheckAndOfferAsync(PortableSettings settings)
    {
        if (pending is null && openWindow is null && UpdateSchedule.IsDue(settings.LastUpdateCheck, DateTimeOffset.UtcNow))
            pending = await FetchOfferedAsync(settings);
        if (pending is { } release && CanOffer)
            OfferIfStillWanted(release);
    }

    private bool CanOffer => openWindow is null && !host.IsBusy();

    // The setting may have been turned off, or the version skipped, while the offer waited.
    private void OfferIfStillWanted(LatestRelease release)
    {
        pending = null;
        if (host.Settings() is { CheckForUpdates: true } settings && release.IsOfferedTo(Running, settings.SkippedUpdate))
            Offer(release);
    }

    private static Version Running => ApplicationVersion.Current ?? new Version(0, 0);

    // The check is recorded before it runs, so a failing network is asked again tomorrow, not every poll.
    private async Task<LatestRelease?> FetchOfferedAsync(PortableSettings settings)
    {
        host.Save(settings with { LastUpdateCheck = DateTimeOffset.UtcNow });
        checking = true;
        try
        {
            var release = LatestRelease.FromGitHubJson(await releases.FetchLatestAsync(CancellationToken.None));
            host.Record("update.checked", null, [("latest", release?.Number)]);
            return release is not null && release.IsOfferedTo(Running, settings.SkippedUpdate) ? release : null;
        }
        catch (Exception exception)
        {
            host.Record("update.check.failed", exception, null);
            return null;
        }
        finally
        {
            checking = false;
        }
    }

    // A window that fails to open is logged and the next day's check tries again.
    private void Offer(LatestRelease release)
    {
        try
        {
            var window = new UpdateAvailableWindow(release, ApplicationVersion.Current);
            window.Closed += (_, _) =>
            {
                openWindow = null;
                Apply(release, window.Choice);
            };
            window.Show();
            openWindow = window;
            host.Record("update.offered", null, [("version", release.Number)]);
        }
        catch (Exception exception)
        {
            host.Record("update.offer.failed", exception, null);
        }
    }

    // However the window closes, the next check is a day after it closed, so Later never asks again sooner.
    private void Apply(LatestRelease release, UpdateChoice choice)
    {
        if (host.Settings() is { } settings)
        {
            var skipped = choice == UpdateChoice.Skip ? release.Number : settings.SkippedUpdate;
            host.Save(settings with { LastUpdateCheck = DateTimeOffset.UtcNow, SkippedUpdate = skipped });
        }
        if (choice == UpdateChoice.OpenDownloadPage)
            OpenDownloadPage(release.Page);
    }

    private void OpenDownloadPage(Uri page)
    {
        try
        {
            ShellLauncher.Open(page.AbsoluteUri);
        }
        catch (Exception exception)
        {
            host.Record("update.page.failed", exception, null);
        }
    }

    public void Dispose()
    {
        timer.Stop();
        openWindow?.Close();
        releases.Dispose();
    }
}
