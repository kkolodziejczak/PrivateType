using System.Windows.Threading;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;

namespace PrivateType.App.Speech;

// Decides when the speech model is in memory: loaded at startup or by a dictation, loaded again after a device change, and
// unloaded after each dictation or once idle. Never while a dictation still needs it. Used on the UI thread.
internal sealed class ModelInMemory : IDisposable
{
    internal const string ReadyStatus = "Dictation ready";
    internal const string LoadsWithEachDictationStatus = "Dictation ready — model loads with each dictation";
    internal const int StandbyAttempts = 3;
    private static readonly TimeSpan StandbyRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LoadDeadline = TimeSpan.FromSeconds(25);

    private readonly ParakeetEngine runtime;
    private readonly DictationSessionCoordinator sessions;
    private readonly Func<PortableSettings> settings;
    private readonly Func<bool> isShortcutHeld;
    private readonly Action<string, Exception?, (string Name, object? Value)[]?> record;
    private readonly Func<TimeSpan, Task> wait;
    private readonly PendingModelLoad pending;
    private readonly DispatcherTimer idleTimer = new();
    private string? path;
    private bool disposed;

    public ModelInMemory(
        ParakeetEngine runtime,
        DictationSessionCoordinator sessions,
        Func<PortableSettings> settings,
        Func<bool> isShortcutHeld,
        Action<string, Exception?, (string Name, object? Value)[]?> record,
        Func<TimeSpan, Task>? wait = null)
    {
        this.runtime = runtime;
        this.sessions = sessions;
        this.settings = settings;
        this.isShortcutHeld = isShortcutHeld;
        this.record = record;
        this.wait = wait ?? Task.Delay;
        pending = new PendingModelLoad(LoadEngineAsync, () => runtime.IsReady && runtime.LoadedDevicePreference == this.settings().ModelDevice);
        idleTimer.Tick += UnloadWhenIdle;
    }

    // What the tray says about the model.
    public event Action<string>? StatusChanged;

    // The model was loaded or unloaded, which the resting bubble shows.
    public event Action? Changed;

    // Every attempt to load it at startup failed.
    public event Action<Exception>? StandbyFailed;

    // The verified model file is there, so dictation can be offered.
    public bool IsAvailable => path is not null;

    // Loaded, and for the device chosen now.
    public bool IsLoaded => pending.IsLoaded;

    // An engine still loaded for another device must first wait for every dictation, so nothing can listen meanwhile.
    public bool CanListenWhileLoading => !IsLoaded && !runtime.IsReady;

    public string RestingStatus => RestingStatusFor(runtime.IsReady, UnloadsAfterEachDictation);

    // What the tray says while no dictation runs.
    internal static string RestingStatusFor(bool loaded, bool unloadsAfterEachDictation) =>
        loaded ? ReadyStatus : unloadsAfterEachDictation ? LoadsWithEachDictationStatus : "Dictation ready — model unloaded";

    // How long the model may now sit idle before it is unloaded, or nothing when no unload is waiting.
    public TimeSpan? IdleUnloadIn => idleTimer.IsEnabled ? idleTimer.Interval : null;

    private bool UnloadsAfterEachDictation => settings().ModelIdleTimeoutMinutes == ModelIdleTimeouts.EachDictation;

    public void UseFile(string modelPath) => path = modelPath;

    // Loads the model before the first shortcut needs it. Right after sign-in other apps compete for
    // the disk and processor, so the engine can miss its start deadline; PrivateType keeps running and
    // tries again, and a shortcut held meanwhile loads the model itself.
    public async Task LoadInStandbyAsync()
    {
        // It would be unloaded again at once; the first shortcut loads it instead.
        if (UnloadsAfterEachDictation)
        {
            StatusChanged?.Invoke(LoadsWithEachDictationStatus);
            return;
        }

        for (var attempt = 1; ; attempt++)
        {
            if (await TryStandbyLoadAsync(attempt))
                return;

            await wait(StandbyRetryDelay);
            if (StandbyLoadNoLongerNeeded)
                return;
        }
    }

    // True when standby loading is over: the model loaded, PrivateType is shutting down, or the last attempt failed.
    private async Task<bool> TryStandbyLoadAsync(int attempt)
    {
        try
        {
            await EnsureLoadedAsync();
            ScheduleUnload();
            return true;
        }
        catch (Exception exception)
        {
            // Shutdown stops the engine mid-load; that is not a failure to report.
            if (disposed)
                return true;
            return ReportStandbyFailure(exception, attempt);
        }
    }

    // True when this was the last attempt.
    private bool ReportStandbyFailure(Exception exception, int attempt)
    {
        ReportLoadFailure(exception, attempt);
        if (attempt != StandbyAttempts)
            return false;

        StandbyFailed?.Invoke(exception);
        return true;
    }

    public void ReportLoadFailure(Exception exception, int? attempt = null)
    {
        record("model.load.failed", exception, attempt is null ? null : [("attempt", attempt)]);
        StatusChanged?.Invoke("Model could not load");
    }

    // Settings may have switched to unloading after each dictation during the wait.
    private bool StandbyLoadNoLongerNeeded => disposed || isShortcutHeld() || IsLoaded || UnloadsAfterEachDictation;

    // One load, for a dictation that already listens: a retry after a device change waits for every dictation to
    // finish, and that dictation's final pass waits for this load.
    public Task LoadOnceAsync() => pending.EnsureLoadedAsync();

    public async Task EnsureLoadedAsync()
    {
        if (path is null)
            throw new InvalidOperationException("The local speech model is not available.");

        // A load already pending may be for the previous device; after a device change, load again.
        for (var attempt = 0; attempt < 3 && !IsLoaded; attempt++)
            await pending.EnsureLoadedAsync();
        if (!IsLoaded)
            throw new InvalidOperationException("The model's device changed while it was loading.");
    }

    private async Task LoadEngineAsync()
    {
        // Reloading the engine for another device must not cut off a dictation that is still recording
        // or finalizing; it keeps the old engine until it is done.
        if (runtime.IsReady)
            await sessions.WhenIdleAsync();
        var file = path ?? throw new InvalidOperationException("The local speech model is not available.");
        record("model.loading", null, null);
        StatusChanged?.Invoke("Loading local model");
        await runtime.StartAsync(file, settings().ModelDevice, LoadDeadline);
        StatusChanged?.Invoke(ReadyStatus);
        Changed?.Invoke();
        record("model.loaded", null, null);
    }

    // Lets a transcription started before the model was ready wait for that load.
    public Func<float[], CancellationToken, Task<string>> TranscribeAfter(Task? load) => async (samples, cancellationToken) =>
    {
        if (load is not null)
        {
            try
            {
                await load.WaitAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new InvalidOperationException("The speech model did not load.", exception);
            }
        }
        return await runtime.TranscribeAsync(samples, cancellationToken);
    };

    // A dictation began; its end schedules the unload again.
    public void KeepLoaded() => idleTimer.Stop();

    public void ScheduleUnload()
    {
        idleTimer.Stop();
        if (isShortcutHeld() || !runtime.IsReady)
            return;

        if (UnloadsAfterEachDictation)
        {
            _ = UnloadAfterDictationsFinishAsync();
            return;
        }

        var minutes = settings().ModelIdleTimeoutMinutes;
        idleTimer.Interval = TimeSpan.FromMinutes(minutes);
        idleTimer.Start();
        record("model.unload.scheduled", null, [("minutes", minutes)]);
    }

    // Waits for every queued dictation to finish, so the unload never cuts a transcription off. A resting
    // bubble is redrawn by the unload; a result or notice still up returns to rest by itself.
    private async Task UnloadAfterDictationsFinishAsync()
    {
        await sessions.WhenIdleAsync();
        // Checked again here on the UI thread, where holds start: a dictation pressed and released after
        // the wait ended is still finalizing, and its own release schedules the unload again.
        if (disposed || isShortcutHeld() || !UnloadsAfterEachDictation || !sessions.IsIdle)
            return;

        Unload();
    }

    private void UnloadWhenIdle(object? sender, EventArgs e)
    {
        idleTimer.Stop();
        if (!isShortcutHeld())
            Unload();
    }

    private void Unload()
    {
        runtime.Stop();
        StatusChanged?.Invoke(RestingStatus);
        Changed?.Invoke();
        record("model.unloaded", null, null);
    }

    // The engine itself is closed by its owner, once no dictation uses it.
    public void Dispose()
    {
        disposed = true;
        idleTimer.Stop();
    }
}
