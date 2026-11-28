using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using PrivateType.App.Audio;
using PrivateType.App.Bubble;
using PrivateType.App.Copies;
using PrivateType.App.Diagnostics;
using PrivateType.App.History;
using PrivateType.App.Hotkeys;
using PrivateType.App.Insertion;
using PrivateType.App.Interop;
using PrivateType.App.Licenses;
using PrivateType.App.Settings;
using PrivateType.App.Speech;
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
    private readonly RuntimeSpeechEngine runtime;
    private readonly DictationCues cues = new();
    private readonly TranscriptionTimeForecast transcriptionForecast = new();
    private readonly EngineLoadCoordinator engineLoads;
    private readonly HoldHotkeyHook hotkey = new();
    // A newer copy that the user chose over this one asks it to quit through this.
    private IDisposable? quitRequests;
    private readonly DictationBubble bubble = new();
    private readonly HttpModelDownloadClient downloader = new();
    private readonly TrayIconSet trayIcons = new();
    private readonly Forms.NotifyIcon trayIcon;
    private readonly Forms.ToolStripMenuItem statusItem;
    private readonly Forms.ToolStripMenuItem settingsItem;
    private readonly Forms.ToolStripMenuItem vocabularyItem;
    private readonly Forms.ToolStripMenuItem copyHeldItem;
    private readonly DictationSessionCoordinator sessions;
    private readonly LatestValueQueue<DictationPresentation> pendingPresentations = new();
    private readonly LatestValueQueue<AudioMeter> pendingAudioMeters = new();
    private readonly WindowsStartupRegistration windowsStartup = new();
    private readonly DispatcherTimer modelIdleTimer;
    private readonly DispatcherTimer historyPruneTimer;
    private readonly DispatcherTimer heldKeyWatchdog;
    private readonly InMemoryDiagnostics diagnostics = new();
    private SettingsWindow? openSettingsWindow;
    private TeachWindow? openTeachWindow;
    private readonly EphemeralTranscriptBuffer lastDictation = new();
    private readonly DictationHistory history = new(TimeProvider.System);
    private DictationHistoryWindow? openHistoryWindow;
    private DateTimeOffset cancellationVisibleUntil;
    private long dictationSequence;
    private PortableSettingsStore? settingsStore;
    private readonly ModelStorageLocation modelStorage = ModelStoragePolicy.Resolve(SpeechModelCatalog.Parakeet.Manifest);
    private readonly ModelProvisioner modelProvisioner;
    private PortableSettings settings = PortableSettings.Default;
    private CancellationTokenSource? provisioningCancellation;
    private string? modelPath;
    private long heldGeneration;
    private bool shortcutHeld;
    // The model load the current hold started while its microphone was already listening; null when
    // the hold began with the model loaded or behind the loading card.
    private Task? loadingWhileListening;
    // When the current hold began, so the diagnostics show how long the microphone took to listen.
    private long pressedAt;
    // Makes "is a new dictation held?" and "start the release cue" one step, so a cue is either
    // stopped by the next hold before its microphone starts or never started at all.
    private readonly object releaseCueGate = new();
    private int presentationVersion;
    private bool disposed;

    public DictationApplication()
    {
        modelProvisioner = new ModelProvisioner(modelStorage.Directory, SpeechModelCatalog.Parakeet.Manifest, downloader);
        runtime = new RuntimeSpeechEngine((eventName, error, details) => RecordDiagnostic(eventName, error, details));
        engineLoads = new EngineLoadCoordinator(LoadEngineAsync, () => runtime.IsReady && runtime.LoadedDevicePreference == settings.ModelDevice);
        sessions = new DictationSessionCoordinator(CreateSession);
        trayIcon = new Forms.NotifyIcon
        {
            Icon = trayIcons.Ready,
            Text = "PrivateType",
            Visible = true,
            ContextMenuStrip = new Forms.ContextMenuStrip()
        };
        var versionItem = (Forms.ToolStripMenuItem)trayIcon.ContextMenuStrip.Items.Add(TrayVersionText(ApplicationVersion.Current));
        versionItem.Enabled = false;
        statusItem = (Forms.ToolStripMenuItem)trayIcon.ContextMenuStrip.Items.Add("Starting…");
        statusItem.Enabled = false;
        settingsItem = (Forms.ToolStripMenuItem)trayIcon.ContextMenuStrip.Items.Add("Settings…", null, (_, _) => ShowSettings());
        settingsItem.Enabled = false;
        vocabularyItem = (Forms.ToolStripMenuItem)trayIcon.ContextMenuStrip.Items.Add("Vocabulary…", null, (_, _) => ShowSettings(openVocabulary: true));
        vocabularyItem.Enabled = false;
        // The keyboard's way to the bubble's Copy, since the bubble never takes focus. It is there only while a notice holds the text.
        copyHeldItem = (Forms.ToolStripMenuItem)trayIcon.ContextMenuStrip.Items.Add(CopyHeldTrayText, null, (_, _) => CopyHeldText());
        copyHeldItem.Visible = false;
        trayIcon.ContextMenuStrip.Items.Add("Quit", null, (_, _) => Quit());
        historyPruneTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        historyPruneTimer.Tick += (_, _) => history.Prune();
        historyPruneTimer.Start();
        modelIdleTimer = new DispatcherTimer();
        modelIdleTimer.Tick += UnloadModelWhenIdle;
        heldKeyWatchdog = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        heldKeyWatchdog.Tick += ReleaseShortcutIfKeyIsUp;
        hotkey.Held += () => Wpf.Application.Current.Dispatcher.BeginInvoke(new Action(() => _ = BeginDictationAsync()));
        hotkey.Released += () => Wpf.Application.Current.Dispatcher.BeginInvoke(new Action(() => _ = EndDictationAsync()));
        hotkey.HistoryRequested += () => Wpf.Application.Current.Dispatcher.BeginInvoke(new Action(() => ShowHistory("shortcut")));
        bubble.PositionChanged += SavePanelPosition;
        bubble.SettingsRequested += () => ShowSettings();
        bubble.VocabularyRequested += () => ShowSettings(openVocabulary: true);
        bubble.TeachRequested += ShowTeach;
        bubble.HistoryRequested += () => ShowHistory("menu");
        lastDictation.Changed += () => bubble.SetTeachAvailable(lastDictation.HasValue);
        bubble.QuitRequested += Quit;
        bubble.DiagnosticsRequested += () => ShowDiagnostics(owner: null);
        bubble.MicrophoneSettingsRequested += OpenMicrophoneSettings;
        bubble.CopyRequested += _ => CopyHeldText();
        bubble.HeldTextChanged += () => copyHeldItem.Visible = bubble.HeldText is not null;
        bubble.RecordingIndicatorChanged += visible => trayIcon.Icon = visible ? trayIcons.Listening : trayIcons.Ready;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    internal static string TrayVersionText(Version? version) => ApplicationVersion.Label(version);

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
        DisposeStep(lastDictation.Clear);
        DisposeStep(historyPruneTimer.Stop);
        DisposeStep(history.Clear);
        DisposeStep(() => openHistoryWindow?.Close());
        DisposeStep(modelIdleTimer.Stop);
        DisposeStep(heldKeyWatchdog.Stop);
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
        if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect)
            RecoverBubbleLater("session");
    }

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
        if (disposed || settingsStore is null || modelPath is null)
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
            if (!SettleCopies(out var startWithWindows))
            {
                Wpf.Application.Current.Shutdown();
                return;
            }
            quitRequests = CopyQuitSignal.Listen(Environment.ProcessId, () => Wpf.Application.Current?.Dispatcher.BeginInvoke(new Action(Quit)));
            settingsStore = new PortableSettingsStore(PortablePaths.SettingsDirectory);
            if (!File.Exists(settingsStore.SettingsPath))
                OfferEarlierSettings(settingsStore);
            var loaded = settingsStore.Load();
            settings = startWithWindows is { } starts ? loaded.Settings with { StartWithWindows = starts } : loaded.Settings;
            if (loaded.Warning is not null)
                trayIcon.ShowBalloonTip(5000, "PrivateType", loaded.Warning, Forms.ToolTipIcon.Warning);
            var microphones = MicrophoneCatalog.Enumerate();
            settings = settings with { MicrophoneId = MicrophoneCatalog.MigrateLegacyId(settings.MicrophoneId, microphones) };
            if (!microphones.Any(microphone => microphone.Id == settings.MicrophoneId))
                trayIcon.ShowBalloonTip(5000, "PrivateType", "The saved microphone is unavailable; the system default will be used until you choose another microphone.", Forms.ToolTipIcon.Warning);

            if (modelProvisioner.IsAvailable())
                await ConfigureReadyAsync(modelProvisioner.ModelPath);
            else
                ShowModelSetup();
        }
        catch (Exception exception)
        {
            ShowStartupFailure(exception.Message);
        }
    }

    // One copy runs at a time. Another running copy, or a different copy that Windows starts, means asking which to use;
    // using this one closes the others and then takes Windows startup. False means this copy closes instead.
    // startWithWindows is whether any copy starts with Windows, or null when that couldn't be read.
    private bool SettleCopies(out bool? startWithWindows)
    {
        var currentExecutablePath = ExecutablePath();
        var currentVersion = WindowsStartupRegistration.VersionOf(currentExecutablePath);
        var (startup, registeredVersion) = ReadStartupOwnership(currentExecutablePath, out startWithWindows);
        var others = RunningCopies.FindStartedEarlier();
        switch (CopyStartPolicy.Decide(currentExecutablePath, others.Select(copy => copy.ExecutablePath).ToArray(), startup))
        {
            case CopyStartDecision.AlreadyRunning:
                RecordDiagnostic("copy.already.running");
                Wpf.MessageBox.Show(AlreadyRunningMessage, "PrivateType", Wpf.MessageBoxButton.OK, Wpf.MessageBoxImage.Information);
                return false;

            case CopyStartDecision.Ask:
                // The copy the choice names: one that can only be ended, if any, so its warning names the right copy.
                var running = others.FirstOrDefault(copy => !CopyQuitSignal.IsListening(copy.ProcessId)) ?? others.FirstOrDefault();
                var claimsStartup = startup is StartupOwnershipDecision.ClaimCurrent or StartupOwnershipDecision.ConfirmCurrent;
                var quitsCleanly = others.All(copy => CopyQuitSignal.IsListening(copy.ProcessId));
                if (new ChooseVersionWindow(running, registeredVersion, claimsStartup, currentVersion, quitsCleanly).ShowDialog() != true)
                {
                    RecordDiagnostic("copy.kept.other");
                    // The other copy may have quit while the choice was open; then this one runs.
                    return !others.Any(RunningCopies.IsRunning);
                }

                foreach (var other in others)
                    RunningCopies.Close(other);
                RecordDiagnostic("copy.used.this", details: [("closed", others.Count)]);
                if (claimsStartup)
                    ClaimStartup(currentExecutablePath);
                return true;

            default:
                if (startup == StartupOwnershipDecision.ClaimCurrent)
                    ClaimStartup(currentExecutablePath);
                return true;
        }
    }

    internal const string AlreadyRunningMessage = "PrivateType is already running. Its icon is in the notification area.";

    // Reading the Windows startup entries can fail; this copy then starts without changing them.
    private (StartupOwnershipDecision Decision, Version? RegisteredVersion) ReadStartupOwnership(string currentExecutablePath, out bool? startWithWindows)
    {
        startWithWindows = null;
        try
        {
            var registration = windowsStartup.Capture();
            startWithWindows = registration.HasPrivateTypeRegistration || registration.HasLegacyRegistration;
            if (StartupOwnershipPolicy.RemovesLegacy(registration.HasPrivateTypeRegistration, registration.HasLegacyRegistration, PortablePaths.IsReleaseCopy))
            {
                windowsStartup.RemoveLegacy();
                registration = registration with { LegacyCommand = null };
            }

            var registeredTarget = windowsStartup.ReadTarget(registration);
            var decision = StartupOwnershipPolicy.Decide(
                registration.HasPrivateTypeRegistration,
                registration.HasLegacyRegistration,
                registeredTarget.ExecutablePath,
                PortablePaths.IsReleaseCopy,
                currentExecutablePath);
            return (decision, registeredTarget.Version);
        }
        catch (Exception exception)
        {
            ReportStartupFailure(exception);
            return (StartupOwnershipDecision.KeepRegistered, null);
        }
    }

    private void ClaimStartup(string currentExecutablePath)
    {
        try
        {
            windowsStartup.Claim(currentExecutablePath);
            RecordDiagnostic("startup.claimed");
        }
        catch (Exception exception)
        {
            ReportStartupFailure(exception);
        }
    }

    private void ReportStartupFailure(Exception exception)
    {
        RecordDiagnostic("startup.failed", exception);
        trayIcon.ShowBalloonTip(5000, "PrivateType", $"Windows startup setting could not be updated: {exception.Message}", Forms.ToolTipIcon.Warning);
    }

    // Asked once, when there are no settings yet: either choice creates the settings file, so the next
    // start (of this or any other copy sharing it) does not ask again.
    private void OfferEarlierSettings(PortableSettingsStore store)
    {
        try
        {
            var startup = RegisteredStartupDirectory() is { } directory ? new[] { directory } : [];
            if (EarlierCopyFinder.FindMostRecent(AppContext.BaseDirectory, startup) is not { } copy)
                return;
            if (new ImportSettingsPromptWindow(copy).ShowDialog() != true)
            {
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

    // Copies up to 1.3 kept settings in their own folder; the one registered to start with Windows is findable.
    private string? RegisteredStartupDirectory()
    {
        try
        {
            return Path.GetDirectoryName(windowsStartup.ReadTarget(windowsStartup.Capture()).ExecutablePath);
        }
        catch (Exception exception)
        {
            RecordDiagnostic("copies.startup.unreadable", exception);
            return null;
        }
    }

    private void ShowModelSetup()
    {
        statusItem.Text = "Model setup required";
        var window = new ModelSetupWindow(modelStorage.Mode);
        window.DownloadRequested += () => _ = ProvisionModelAsync(window);
        window.CancelRequested += () => Wpf.Application.Current.Shutdown();
        window.Show();
    }

    private async Task ProvisionModelAsync(ModelSetupWindow window)
    {
        if (settingsStore is null || provisioningCancellation is not null)
            return;

        provisioningCancellation = new CancellationTokenSource();
        try
        {
            var progress = new Progress<long>(downloaded => window.ShowProgress(downloaded, SpeechModelCatalog.Parakeet.Manifest.ExpectedBytes));
            var modelPath = await modelProvisioner.EnsureAvailableAsync(progress, provisioningCancellation.Token);
            window.CloseAfterSuccess();
            await StartEngineAfterProvisioningAsync(modelPath);
        }
        catch (OperationCanceledException)
        {
            statusItem.Text = "Model setup cancelled";
        }
        catch (Exception exception)
        {
            window.ShowFailure(exception, Path.GetPathRoot(modelStorage.Directory));
            statusItem.Text = "Model setup failed";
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

    private const int StandbyLoadAttempts = 3;
    private static readonly TimeSpan StandbyLoadRetryDelay = TimeSpan.FromSeconds(30);

    // Loads the model before the first shortcut needs it. Right after sign-in other apps compete for
    // the disk and processor, so the engine can miss its start deadline; PrivateType keeps running and
    // tries again, and a shortcut held meanwhile loads the model itself.
    private async Task LoadModelInStandbyAsync()
    {
        // It would be unloaded again at once; the first shortcut loads it instead.
        if (UnloadsAfterEachDictation)
        {
            statusItem.Text = LoadsWithEachDictationStatus;
            trayIcon.Text = $"PrivateType — {statusItem.Text}";
            return;
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await EnsureEngineLoadedAsync();
                // A dictation that shared this load owns the bubble now, also while it finalizes.
                if (!shortcutHeld && loadingWhileListening is null)
                    ShowReadyPanel();
                ScheduleModelUnload();
                return;
            }
            catch (Exception exception)
            {
                // Shutdown stops the engine mid-load; that is not a failure to report.
                if (disposed)
                    return;
                RecordDiagnostic("model.load.failed", exception, [("attempt", attempt)]);
                statusItem.Text = "Model could not load";
                trayIcon.Text = $"PrivateType — {statusItem.Text}";
                if (attempt == StandbyLoadAttempts)
                {
                    trayIcon.ShowBalloonTip(5000, "PrivateType", $"The local model could not load: {exception.Message} The next shortcut tries again.", Forms.ToolTipIcon.Error);
                    return;
                }
            }

            await Task.Delay(StandbyLoadRetryDelay);
            // Settings may have switched to unloading after each dictation during the wait.
            if (disposed || shortcutHeld || engineLoads.IsLoaded || UnloadsAfterEachDictation)
                return;
        }
    }

    // The live preview re-transcribes the latest speech this often while the shortcut is held.
    internal static readonly TimeSpan PreviewInterval = TimeSpan.FromSeconds(1);

    // The whole hold is transcribed after release, and the engine may still be finishing the last
    // preview when the final pass is queued, so long dictations get time for both.
    internal static readonly TimeSpan FinalizationTimeout = TimeSpan.FromSeconds(120);

    private const string ReadyStatus = "Dictation ready";

    private async Task ConfigureReadyAsync(string modelPath)
    {
        this.modelPath = modelPath;
        hotkey.ToggleMode = settings.ShortcutMode == DictationShortcutModes.Toggle;
        ApplyHistorySettings();
        hotkey.Start(HotkeyCatalog.Dictation(settings.DictationKey));
        settingsItem.Enabled = true;
        vocabularyItem.Enabled = true;
        statusItem.Text = $"{ReadyStatus} — loading local model";
        trayIcon.Text = $"PrivateType — {statusItem.Text}";
        ShowReadyPanel();
        RecordDiagnostic("model.standby");
        await LoadModelInStandbyAsync();
    }

    private void ShowSettings(bool openVocabulary = false)
    {
        if (settingsStore is null || modelPath is null)
            return;

        // The tray menu stays clickable while a modal window is open. A second window would
        // interleave hotkey suspend/resume and leave the first dialog disabling the bubble,
        // so reuse the open window instead.
        if (openSettingsWindow is not null)
        {
            if (openVocabulary)
                openSettingsWindow.ShowVocabularyPage();
            BringToForeground(openSettingsWindow);
            return;
        }
        if (openTeachWindow is not null)
        {
            BringToForeground(openTeachWindow);
            return;
        }

        openHistoryWindow?.Close();
        hotkey.Suspend();
        var (window, result) = ShowSettingsWindow(settings, openVocabulary, notice: null);
        // Importing another copy reopens Settings showing its values; nothing changes until Save.
        while (window.ImportedSettings is { } imported)
        {
            RecordDiagnostic("settings.import.reviewed");
            (window, result) = ShowSettingsWindow(PrepareImportReview(imported), openVocabulary: false, ImportNotice(window.ImportedFrom!, window.ImportWarning));
        }

        if (result != true || window.SavedSettings is null)
        {
            RestoreHotkey();
            return;
        }

        var newSettings = window.SavedSettings;
        if (!hotkey.Resume(HotkeyCatalog.Dictation(newSettings.DictationKey)))
        {
            trayIcon.ShowBalloonTip(
                5000,
                "PrivateType",
                "The chosen shortcut is in use by another program. The previous shortcut remains active.",
                Forms.ToolTipIcon.Warning);
            RestoreHotkey();
            return;
        }

        var startupUpdate = StartupPreferencePolicy.DecideUpdate(settings.StartWithWindows, newSettings.StartWithWindows);
        try
        {
            StartupPreferenceTransaction.Apply(
                startupUpdate,
                windowsStartup,
                ExecutablePath(),
                () =>
                {
                    if (newSettings.ReadySound == "custom" &&
                        (newSettings.CustomReadySoundPath != settings.CustomReadySoundPath || settings.ReadySound != "custom"))
                    {
                        newSettings = newSettings with
                        {
                            CustomReadySoundPath = ReadySoundStorage.Import(newSettings.CustomReadySoundPath!, PortablePaths.SettingsDirectory)
                        };
                    }
                    settingsStore.Save(newSettings);
                });
            settings = newSettings;
            hotkey.ToggleMode = settings.ShortcutMode == DictationShortcutModes.Toggle;
            ApplyHistorySettings();
            statusItem.Text = ReadyStatus;
            trayIcon.Text = $"PrivateType — {statusItem.Text}";
            ShowReadyPanel();
            ScheduleModelUnload();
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
        var window = new SettingsWindow(shown, MicrophoneCatalog.Enumerate(), adapters, deviceStatus, openVocabulary, notice, canChangeStartup: PortablePaths.IsReleaseCopy);
        window.Loaded += (_, _) => BringToForeground(window);
        window.DiagnosticsRequested += () => ShowDiagnostics(window);
        window.LicensesRequested += () => new OpenSourceLicensesWindow { Owner = window }.ShowDialog();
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
        if (!hotkey.Resume(HotkeyCatalog.Dictation(settings.DictationKey)))
            ShowStartupFailure("The dictation shortcut could not be registered again after closing Settings.");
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
            bubble.ShowCopyResult(copied: true);
        }
        catch (Exception exception)
        {
            RecordDiagnostic("held.copy.failed", exception);
            bubble.ShowCopyResult(copied: false);
        }
    }

    internal const string CopyHeldTrayText = "Copy the dictation that wasn't inserted";

    private static string ExecutablePath() =>
        Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? throw new InvalidOperationException("The current executable path is unavailable.");

    private void SavePanelPosition(string displayDeviceName, double leftFraction, double topFraction)
    {
        if (settingsStore is null)
            return;

        settings = settings with
        {
            PanelDisplayDeviceName = displayDeviceName,
            PanelLeftFraction = leftFraction,
            PanelTopFraction = topFraction
        };
        try
        {
            settingsStore.Save(settings);
        }
        catch (Exception exception)
        {
            trayIcon.ShowBalloonTip(5000, "PrivateType", $"Panel position was not saved: {exception.Message}", Forms.ToolTipIcon.Warning);
        }
    }

    private void ShowStartupFailure(string message)
    {
        statusItem.Text = "Setup error";
        Wpf.MessageBox.Show(
            message,
            "PrivateType setup error",
            Wpf.MessageBoxButton.OK,
            Wpf.MessageBoxImage.Error);
        Wpf.Application.Current.Shutdown();
    }

    // Opens on demand only. The sentence is discarded when the dialog closes, however it closes.
    private void ShowTeach()
    {
        if (openSettingsWindow is not null || openTeachWindow is not null || lastDictation.Current is not { } dictation)
            return;

        openHistoryWindow?.Close();
        hotkey.Suspend();
        var window = new TeachWindow(dictation, SaveTaughtPhrases);
        window.Loaded += (_, _) => BringToForeground(window);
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
            ShowSettings(openVocabulary: true);
    }

    // Adds the phrases and the wordings they replace in one save, or none of them. In-memory
    // settings change only after the file is saved.
    private string? SaveTaughtPhrases(TaughtTerms taught)
    {
        if (settingsStore is null)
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
            settingsStore.Save(candidate);
        }
        catch (Exception exception)
        {
            RecordDiagnostic("vocabulary.teach.save.failed", exception);
            return "The phrases could not be saved. Check that the PrivateType folder is writable, then try again.";
        }

        settings = candidate;
        RecordDiagnostic("vocabulary.taught");
        return null;
    }

    private DictationSession CreateSession()
    {
        var sequence = Interlocked.Read(ref dictationSequence);
        var session = new DictationSession(
            new DefaultMicrophoneCapture(settings.MicrophoneId),
            // The final pass queues behind a preview the engine is still running.
            new OfflineRecognizer(TranscribeWhenLoaded(loadingWhileListening), PreviewInterval,
                (eventName, details) => RecordDiagnostic(eventName, details: details)),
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
        session.PresentationChanged += Present;
        // Building and starting the cue takes tens of milliseconds; the final pass must not wait for it.
        session.FinalizingStarted += recorded =>
        {
            var releasedGeneration = Interlocked.Read(ref heldGeneration);
            _ = Task.Run(() => PlayReleaseCue(recorded, releasedGeneration));
        };
        session.FinalizingCompleted += LearnTranscriptionTime;
        session.AudioMeterChanged += PresentAudioMeter;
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

    // What the bubble says after a recent dictation was handed back: its title names what happened.
    internal const string CopiedTitle = "Copied";
    internal const string CopiedText = "Press Ctrl+V to paste it.";
    internal const string PasteFailedTitle = "Couldn't paste";
    internal const string PasteFailedText = "The dictation could not be pasted or copied.";

    // A failed dictation names what failed in the bubble's title and says what to try next in words.
    // Every session failure is reported as the microphone's, with the step that fixes the microphone.
    internal const string DictationStoppedTitle = "Microphone unavailable";
    internal const string ModelLoadFailedTitle = "Model didn't load";
    // The session's own reason stays in Diagnostics; the bubble gives the one fix and the key to Windows' microphone page.
    internal const string DictationStoppedText = SystemLinks.MicrophoneFix;
    internal const string ModelLoadFailedText = "Try again. If it keeps failing, Diagnostics shows why.";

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
        if (disposed || settingsStore is null || openSettingsWindow is not null || openTeachWindow is not null)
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
        RecordDiagnostic("history.opened", details: [("source", source), ("foreground", window.TakeForeground())]);
    }

    // Pastes into the window that was active when the list opened. When that window cannot take
    // input (it closed, it is elevated, or the list was opened from the bubble menu), the text is
    // copied instead so the user can paste it with Ctrl+V.
    private async Task PasteFromHistoryAsync(string text, Win32ForegroundTarget foreground, DictationTarget target)
    {
        try
        {
            await WaitForModifierReleaseAsync(settings.HistoryShortcut.VirtualKey);
            if (await RestoreForegroundAsync(foreground, target))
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
            ShowTransientNotice(CopiedTitle, CopiedText);
        }
        catch (Exception exception)
        {
            RecordDiagnostic("history.paste.failed", exception);
            ShowTransientNotice(PasteFailedTitle, PasteFailedText);
        }
    }

    // Modifiers or the key still held from the history shortcut would turn the synthetic Ctrl+V into
    // another shortcut, so wait (briefly) until they are up.
    private static async Task WaitForModifierReleaseAsync(int historyKey)
    {
        int[] keys = [0x5B, 0x5C, 0x10, 0x11, 0x12, historyKey];
        for (var attempt = 0; attempt < 40 && keys.Any(key => (GetAsyncKeyState(key) & 0x8000) != 0); attempt++)
            await Task.Delay(25);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    private static async Task<bool> RestoreForegroundAsync(Win32ForegroundTarget foreground, DictationTarget target)
    {
        if (!Win32ForegroundTarget.TryGetHandle(target, out var handle) || !NativeMethods.IsWindow(handle) || IsOwnWindow(handle))
            return false;

        NativeMethods.SetForegroundWindow(handle);
        // The target restores focus to its own text field asynchronously after activation.
        for (var attempt = 0; attempt < 20 && NativeMethods.GetForegroundWindow() != handle; attempt++)
            await Task.Delay(25);
        await Task.Delay(60);
        return foreground.GetEligibility(target) == TargetEligibility.Eligible;
    }

    private static bool IsOwnWindow(nint handle) =>
        NativeMethods.GetWindowThreadProcessId(handle, out var processId) != 0 && processId == Environment.ProcessId;

    private void ShowTransientNotice(string title, string message)
    {
        // Never cover a dictation that started meanwhile.
        if (shortcutHeld)
            return;

        var version = ++presentationVersion;
        bubble.ShowNotice(succeeded: title == CopiedTitle, title, message);
        cancellationVisibleUntil = DateTimeOffset.UtcNow + CancellationHoldTime;
        _ = ReturnToReadyWhenCurrentAsync(version, CancellationHoldTime);
    }

    private async Task BeginDictationAsync()
    {
        // Discard the previous sentence before anything else happens for the new dictation.
        pressedAt = Stopwatch.GetTimestamp();
        lastDictation.Clear();
        Interlocked.Increment(ref dictationSequence);
        lock (releaseCueGate)
            shortcutHeld = true;
        var generation = ++heldGeneration;
        modelIdleTimer.Stop();
        // In toggle mode the key is up while dictating, so only hold mode needs the watchdog.
        if (!hotkey.ToggleMode)
            heldKeyWatchdog.Start();
        bubble.MoveToDictationScreen();
        loadingWhileListening = null;
        if (CanListenWhileLoading)
        {
            await ListenWhileLoadingAsync(generation);
            return;
        }

        PlayCue(cues.KeepOutputAwake);
        if (!engineLoads.IsLoaded)
        {
            // A pending return to rest from the previous dictation must not cover this load.
            presentationVersion++;
            bubble.ShowModelLoading(hotkey.ToggleMode);
            PlayCue(() => cues.Announce(SpokenCue.LoadingModel, settings));
        }
        try
        {
            await EnsureEngineLoadedAsync();
            if (!shortcutHeld || generation != heldGeneration)
            {
                if (!shortcutHeld)
                    ShowReadyPanel();
                ScheduleModelUnload();
                return;
            }

            // The microphone must not record the end of "Loading model".
            PlayCue(cues.Stop);
            await sessions.HoldAsync();
            // The ping means the microphone is listening, whether or not the model had to load.
            if (shortcutHeld && generation == heldGeneration && sessions.IsRecording)
                PlayReadyCue(modelLoading: false);
        }
        catch (Exception exception)
        {
            ReportModelLoadFailure(exception);
            bubble.ShowError(ModelLoadFailedTitle, ModelLoadFailedText, BubbleAction.Diagnostics);
        }
    }

    // The engine only needs the model to transcribe, and the recording is held in memory until then, so
    // the microphone opens while the model loads. An engine still loaded for another device must first
    // wait for every dictation, this one included, so it takes the loading path.
    private bool CanListenWhileLoading => !engineLoads.IsLoaded && !runtime.IsReady;

    private async Task ListenWhileLoadingAsync(long generation)
    {
        // One load, not EnsureEngineLoadedAsync's retries: a retry after a device change waits for every
        // dictation to finish, and this dictation's final pass waits for this load.
        var load = engineLoads.EnsureLoadedAsync();
        // The session created for this hold waits for this load before each transcription.
        loadingWhileListening = load;
        PlayCue(cues.KeepOutputAwake);
        // The microphone must not record the end of an earlier cue.
        PlayCue(cues.Stop);
        try
        {
            await sessions.HoldAsync();
            if (shortcutHeld && generation == heldGeneration && sessions.IsRecording)
                PlayReadyCue(modelLoading: true);
        }
        catch (Exception exception)
        {
            // The load goes on and is unloaded below like any other; only the microphone failed.
            RecordDiagnostic("dictation.start.failed", exception);
            ShowFailure(DictationStoppedTitle, DictationStoppedText, BubbleAction.MicrophoneSettings);
        }

        try
        {
            await load;
        }
        catch (Exception exception)
        {
            ReportModelLoadFailure(exception);
            // Shown here too, because a hold released before its recording started has no session to fail.
            ShowFailure(ModelLoadFailedTitle, ModelLoadFailedText, BubbleAction.Diagnostics);
            // Nothing can transcribe the recording: end it now; its failure shows the same card.
            if (generation == heldGeneration)
                _ = sessions.ReleaseAsync();
            return;
        }

        // A release during the load left no loaded model to unload yet.
        if (!shortcutHeld || generation != heldGeneration)
            ScheduleModelUnload();
    }

    // Stays as long as a session's own failure does, then returns to rest unless something newer is shown.
    private void ShowFailure(string title, string text, BubbleAction action)
    {
        var version = ++presentationVersion;
        bubble.ShowError(title, text, action);
        cancellationVisibleUntil = DateTimeOffset.UtcNow + CancellationHoldTime;
        _ = ReturnToReadyWhenCurrentAsync(version, CancellationHoldTime);
    }

    private void ReportModelLoadFailure(Exception exception)
    {
        RecordDiagnostic("model.load.failed", exception);
        statusItem.Text = "Model could not load";
        trayIcon.ShowBalloonTip(5000, "PrivateType", $"The local model could not load: {exception.Message}", Forms.ToolTipIcon.Error);
    }

    // The ping means the microphone is listening. The diagnostics keep how long that took from the press.
    private void PlayReadyCue(bool modelLoading)
    {
        PlayCue(() => cues.PlayReady(settings));
        RecordDiagnostic("app.listening", details: [("afterPressSeconds", SecondsSincePress()), ("modelLoading", modelLoading)]);
    }

    private double SecondsSincePress() => Math.Round(Stopwatch.GetElapsedTime(Interlocked.Read(ref pressedAt)).TotalSeconds, 2);

    // Lets a transcription started before the model was ready wait for it.
    private Func<float[], CancellationToken, Task<string>> TranscribeWhenLoaded(Task? load) => async (samples, cancellationToken) =>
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

    private async Task EnsureEngineLoadedAsync()
    {
        if (modelPath is null)
            throw new InvalidOperationException("The local speech model is not available.");

        // A load already pending may be for the previous device; after a device change, load again.
        for (var attempt = 0; attempt < 3 && !engineLoads.IsLoaded; attempt++)
            await engineLoads.EnsureLoadedAsync();
        if (!engineLoads.IsLoaded)
            throw new InvalidOperationException("The model's device changed while it was loading.");
    }

    private static readonly TimeSpan LoadDeadline = TimeSpan.FromSeconds(25);

    private async Task LoadEngineAsync()
    {
        // Reloading the engine for another device must not cut off a dictation that is still recording
        // or finalizing; it keeps the old engine until it is done.
        if (runtime.IsReady)
            await sessions.WhenIdleAsync();
        var path = modelPath ?? throw new InvalidOperationException("The local speech model is not available.");
        RecordDiagnostic("model.loading");
        statusItem.Text = "Loading local model";
        await runtime.StartAsync(path, settings.ModelDevice, LoadDeadline);
        statusItem.Text = ReadyStatus;
        trayIcon.Text = $"PrivateType — {statusItem.Text}";
        RecordDiagnostic("model.loaded");
    }

    private async Task EndDictationAsync()
    {
        shortcutHeld = false;
        var generation = ++heldGeneration;
        heldKeyWatchdog.Stop();
        await sessions.ReleaseAsync();
        // Only the loading card needs taking down here; a hold that listened while loading shows its own result.
        if (!engineLoads.IsLoaded && loadingWhileListening is null)
            ShowReadyPanel();
        ScheduleModelUnload();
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

    private bool UnloadsAfterEachDictation => settings.ModelIdleTimeoutMinutes == ModelIdleTimeouts.EachDictation;
    private const string LoadsWithEachDictationStatus = "Dictation ready — model loads with each dictation";

    private void ScheduleModelUnload()
    {
        modelIdleTimer.Stop();
        if (shortcutHeld)
            return;

        if (UnloadsAfterEachDictation)
        {
            // A device change makes IsLoaded false while the old engine is still resident.
            if (runtime.IsReady)
                _ = UnloadAfterDictationsFinishAsync();
            return;
        }

        if (!engineLoads.IsLoaded)
            return;

        modelIdleTimer.Interval = TimeSpan.FromMinutes(settings.ModelIdleTimeoutMinutes);
        modelIdleTimer.Start();
        RecordDiagnostic("model.unload.scheduled", details: [("minutes", settings.ModelIdleTimeoutMinutes)]);
    }

    // Waits for every queued dictation to finish, so the unload never cuts a transcription off. The bubble may
    // still show a result, a notice, or a load that ended without a dictation; it returns to rest when that is done.
    private async Task UnloadAfterDictationsFinishAsync()
    {
        await sessions.WhenIdleAsync();
        // Checked again here on the UI thread, where holds start: a dictation pressed and released after
        // the wait ended is still finalizing, and its own release schedules the unload again.
        if (disposed || shortcutHeld || !UnloadsAfterEachDictation || !sessions.IsIdle)
            return;

        UnloadModel();
        _ = ReturnToReadyWhenCurrentAsync(presentationVersion, RestDelay());
    }

    private void UnloadModelWhenIdle(object? sender, EventArgs e)
    {
        modelIdleTimer.Stop();
        if (shortcutHeld)
            return;

        UnloadModel();
        ShowReadyPanel();
    }

    private void UnloadModel()
    {
        runtime.Stop();
        statusItem.Text = UnloadsAfterEachDictation ? LoadsWithEachDictationStatus : "Dictation ready — model unloaded";
        trayIcon.Text = $"PrivateType — {statusItem.Text}";
        RecordDiagnostic("model.unloaded");
    }

    private void Present(DictationPresentation presentation)
    {
        if (!pendingPresentations.Enqueue(presentation))
            return;

        _ = Wpf.Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(RenderLatestPresentation));
    }

    private void RenderLatestPresentation()
    {
        if (pendingPresentations.TryTake(out var presentation))
            RenderPresentation(presentation!);
    }

    private void RenderPresentation(DictationPresentation presentation)
    {
        var version = ++presentationVersion;
        var bubblePresentation = BubblePresentationMapper.Map(presentation);
        switch (bubblePresentation.Kind)
        {
            case BubblePresentationKind.Recording:
                cancellationVisibleUntil = default;
                bubble.ShowRecording();
                bubble.ShowTranscript(bubblePresentation.Text);
                break;
            case BubblePresentationKind.Finalizing:
                bubble.ShowFinalizing();
                break;
            case BubblePresentationKind.Cancellation:
                trayIcon.Icon = trayIcons.Ready;
                if (bubblePresentation.NotInserted is { } cause)
                    bubble.ShowNotInserted(cause, bubblePresentation.HeldText, savedToHistory: history.IsEnabled);
                else
                    bubble.ShowNotice(succeeded: false, DictationBubble.NotInsertedTitle, bubblePresentation.Text);
                cancellationVisibleUntil = DateTimeOffset.UtcNow + CancellationHoldTime;
                break;
            case BubblePresentationKind.Error:
                trayIcon.Icon = trayIcons.Ready;
                // A failure stays as long as "Not inserted" does: three lines can't be read in two seconds.
                // A load that failed or timed out leaves nothing to transcribe with.
                if (loadingWhileListening is { IsCompleted: true, IsCompletedSuccessfully: false })
                    bubble.ShowError(ModelLoadFailedTitle, ModelLoadFailedText, BubbleAction.Diagnostics);
                else
                    bubble.ShowError(DictationStoppedTitle, DictationStoppedText, BubbleAction.MicrophoneSettings);
                cancellationVisibleUntil = DateTimeOffset.UtcNow + CancellationHoldTime;
                _ = ReturnToReadyWhenCurrentAsync(version, CancellationHoldTime);
                break;
            case BubblePresentationKind.Hide:
                // A "Text not inserted" message stays readable even though Ready follows it at once.
                _ = ReturnToReadyWhenCurrentAsync(version, RestDelay());
                break;
        }
    }

    private TimeSpan RestDelay()
    {
        var cancellationRemaining = cancellationVisibleUntil - DateTimeOffset.UtcNow;
        return cancellationRemaining > HideDelay ? cancellationRemaining : HideDelay;
    }

    private static readonly TimeSpan HideDelay = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan CancellationHoldTime = TimeSpan.FromSeconds(5);

    // A notice stays up while the pointer rests on it, and closes a full hold after the pointer leaves.
    private async Task ReturnToReadyWhenCurrentAsync(int version, TimeSpan delay)
    {
        var closeAt = DateTimeOffset.UtcNow + delay;
        while (true)
        {
            var remaining = closeAt - DateTimeOffset.UtcNow;
            await Task.Delay(remaining < NoticeHoverPoll && remaining > TimeSpan.Zero ? remaining : NoticeHoverPoll);
            if (version != presentationVersion)
                return;
            if (bubble.IsNoticeUnderPointer())
                closeAt = DateTimeOffset.UtcNow + CancellationHoldTime;
            else if (DateTimeOffset.UtcNow >= closeAt)
                break;
        }

        ShowReadyPanel();
    }

    private static readonly TimeSpan NoticeHoverPoll = TimeSpan.FromMilliseconds(250);

    private void ShowReadyPanel()
    {
        trayIcon.Icon = trayIcons.Ready;
        bubble.ShowReady(settings, engineLoads.IsLoaded);
    }

    private void PresentAudioMeter(AudioMeter meter)
    {
        if (!pendingAudioMeters.Enqueue(meter))
            return;

        _ = Wpf.Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(RenderLatestAudioMeter));
    }

    private void RenderLatestAudioMeter()
    {
        if (pendingAudioMeters.TryTake(out var meter))
            bubble.ShowAudioMeter(meter!);
    }

    private void RecordDiagnostic(string eventName, Exception? error = null, (string Name, object? Value)[]? details = null)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in details ?? [])
            values[name] = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

        diagnostics.Record(new DictationDiagnostic("application", DateTimeOffset.UtcNow, eventName, values, error));
    }
}
