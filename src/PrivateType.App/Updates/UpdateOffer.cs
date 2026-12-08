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

// With the setting on, asks GitHub for the latest release when PrivateType starts, at most once a calendar
// day, and offers a newer one when the person is not busy with PrivateType: no dictation held and no other
// PrivateType window open. Skip remembers the version, so only a newer one is offered again; Later and
// closing wait for the first start of another day.
internal sealed class UpdateOffer(UpdateHost host, GitHubReleases releases) : IDisposable
{
    // Soon after startup; then, while the person is busy, often enough that a held-back offer follows soon.
    private static readonly TimeSpan CheckAfterStart = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan OfferRetry = TimeSpan.FromMinutes(10);

    private readonly DispatcherTimer timer = new() { Interval = CheckAfterStart };
    private LatestRelease? pending;
    private UpdateAvailableWindow? openWindow;
    private bool startChecked;
    private bool disposed;

    public void Start()
    {
        timer.Tick += (_, _) => _ = TickAsync();
        timer.Start();
    }

    // The first tick is this start's only check; later ticks only retry offering what it found.
    private async Task TickAsync()
    {
        timer.Stop();
        if (!startChecked)
            await CheckOnceAsync();
        if (disposed || pending is not { } release)
            return;
        if (host.IsBusy())
        {
            timer.Interval = OfferRetry;
            timer.Start();
            return;
        }
        OfferIfStillWanted(release);
    }

    private async Task CheckOnceAsync()
    {
        startChecked = true;
        if (host.Settings() is { CheckForUpdates: true } settings && UpdateSchedule.IsDue(settings.LastUpdateCheck, DateTimeOffset.UtcNow, TimeZoneInfo.Local))
            pending = await FetchOfferedAsync(settings);
    }

    // The setting may have been turned off, or the version skipped, while the offer waited.
    private void OfferIfStillWanted(LatestRelease release)
    {
        pending = null;
        if (host.Settings() is { CheckForUpdates: true } settings && release.IsOfferedTo(Running, settings.SkippedUpdate))
            Offer(release);
    }

    private static Version Running => ApplicationVersion.Current ?? new Version(0, 0);

    // The check is recorded before it runs, so a failing network is asked again on another day's start.
    private async Task<LatestRelease?> FetchOfferedAsync(PortableSettings settings)
    {
        host.Save(settings with { LastUpdateCheck = DateTimeOffset.UtcNow });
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
    }

    // A window that fails to open is logged; another day's start tries again.
    private void Offer(LatestRelease release)
    {
        try
        {
            var window = new UpdateAvailableWindow(release, ApplicationVersion.Current);
            // Closed by quitting, it was not answered: the next start of a later day offers it again.
            window.Closed += (_, _) =>
            {
                openWindow = null;
                if (!disposed)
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

    // However the window closes, it counts as that day's check, so Later never asks again before the next day.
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
        disposed = true;
        timer.Stop();
        openWindow?.Close();
        releases.Dispose();
    }
}
