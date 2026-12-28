using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using PrivateType.App.Audio;
using PrivateType.App.Bubble;
using PrivateType.App.Copies;
using PrivateType.App.Diagnostics;
using PrivateType.App.GettingStarted;
using PrivateType.App.History;
using PrivateType.App.Hotkeys;
using PrivateType.App.Insertion;
using PrivateType.App.Licenses;
using PrivateType.App.Settings;
using PrivateType.App.Speech;
using PrivateType.App.Updates;
using PrivateType.App.Vocabulary;
using PrivateType.Core.Dictation;
using PrivateType.Core.Model;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;
using Forms = System.Windows.Forms;
using Wpf = System.Windows;

namespace PrivateType.App;

internal sealed class DictationApplication : IDisposable
{
    private readonly ParakeetEngine runtime;
    private readonly DictationCues cues = new();
    private readonly TranscriptionTimeForecast transcriptionForecast = new();
    private readonly ModelInMemory model;
    private readonly ShortcutHook hotkey = new();
    // A newer copy that the user chose over this one asks it to quit through this.
    private IDisposable? quitRequests;
    private readonly DictationBubble bubble = new();
    private readonly BubbleDisplay display;
    private readonly HttpModelDownloadClient downloader = new();
    private readonly TrayIconSet trayIcons = new();
    private readonly Forms.NotifyIcon trayIcon;
    private readonly TrayMenu trayMenu;
    private readonly DictationSessionCoordinator sessions;
    private readonly WindowsStartupRegistration windowsStartup = new();
    private readonly CopyStartup copyStartup;
    private readonly DispatcherTimer historyPruneTimer;
    private readonly DispatcherTimer heldKeyWatchdog;
    private readonly UpdateOffer updates;
    private readonly InMemoryDiagnostics diagnostics = new();
    private SettingsWindow? openSettingsWindow;
    private TeachWindow? openTeachWindow;
    private GettingStartedWindow? openGettingStartedWindow;
    // Settings → Getting started… closes Settings first; the walkthrough opens once it has gone.
    private bool gettingStartedAfterSettings;
    private readonly EphemeralTranscriptBuffer lastDictation = new();
    private readonly DictationHistory history = new(TimeProvider.System);
    private DictationHistoryWindow? openHistoryWindow;
    private long dictationSequence;
    // Null until the settings are read at startup.
    private SettingsInUse? settingsInUse;
    private PortableSettings settings => settingsInUse?.Current ?? PortableSettings.Default;
    private CancellationTokenSource? provisioningCancellation;
    // Moves on with every press and release; the release cue and the output-sleep cue compare it.
    private long heldGeneration;
    // The hook's number for the latest press. A late step of an older press compares its own number with it.
    private long latestPress;
    private bool shortcutHeld;
    // The model load the current hold started while its microphone was already listening; null when
    // the hold began with the model loaded or behind the loading card.
    private Task? loadingWhileListening;
    // When the current hold began, so the diagnostics show how long the microphone took to listen.
    private long pressedAt;
    // Makes "is a new dictation held?" and "start the release cue" one step, so a cue is either
    // stopped by the next hold before its microphone starts or never started at all.
    private readonly object releaseCueGate = new();
    private bool disposed;

    public DictationApplication()
    {
        runtime = new ParakeetEngine((eventName, error, details) => RecordDiagnostic(eventName, error, details));
        sessions = new DictationSessionCoordinator(CreateSession);
        model = new ModelInMemory(runtime, sessions, () => settings, () => shortcutHeld, RecordDiagnostic);
        model.StatusChanged += SetStatus;
        display = new BubbleDisplay(
            bubble,
            new BubbleSurroundings(() => settings, () => model.IsLoaded, () => shortcutHeld, IsCurrentHold, () => hotkey.ToggleMode, () => history.IsEnabled),
            render => Wpf.Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Render, render),
            TimeProvider.System,
            Task.Delay);
        display.ListeningEnded += () => trayIcon!.Icon = trayIcons.Ready;
        display.DictationFailed += EndToggleAfterFailure;
        model.Changed += display.RefreshResting;
        model.StandbyFailed += exception => trayIcon!.ShowBalloonTip(5000, "PrivateType", $"The local model could not load: {exception.Message} The next shortcut tries again.", Forms.ToolTipIcon.Error);
        trayIcon = new Forms.NotifyIcon
        {
            Icon = trayIcons.Ready,
            Text = "PrivateType",
            Visible = true
        };
        copyStartup = new CopyStartup(windowsStartup, RecordDiagnostic,
            message => trayIcon.ShowBalloonTip(5000, "PrivateType", message, Forms.ToolTipIcon.Warning));
        trayMenu = new TrayMenu(TrayVersionText, () => ShowHistory("tray"), ShowTeach, () => ShowSettings(openVocabulary: true),
            () => ShowSettings(), CopyHeldText, Quit);
        trayIcon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Right)
                trayMenu.Open();
        };
        historyPruneTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        historyPruneTimer.Tick += (_, _) => history.Prune();
        historyPruneTimer.Start();
        heldKeyWatchdog = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        heldKeyWatchdog.Tick += ReleaseShortcutIfKeyIsUp;
        updates = new UpdateOffer(new UpdateHost(() => settingsInUse?.Current, SaveSettings, IsBusyWithPrivateType, RecordDiagnostic), new GitHubReleases());
        hotkey.Held += press => Wpf.Application.Current.Dispatcher.BeginInvoke(new Action(() => _ = BeginDictationAsync(press)));
        hotkey.Released += () => Wpf.Application.Current.Dispatcher.BeginInvoke(new Action(() => _ = EndDictationAsync()));
        hotkey.HistoryRequested += () => Wpf.Application.Current.Dispatcher.BeginInvoke(new Action(() => ShowHistory("shortcut")));
        bubble.PositionChanged += SavePanelPosition;
        bubble.SettingsRequested += () => ShowSettings();
        bubble.VocabularyRequested += () => ShowSettings(openVocabulary: true);
        bubble.TeachRequested += ShowTeach;
        bubble.HistoryRequested += () => ShowHistory("menu");
        lastDictation.Changed += ShowLastDictation;
        bubble.QuitRequested += Quit;
        bubble.DiagnosticsRequested += () => ShowDiagnostics(owner: null);
        bubble.MicrophoneSettingsRequested += OpenMicrophoneSettings;
        bubble.CopyRequested += _ => CopyHeldText();
        bubble.HeldTextChanged += () => trayMenu.CopyHeld.Visibility = bubble.HeldText is null ? Wpf.Visibility.Collapsed : Wpf.Visibility.Visible;
        bubble.RecordingIndicatorChanged += visible => trayIcon.Icon = visible ? trayIcons.Listening : trayIcons.Ready;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    // The tray menu's first, disabled item: the running copy's own version.
    internal static string TrayVersionText => ApplicationVersion.Label(ApplicationVersion.Current);

    internal static readonly TimeSpan SessionShutdownTimeout = TimeSpan.FromSeconds(3);

    public void Start() => _ = InitializeAsync();

    private void Quit()
    {
        // Close the bubble menu first so its popup window is torn down by a live dispatcher.
        bubble.CloseMenu();
        Wpf.Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Wpf.Application.Current.Shutdown));
    }

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        // Each step is isolated so one failure cannot skip the rest of the teardown.
        DisposeStep(() => quitRequests?.Dispose());
        DisposeStep(SaveUnsavedSettings);
        DisposeStep(lastDictation.Clear);
        DisposeStep(historyPruneTimer.Stop);
        DisposeStep(history.Clear);
        DisposeStep(() => openHistoryWindow?.Close());
        DisposeStep(CloseGettingStarted);
        DisposeStep(model.Dispose);
        DisposeStep(heldKeyWatchdog.Stop);
        DisposeStep(updates.Dispose);
        DisposeStep(() => provisioningCancellation?.Cancel());
        DisposeStep(hotkey.Dispose);
        DisposeStep(WaitForSessionsToFinish);
        DisposeStep(bubble.CloseMenu);
        DisposeStep(bubble.Close);
        DisposeStep(trayIcon.Dispose);
        DisposeStep(trayIcons.Dispose);
        DisposeStep(runtime.Dispose);
        DisposeStep(cues.Dispose);
        DisposeStep(downloader.Dispose);
        DisposeStep(() => provisioningCancellation?.Dispose());
    }

    // Bounded: the UI thread waits here, so a stuck session must not hang exit forever.
    private void WaitForSessionsToFinish()
    {
        var finish = sessions.DisposeAsync().AsTask();
        if (!finish.Wait(SessionShutdownTimeout))
            RecordDiagnostic("shutdown.sessions.timeout");
    }

    private void DisposeStep(Action step)
    {
        try
        {
            step();
        }
        catch (Exception exception)
        {
            RecordDiagnostic("shutdown.step.failed", exception);
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => RecoverBubbleLater("display");

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
            RecoverBubbleLater("resume");
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        if (EndsDictation(e.Reason))
            Wpf.Application.Current?.Dispatcher.BeginInvoke(new Action(hotkey.ReleaseHeld));
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
            RecoverBubbleLater("session");
    }

    // Behind the lock screen nobody can press the shortcut to stop, so a toggled dictation would go on recording the room.
    // What was said so far is transcribed and waits in Recent dictations, unless that list is off.
    internal static bool EndsDictation(SessionSwitchReason reason) =>
        reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect;

    // System events arrive on their own thread and before displays settle, so
    // recover on the dispatcher after a short delay.
    private void RecoverBubbleLater(string reason)
    {
        _ = Wpf.Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(1.5));
            RecoverBubble(reason);
        }));
    }

    private void RecoverBubble(string reason)
    {
        // Only once dictation is configured; during first-run setup the bubble is intentionally unshown.
        if (disposed || settingsInUse is null || !model.IsAvailable)
            return;

        try
        {
            bubble.RecoverPlacement(settings);
            RecordDiagnostic("bubble.recovered", details: [("reason", reason)]);
        }
        catch (Exception exception)
        {
            RecordDiagnostic("bubble.recover.failed", exception);
        }
    }

    private async Task InitializeAsync()
    {
        try
        {
            PortablePaths.EnsureWritable();
            LegacyDiagnosticsCleanup.DeleteKnownLogs(PortablePaths.DataDirectory, diagnostics);
            // Before the shared settings are read: a copy closed here may still write them on its way out.
            if (!copyStartup.Settle(ExecutablePath(), out var startWithWindows))
            {
                Wpf.Application.Current.Shutdown();
                return;
            }
            quitRequests = CopyQuitSignal.Listen(Environment.ProcessId, () => Wpf.Application.Current?.Dispatcher.BeginInvoke(new Action(Quit)));
            settingsInUse = LoadSettings(new PortableSettingsStore(PortablePaths.SettingsDirectory), startWithWindows);
            settingsInUse.NotSaved += ReportSettingsNotSaved;
            UseAvailableMicrophone(settingsInUse);

            // Resolved here, so a model folder that can't be used shows as a setup error.
            var modelStorage = ModelStoragePolicy.Resolve(ParakeetModel.Manifest);
            var modelProvisioner = new ModelProvisioner(modelStorage.Directory, ParakeetModel.Manifest, downloader);
            // Checking the model reads all of it, which on a slow drive takes seconds; the tray stays responsive
            // meanwhile, so Quit may come first.
            var available = await Task.Run(modelProvisioner.IsAvailable);
            if (disposed)
                return;
            if (available)
                await ConfigureReadyAsync(modelProvisioner.ModelPath);
            else
                ShowModelSetup(modelStorage, modelProvisioner);
        }
        catch (Exception exception)
        {
            ShowStartupFailure(exception.Message);
        }
    }

    private SettingsInUse LoadSettings(PortableSettingsStore store, bool? startWithWindows)
    {
        if (!File.Exists(store.SettingsPath))
            OfferEarlierSettings(store);
        var loaded = store.Load();
        var inUse = new SettingsInUse(store);
        inUse.Use(startWithWindows is { } starts ? loaded.Settings with { StartWithWindows = starts } : loaded.Settings);
        if (loaded.Warning is not null)
            trayIcon.ShowBalloonTip(5000, "PrivateType", loaded.Warning, Forms.ToolTipIcon.Warning);
        return inUse;
    }

    private void ReportSettingsNotSaved(Exception exception)
    {
        RecordDiagnostic("settings.save.failed", exception);
        trayIcon.ShowBalloonTip(5000, "PrivateType", $"Your settings are in use, but could not be saved yet: {exception.Message} PrivateType tries again with your next change and when it closes.", Forms.ToolTipIcon.Warning);
    }

    private void UseAvailableMicrophone(SettingsInUse inUse)
    {
        var microphones = MicrophoneCatalog.Enumerate();
        inUse.Use(settings with { MicrophoneId = MicrophoneCatalog.MigrateLegacyId(settings.MicrophoneId, microphones) });
        if (!microphones.Any(microphone => microphone.Id == settings.MicrophoneId))
            trayIcon.ShowBalloonTip(5000, "PrivateType", "The saved microphone is unavailable; the system default will be used until you choose another microphone.", Forms.ToolTipIcon.Warning);
    }

    // Asked once, when there are no settings yet: either choice creates the settings file, so the next
    // start (of this or any other copy sharing it) does not ask again.
    private void OfferEarlierSettings(PortableSettingsStore store)
    {
        try
        {
            var startup = copyStartup.RegisteredStartupDirectory() is { } directory ? new[] { directory } : [];
            if (EarlierCopyFinder.FindMostRecent(AppContext.BaseDirectory, startup) is not { } copy)
                return;
            if (new ImportSettingsPromptWindow(copy).ShowDialog() != true)
            {
                store.Save(PortableSettings.Default);
                RecordDiagnostic("settings.import.declined");
                return;
            }

            var imported = SettingsImport.ImportInto(copy, store, PortablePaths.SettingsDirectory);
            RecordDiagnostic("settings.imported");
            if (imported.Warning is not null)
                trayIcon.ShowBalloonTip(5000, "PrivateType", $"Settings were imported. {imported.Warning}", Forms.ToolTipIcon.Warning);
        }
        catch (Exception exception)
        {
            RecordDiagnostic("settings.import.failed", exception);
            trayIcon.ShowBalloonTip(5000, "PrivateType", "Settings could not be imported from the earlier copy, so this copy starts fresh.", Forms.ToolTipIcon.Warning);
        }
    }

    // The status shows as the first tray menu item and in the tray icon's tooltip. While another program
    // holds the dictation shortcut, that is what they say instead.
    private void SetStatus(string status)
    {
        this.status = status;
        var shown = TrayStatus(shortcutUnavailable ? ShortcutUnavailableStatus : status);
        trayMenu.ShowStatus(shown);
        trayIcon.Text = shown is null ? "PrivateType" : $"PrivateType — {shown}";
    }

    // The model loads so fast that "ready" and whether it is loaded are no longer worth a line; anything else is.
    internal static string? TrayStatus(string status) => status.StartsWith(ModelInMemory.ReadyStatus, StringComparison.Ordinal) ? null : status;

    private string status = "Starting…";
    // Another program held the dictation shortcut when it was last reserved.
    private bool shortcutUnavailable;
    internal const string ShortcutUnavailableStatus = "Shortcut in use — choose another in Settings";

    private void ShowModelSetup(ModelStorageLocation modelStorage, ModelProvisioner modelProvisioner)
    {
        SetStatus("Model setup required");
        var window = new ModelSetupWindow(modelStorage.Mode);
        window.DownloadRequested += () => _ = ProvisionModelAsync(window, modelStorage, modelProvisioner);
        window.CancelRequested += () => Wpf.Application.Current.Shutdown();
        window.Show();
    }

    private async Task ProvisionModelAsync(ModelSetupWindow window, ModelStorageLocation modelStorage, ModelProvisioner modelProvisioner)
    {
        if (settingsInUse is null || provisioningCancellation is not null)
            return;

        provisioningCancellation = new CancellationTokenSource();
        try
        {
            var progress = new Progress<long>(downloaded => window.ShowProgress(downloaded, ParakeetModel.Manifest.ExpectedBytes));
            var modelPath = await modelProvisioner.EnsureAvailableAsync(progress, provisioningCancellation.Token);
            window.CloseAfterSuccess();
            await StartEngineAfterProvisioningAsync(modelPath);
        }
        catch (OperationCanceledException)
        {
            SetStatus("Model setup cancelled");
        }
        catch (Exception exception)
        {
            window.ShowFailure(exception, Path.GetPathRoot(modelStorage.Directory));
            SetStatus("Model setup failed");
        }
        finally
        {
            provisioningCancellation?.Dispose();
            provisioningCancellation = null;
        }
    }

    private async Task StartEngineAfterProvisioningAsync(string modelPath)
    {
        try
        {
            await ConfigureReadyAsync(modelPath);
        }
        catch (Exception exception)
        {
            ShowStartupFailure($"The local model is verified, but PrivateType could not become ready: {exception.Message}");
        }
    }

    // The live preview re-transcribes the latest speech this often while the shortcut is held.
    internal static readonly TimeSpan PreviewInterval = TimeSpan.FromSeconds(1);

    // The whole hold is transcribed after release, and the engine may still be finishing the last
    // preview when the final pass is queued. The session adds the length of the recording to this.
    internal static readonly TimeSpan FinalizationTimeout = TimeSpan.FromSeconds(120);

    private async Task ConfigureReadyAsync(string modelPath)
    {
        model.UseFile(modelPath);
        hotkey.ToggleMode = settings.ShortcutMode == DictationShortcutModes.Toggle;
        ApplyHistorySettings();
        shortcutUnavailable = !hotkey.Start(DictationHotkey.Dictation(settings.DictationKey));
        if (shortcutUnavailable)
            ReportShortcutUnavailable();
        trayMenu.History.IsEnabled = true;
        trayMenu.Settings.IsEnabled = true;
        trayMenu.Vocabulary.IsEnabled = true;
        SetStatus($"{ModelInMemory.ReadyStatus} — loading local model");
        display.ShowReady();
        if (!settings.SeenGettingStarted)
            ShowGettingStarted();
        // Only a copy from the portable ZIP has a release to compare with; one built from source does not. Nothing is
        // asked before the walkthrough, where the person chooses, so the first check is on a later start.
        if (PortablePaths.IsReleaseCopy && settings.SeenGettingStarted)
            updates.Start();
        RecordDiagnostic("model.standby");
        await model.LoadInStandbyAsync();
    }

    private void ShowSettings(bool openVocabulary = false)
    {
        if (settingsInUse is not { } inUse || !model.IsAvailable)
            return;
        if (RaiseOpenDialog(openVocabulary))
            return;

        EditSettings(inUse, openVocabulary);
        if (gettingStartedAfterSettings)
        {
            gettingStartedAfterSettings = false;
            ShowGettingStarted();
        }
    }

    // Once after the model is ready, and from Settings → Getting started…. It stays open beside dictation, so the
    // practice dictation on its first page goes into its own text box.
    private void ShowGettingStarted()
    {
        if (disposed || settingsInUse is null || !model.IsAvailable || RaiseOpenDialog(openVocabulary: false))
            return;

        var window = new GettingStartedWindow(settings, MicrophoneCatalog.Enumerate(), ApplyGettingStartedChange);
        window.Loaded += (_, _) => BringToForeground(window);
        window.Closed += (_, _) => GettingStartedClosed();
        window.TeachRequested += ShowTeach;
        window.VocabularyRequested += ShowVocabulary;
        openGettingStartedWindow = window;
        window.Show();
        RecordDiagnostic("gettingstarted.opened");
    }

    // Quitting closes its microphone check too. Unfinished then, it shows again next time.
    private void CloseGettingStarted() => openGettingStartedWindow?.Close();

    // Skipped, closed or finished, it isn't shown by itself again; cut short by quitting, it is.
    private void GettingStartedClosed()
    {
        openGettingStartedWindow = null;
        if (!disposed && !settings.SeenGettingStarted && settingsInUse is { } inUse)
            ApplySavedSettings(inUse, settings with { SeenGettingStarted = true });
        RecordDiagnostic("gettingstarted.closed");
    }

    // A change made in the walkthrough is saved at once, as Settings saves, on top of the current settings; a shortcut
    // another program holds is refused and the walkthrough says so.
    private (PortableSettings Saved, string? Notice) ApplyGettingStartedChange(Func<PortableSettings, PortableSettings> change)
    {
        if (settingsInUse is not { } inUse)
            return (settings, null);

        var chosen = change(settings);
        string? notice = null;
        if (chosen.DictationKey != settings.DictationKey)
        {
            hotkey.Suspend();
            if (hotkey.Resume(DictationHotkey.Dictation(chosen.DictationKey)))
            {
                shortcutUnavailable = false;
            }
            else
            {
                (chosen, notice) = WithoutTakenShortcut(settings, chosen);
                RestoreHotkey();
            }
        }

        ApplySavedSettings(inUse, chosen);
        return (settings, notice);
    }

    // The tray menu stays clickable while a modal window is open. A second window would
    // interleave hotkey suspend/resume and leave the first dialog disabling the bubble,
    // so reuse the open window instead.
    private bool RaiseOpenDialog(bool openVocabulary)
    {
        if (openSettingsWindow is not null)
        {
            if (openVocabulary)
                openSettingsWindow.ShowVocabularyPage();
            BringToForeground(openSettingsWindow);
            return true;
        }
        if (openTeachWindow is not null)
        {
            BringToForeground(openTeachWindow);
            return true;
        }
        // The walkthrough saves each change as it is made; Settings opened beside it would save over them.
        if (openGettingStartedWindow is not null)
        {
            BringToForeground(openGettingStartedWindow);
            return true;
        }
        return false;
    }

    private void EditSettings(SettingsInUse inUse, bool openVocabulary)
    {
        openHistoryWindow?.Close();
        hotkey.Suspend();
        if (ShowSettingsUntilClosed(openVocabulary) is not { } newSettings)
        {
            RestoreHotkey();
            return;
        }

        if (hotkey.Resume(DictationHotkey.Dictation(newSettings.DictationKey)))
        {
            shortcutUnavailable = false;
        }
        else
        {
            (newSettings, var notice) = WithoutTakenShortcut(settings, newSettings);
            if (notice is not null)
                trayIcon.ShowBalloonTip(5000, "PrivateType", notice, Forms.ToolTipIcon.Warning);
            // Reports the shortcut as unavailable again when the old one is taken too.
            RestoreHotkey();
        }
        ApplySavedSettings(inUse, newSettings);
    }

    internal const string ChosenShortcutTakenNotice = "The chosen shortcut is in use by another program, so the shortcut was not changed. Your other changes were saved.";

    // A shortcut another program holds can't be reserved; every other change is still saved.
    internal static (PortableSettings Saved, string? Notice) WithoutTakenShortcut(PortableSettings current, PortableSettings chosen) =>
        chosen.DictationKey == current.DictationKey
            ? (chosen, null)
            : (chosen with { DictationKey = current.DictationKey }, ChosenShortcutTakenNotice);

    // The saved settings, or null when the user closed Settings without saving.
    private PortableSettings? ShowSettingsUntilClosed(bool openVocabulary)
    {
        var opened = settings;
        var (window, result) = ShowSettingsWindow(opened, openVocabulary, notice: null);
        // Importing another copy reopens Settings showing its values; nothing changes until Save.
        while (window.ImportedSettings is { } imported)
        {
            RecordDiagnostic("settings.import.reviewed");
            (window, result) = ShowSettingsWindow(PrepareImportReview(imported), openVocabulary: false, ImportNotice(window.ImportedFrom!, window.ImportWarning));
        }

        return result == true && window.SavedSettings is { } saved ? KeepChangesMadeMeanwhile(saved, opened, settings) : null;
    }

    // The update check may have run and the bubble may have been moved while Settings was open. Settings never changes what
    // the check recorded, nor, after importing another copy's settings, whether the walkthrough was already seen here.
    internal static PortableSettings KeepChangesMadeMeanwhile(PortableSettings saved, PortableSettings opened, PortableSettings current)
    {
        var kept = saved with { LastUpdateCheck = current.LastUpdateCheck, SkippedUpdate = current.SkippedUpdate, SeenGettingStarted = current.SeenGettingStarted };
        return PanelPosition(current) == PanelPosition(opened)
            ? kept
            : kept with
            {
                PanelDisplayDeviceName = current.PanelDisplayDeviceName,
                PanelLeftFraction = current.PanelLeftFraction,
                PanelTopFraction = current.PanelTopFraction
            };
    }

    private static (string?, double?, double?) PanelPosition(PortableSettings settings) =>
        (settings.PanelDisplayDeviceName, settings.PanelLeftFraction, settings.PanelTopFraction);

    private void ApplySavedSettings(SettingsInUse inUse, PortableSettings newSettings)
    {
        var startupUpdate = StartupPreferencePolicy.DecideUpdate(settings.StartWithWindows, newSettings.StartWithWindows);
        try
        {
            StartupPreferenceTransaction.Apply(
                startupUpdate,
                windowsStartup,
                ExecutablePath(),
                () =>
                {
                    if (CustomReadySound.IsNewlyChosen(settings, newSettings))
                    {
                        newSettings = newSettings with
                        {
                            CustomReadySoundPath = ReadySoundStorage.Import(newSettings.CustomReadySoundPath!, PortablePaths.SettingsDirectory)
                        };
                    }
                    inUse.Save(newSettings);
                });
            hotkey.ToggleMode = settings.ShortcutMode == DictationShortcutModes.Toggle;
            ApplyHistorySettings();
            SetStatus(model.RestingStatus);
            // The walkthrough saves while a practice dictation may still be on screen; that dictation's own return
            // to rest shows the new settings.
            if (display.IsResting)
                display.ShowReady();
            model.ScheduleUnload();
            RecordDiagnostic(newSettings.StartWithWindows ? "startup.enabled" : "startup.disabled");
        }
        catch (Exception exception)
        {
            RecordDiagnostic("settings.save.failed", exception);
            hotkey.Suspend();
            RestoreHotkey();
            trayIcon.ShowBalloonTip(5000, "PrivateType", $"Settings were not saved: {exception.Message}", Forms.ToolTipIcon.Error);
        }
    }

    private static PortableSettings PrepareImportReview(PortableSettings imported) =>
        imported with { MicrophoneId = MicrophoneCatalog.MigrateLegacyId(imported.MicrophoneId, MicrophoneCatalog.Enumerate()) };

    private static string ImportNotice(EarlierCopy source, string? warning) =>
        $"Showing settings from {source.Label}. Choose Save changes to use them." + (warning is null ? string.Empty : $" {warning}");

    private (SettingsWindow Window, bool? Result) ShowSettingsWindow(PortableSettings shown, bool openVocabulary, string? notice)
    {
        var adapters = GraphicsAdapters.List();
        var deviceStatus = ModelDeviceStatus.Of(runtime.Backend, runtime.IsUsingGpu, settings.ModelDevice, adapters);
        // Opened over the walkthrough (Vocabulary from it), it stays above it and hands the focus back when it closes.
        var window = new SettingsWindow(shown, MicrophoneCatalog.Enumerate(), adapters, deviceStatus, openVocabulary, notice, canChangeStartup: PortablePaths.IsReleaseCopy)
        {
            Owner = openGettingStartedWindow
        };
        window.Loaded += (_, _) => BringToForeground(window);
        window.DiagnosticsRequested += () => ShowDiagnostics(window);
        window.LicensesRequested += () => new OpenSourceLicensesWindow { Owner = window }.ShowDialog();
        window.GettingStartedRequested += () =>
        {
            gettingStartedAfterSettings = true;
            window.Close();
        };
        openSettingsWindow = window;
        try
        {
            return (window, window.ShowDialog());
        }
        finally
        {
            openSettingsWindow = null;
        }
    }

    private static void BringToForeground(Wpf.Window window)
    {
        window.WindowState = Wpf.WindowState.Normal;
        window.Topmost = true;
        window.Activate();
        window.Topmost = false;
    }

    private void RestoreHotkey()
    {
        shortcutUnavailable = !hotkey.Resume(DictationHotkey.Dictation(settings.DictationKey));
        if (shortcutUnavailable)
            ReportShortcutUnavailable();
        SetStatus(status);
    }

    private void ReportShortcutUnavailable()
    {
        RecordDiagnostic("shortcut.unavailable");
        trayIcon.ShowBalloonTip(5000, "PrivateType", ShortcutHook.NoAvailableShortcutMessage, Forms.ToolTipIcon.Warning);
    }

    // From Settings it opens over Settings; from the bubble it opens on its own.
    private void ShowDiagnostics(Wpf.Window? owner)
    {
        var window = new DiagnosticsWindow(diagnostics) { Owner = owner };
        if (owner is null)
            window.Loaded += (_, _) => BringToForeground(window);
        window.ShowDialog();
    }

    private void OpenMicrophoneSettings()
    {
        try
        {
            SystemLinks.OpenMicrophoneSettings();
        }
        catch (Exception exception)
        {
            RecordDiagnostic("microphone.settings.failed", exception);
        }
    }

    // Copies the whole not-inserted dictation the bubble holds, never its cut preview, and says what happened there.
    private void CopyHeldText()
    {
        if (bubble.HeldText is not { } text)
            return;

        try
        {
            ClipboardPasteInjector.Copy(text, settings.IncludeInClipboardHistory);
            RecordDiagnostic("held.copied");
            display.ShowCopyResult(copied: true);
        }
        catch (Exception exception)
        {
            RecordDiagnostic("held.copy.failed", exception);
            display.ShowCopyResult(copied: false);
        }
    }

    internal const string CopyHeldTrayText = "Copy the dictation that wasn't inserted";

    private static string ExecutablePath() =>
        Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? throw new InvalidOperationException("The current executable path is unavailable.");

    private void SavePanelPosition(string displayDeviceName, double leftFraction, double topFraction) =>
        SaveSettings(settings with
        {
            PanelDisplayDeviceName = displayDeviceName,
            PanelLeftFraction = leftFraction,
            PanelTopFraction = topFraction
        });

    private void SaveSettings(PortableSettings next) => settingsInUse?.Save(next);

    private void SaveUnsavedSettings() => settingsInUse?.SaveUnsaved();

    // An update is offered only while the person is not dictating or using another PrivateType window:
    // Settings, Teach, Recent dictations, Diagnostics, or any prompt.
    private bool IsBusyWithPrivateType() => disposed || shortcutHeld || AnyOtherWindowOpen();

    private static bool AnyOtherWindowOpen() =>
        Wpf.Application.Current.Windows.OfType<Wpf.Window>().Any(window => window.IsVisible && window is not DictationBubble and not UpdateAvailableWindow);

    private void ShowStartupFailure(string message)
    {
        SetStatus("Setup error");
        Wpf.MessageBox.Show(
            message,
            "PrivateType setup error",
            Wpf.MessageBoxButton.OK,
            Wpf.MessageBoxImage.Error);
        Wpf.Application.Current.Shutdown();
    }

    // Teach works on the last dictation, so it is offered only while there is one; the walkthrough shows it on page 4.
    private void ShowLastDictation()
    {
        bubble.SetTeachAvailable(lastDictation.HasValue);
        trayMenu.Teach.IsEnabled = lastDictation.HasValue;
        openGettingStartedWindow?.ShowLastDictation(lastDictation.Current);
    }

    // Opens on demand only. The sentence is discarded when the dialog closes, however it closes.
    private void ShowTeach()
    {
        if (openSettingsWindow is not null || openTeachWindow is not null || lastDictation.Current is not { } dictation)
            return;

        openHistoryWindow?.Close();
        hotkey.Suspend();
        // Over the walkthrough, it stays above it and hands the focus back when it closes.
        var window = new TeachWindow(dictation, SaveTaughtPhrases) { Owner = openGettingStartedWindow };
        window.Loaded += (_, _) => TeachShown(window);
        openTeachWindow = window;
        try
        {
            window.ShowDialog();
        }
        finally
        {
            openTeachWindow = null;
            lastDictation.Clear();
            RestoreHotkey();
        }

        if (window.OpensVocabularyAfterClose)
            ShowVocabulary();
    }

    // Opening Teach, from anywhere, is the walkthrough's page 4 step.
    private void TeachShown(TeachWindow window)
    {
        BringToForeground(window);
        openGettingStartedWindow?.TeachOpened();
    }

    // Settings guards against opening beside the walkthrough, which saves as it goes. Vocabulary asked for from the
    // walkthrough or from a Teach it opened is safe: Settings is modal, so the walkthrough can't save until it closes,
    // and then shows what Settings saved.
    private void ShowVocabulary()
    {
        if (openGettingStartedWindow is not { } walkthrough)
        {
            ShowSettings(openVocabulary: true);
            return;
        }
        if (settingsInUse is not { } inUse || openSettingsWindow is not null || openTeachWindow is not null)
            return;

        EditSettings(inUse, openVocabulary: true);
        // Getting started… in Settings has nothing to open: the walkthrough is open already.
        gettingStartedAfterSettings = false;
        walkthrough.ShowSaved(settings, MicrophoneCatalog.Enumerate());
    }

    // Adds the phrases and the wordings they replace in one save, or none of them. In-memory
    // settings change only after the file is saved.
    private string? SaveTaughtPhrases(TaughtTerms taught)
    {
        if (settingsInUse is null)
            return "Settings are not available yet.";

        var candidate = settings with
        {
            Vocabulary = TaughtVocabulary.Merge(settings.Vocabulary, taught.Entries),
            VocabularyCorrections = VocabularyCorrectionRules.Merge(settings.VocabularyCorrections, taught.Corrections)
        };
        if (PortableSettingsValidator.Validate(candidate) is { } error)
            return error;

        try
        {
            settingsInUse.SaveNow(candidate);
        }
        catch (Exception exception)
        {
            RecordDiagnostic("vocabulary.teach.save.failed", exception);
            return "The phrases could not be saved. Check that the PrivateType folder is writable, then try again.";
        }

        openGettingStartedWindow?.ShowTaught(taught);
        RecordDiagnostic("vocabulary.taught");
        return null;
    }

    // press is the hook's number for the press this session is created for, given by the coordinator.
    private DictationSession CreateSession(long press)
    {
        var sequence = Interlocked.Read(ref dictationSequence);
        // The load this dictation waits for; a newer hold may start its own before this one is shown.
        var load = loadingWhileListening;
        var session = new DictationSession(
            new DefaultMicrophoneCapture(settings.MicrophoneId),
            // The final pass queues behind a preview the engine is still running.
            new HeldAudioRecognizer(model.TranscribeAfter(load), PreviewInterval,
                (eventName, details) => RecordDiagnostic(eventName, details: details),
                runsOnProcessor: () => runtime.IsReady && !runtime.IsUsingGpu),
            new ForegroundTargetGuard(new Win32ForegroundTarget()),
            CreateInjector(),
            finalizationTimeout: FinalizationTimeout,
            diagnostics: diagnostics,
            correctText: settings.CorrectAfterDictation
                ? TranscriptCorrector.Create(settings.Vocabulary, settings.VocabularyPacks, settings.VocabularyCorrections).Correct
                : null,
            // A text that wasn't inserted is kept in Recent dictations; with that list off, the message says it is gone.
            keptTextHint: history.IsEnabled ? KeptTextHint(settings.HistoryShortcut) : NotKeptNotice);
        RecordDiagnostic("app.session.created", details: [("afterPressSeconds", SecondsSincePress())]);
        session.PresentationChanged += presentation => display.Present(presentation, load, press);
        // Building and starting the cue takes tens of milliseconds; the final pass must not wait for it.
        session.FinalizingStarted += recorded =>
        {
            var releasedGeneration = Interlocked.Read(ref heldGeneration);
            _ = Task.Run(() => PlayReleaseCue(recorded, releasedGeneration));
        };
        session.FinalizingCompleted += LearnTranscriptionTime;
        session.AudioMeterChanged += display.PresentAudioMeter;
        // Keep the result only if no newer dictation has started since this one.
        session.Finalized += result => Wpf.Application.Current.Dispatcher.BeginInvoke(new Action(() =>
        {
            if (disposed)
                return;
            history.Add(result);
            if (sequence == Interlocked.Read(ref dictationSequence))
                lastDictation.Replace(result);
        }));
        return session;
    }

    // Runs on a pool thread as soon as the microphone stops after release.
    // Every release says "microphone off"; only a dictation long enough to wait for adds "Transcribing".
    private void PlayReleaseCue(TimeSpan recorded, long releasedGeneration)
    {
        var announced = false;
        // Never play into the microphone of a dictation that started meanwhile. A hold that begins
        // after this check stops the cue before its own microphone starts.
        lock (releaseCueGate)
        {
            // Running late on the pool, it must also skip a dictation that started and was released meanwhile.
            if (!shortcutHeld && releasedGeneration == Interlocked.Read(ref heldGeneration))
            {
                announced = transcriptionForecast.IsWorthAnnouncing(recorded);
                PlayCue(() => cues.PlayReleased(settings, announced));
            }
        }
        RecordDiagnostic("cue.transcribing", details:
        [
            ("recordedSeconds", Math.Round(recorded.TotalSeconds, 1)),
            ("predictedSeconds", Math.Round(transcriptionForecast.Predict(recorded).TotalSeconds, 1)),
            ("announced", announced)
        ]);
    }

    private void LearnTranscriptionTime(TimeSpan recorded, TimeSpan took)
    {
        transcriptionForecast.Learn(recorded, took);
        RecordDiagnostic("transcription.timed", details:
        [
            ("recordedSeconds", Math.Round(recorded.TotalSeconds, 1)),
            ("tookSeconds", Math.Round(took.TotalSeconds, 2))
        ]);
    }

    internal static string KeptTextHint(KeyChord historyShortcut) => $"Press {historyShortcut.Label} to paste it.";
    internal const string NotKeptNotice = "It wasn't kept, because Recent dictations is off.";

    private ITextInjector CreateInjector() => settings.InsertionMode == TextInsertionModes.Paste
        ? new ClipboardPasteInjector(settings.IncludeInClipboardHistory)
        : new UnicodeTextInjector();

    private void ApplyHistorySettings()
    {
        history.Retention = settings.DictationHistory;
        hotkey.HistoryShortcut = settings.HistoryShortcut;
        hotkey.HistoryShortcutEnabled = history.IsEnabled;
    }

    // Remembers the active window before the list takes focus, so the chosen dictation goes back there.
    private void ShowHistory(string source)
    {
        if (disposed || settingsInUse is null || openSettingsWindow is not null || openTeachWindow is not null)
            return;
        if (openHistoryWindow is not null)
        {
            RecordDiagnostic("history.raised", details: [("source", source), ("foreground", openHistoryWindow.TakeForeground())]);
            return;
        }

        var foreground = new Win32ForegroundTarget();
        var target = foreground.Capture();
        var window = new DictationHistoryWindow(history, TimeProvider.System, settings: settings);
        window.Chosen += entry => _ = PasteFromHistoryAsync(entry.Text, foreground, target);
        window.Closed += (_, _) =>
        {
            openHistoryWindow = null;
            RecordDiagnostic("history.closed", details: [("reason", window.CloseReason), ("heldForeground", window.HeldForeground)]);
        };
        openHistoryWindow = window;
        window.Show();
        HistoryShown(window, source);
    }

    // Opening Recent dictations, from anywhere, is the walkthrough's page 2 step.
    private void HistoryShown(DictationHistoryWindow window, string source)
    {
        RecordDiagnostic("history.opened", details: [("source", source), ("foreground", window.TakeForeground())]);
        openGettingStartedWindow?.RecentDictationsOpened();
    }

    // Pastes into the window that was active when the list opened. When that window cannot take
    // input (it closed, it is elevated, or the list was opened from the bubble menu), the text is
    // copied instead so the user can paste it with Ctrl+V.
    private async Task PasteFromHistoryAsync(string text, Win32ForegroundTarget foreground, DictationTarget target)
    {
        try
        {
            await HistoryPasteTarget.WaitForModifierReleaseAsync(settings.HistoryShortcut.VirtualKey);
            if (await HistoryPasteTarget.RestoreAsync(foreground, target))
            {
                try
                {
                    CreateInjector().Inject(text);
                    RecordDiagnostic("history.pasted");
                    return;
                }
                catch (Exception exception)
                {
                    RecordDiagnostic("history.inject.failed", exception);
                }
            }

            ClipboardPasteInjector.Copy(text, settings.IncludeInClipboardHistory);
            RecordDiagnostic("history.copied");
            display.ShowCopied();
        }
        catch (Exception exception)
        {
            RecordDiagnostic("history.paste.failed", exception);
            // The same card as a dictation that could not be pasted, with its key to Diagnostics; never over a new dictation.
            display.ShowHistoryFailure();
        }
    }

    // press is the hook's number for this press. Every later step of the press carries it, so a step that
    // resumes after a newer press began changes nothing that belongs to the newer one.
    private async Task BeginDictationAsync(long press)
    {
        StartHold(press);
        // The engine only needs the model to transcribe, and the recording is held in memory until then, so
        // the microphone opens while the model loads.
        if (model.CanListenWhileLoading)
        {
            await ListenWhileLoadingAsync(press);
            return;
        }

        await ListenAfterLoadingAsync(press);
    }

    private void StartHold(long press)
    {
        // Discard the previous sentence before anything else happens for the new dictation.
        pressedAt = Stopwatch.GetTimestamp();
        lastDictation.Clear();
        Interlocked.Increment(ref dictationSequence);
        lock (releaseCueGate)
            shortcutHeld = true;
        ++heldGeneration;
        latestPress = press;
        model.KeepLoaded();
        // In toggle mode the key is up while dictating, so only hold mode needs the watchdog.
        if (!hotkey.ToggleMode)
            heldKeyWatchdog.Start();
        bubble.MoveToDictationScreen();
        loadingWhileListening = null;
    }

    // This press is still the one held down.
    private bool IsCurrentHold(long press) => shortcutHeld && press == latestPress;

    // No newer press began after this one, held or released; a late failure may still be shown for it.
    private bool IsLatestPress(long press) => press == latestPress;

    private async Task ListenWhileLoadingAsync(long press)
    {
        var load = model.LoadOnceAsync();
        // The session created for this hold waits for this load before each transcription.
        loadingWhileListening = load;
        PlayCue(cues.KeepOutputAwake);
        // The microphone must not record the end of an earlier cue.
        PlayCue(cues.Stop);
        // If the hold fails, the load goes on and is unloaded below like any other.
        if (await TryHoldAsync(press))
            PlayReadyCueIfListening(press, modelLoading: true);

        try
        {
            await load;
        }
        catch (Exception exception)
        {
            // Shown here too, because a hold released before its recording started has no session to fail.
            ShowModelLoadFailure(press, exception);
            // Nothing can transcribe the recording: end it now; its failure shows the same card.
            if (IsCurrentHold(press))
                _ = sessions.ReleaseAsync();
            return;
        }

        // A release during the load left no loaded model to unload yet.
        if (!IsCurrentHold(press))
            model.ScheduleUnload();
    }

    // A dictation reports its own failures, naming the part that failed. A hold fails here only when
    // no dictation could be made at all, which names no part.
    private async Task<bool> TryHoldAsync(long press)
    {
        try
        {
            await sessions.HoldAsync(press);
            return true;
        }
        catch (Exception exception)
        {
            RecordDiagnostic("dictation.start.failed", exception);
            if (IsLatestPress(press))
                display.ShowFailure(FailureCard.Unknown);
            EndToggleAfterFailure(press);
            return false;
        }
    }

    // In toggle mode nothing else releases a dictation that ended by itself, so the next press would only
    // stop it; end the toggle as that press would have. The hook ends it only while this press is still
    // the one toggled on, so a newer press is never ended. Hold mode waits for the key's own release.
    private void EndToggleAfterFailure(long press)
    {
        if (hotkey.EndToggle(press))
            _ = EndDictationAsync();
    }

    private void PlayReadyCueIfListening(long press, bool modelLoading)
    {
        if (IsCurrentHold(press) && sessions.IsRecording)
            PlayReadyCue(modelLoading);
    }

    private async Task ListenAfterLoadingAsync(long press)
    {
        PlayCue(cues.KeepOutputAwake);
        if (!model.IsLoaded)
            ShowModelLoading(press);
        try
        {
            await model.EnsureLoadedAsync();
        }
        catch (Exception exception)
        {
            ShowModelLoadFailure(press, exception);
            return;
        }
        finally
        {
            display.ModelLoadEnded(press);
        }

        if (!IsCurrentHold(press))
        {
            EndLoadWithoutDictation(press);
            return;
        }

        // The microphone must not record the end of "Loading model".
        PlayCue(cues.Stop);
        // The ping means the microphone is listening, whether or not the model had to load.
        if (await TryHoldAsync(press))
            PlayReadyCueIfListening(press, modelLoading: false);
    }

    // The load is reported either way; its card would cover a newer press, which shows its own result.
    private void ShowModelLoadFailure(long press, Exception exception)
    {
        ReportModelLoadFailure(exception);
        if (IsLatestPress(press))
            display.ShowModelLoadFailure(press);
        EndToggleAfterFailure(press);
    }

    private void ShowModelLoading(long press)
    {
        display.ShowModelLoading(press);
        PlayCue(() => cues.Announce(SpokenCue.LoadingModel, settings));
    }

    // The hold ended, or a newer one began, while the model loaded: only this press's own loading card
    // comes down; anything newer stays.
    private void EndLoadWithoutDictation(long press)
    {
        display.EndModelLoading(press);
        model.ScheduleUnload();
    }

    private void ReportModelLoadFailure(Exception exception)
    {
        model.ReportLoadFailure(exception);
        trayIcon.ShowBalloonTip(5000, "PrivateType", $"The local model could not load: {exception.Message}", Forms.ToolTipIcon.Error);
    }

    // The ping means the microphone is listening. The diagnostics keep how long that took from the press.
    private void PlayReadyCue(bool modelLoading)
    {
        PlayCue(() => cues.PlayReady(settings));
        RecordDiagnostic("app.listening", details: [("afterPressSeconds", SecondsSincePress()), ("modelLoading", modelLoading)]);
    }

    private double SecondsSincePress() => Math.Round(Stopwatch.GetElapsedTime(Interlocked.Read(ref pressedAt)).TotalSeconds, 2);

    private void PlayCue(Action play)
    {
        try
        {
            play();
        }
        catch (Exception exception)
        {
            RecordDiagnostic("cue.failed", exception);
        }
    }

    private async Task EndDictationAsync()
    {
        // The release belongs to the latest press: releases are queued behind their presses.
        var press = latestPress;
        shortcutHeld = false;
        var generation = ++heldGeneration;
        heldKeyWatchdog.Stop();
        await sessions.ReleaseAsync();
        // The card can outlive the load when the release came before recording.
        display.EndModelLoading(press);
        // The model may have loaded while the shortcut was held, when the resting bubble was not redrawn.
        display.RefreshResting();
        model.ScheduleUnload();
        await LetOutputSleepWhenQuietAsync(generation);
    }

    // The released dictation is inserted by now; leave time for its cue to finish playing.
    private async Task LetOutputSleepWhenQuietAsync(long generation)
    {
        await Task.Delay(TimeSpan.FromSeconds(3));
        if (!shortcutHeld && generation == heldGeneration)
            PlayCue(cues.LetOutputSleep);
    }

    private void ReleaseShortcutIfKeyIsUp(object? sender, EventArgs e)
    {
        if (hotkey.ReleaseIfKeyIsUp())
            RecordDiagnostic("shortcut.release.recovered");
    }

    private void RecordDiagnostic(string eventName, Exception? error = null, (string Name, object? Value)[]? details = null) =>
        diagnostics.Record(DictationDiagnostic.Create("application", eventName, error, details ?? []));
}
