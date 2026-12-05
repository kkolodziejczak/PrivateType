using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PrivateType.App.Bubble;
using PrivateType.App.Copies;
using PrivateType.App.Diagnostics;
using PrivateType.App.Interop;
using PrivateType.App.Licenses;
using PrivateType.App.Settings;
using PrivateType.App.Speech;
using PrivateType.App;
using PrivateType.Core.Dictation;
using PrivateType.Core.Model;
using PrivateType.Core.Settings;
using Forms = System.Windows.Forms;

// A capture and the layout checks show windows, give them keyboard focus and hold them under the pointer. Each run does
// that on a desktop of its own, so nothing appears on the screen and nothing a person or another run does can change it.
if (args.Length >= 3 && IsArgument(args[0], "--cache-worker"))
    RunCacheWorker(args[1], args[2], offline: args.Length >= 4 && IsArgument(args[3], "--offline"));
else if (args.Length > 0 && args[0].StartsWith("--capture", StringComparison.OrdinalIgnoreCase))
    RunCapture(args);
else
    RunChecks(args);

internal partial class Program
{
    private static bool IsArgument(string argument, string expected) =>
        string.Equals(argument, expected, StringComparison.OrdinalIgnoreCase);

    private static void RunCapture(string[] args)
    {
        if (args.Length == 2 && IsArgument(args[0], "--capture"))
        {
            // Without its last backslash, which would swallow the closing quote.
            Environment.ExitCode = HiddenDesktop.Run(Environment.ProcessPath!, $"--capture-on-this-desktop \"{Path.TrimEndingDirectorySeparator(args[1])}\"");
        }
        else if (args.Length == 2 && IsArgument(args[0], "--capture-on-this-desktop"))
        {
            RunOnStaThread(() => CaptureOnThisDesktop(args[1]));
        }
        else
        {
            throw new ArgumentException($"--capture takes one output folder, and got {args.Length - 1} arguments: a capture never falls back to the layout checks.");
        }
    }

    private static void CaptureOnThisDesktop(string outputFolder)
    {
        HiddenDesktop.RequireCurrent();
        LoadTheme();
        // As on the app's own UI thread, what a window reports or awaits comes back here, where the drawing waits for it.
        // Without it a download's progress arrived on another thread, and one capture in sixty drew "0 of 708 MiB".
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        CaptureProbe.Run(outputFolder);
    }

    // The monitor placement checks alone stay on the visible desktop, as they were: nobody has tried them on a hidden one.
    private static void RunChecks(string[] args)
    {
        if (args.Length == 1 && IsArgument(args[0], "--monitor-placement-only"))
            RunOnStaThread(() => RenderWindows(monitorPlacementOnly: true));
        else if (args.Length == 1 && IsArgument(args[0], "--checks-on-this-desktop"))
            RunOnStaThread(RunChecksOnThisDesktop);
        else
            Environment.ExitCode = HiddenDesktop.Run(Environment.ProcessPath!, "--checks-on-this-desktop");
    }

    private static void RunChecksOnThisDesktop()
    {
        HiddenDesktop.RequireCurrent();
        RenderWindows(monitorPlacementOnly: false);
    }

    private static void RunOnStaThread(Action work)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                work();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        }) { IsBackground = false };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
            throw failure;
    }

    // Load only the theme: instantiating App would start a real PrivateType (hotkeys, tray, model load).
    private static void LoadTheme()
    {
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/PrivateType;component/Styles/Theme.xaml", UriKind.Relative) });
    }

    private static void RenderWindows(bool monitorPlacementOnly)
    {
        WindowsTaskbarIdentity.Apply();
        var inputSize = MeasureInputLayout();
        LoadTheme();
        var outputDirectory = Path.Combine(Path.GetTempPath(), "live-dictation-layout-probe");
        Directory.CreateDirectory(outputDirectory);

        VerifyTargetMonitorPlacementFromOffscreenCoordinates(outputDirectory);
        if (monitorPlacementOnly)
        {
            VerifyTargetMonitorPlacement();
            BubbleDragProbe.Run();
            return;
        }

        RenderSettingsAndDialogs(outputDirectory);
        RenderBubbleStates(outputDirectory);

        BubbleStateProbe.Run();
        VerifyTargetMonitorPlacement();
        BubbleDragProbe.Run();
        VerifyRestingKeyHoldsThePointer();
        VerifyTranscriptPreviewClearsTaskbars();

        Console.WriteLine($"PASS: Win32 x64 INPUT layout is {inputSize} bytes.");
        PrintRenderedPaths(outputDirectory);
    }

    private static int MeasureInputLayout()
    {
        var inputSize = Marshal.SizeOf<NativeMethods.Input>();
        if (inputSize != 40)
            throw new InvalidOperationException($"Win32 x64 INPUT must be 40 bytes; actual size was {inputSize}.");
        return inputSize;
    }

    private static void RenderSettingsAndDialogs(string outputDirectory)
    {
        Render(ProbeSettings.Window(PortableSettings.Default), Path.Combine(outputDirectory, "settings.png"), VerifySettingsVersion);
        SettingsStartupProbe.Run(outputDirectory);
        SettingsSoundProbe.Run(outputDirectory);
        SettingsModelSectionProbe.Run(outputDirectory);
        SettingsVocabularyProbe.Run(outputDirectory);
        SettingsPackProbe.Run(outputDirectory);
        TeachProbe.Run(outputDirectory);
        HistoryProbe.Run(outputDirectory);
        ImportProbe.Run(outputDirectory);
        DocsScreenshotProbe.Run(outputDirectory);
        Render(new DiagnosticsWindow(new InMemoryDiagnostics()), Path.Combine(outputDirectory, "diagnostics-empty.png"));
        Render(new OpenSourceLicensesWindow(), Path.Combine(outputDirectory, "open-source-licenses.png"));
        Render(new ModelSetupWindow(), Path.Combine(outputDirectory, "model-consent-shared.png"), VerifyModelTermsLinkAndSharedCopy);
        Render(new ModelSetupWindow(ModelStorageMode.Portable), Path.Combine(outputDirectory, "model-consent-portable.png"), VerifyPortableCopy);
        var modelSetup = new ModelSetupWindow();
        modelSetup.ShowProgress(148L * 1024 * 1024, 240L * 1024 * 1024);
        Render(modelSetup, Path.Combine(outputDirectory, "model-setup.png"), VerifyModelProgressGeometry);
        Render(ChooseVersionSample(running: true, quitsCleanly: false), Path.Combine(outputDirectory, "choose-version-running.png"));
        Render(ChooseVersionSample(running: false, quitsCleanly: true), Path.Combine(outputDirectory, "choose-version-startup.png"));
        Render(
            new ChooseVersionWindow(new RunningCopy(1, @"C:\Apps\PrivateType\app\PrivateType.exe", DateTime.UnixEpoch, null), null, true, null, false),
            Path.Combine(outputDirectory, "choose-version-unknown.png"));
        VerifyChooseVersionChoice(useCurrent: false);
        VerifyChooseVersionChoice(useCurrent: true);
    }

    private static void RenderBubbleStates(string outputDirectory)
    {
        var panel = new DictationBubble();
        panel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
        Render(panel, Path.Combine(outputDirectory, "status-panel.png"));

        var unloadedPanel = new DictationBubble();
        unloadedPanel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: false);
        Render(unloadedPanel, Path.Combine(outputDirectory, "status-panel-model-unloaded.png"));

        var recordingPanel = new DictationBubble();
        recordingPanel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
        recordingPanel.ShowRecording();
        recordingPanel.ShowAudioMeter(new AudioMeter(0.72, Spectrum(speech: 0.95, rest: 0.24)));
        // Sample text doubles as the README screenshot; the first line must scroll out of view.
        recordingPanel.ShowTranscript("Quick update on the release before the weekend.\nThe installer is ready and the notes are written.\nI will send the download link to the team today\nand check the feedback on Monday morning.");
        Render(recordingPanel, Path.Combine(outputDirectory, "status-panel-recording.png"), window => VerifyRecordingHeader((DictationBubble)window));

        var quietRecordingPanel = new DictationBubble();
        quietRecordingPanel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
        quietRecordingPanel.ShowRecording();
        quietRecordingPanel.ShowAudioMeter(new AudioMeter(0.05, Spectrum(speech: 0.16, rest: 0.03)));
        quietRecordingPanel.ShowTranscript("Quiet speech still has a readable spectrum.");
        Render(quietRecordingPanel, Path.Combine(outputDirectory, "status-panel-recording-quiet.png"));

        var modelLoadingPanel = new DictationBubble();
        modelLoadingPanel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: false);
        modelLoadingPanel.ShowModelLoading();
        Render(modelLoadingPanel, Path.Combine(outputDirectory, "status-panel-model-loading.png"));

        RenderFinishedBubbleStates(outputDirectory);
    }

    // A 44-band spectrum with the voice in the middle bands.
    private static double[] Spectrum(double speech, double rest) =>
        Enumerable.Range(0, 44).Select(index => index is > 15 and < 28 ? speech : rest).ToArray();

    private static void RenderFinishedBubbleStates(string outputDirectory)
    {
        var finalizingPanel = new DictationBubble();
        finalizingPanel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
        finalizingPanel.ShowRecording();
        finalizingPanel.ShowFinalizing();
        Render(finalizingPanel, Path.Combine(outputDirectory, "status-panel-finalizing.png"));
        var directFinalizingPanel = new DictationBubble();
        directFinalizingPanel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
        directFinalizingPanel.ShowFinalizing();
        Render(directFinalizingPanel, Path.Combine(outputDirectory, "status-panel-finalizing-direct.png"));
        if (directFinalizingPanel.ActualWidth < 200)
            throw new InvalidOperationException($"A finalizing bubble shown straight from ready stayed {directFinalizingPanel.ActualWidth:F0} px wide.");

        var cancelledPanel = new DictationBubble();
        cancelledPanel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
        cancelledPanel.ShowNotInserted(TargetEligibility.Ineligible, "Send the installer link to the team.", savedToHistory: false);
        Render(cancelledPanel, Path.Combine(outputDirectory, "status-panel-cancelled.png"));

        var keptPanel = new DictationBubble();
        keptPanel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
        keptPanel.ShowNotInserted(TargetEligibility.Changed, "Send the installer link to the team.", savedToHistory: true);
        Render(keptPanel, Path.Combine(outputDirectory, "status-panel-kept.png"));

        var errorPanel = new DictationBubble();
        errorPanel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
        errorPanel.ShowError(FailureCard.Microphone);
        Render(errorPanel, Path.Combine(outputDirectory, "status-panel-error.png"));
    }

    private static void PrintRenderedPaths(string outputDirectory)
    {
        Console.WriteLine($"Rendered settings: {Path.Combine(outputDirectory, "settings.png")}");
        Console.WriteLine($"Rendered empty diagnostics: {Path.Combine(outputDirectory, "diagnostics-empty.png")}");
        Console.WriteLine($"Rendered open-source licenses: {Path.Combine(outputDirectory, "open-source-licenses.png")}");
        Console.WriteLine($"Rendered shared model consent: {Path.Combine(outputDirectory, "model-consent-shared.png")}");
        Console.WriteLine($"Rendered portable model consent: {Path.Combine(outputDirectory, "model-consent-portable.png")}");
        Console.WriteLine($"Rendered first-run setup: {Path.Combine(outputDirectory, "model-setup.png")}");
        Console.WriteLine($"Rendered startup version prompt: {Path.Combine(outputDirectory, "startup-version-prompt.png")}");
        Console.WriteLine($"Rendered unknown startup version prompt: {Path.Combine(outputDirectory, "startup-version-prompt-unknown.png")}");
        Console.WriteLine($"Rendered status panel: {Path.Combine(outputDirectory, "status-panel.png")}");
        Console.WriteLine($"Rendered unloaded-model status panel: {Path.Combine(outputDirectory, "status-panel-model-unloaded.png")}");
        Console.WriteLine($"Rendered recording panel: {Path.Combine(outputDirectory, "status-panel-recording.png")}");
        Console.WriteLine($"Rendered quiet recording panel: {Path.Combine(outputDirectory, "status-panel-recording-quiet.png")}");
        Console.WriteLine($"Rendered model-loading panel: {Path.Combine(outputDirectory, "status-panel-model-loading.png")}");
        Console.WriteLine($"Rendered finalizing panel: {Path.Combine(outputDirectory, "status-panel-finalizing.png")}");
        Console.WriteLine($"Rendered cancelled panel: {Path.Combine(outputDirectory, "status-panel-cancelled.png")}");
        Console.WriteLine($"Rendered error panel: {Path.Combine(outputDirectory, "status-panel-error.png")}");
    }

    private static void RunCacheWorker(string cacheDirectory, string markerPath, bool offline)
    {
        var payload = "synthetic two-process model"u8.ToArray();
        var manifest = new ModelManifest(
            "process-test",
            new Uri("https://example.test/process-model"),
            "process-model.gguf",
            payload.Length,
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(payload)));
        IModelDownloadClient downloader = offline
            ? new OfflineFailDownloader()
            : new ProcessMarkerDownloader(payload, markerPath);
        var provisioner = new ModelProvisioner(cacheDirectory, manifest, downloader);
        var modelPath = provisioner.EnsureAvailableAsync(null, CancellationToken.None).GetAwaiter().GetResult();
        if (!provisioner.IsAvailable())
            throw new InvalidOperationException($"Process worker did not produce a verified model: {modelPath}");

        Console.WriteLine($"PASS: synthetic {(offline ? "offline " : string.Empty)}cache worker reused/promoted {modelPath}");
    }

    // The version comes from the running PrivateType file's own version resource, which a release build stamps, not from
    // the app's formatter: major.minor always, then build and revision only up to the last one that isn't zero.
    private static void VerifySettingsVersion(Window window)
    {
        var file = System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(SettingsWindow).Assembly.Location);
        // Written as in release tags: major.minor.patch, plus the fourth part only when it is set.
        int[] parts = [file.FileMajorPart, file.FileMinorPart, file.FileBuildPart, file.FilePrivatePart];
        var expectedNumber = string.Join('.', parts.Take(file.FilePrivatePart > 0 ? 4 : 3));
        var header = (System.Windows.Controls.TextBlock)window.FindName("SettingsHeaderText");
        if (!header.IsVisible || !string.Equals(header.Text, expectedNumber, StringComparison.Ordinal))
            throw new InvalidOperationException($"Settings header showed '{header.Text}' (visible {header.IsVisible}); the running file is version {file.FileVersion}, so expected '{expectedNumber}'.");
        var expectedTitle = $"PrivateType {expectedNumber} settings";
        if (!string.Equals(window.Title, expectedTitle, StringComparison.Ordinal))
            throw new InvalidOperationException($"Settings window title was '{window.Title}'; expected '{expectedTitle}'.");

        Console.WriteLine($"PASS: Settings shows version {expectedNumber} of the running PrivateType file ({file.FileVersion}) and titles itself '{expectedTitle}'.");
    }

    private static void VerifyModelTermsLinkAndSharedCopy(Window window)
    {
        // Setup opens on the terms; there is no model to choose first.
        var heading = (System.Windows.Controls.TextBlock)window.FindName("HeadingText");
        if (heading.Text != ModelSetupWindow.ReviewHeading)
            throw new InvalidOperationException($"Setup opened on '{heading.Text}', not on the terms and download.");
        VerifyModelTermsLink(window);

        var storageNotice = (System.Windows.Controls.TextBlock)window.FindName("StorageNoticeText");
        if (!storageNotice.Text.Contains("shared", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Shared model setup copy does not explain shared storage.");

        Console.WriteLine("PASS: Setup opens on the terms, which use the canonical HTTPS hyperlink and receive keyboard focus.");
    }

    private static void VerifyModelTermsLink(Window window)
    {
        var link = window.FindName("ModelTermsLink") as System.Windows.Documents.Hyperlink
            ?? throw new InvalidOperationException("Model terms were not rendered as a hyperlink.");
        if (link.NavigateUri != new Uri("https://creativecommons.org/licenses/by/4.0/"))
            throw new InvalidOperationException($"Model terms hyperlink targets an unexpected URI: {link.NavigateUri}");
        if (!link.Focus() || !link.IsKeyboardFocused)
            throw new InvalidOperationException("Model terms hyperlink could not receive keyboard focus.");
    }

    // While dictating, the card names only the state, and the voice meter is a wide row of bars.
    private static void VerifyRecordingHeader(DictationBubble bubble)
    {
        var detail = ((System.Windows.Documents.Run)bubble.FindName("StateDetail")).Text;
        if (detail.Length > 0)
            throw new InvalidOperationException($"The recording header shows '{detail}' after Listening.");
        var meter = (System.Windows.Controls.StackPanel)bubble.FindName("WaveformBars");
        var bars = meter.Children.OfType<FrameworkElement>().Count(bar => bar.IsVisible && bar.ActualWidth > 0 && bar.ActualHeight > 0);
        if (!meter.IsVisible || bars != 20)
            throw new InvalidOperationException($"The voice meter draws {bars} bars (visible {meter.IsVisible}), not the 20 the design shows.");

        Console.WriteLine("PASS: The recording header says only Listening, beside a 20-bar voice meter.");
    }

    private static void VerifyPortableCopy(Window window)
    {
        var storageNotice = (System.Windows.Controls.TextBlock)window.FindName("StorageNoticeText");
        if (!storageNotice.Text.Contains("app\\models", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Portable model setup copy does not explain the app\\models opt-in.");

        Console.WriteLine("PASS: Portable model setup copy explains the explicit app\\models opt-in.");
    }

    private static void VerifyModelProgressGeometry(Window window)
    {
        var setup = (ModelSetupWindow)window;
        var progress = (System.Windows.Controls.ProgressBar)setup.FindName("ProgressBar");
        progress.ApplyTemplate();
        var track = progress.Template.FindName("PART_Track", progress) as FrameworkElement
            ?? throw new InvalidOperationException("Model progress template is missing PART_Track.");
        var indicator = progress.Template.FindName("PART_Indicator", progress) as FrameworkElement
            ?? throw new InvalidOperationException("Model progress template is missing PART_Indicator.");

        VerifyModelProgressWidth(setup, track, indicator, downloaded: 0, total: 240);
        VerifyModelProgressWidth(setup, track, indicator, downloaded: 148, total: 240);
        VerifyModelProgressWidth(setup, track, indicator, downloaded: 240, total: 240);
        setup.ShowProgress(148L * 1024 * 1024, 240L * 1024 * 1024);
        setup.UpdateLayout();

        Console.WriteLine("PASS: Model progress indicator matches 0%, partial, and complete download values.");
    }

    private static void VerifyModelProgressWidth(
        ModelSetupWindow setup,
        FrameworkElement track,
        FrameworkElement indicator,
        long downloaded,
        long total)
    {
        setup.ShowProgress(downloaded * 1024 * 1024, total * 1024 * 1024);
        setup.UpdateLayout();
        var expectedWidth = track.ActualWidth * downloaded / total;
        if (Math.Abs(indicator.ActualWidth - expectedWidth) > 1)
            throw new InvalidOperationException($"Model progress indicator width was {indicator.ActualWidth:F1} at {downloaded}/{total}; expected {expectedWidth:F1}.");
    }

    // Windows passes the pointer through every pixel a transparent window leaves fully clear. The resting key must draw
    // something everywhere inside its circle, or the pointer falls through between the ring and the microphone and the
    // key can't be grabbed there.
    private static void VerifyRestingKeyHoldsThePointer()
    {
        foreach (var modelLoaded in new[] { true, false })
        {
            var bubble = new DictationBubble();
            bubble.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded);
            bubble.UpdateLayout();
            var key = (FrameworkElement)bubble.FindName("IconTile");
            var size = (int)Math.Ceiling(key.ActualWidth);
            var drawing = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            drawing.Render(key);
            bubble.Close();

            var pixels = new byte[size * size * 4];
            drawing.CopyPixels(pixels, size * 4, 0);
            // Between the ring and the microphone, on the key's horizontal centre line, left and right.
            foreach (var x in new[] { 8, size - 9 })
            {
                var alpha = pixels[((size / 2) * size + x) * 4 + 3];
                if (alpha == 0)
                    throw new InvalidOperationException(
                        $"The resting key {(modelLoaded ? "with" : "without")} a model is fully clear at {x},{size / 2}, so the pointer falls through it there.");
            }
        }

        Console.WriteLine("PASS: The resting key holds the pointer inside its whole circle, with and without a model.");
    }

    private static void VerifyTranscriptPreviewClearsTaskbars()
    {
        var previews = new[]
        {
            "First preview line.\nSecond preview line.\nThird preview line.",
            "First preview line.\nSecond preview line.\nThird preview line.\nFourth preview line.",
            "First preview line."
        };

        foreach (var screen in Forms.Screen.AllScreens)
        {
            foreach (var preview in previews)
                VerifyTranscriptPreviewClearsTaskbar(screen, preview);
        }

        Console.WriteLine($"PASS: Growing transcript previews clear the taskbar on {Forms.Screen.AllScreens.Length} monitor(s).");
    }

    private static void VerifyTranscriptPreviewClearsTaskbar(Forms.Screen screen, string preview)
    {
        const double bottomClearance = 8;
        var panel = new DictationBubble();
        panel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
        var workArea = WorkAreaInDips(panel, screen);
        panel.Left = workArea.Left + 16;
        panel.Top = workArea.Bottom - panel.ActualHeight;
        panel.UpdateLayout();
        panel.ShowRecording();
        FlushRender(panel);
        var leftBeforePreview = panel.Left;

        panel.ShowTranscript(preview);
        panel.UpdateLayout();
        FlushRender(panel);
        var actualBottom = panel.Top + panel.ActualHeight;
        var leftAfterPreview = panel.Left;
        panel.Close();

        var maximumBottom = workArea.Bottom - bottomClearance;
        if (actualBottom > maximumBottom + 1)
            throw new InvalidOperationException($"Transcript preview ended at {actualBottom:F1} on {screen.DeviceName}; expected at or above {maximumBottom:F1}.");
        if (Math.Abs(leftAfterPreview - leftBeforePreview) > 1)
            throw new InvalidOperationException($"Transcript preview moved horizontally on {screen.DeviceName}.");
    }

    private static void FlushRender(Window window)
    {
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
    }

    // The bubble's Left and Top are DIPs while screens report device pixels.
    private static DictationBubble.DisplayWorkArea WorkAreaInDips(Window window, Forms.Screen screen)
    {
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(window);
        return DictationBubble.WorkAreaInDips(screen.WorkingArea, dpi.DpiScaleX, dpi.DpiScaleY);
    }

    private static bool IsFullyInside(Window panel, DictationBubble.DisplayWorkArea workArea) =>
        panel.Left >= workArea.Left &&
        panel.Top >= workArea.Top &&
        panel.Left + panel.ActualWidth <= workArea.Right &&
        panel.Top + panel.ActualHeight <= workArea.Bottom;

    private static ChooseVersionWindow ChooseVersionSample(bool running, bool quitsCleanly) => new(
        running ? new RunningCopy(1, @"C:\Apps\PrivateType 1.5.3\app\PrivateType.exe", DateTime.UnixEpoch, new Version(1, 5, 3)) : null,
        new Version(1, 5, 3),
        claimsStartup: true,
        new Version(1, 6, 1),
        quitsCleanly);

    private static void VerifyChooseVersionChoice(bool useCurrent)
    {
        var prompt = ChooseVersionSample(running: true, quitsCleanly: false);
        Exception? loadedFailure = null;
        var loadedTimer = new System.Windows.Threading.DispatcherTimer(
            System.Windows.Threading.DispatcherPriority.ApplicationIdle,
            prompt.Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(50)
        };
        loadedTimer.Tick += (_, _) =>
        {
            if (!prompt.IsLoaded)
                return;

            loadedTimer.Stop();
            try
            {
                ChooseVersion(prompt, useCurrent);
            }
            catch (Exception exception)
            {
                loadedFailure = exception;
                prompt.Close();
            }
        };

        loadedTimer.Start();
        var result = prompt.ShowDialog();
        if (loadedFailure is not null)
            throw new InvalidOperationException("Startup-version prompt verification failed after loading.", loadedFailure);
        if (result != useCurrent)
            throw new InvalidOperationException($"Startup-version prompt returned {result} for {useCurrent}.");

        Console.WriteLine($"PASS: Startup-version prompt returned {result} for {(useCurrent ? "Use this version" : "Keep registered version")}.");
    }

    private static void ChooseVersion(ChooseVersionWindow prompt, bool useCurrent)
    {
        prompt.Activate();
        var keepButton = (System.Windows.Controls.Button)prompt.FindName("KeepButton");
        if (!keepButton.IsKeyboardFocused)
            throw new InvalidOperationException("The safe version choice did not receive initial keyboard focus.");

        var buttonName = useCurrent ? "UseButton" : "KeepButton";
        var selectedButton = (System.Windows.Controls.Button)prompt.FindName(buttonName);
        selectedButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    }

    private static void VerifyTargetMonitorPlacement()
    {
        var targetScreen = Forms.Screen.FromPoint(Forms.Cursor.Position);
        var sourceScreen = Forms.Screen.AllScreens.FirstOrDefault(
            screen => !string.Equals(screen.DeviceName, targetScreen.DeviceName, StringComparison.OrdinalIgnoreCase));
        if (sourceScreen is null)
        {
            Console.WriteLine("SKIP: Monitor transition requires at least two monitors.");
            return;
        }

        VerifyTargetMonitorPlacementThrough(
            "ready",
            panel => { },
            sourceScreen,
            targetScreen);
        VerifyTargetMonitorPlacementThrough(
            "model loading",
            panel => panel.ShowModelLoading(),
            sourceScreen,
            targetScreen);
        VerifyTargetMonitorPlacementThrough(
            "recording",
            panel => panel.ShowRecording(),
            sourceScreen,
            targetScreen);
    }

    private static void VerifyTargetMonitorPlacementThrough(
        string state,
        Action<DictationBubble> showState,
        Forms.Screen sourceScreen,
        Forms.Screen targetScreen)
    {
        var panel = new DictationBubble();
        panel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
        var sourceWorkArea = WorkAreaInDips(panel, sourceScreen);
        panel.Left = sourceWorkArea.Left;
        panel.Top = sourceWorkArea.Top;
        panel.UpdateLayout();
        panel.MoveToScreen(targetScreen);
        showState(panel);
        panel.UpdateLayout();

        var fullyInsideTarget = IsFullyInside(panel, WorkAreaInDips(panel, targetScreen));
        panel.Close();

        if (!fullyInsideTarget)
            throw new InvalidOperationException($"Bubble entered {state} outside target monitor {targetScreen.DeviceName}.");

        Console.WriteLine($"PASS: Bubble entered {state} after moving from {sourceScreen.DeviceName} to target monitor {targetScreen.DeviceName}.");
    }

    private static void VerifyTargetMonitorPlacementFromOffscreenCoordinates(string outputDirectory)
    {
        var targetScreen = Forms.Screen.FromPoint(Forms.Cursor.Position);
        VerifyTargetMonitorRecoveryThrough(
            "unloaded ready",
            "monitor-recovery-unloaded.png",
            panel => { },
            outputDirectory,
            targetScreen);
        VerifyTargetMonitorRecoveryThrough(
            "model loading",
            "monitor-recovery-model-loading.png",
            panel => panel.ShowModelLoading(),
            outputDirectory,
            targetScreen);
        VerifyTargetMonitorRecoveryThrough(
            "recording",
            "monitor-recovery-recording.png",
            panel => panel.ShowRecording(),
            outputDirectory,
            targetScreen);
    }

    private static void VerifyTargetMonitorRecoveryThrough(
        string state,
        string imageFileName,
        Action<DictationBubble> showState,
        string outputDirectory,
        Forms.Screen targetScreen)
    {
        var panel = new DictationBubble();
        panel.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: false);
        var targetWorkArea = WorkAreaInDips(panel, targetScreen);
        panel.Left = targetWorkArea.Right + 1000;
        panel.Top = targetWorkArea.Bottom + 1000;
        panel.UpdateLayout();

        panel.MoveToScreen(targetScreen);
        panel.UpdateLayout();
        if (!IsFullyInside(panel, targetWorkArea))
        {
            panel.Close();
            throw new InvalidOperationException($"Bubble remained outside the target monitor before entering {state} after its previous monitor disappeared.");
        }

        showState(panel);
        Render(panel, Path.Combine(outputDirectory, imageFileName));

        Console.WriteLine($"PASS: Bubble recovered in {state} onto target monitor {targetScreen.DeviceName} from stale off-screen coordinates.");
    }

    private static void Render(Window window, string outputPath, Action<Window>? verify = null)
    {
        if (window is not DictationBubble)
            VerifyWindowIcon(window);

        window.ShowInTaskbar = false;
        window.Show();
        window.UpdateLayout();
        verify?.Invoke(window);
        var width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth));
        var height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(outputPath);
        encoder.Save(output);
        window.Close();
    }

    private static void VerifyWindowIcon(Window window)
    {
        if (window.Icon is null)
            throw new InvalidOperationException($"{window.GetType().Name} did not resolve the PrivateType window icon.");
    }
}

sealed class ProcessMarkerDownloader(byte[] payload, string markerPath) : IModelDownloadClient
{
    public async Task DownloadAsync(Uri source, Stream destination, IProgress<long>? progress, CancellationToken cancellationToken)
    {
        await Task.Delay(350, cancellationToken);
        await using (var marker = new FileStream(markerPath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
        await using (var writer = new StreamWriter(marker))
            await writer.WriteLineAsync("download");

        await destination.WriteAsync(payload, cancellationToken);
        progress?.Report(payload.Length);
    }
}

sealed class OfflineFailDownloader : IModelDownloadClient
{
    public Task DownloadAsync(Uri source, Stream destination, IProgress<long>? progress, CancellationToken cancellationToken)
        => Task.FromException(new InvalidOperationException("Offline cache worker attempted an unexpected download."));
}
