using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PrivateType.App.Bubble;
using PrivateType.App.Copies;
using PrivateType.App.Diagnostics;
using PrivateType.App.GettingStarted;
using PrivateType.App.History;
using PrivateType.App.Interop;
using PrivateType.App.Licenses;
using PrivateType.App.Settings;
using PrivateType.App.Speech;
using PrivateType.App.Updates;
using PrivateType.App.Vocabulary;
using PrivateType.App;
using PrivateType.Core.Dictation;
using PrivateType.Core.Model;
using PrivateType.Core.Settings;
using PrivateType.Core.Updates;
using PrivateType.Core.Vocabulary;

// Draws every window in its realistic states as <screen>/<state>-dark.png for design review, with fixed synthetic data,
// at the owner's display scale, composited on a plain desktop colour. It checks nothing; the layout probe does that.
internal static class CaptureProbe
{
    private const double Scale = 1.25;
    private const double Backdrop = 24;
    private static readonly Color Desktop = Color.FromRgb(0x5A, 0x63, 0x6E);
    private static readonly DateTimeOffset Now = new(2026, 10, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly VocabularyPack Development = new("Software development", IsEnabled: true,
        ["GitHub", "TypeScript", "pull request", "CI pipeline"]);

    private static PortableSettings Sample => PortableSettings.Default with
    {
        Vocabulary = [new("PrivateType"), new("Kubernetes"), new("PostgreSQL"), new("WireGuard")],
        VocabularyCorrections = [new("three D printing", "3D printing"), new("fusion three sixty", "Fusion 360")],
        VocabularyPacks = [Development]
    };

    public static void Run(string output)
    {
        try
        {
            Settings(output);
            Bubble(output);
            TrayMenu(output);
            ModelSetup(output);
            History(output);
            Teach(output);
            Vocabulary(output);
            Prompts(output);
            GettingStarted(output);
        }
        finally
        {
            if (Directory.Exists(Fixtures))
                Directory.Delete(Fixtures, recursive: true);
        }
    }

    // The files a drawn window reads, in a folder of this capture's own: captures run several at a time.
    private static readonly string Fixtures = Path.Combine(Path.GetTempPath(), $"privatetype-capture-fixtures-{Guid.NewGuid():N}");

    private static void Settings(string output)
    {
        Draw(NewSettings(), output, "settings", "settings-general");
        Draw(NewSettings(), output, "settings", "settings-general-end", window => Scroll(window).ScrollToBottom());
        Draw(NewSettings(), output, "settings", "settings-general-focus", window => FocusKeyboard(window, (Control)window.FindName("InsertionModeBox")));
        Draw(NewSettings(), output, "settings", "settings-general-picker-open", window =>
        {
            var picker = (ComboBox)window.FindName("InsertionModeBox");
            FocusKeyboard(window, picker);
            picker.IsDropDownOpen = true;
        });
        // General's Model section: where the model runs, the device list open, and the unload choices open.
        Draw(NewSettings(), output, "settings", "settings-general-model", window => ((FrameworkElement)window.FindName("ModelDeviceBox")).BringIntoView());
        Draw(NewSettings(), output, "settings", "settings-general-device-picker-open", window =>
        {
            var picker = (ComboBox)window.FindName("ModelDeviceBox");
            picker.BringIntoView();
            FocusKeyboard(window, picker);
            picker.IsDropDownOpen = true;
        });
        Draw(NewSettings(), output, "settings", "settings-general-unload-picker-open", window =>
        {
            var picker = (ComboBox)window.FindName("IdleTimeoutBox");
            picker.BringIntoView();
            FocusKeyboard(window, picker);
            picker.IsDropDownOpen = true;
        });
        // A pointer over a picker and over a switch row: each window is placed so that control lies under the pointer where it already is.
        Draw(NewSettings(), output, "settings", "settings-general-hover", window => Hover(window, (FrameworkElement)window.FindName("MicrophoneBox")));
        Draw(NewSettings(), output, "settings", "settings-general-hover-switch", window => Hover(window, (FrameworkElement)window.FindName("ClipboardHistoryCheckBox")));
        Draw(NewSettings(), output, "settings", "settings-general-shortcut-recording", window => FocusKeyboard(window, (Control)window.FindName("DictationKeyBox")));
        Draw(NewSettings(), output, "settings", "settings-dirty", window => ((ComboBox)window.FindName("ShortcutModeBox")).SelectedIndex = 1);
        // An edit on General, then another page: what the footer shows for a change made elsewhere.
        Draw(NewSettings(), output, "settings", "settings-dirty-cross-page", window =>
        {
            ((ComboBox)window.FindName("ShortcutModeBox")).SelectedIndex = 1;
            Flush(window);
            Page(window, "VocabularyTab");
        });
        Draw(NewSettings(), output, "settings", "settings-short", window => ((SettingsWindow)window).FitToWorkArea(600));
        Draw(NewSettings(), output, "settings", "settings-vocabulary", window => Page(window, "VocabularyTab"));
        Draw(NewSettings(), output, "settings", "settings-vocabulary-end", window =>
        {
            Page(window, "VocabularyTab");
            Flush(window);
            Scroll(window).ScrollToBottom();
        });
        Draw(NewSettings(), output, "settings", "settings-vocabulary-edit", window =>
        {
            Page(window, "VocabularyTab");
            Flush(window);
            FocusKeyboard(window, Descendants((ItemsControl)window.FindName("VocabularyList")).OfType<TextBox>().First());
        });
    }

    private static SettingsWindow NewSettings() => ProbeSettings.Window(Sample);

    private static void Page(Window window, string tab) => ((RadioButton)window.FindName(tab)).IsChecked = true;

    // Keyboard focus needs an active window; the window stays off screen.
    private static void FocusKeyboard(Window window, IInputElement element)
    {
        window.Activate();
        Flush(window);
        System.Windows.Input.Keyboard.Focus(element);
    }

    private static ScrollViewer Scroll(Window window) => (ScrollViewer)window.FindName("SettingsScrollViewer");

    // The one window drawn with the pointer over it, and where; every other window is drawn with hit testing off.
    private static Window? hovered;
    private static Point hoverPoint;

    // Marks the element's centre as the point to hover. The real pointer never moves: just before drawing, the window is put
    // under it where it already is and told the mouse moved there.
    private static void Hover(Window window, FrameworkElement element)
    {
        hovered = window;
        hoverPoint = element.TranslatePoint(new Point(element.ActualWidth / 2, element.ActualHeight / 2), window);
    }

    // Windows and WPF only take a mouse move over a window that is really under the pointer. On the capture's own desktop
    // no pointer can be read, so the position stays 0,0 and the window is put with the hovered point there.
    internal static void MoveMouseOver(Window window, Point at)
    {
        var toDevice = PresentationSource.FromVisual(window)!.CompositionTarget!.TransformToDevice;
        NativeMethods.GetCursorPos(out var cursor);
        var pointer = PresentationSource.FromVisual(window)!.CompositionTarget!.TransformFromDevice.Transform(new Point(cursor.X, cursor.Y));
        window.Topmost = true;
        window.Left = pointer.X - at.X;
        window.Top = pointer.Y - at.Y;
        Flush(window);
        var device = toDevice.Transform(at);
        var position = ((int)Math.Round(device.Y) << 16) | ((int)Math.Round(device.X) & 0xFFFF);
        SendMessage(new System.Windows.Interop.WindowInteropHelper(window).Handle, WmMouseMove, 0, position);
        System.Windows.Input.Mouse.Synchronize();
        window.UpdateLayout();
    }

    private const int WmMouseMove = 0x0200;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    private static void Bubble(string output)
    {
        Draw(Ready(loaded: true), output, "bubble", "bubble-ready");
        Draw(Ready(loaded: false), output, "bubble", "bubble-unloaded");
        var loading = Ready(loaded: false);
        loading.ShowModelLoading();
        Draw(loading, output, "bubble", "bubble-loading");
        var recording = Ready(loaded: true);
        recording.ShowRecording();
        recording.ShowAudioMeter(new AudioMeter(0.72, Enumerable.Range(0, 44).Select(index => index is > 15 and < 28 ? 0.95 : 0.24).ToArray()));
        recording.ShowTranscript(SpokenText);
        Draw(recording, output, "bubble", "bubble-recording");
        var quiet = Ready(loaded: true);
        quiet.ShowRecording();
        quiet.ShowAudioMeter(new AudioMeter(0.05, Enumerable.Range(0, 44).Select(index => index is > 15 and < 28 ? 0.16 : 0.03).ToArray()));
        Draw(quiet, output, "bubble", "bubble-recording-quiet");
        var finalizing = Ready(loaded: true);
        finalizing.ShowRecording();
        finalizing.ShowFinalizing();
        Draw(finalizing, output, "bubble", "bubble-finalizing");
        var finalizingPreview = Ready(loaded: true);
        finalizingPreview.ShowRecording();
        finalizingPreview.ShowTranscript(SpokenText);
        finalizingPreview.ShowFinalizing();
        Draw(finalizingPreview, output, "bubble", "bubble-finalizing-preview");
        // A dictation that wasn't inserted shows its own words, with Recent dictations (when the list kept it) and Copy.
        var kept = Ready(loaded: true);
        kept.ShowNotInserted(TargetEligibility.Changed, ShortDictation, savedToHistory: true);
        Draw(kept, output, "bubble", "bubble-kept");
        // A failed dictation names the part that failed.
        var error = Ready(loaded: true);
        error.ShowError(FailureCard.Microphone);
        Draw(error, output, "bubble", "bubble-error");
        var transcriptionFailed = Ready(loaded: true);
        transcriptionFailed.ShowError(FailureCard.Transcription);
        Draw(transcriptionFailed, output, "bubble", "bubble-transcription-failed");
        var insertionFailed = Ready(loaded: true);
        insertionFailed.ShowError(FailureCard.Insertion);
        Draw(insertionFailed, output, "bubble", "bubble-insertion-failed");
        var unknownFailed = Ready(loaded: true);
        unknownFailed.ShowError(FailureCard.Unknown);
        Draw(unknownFailed, output, "bubble", "bubble-unknown-failed");
        var loadFailed = Ready(loaded: false);
        loadFailed.ShowError(FailureCard.ModelLoad);
        Draw(loadFailed, output, "bubble", "bubble-load-failed");
        // A recent dictation handed back from the list and copied instead of pasted. One that is neither shows
        // bubble-insertion-failed, like a dictation.
        var copied = Ready(loaded: true);
        copied.ShowNotice(succeeded: true, DictationApplication.CopiedTitle, DictationApplication.CopiedText);
        Draw(copied, output, "bubble", "bubble-copied");
        // With Recent dictations off nothing else keeps the text: the notice says so, and only Copy is offered.
        var keptNoHistory = Ready(loaded: true);
        keptNoHistory.ShowNotInserted(TargetEligibility.Changed, ShortDictation, savedToHistory: false);
        Draw(keptNoHistory, output, "bubble", "bubble-kept-no-history");
        // The longest cause the bubble names.
        var keptIneligible = Ready(loaded: true);
        keptIneligible.ShowNotInserted(TargetEligibility.Ineligible, ShortDictation, savedToHistory: true);
        Draw(keptIneligible, output, "bubble", "bubble-kept-ineligible");
        // A three-sentence dictation held with Recent dictations off: cut at three lines, copied whole.
        var keptText = Ready(loaded: true);
        keptText.ShowNotInserted(TargetEligibility.Changed, SpokenText, savedToHistory: false);
        Draw(keptText, output, "bubble", "bubble-kept-text");
        var keptCopied = Ready(loaded: true);
        keptCopied.ShowNotInserted(TargetEligibility.Changed, SpokenText, savedToHistory: true);
        keptCopied.ShowCopyResult(copied: true);
        Draw(keptCopied, output, "bubble", "bubble-kept-copied");
        var keptCopyFailed = Ready(loaded: true);
        keptCopyFailed.ShowNotInserted(TargetEligibility.Changed, SpokenText, savedToHistory: true);
        keptCopyFailed.ShowCopyResult(copied: false);
        Draw(keptCopyFailed, output, "bubble", "bubble-kept-copy-failed");
        // The pointer resting on the notice's Copy key, which holds the notice open.
        var keptHover = Ready(loaded: true);
        keptHover.ShowNotInserted(TargetEligibility.Changed, SpokenText, savedToHistory: true);
        Draw(keptHover, output, "bubble", "bubble-kept-hover", window => Hover(window, (FrameworkElement)window.FindName("CopyAction")));
        var loadingToggle = Ready(loaded: false);
        loadingToggle.ShowModelLoading(toggleMode: true);
        Draw(loadingToggle, output, "bubble", "bubble-loading-toggle");
        // A short synthetic Polish sentence: the model hears the language itself, and the card names none.
        var polish = Ready(loaded: true);
        polish.ShowRecording();
        polish.ShowAudioMeter(new AudioMeter(0.72, Enumerable.Range(0, 44).Select(index => index is > 15 and < 28 ? 0.95 : 0.24).ToArray()));
        polish.ShowTranscript("Wyślę link do pobrania zespołowi jeszcze dziś.");
        Draw(polish, output, "bubble", "bubble-recording-polish");
        // The pointer on the resting key shows nothing more.
        Draw(Ready(loaded: true), output, "bubble", "bubble-ready-hover", window => Hover(window, (FrameworkElement)window.FindName("IconTile")));
        // Listening and transcribing over a page of text in another program: what the card covers.
        var onEditor = Ready(loaded: true);
        onEditor.ShowRecording();
        onEditor.ShowAudioMeter(new AudioMeter(0.72, Enumerable.Range(0, 44).Select(index => index is > 15 and < 28 ? 0.95 : 0.24).ToArray()));
        onEditor.ShowTranscript(SpokenText);
        Draw(onEditor, output, "bubble", "bubble-on-editor", onEditor: true);
        var finalizingOnEditor = Ready(loaded: true);
        finalizingOnEditor.ShowRecording();
        finalizingOnEditor.ShowTranscript(SpokenText);
        finalizingOnEditor.ShowFinalizing();
        Draw(finalizingOnEditor, output, "bubble", "bubble-finalizing-on-editor", onEditor: true);
        // The right-click menu on the resting key; it stays open for the drawing, which widens to hold it.
        Draw(Ready(loaded: true), output, "bubble", "bubble-menu", window =>
        {
            var menu = BubbleMenu(window)!;
            menu.StaysOpen = true;
            menu.IsOpen = true;
        });
    }

    // The tray icon's menu in the app's style, with the pointer on Settings and no dictation to teach from yet.
    private static void TrayMenu(string output)
    {
        var tray = new TrayMenu("PrivateType 2.0.0", () => { }, () => { }, () => { }, () => { }, () => { }, () => { });
        tray.ShowStatus(DictationApplication.TrayStatus("Dictation ready — model loads with each dictation"));
        tray.History.IsEnabled = tray.Vocabulary.IsEnabled = tray.Settings.IsEnabled = true;
        var host = new Window { Width = 1, Height = 1, Left = -32000, Top = -32000, WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false };
        host.Show();
        try
        {
            tray.Menu.PlacementTarget = host;
            tray.Menu.StaysOpen = true;
            tray.Menu.IsOpen = true;
            host.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            var menu = tray.Menu;
            var scene = new DrawingVisual();
            using (var context = scene.RenderOpen())
            {
                context.DrawRectangle(new SolidColorBrush(Desktop), null, new Rect(0, 0, menu.ActualWidth + 2 * Backdrop, menu.ActualHeight + 2 * Backdrop));
                context.DrawRectangle(new VisualBrush(menu) { Stretch = Stretch.None }, null, new Rect(Backdrop, Backdrop, menu.ActualWidth, menu.ActualHeight));
            }
            var bitmap = new RenderTargetBitmap(Pixels(menu.ActualWidth + 2 * Backdrop), Pixels(menu.ActualHeight + 2 * Backdrop), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
            bitmap.Render(scene);
            Save(bitmap, output, "tray", "tray-menu");
        }
        finally
        {
            tray.Menu.IsOpen = false;
            host.Close();
        }
    }

    private static ContextMenu? BubbleMenu(Window window) =>
        window is DictationBubble ? ((FrameworkElement)window.FindName("BubbleShell")).ContextMenu : null;

    // What the recognizer hands the bubble: one running text, wrapped by the bubble itself.
    private const string ShortDictation = "Send the installer link to the team and ask them to test it before Friday.";

    private const string SpokenText = "Quick update on the release before the weekend. The installer is ready and the notes are written. I will send the download link to the team today and check the feedback on Monday morning.";

    private static DictationBubble Ready(bool loaded)
    {
        var bubble = new DictationBubble();
        bubble.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: loaded);
        return bubble;
    }

    private static void ModelSetup(string output)
    {
        // Setup opens on the terms: on arrival the box is empty, then ticked, then with keyboard focus on the terms link.
        Draw(Review(ticked: false), output, "model-setup", "setup-review");
        Draw(Review(ticked: true), output, "model-setup", "setup-consent-ticked");
        Draw(Review(ticked: false), output, "model-setup", "setup-review-focus", window =>
            FocusKeyboard(window, (IInputElement)window.FindName("TermsCheckBox")));
        // A portable-local copy has the longest storage sentence: the tightest fit.
        Draw(Review(ticked: false, ModelStorageMode.Portable), output, "model-setup", "setup-consent-portable");
        // The app reports the chosen model's manifest size as the download total.
        var total = ParakeetModel.Manifest.ExpectedBytes;
        var downloadStart = new ModelSetupWindow();
        downloadStart.ShowProgress(0, total);
        Draw(downloadStart, output, "model-setup", "setup-download-start");
        var download = new ModelSetupWindow();
        download.ShowProgress(400L * 1024 * 1024, total);
        Draw(download, output, "model-setup", "setup-download");
        var verifying = new ModelSetupWindow();
        verifying.ShowProgress(total, total);
        Draw(verifying, output, "model-setup", "setup-verifying");
        var failure = new ModelSetupWindow();
        failure.ShowProgress(400L * 1024 * 1024, total);
        failure.ShowFailure("Unable to read data from the transport connection.", SetupFailure.ConnectionDropped);
        Draw(failure, output, "model-setup", "setup-failure");
        // A failure that is not a dropped connection, with a system message long enough to wrap.
        var otherFailure = new ModelSetupWindow();
        otherFailure.ShowProgress(400L * 1024 * 1024, total);
        otherFailure.ShowFailure("The downloaded file did not match the size the server reported. Expected 714080256 bytes and received 419430400 bytes.", SetupFailure.Unfinished);
        Draw(otherFailure, output, "model-setup", "setup-failure-other");
        // The whole file arrived but failed its check against the pinned size and hash.
        var checkFailed = new ModelSetupWindow();
        checkFailed.ShowProgress(total, total);
        checkFailed.ShowFailure(new InvalidDataException("Downloaded model did not match the pinned size and SHA-256 hash."));
        Draw(checkFailed, output, "model-setup", "setup-check-failed");
        var diskFull = new ModelSetupWindow();
        diskFull.ShowProgress(400L * 1024 * 1024, total);
        diskFull.ShowFailure(new IOException("There is not enough space on the disk.", unchecked((int)0x80070070)), @"C:\");
        Draw(diskFull, output, "model-setup", "setup-failure-disk-full");
    }

    // Setup as it opens, with the terms box ticked or not.
    private static ModelSetupWindow Review(bool ticked, ModelStorageMode storage = ModelStorageMode.Shared)
    {
        var review = new ModelSetupWindow(storage);
        ((CheckBox)review.FindName("TermsCheckBox")).IsChecked = ticked;
        return review;
    }

    private static void History(string output)
    {
        var clock = new FixedClock(Now.AddDays(-1));
        var history = new DictationHistory(clock);
        history.Add(new FinalizedDictation("Order more filament before the weekend print run."));
        clock.Now = Now.AddMinutes(-42);
        history.Add(new FinalizedDictation("Przypomnij mi o spotkaniu z zespołem w czwartek rano."));
        clock.Now = Now.AddMinutes(-3);
        history.Add(new FinalizedDictation("Thanks for the review. I moved the retry into the download client and kept the timeout where it was, so the settings page no longer waits on the network before it opens.") { Inserted = false });
        clock.Now = Now;
        history.Add(new FinalizedDictation("Short note."));
        Draw(new DictationHistoryWindow(history, clock, () => 100), output, "history", "history-list");
        // The not-inserted row selected from the keyboard: its actions are the row's own keys (Enter pastes, Del removes).
        Draw(new DictationHistoryWindow(history, clock, () => 100), output, "history", "history-list-focus", window =>
        {
            ((DictationHistoryWindow)window).Refresh(selectIndex: 1);
            Flush(window);
            var entries = (ListBox)window.FindName("EntriesList");
            FocusKeyboard(window, (IInputElement)entries.ItemContainerGenerator.ContainerFromIndex(1));
        });
        Draw(new DictationHistoryWindow(new DictationHistory(clock), clock, () => 100, Sample), output, "history", "history-empty");
    }

    private static void Teach(string output)
    {
        const string sentence = "The app uses model view model for the settings screen.";
        Draw(new TeachWindow(new FinalizedDictation(sentence), _ => null), output, "teach", "teach-start");
        Draw(new TeachWindow(new FinalizedDictation(sentence), _ => null), output, "teach", "teach-fix", window =>
        {
            var chips = Descendants((ItemsControl)window.FindName("WordList")).OfType<ToggleButton>().ToList();
            Toggle(chips[3]);
            Flush(window);
            Toggle(chips[5]);
            Flush(window);
            ((TextBox)window.FindName("DesiredBox")).Text = "MVVM";
        });
        Draw(new TeachWindow(new FinalizedDictation(sentence), _ => null), output, "teach", "teach-fixes-pending", window =>
        {
            var teach = (TeachWindow)window;
            AddFix(teach, 3, 5, "MVVM");
            AddFix(teach, 8, 8, "settings view");
        });
        Draw(new TeachWindow(new FinalizedDictation(sentence), _ => null), output, "teach", "teach-saved", window =>
        {
            var teach = (TeachWindow)window;
            AddFix(teach, 3, 5, "MVVM");
            Click((Button)teach.FindName("SaveButton"));
        });
        const string longSentence = "After the stand-up we agreed to move the cube nets deployment to the staging cluster, rerun the post gress migration on Thursday, and ask the wire guard maintainers whether the new handshake timeout is configurable per peer.";
        Draw(new TeachWindow(new FinalizedDictation(longSentence), _ => null), output, "teach", "teach-long", window =>
        {
            var teach = (TeachWindow)window;
            AddFix(teach, 8, 9, "Kubernetes");
            teach.ActivateWord(17);
            teach.ActivateWord(18);
            Flush(window);
            ((TextBox)teach.FindName("DesiredBox")).Text = "PostgreSQL";
        });
        // A range that runs from the end of one line of words onto the next, beside a set-aside fix longer than the words it replaces.
        Draw(new TeachWindow(new FinalizedDictation(longSentence), _ => null), output, "teach", "teach-range-wrap", window =>
        {
            var teach = (TeachWindow)window;
            AddFix(teach, 25, 26, "WireGuard VPN tunnel");
            teach.ActivateWord(17);
            teach.ActivateWord(19);
            Flush(window);
            ((TextBox)teach.FindName("DesiredBox")).Text = "PostgreSQL migration";
        });
    }

    // Selects the words first..last, types the correction and adds it as a pending fix.
    private static void AddFix(TeachWindow window, int first, int last, string correction)
    {
        window.ActivateWord(first);
        if (last != first)
            window.ActivateWord(last);
        Flush(window);
        ((TextBox)window.FindName("DesiredBox")).Text = correction;
        Flush(window);
        Click((Button)window.FindName("AddFixButton"));
        Flush(window);
    }

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Toggle(ToggleButton chip)
    {
        chip.IsChecked = chip.IsChecked != true;
        chip.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    private static void Vocabulary(string output)
    {
        var importing = new VocabularyEditor([], [Development]);
        Draw(new ImportPackWindow("software-development" + VocabularyPackCodec.Extension, ["Grafana", "Terraform", "Zigbee"], importing),
            output, "import-pack", "import-pack-preview");
        var editing = new VocabularyEditor([], [Development]);
        Draw(new PackEditorWindow(editing.PackItems.Single(), editing), output, "pack-editor", "pack-editor");
        Draw(new ExportPhrasesWindow("Software development", Development.Phrases, "Software development"), output, "export", "export-review");
        const string longPack = "Mechanical engineering and additive manufacturing for production tooling";
        string[] longPhrases = ["fused deposition modelling", "selective laser sintering", "thermoplastic polyurethane filament",
            "Fusion 360 parametric timeline", "PrusaSlicer variable layer height"];
        Draw(new ExportPhrasesWindow(longPack, longPhrases, longPack), output, "export", "export-review-long");
        // Some and none of the same five phrases ticked.
        Draw(new ExportPhrasesWindow(longPack, longPhrases, longPack), output, "export", "export-review-partial", window => Untick(window, 2));
        Draw(new ExportPhrasesWindow(longPack, longPhrases, longPack), output, "export", "export-review-none", window => Untick(window, longPhrases.Length));
    }

    private static void Untick(Window window, int count)
    {
        foreach (var box in Descendants(window).OfType<CheckBox>().Take(count))
            box.IsChecked = false;
    }

    private const string ShortNotes = """
        ### Faster loading
        The model now loads in about half the time on **graphics cards**.

        ### Fixes
        - Recent dictations keeps the newest entry first.
        - The bubble no longer flickers when you release quickly.
        - Settings remembers the window size in `settings.json`.
        """;

    private static LatestRelease SampleRelease(string notes) =>
        new(new Version(2, 1, 0), "2.1.0", new Uri("https://github.com/kkolodziejczak/privatetype/releases/tag/v2.1.0"),
            new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero), notes);

    // The walkthrough's five pages with each step tried, a fix saved on page 4, and the meter caught mid-word; and
    // page 1 before the practice dictation, with Next still locked.
    private static void GettingStarted(string output)
    {
        for (var page = 0; page < 5; page++)
            GettingStartedPage(output, page, $"getting-started-{page + 1}", tried: true);
        GettingStartedPage(output, 0, "getting-started-1-waiting", tried: false);
    }

    private static void GettingStartedPage(string output, int page, string name, bool tried)
    {
        const string sentence = "The app uses model view model for the settings screen.";
        var window = new GettingStartedWindow(PortableSettings.Default, ProbeSettings.Microphones,
            change => (change(PortableSettings.Default), null), _ => new SilentMicrophone());
        Draw(window, output, "getting-started", name, shown =>
        {
            var tour = (GettingStartedWindow)shown;
            if (tried)
            {
                tour.PracticeBox.Text = sentence;
                tour.ShowLastDictation(new(sentence));
                tour.RecentDictationsOpened();
                tour.TeachOpened();
                tour.ShowTaught(new TaughtTerms([new("MVVM")], [new("model view model", "MVVM")]));
                // Teach discards the sentence when it closes, as after the real Teach window.
                tour.ShowLastDictation(null);
            }
            for (var step = 0; step < page; step++)
                Click(tour.NextButton);
            for (var frame = 0; frame < 6; frame++)
                tour.MicrophoneMeter.Show(new AudioMeter(0.72, Enumerable.Range(0, 44).Select(index => index is > 12 and < 30 ? 0.95 : 0.3).ToArray()));
        });
    }

    // The walkthrough's microphone check without a microphone: it opens, and nothing arrives.
    private sealed class SilentMicrophone : IAudioCapture
    {
        public event Func<ReadOnlyMemory<byte>, ValueTask>? PcmAvailable { add { } remove { } }
        public event Action<Exception>? Faulted { add { } remove { } }
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private static void Prompts(string output)
    {
        var copy = new EarlierCopy(@"D:\Apps\PrivateType 1.3.0", new Version(1, 3, 0), new DateTime(2026, 9, 28, 9, 0, 0, DateTimeKind.Utc));
        Draw(new ImportSettingsPromptWindow(copy), output, "import-prompt", "import-prompt");
        var deepCopy = new EarlierCopy(@"D:\Users\Shared\Portable applications\Dictation tools\PrivateType portable releases\PrivateType 1.3.0 (September build)",
            new Version(1, 3, 0), new DateTime(2026, 9, 28, 9, 0, 0, DateTimeKind.Utc));
        Draw(new ImportSettingsPromptWindow(deepCopy), output, "import-prompt", "import-prompt-long-path");
        // The version choice: another copy running (one too old to ask, one that quits on request) and Windows starting another copy.
        var earlier = new RunningCopy(1, @"C:\Apps\PrivateType 1.5.3\app\PrivateType.exe", DateTime.UnixEpoch, new Version(1, 5, 3));
        Draw(new ChooseVersionWindow(earlier, new Version(1, 5, 3), claimsStartup: true, new Version(1, 6, 1), quitsCleanly: false), output, "version-prompt", "version-running-ended");
        Draw(new ChooseVersionWindow(earlier, new Version(1, 5, 3), claimsStartup: true, new Version(1, 6, 1), quitsCleanly: true), output, "version-prompt", "version-running-quits");
        Draw(new ChooseVersionWindow(null, new Version(1, 5, 3), claimsStartup: true, new Version(1, 6, 1), quitsCleanly: true), output, "version-prompt", "version-startup");
        // A newer release with short notes, and with notes long enough to scroll.
        Draw(new UpdateAvailableWindow(SampleRelease(ShortNotes), new Version(2, 0, 0)), output, "update", "update-available");
        Draw(new UpdateAvailableWindow(SampleRelease(string.Concat(Enumerable.Repeat(ShortNotes + "\n\n", 4))), new Version(2, 0, 0)), output, "update", "update-available-long");
        Draw(new DiagnosticsWindow(new InMemoryDiagnostics(), Clock), output, "diagnostics", "diagnostics-empty");
        Draw(new DiagnosticsWindow(SampleDiagnostics(), Clock), output, "diagnostics", "diagnostics-entries");
        // The Error row reached with the arrow keys: selected, focused and open on its raw line.
        Draw(new DiagnosticsWindow(SampleDiagnostics(), Clock), output, "diagnostics", "diagnostics-row-focus", window =>
        {
            var entries = (ListBox)window.FindName("Entries");
            entries.SelectedIndex = 0;
            Flush(window);
            FocusKeyboard(window, (IInputElement)entries.ItemContainerGenerator.ContainerFromIndex(0));
        });
        Draw(new DiagnosticsWindow(BusyDiagnostics(), Clock), output, "diagnostics", "diagnostics-busy");
        Draw(new DiagnosticsWindow(InformationOnlyDiagnostics(), Clock), output, "diagnostics", "diagnostics-info-only");
        // The report's outcomes, through seams that never touch the clipboard, open a dialog or write a file.
        Draw(new DiagnosticsWindow(SampleDiagnostics(), Clock) { SetClipboard = _ => { } }, output, "diagnostics", "diagnostics-copied",
            window => Click((Button)window.FindName("CopyButton")));
        Draw(new DiagnosticsWindow(SampleDiagnostics(), Clock) { PickReportFile = _ => SavedReport, WriteReport = (_, _) => { } }, output, "diagnostics", "diagnostics-saved",
            window => Click((Button)window.FindName("SaveButton")));
        Draw(new DiagnosticsWindow(SampleDiagnostics(), Clock) { PickReportFile = _ => SavedReport, WriteReport = (_, _) => throw new UnauthorizedAccessException("Access to the path is denied.") },
            output, "diagnostics", "diagnostics-save-failed", window => Click((Button)window.FindName("SaveButton")));
        Draw(new DiagnosticsWindow(NextStepDiagnostics(), Clock), output, "diagnostics", "diagnostics-next-step");
        Draw(new DiagnosticsWindow(RepeatedDiagnostics(), Clock), output, "diagnostics", "diagnostics-repeated");
        Draw(new DiagnosticsWindow(SampleDiagnostics(), Clock), output, "diagnostics", "diagnostics-cleared", window => Click((Button)window.FindName("ClearButton")));
        Draw(new DiagnosticsWindow(BusyDiagnostics(), Clock), output, "diagnostics", "diagnostics-busy-end",
            window => Descendants((ListBox)window.FindName("Entries")).OfType<ScrollViewer>().First().ScrollToBottom());
        Draw(new OpenSourceLicensesWindow(), output, "licenses", "licenses");
        Draw(new OpenSourceLicensesWindow(BundledLicenses(everyFile: false)), output, "licenses", "licenses-bundled");
        Draw(new OpenSourceLicensesWindow(BundledLicenses(everyFile: false)), output, "licenses", "licenses-bundled-end",
            window => ((RichTextBox)window.FindName("CreditsPage")).ScrollToEnd());
        Draw(new OpenSourceLicensesWindow(BundledLicenses(everyFile: true)), output, "licenses", "licenses-bundled-full");
    }

    // The person's clock in every diagnostics capture: two hours ahead of the UTC timestamps the log keeps, whatever zone the capture runs in.
    private static readonly TimeZoneInfo Clock = TimeZoneInfo.CreateCustomTimeZone("capture", TimeSpan.FromHours(2), "capture", "capture");

    // Three warnings and one error, as the code records them: the application's own events under "application", each
    // dictation under its own session ID. The newest problem is a warning, and an older error sits under it.
    private static InMemoryDiagnostics SampleDiagnostics()
    {
        var diagnostics = new InMemoryDiagnostics();
        void Record(string session, int minute, string name, Exception? error = null, params (string Key, string Value)[] details) =>
            diagnostics.Record(new DictationDiagnostic(session, Now.AddMinutes(minute), name, details.ToDictionary(pair => pair.Key, pair => pair.Value), error));
        Record("application", -14, "preview.failed", details: [("error", "IOException")]);
        Record("d41a07", -9, "injection.skipped", details: [("reason", "empty-transcript")]);
        Record("e8802c", -6, "session.failed", new InvalidOperationException("synthetic"), ("phase", "capture.start"), ("state", "Ready"));
        Record("f3c95b", -2, "injection.skipped", details: [("reason", "target-ineligible"), ("targetEligibility", "Changed"), ("characters", "142")]);
        return diagnostics;
    }

    private static readonly string SavedReport = Path.Combine(Path.GetTempPath(), "privatetype-diagnostics-20261002-140000.json");

    // The short sample, then the model failing to load a minute ago: the latest problem is one with a next step.
    private static InMemoryDiagnostics NextStepDiagnostics()
    {
        var diagnostics = SampleDiagnostics();
        diagnostics.Record(new DictationDiagnostic("application", Now.AddMinutes(-1), "model.load.failed", new Dictionary<string, string>(), new InvalidOperationException("synthetic")));
        return diagnostics;
    }

    // One fault that keeps happening: the microphone fails to start in four dictations over twenty minutes, with one
    // dictation between them that recognized no words, and each dictation's own information events.
    private static InMemoryDiagnostics RepeatedDiagnostics()
    {
        var diagnostics = new InMemoryDiagnostics();
        void Record(string session, int minute, int second, string name, Exception? error = null, params (string Key, string Value)[] details) =>
            diagnostics.Record(new DictationDiagnostic(session, Now.AddMinutes(minute).AddSeconds(second), name, details.ToDictionary(pair => pair.Key, pair => pair.Value), error));
        void MicrophoneFailed(string session, int minute)
        {
            Record(session, minute, 0, "session.started", details: []);
            Record(session, minute, 1, "session.failed", new InvalidOperationException("synthetic"), ("phase", "capture.start"), ("state", "Ready"));
            Record(session, minute, 1, "session.state", details: [("state", "Error")]);
        }

        MicrophoneFailed("b71e04", -20);
        MicrophoneFailed("c09a3d", -14);
        Record("d41a07", -11, 0, "session.started", details: []);
        Record("d41a07", -11, 6, "session.state", details: [("state", "Finalizing")]);
        Record("d41a07", -11, 6, "session.finalizing", details: [("timeoutMilliseconds", "15000")]);
        Record("d41a07", -11, 7, "injection.skipped", details: [("reason", "empty-transcript")]);
        Record("d41a07", -11, 7, "session.completed");
        Record("d41a07", -11, 7, "session.state", details: [("state", "Ready")]);
        MicrophoneFailed("e8802c", -7);
        MicrophoneFailed("f3c95b", -1);
        return diagnostics;
    }

    // A real log: the application and four dictations, each under its own session ID. Most entries are information;
    // the four problems of the short sample are among them. Only event names the code records and the details the log keeps.
    private static InMemoryDiagnostics BusyDiagnostics()
    {
        var diagnostics = new InMemoryDiagnostics();
        var at = Now.AddMinutes(-21);
        void Record(string session, int secondsLater, string name, (string Key, string Value)[] details, Exception? error = null)
        {
            at = at.AddSeconds(secondsLater);
            diagnostics.Record(new DictationDiagnostic(session, at, name, details.ToDictionary(pair => pair.Key, pair => pair.Value), error));
        }

        void Dictation(string session, int secondsLater, string recorded, string took, string characters, string? skipped = null)
        {
            Record(session, secondsLater, "session.started", []);
            Record(session, 9, "session.state", [("state", "Finalizing")]);
            Record(session, 0, "session.finalizing", [("timeoutMilliseconds", "15000")]);
            Record("application", 0, "cue.transcribing", [("recordedSeconds", recorded), ("predictedSeconds", took), ("announced", "False")]);
            Record("application", 1, "transcription.timed", [("recordedSeconds", recorded), ("tookSeconds", took)]);
            if (skipped is null)
            {
                Record(session, 0, "injection.started", [("characters", characters)]);
                Record(session, 0, "injection.completed", [("characters", characters)]);
            }
            else
            {
                Record(session, 0, "injection.skipped", skipped == "empty-transcript"
                    ? [("reason", skipped)]
                    : [("reason", skipped), ("targetEligibility", "Changed"), ("characters", characters)]);
            }

            Record(session, 0, "session.completed", []);
            Record(session, 0, "session.state", [("state", "Ready")]);
        }

        Record("application", 0, "model.standby", []);
        Record("application", 0, "model.loading", []);
        Record("application", 1, "runtime.loaded", [("backend", "GPU: NVIDIA GeForce MX450 (D3D12)"), ("usingGpu", "True"), ("tookSeconds", "2.1")]);
        Record("application", 0, "model.loaded", []);
        Dictation("a5c210", 290, "8.4", "1.2", "96", skipped: "empty-transcript");
        Dictation("d41a07", 62, "13.2", "1.1", "142", skipped: "target-ineligible");
        Record("application", 44, "history.opened", [("source", "shortcut"), ("foreground", "True")]);
        Record("application", 6, "history.pasted", []);
        Record("application", 0, "history.closed", [("reason", "pasted"), ("heldForeground", "True")]);
        Record("e8802c", 214, "session.started", []);
        Record("e8802c", 1, "session.failed", [("phase", "capture.start"), ("state", "Ready")], new InvalidOperationException("synthetic"));
        Record("e8802c", 0, "session.state", [("state", "Error")]);
        Dictation("f3c95b", 240, "21.4", "1.8", "264");
        Record("application", 30, "model.unload.scheduled", [("minutes", "10")]);
        return diagnostics;
    }

    // Nothing failed, but the log is not empty: one start and one dictation, all information.
    private static InMemoryDiagnostics InformationOnlyDiagnostics()
    {
        var diagnostics = new InMemoryDiagnostics();
        void Record(string session, int second, string name, params (string Key, string Value)[] details) =>
            diagnostics.Record(new DictationDiagnostic(session, Now.AddMinutes(-4).AddSeconds(second), name, details.ToDictionary(pair => pair.Key, pair => pair.Value)));
        Record("application", 0, "model.standby");
        Record("application", 0, "model.loading");
        Record("application", 3, "runtime.loaded", ("backend", "GPU: NVIDIA GeForce MX450 (D3D12)"), ("usingGpu", "True"), ("tookSeconds", "2.1"));
        Record("application", 0, "model.loaded");
        Record("d41a07", 62, "session.started");
        Record("application", 75, "transcription.timed", ("recordedSeconds", "11.8"), ("tookSeconds", "0.9"));
        Record("d41a07", 75, "injection.completed", ("characters", "126"));
        return diagnostics;
    }

    // The licenses folder a portable release ships. The window shows the app's own credits and only opens the notices, so
    // they are a stand-in; with every file, the other license texts lie beside them under the names the release uses:
    // PrivateType's own license in full, and a short stand-in for each text the release copies from a package.
    private static string BundledLicenses(bool everyFile, [CallerFilePath] string source = "")
    {
        var repository = Path.Combine(Path.GetDirectoryName(source)!, "..", "..");
        var folder = Directory.CreateDirectory(Path.Combine(Fixtures, everyFile ? "licenses-full" : "licenses")).FullName;
        File.WriteAllText(Path.Combine(folder, OpenSourceLicensesWindow.NoticesFileName),
            "Stand-in for the capture: the release writes the notices here from Credits.json.");
        if (!everyFile)
            return folder;

        File.Copy(Path.Combine(repository, "LICENSE"), Path.Combine(folder, "PrivateType-MIT.txt"), overwrite: true);
        (string Name, string Text)[] standIns =
        [
            ("NAudio-MIT.txt", "MIT License\n\nStand-in for the capture: the release ships the NAudio 2.2.1 license text here."),
            ("ParakeetRuntime.Net-MIT.txt", "MIT License\n\nStand-in for the capture: the release writes ParakeetRuntime.Net's license text here."),
            ("ParakeetRuntime.Net-THIRD-PARTY-NOTICES.md", "Stand-in for the capture: the release ships ParakeetRuntime.Net's third-party notices here."),
            ("System.IO.Abstractions-MIT.txt", "MIT License\n\nStand-in for the capture: the release writes System.IO.Abstractions' license text here."),
            ("Testably.Abstractions-MIT.txt", "MIT License\n\nStand-in for the capture: the release writes Testably.Abstractions' license text here."),
            ("dotnet-LICENSE.txt", "The MIT License (MIT)\n\nStand-in for the capture: the release ships the .NET runtime license here."),
            ("dotnet-THIRD-PARTY-NOTICES.txt", "Stand-in for the capture: the release ships the .NET runtime's third-party notices here.")
        ];
        foreach (var (file, text) in standIns)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, file))!);
            File.WriteAllText(Path.Combine(folder, file), text);
        }

        return folder;
    }

    // Shows the window without focus, lets it settle, stops animations so two captures match, and draws it on the desktop colour.
    private static void Draw(Window window, string output, string screen, string state, Action<Window>? arrange = null, bool onEditor = false)
    {
        ShowUnfocused(window);
        try
        {
            Settle(window, arrange);
            Save(Compose(window, onEditor), output, screen, state);
        }
        finally
        {
            hovered = null;
            if (window is DictationBubble bubble)
                bubble.CloseMenu();
            window.Close();
        }
    }

    // The bubble places itself; every other window opens far off the screen.
    private static void ShowUnfocused(Window window)
    {
        window.ShowInTaskbar = false;
        window.ShowActivated = false;
        if (window is not DictationBubble)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = -20000;
            window.Top = -20000;
        }

        window.Show();
    }

    private static void Settle(Window window, Action<Window>? arrange)
    {
        Flush(window);
        if (arrange is not null)
        {
            arrange(window);
            Flush(window);
        }

        StopAnimations(window);
        StopHitTesting(window);
        Flush(window);
        System.Windows.Input.Mouse.Synchronize();
        Flush(window);
        // Last, so nothing settles between the pointer arriving and the drawing.
        if (window == hovered)
            MoveMouseOver(window, hoverPoint);
    }

    // Some windows place themselves under the pointer; take the content out of hit testing so nothing draws hovered.
    // An open dropdown holds the mouse capture and would close without it, so its window keeps hit testing; it is off screen.
    private static void StopHitTesting(Window window)
    {
        if (window.Content is UIElement content && System.Windows.Input.Mouse.Captured is null && window != hovered)
            content.IsHitTestVisible = false;
        foreach (var popup in Descendants(window).OfType<Popup>().Where(popup => popup.Child is not null))
            popup.Child.IsHitTestVisible = false;
    }

    // The window with its open popups on the desktop colour, or on a page of text when the bubble floats over an editor.
    private static RenderTargetBitmap Compose(Window window, bool onEditor)
    {
        // The window's own pixels, one to one: its size in whole pixels at the capture scale, so nothing is resampled.
        var width = Pixels(window.ActualWidth) / Scale;
        var height = Pixels(window.ActualHeight) / Scale;
        var shot = new RenderTargetBitmap(Pixels(width), Pixels(height), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        shot.Render(window);

        var popups = PopupsBeside(window, width);
        var bounds = new Rect(0, 0, width, height);
        foreach (var popup in popups)
            bounds.Union(popup.Area);
        var sceneWidth = bounds.Width + 2 * Backdrop;
        var sceneHeight = bounds.Height + 2 * Backdrop;
        var origin = new Vector(Backdrop - bounds.X, Backdrop - bounds.Y);
        var scene = new DrawingVisual();
        using (var context = scene.RenderOpen())
        {
            context.DrawRectangle(new SolidColorBrush(Desktop), null, new Rect(0, 0, sceneWidth, sceneHeight));
            if (onEditor)
                DrawEditor(context, sceneWidth, sceneHeight);
            context.DrawImage(shot, new Rect(origin.X, origin.Y, width, height));
            foreach (var popup in popups)
                context.DrawRectangle(popup.Brush, null, Rect.Offset(popup.Area, origin));
        }

        var composed = new RenderTargetBitmap(Pixels(sceneWidth), Pixels(sceneHeight), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        composed.Render(scene);
        return composed;
    }

    // Open popups and the bubble's menu (it opens to the right) are windows of their own, so the drawing grows to hold them.
    private static List<(Brush Brush, Rect Area)> PopupsBeside(Window window, double width)
    {
        var popups = OpenPopups(window).ToList();
        if (BubbleMenu(window) is { IsOpen: true } menu)
            popups.Add((new VisualBrush(menu) { Stretch = Stretch.None }, new Rect(width + menu.HorizontalOffset, 0, menu.ActualWidth, menu.ActualHeight)));
        return popups;
    }

    private static void Save(BitmapSource drawing, string output, string screen, string state)
    {
        var folder = Directory.CreateDirectory(Path.Combine(output, screen)).FullName;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(drawing, PixelFormats.Rgb24, null, 0)));
        using var file = File.Create(Path.Combine(folder, $"{state}-dark.png"));
        encoder.Save(file);
    }

    // A synthetic page of text in another program, behind the bubble, so a capture shows what the bubble covers.
    private static void DrawEditor(DrawingContext context, double width, double height)
    {
        context.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xFA, 0xFA, 0xF8)), null, new Rect(0, 0, width, height));
        const string page = "The quarterly plan covers the installer, the release notes and the support rota. Each team lists its open items " +
            "and the date it expects to close them. Testing starts on Monday with the portable build and the setup flow on a clean machine.";
        var text = new FormattedText(page + " " + page, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), 14, new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B)), 1.25)
        { MaxTextWidth = width - 32, LineHeight = 22 };
        context.DrawText(text, new Point(16, 10));
    }

    // An open popup, such as a dropdown or the bubble's shortcut card, is its own window, so it is drawn where it opens.
    private static IEnumerable<(Brush Brush, Rect Area)> OpenPopups(Window window)
    {
        foreach (var popup in Descendants(window).OfType<Popup>().Where(popup => popup.IsOpen && popup.Child is FrameworkElement))
        {
            var child = (FrameworkElement)popup.Child;
            var target = popup.PlacementTarget as FrameworkElement ?? (FrameworkElement)VisualTreeHelper.GetParent(popup);
            // Below the target, or with Top its bottom edge on the target's top, each moved by the popup's offsets.
            var top = popup.Placement == PlacementMode.Top ? popup.VerticalOffset - child.DesiredSize.Height : target.ActualHeight + popup.VerticalOffset;
            var origin = target.TranslatePoint(new Point(popup.HorizontalOffset, top), window);
            // The brush draws the child at its own offset in the popup (its margin), so the viewbox is taken there and drawn there.
            var offset = VisualTreeHelper.GetOffset(child);
            var bounds = Rect.Union(VisualTreeHelper.GetContentBounds(child), VisualTreeHelper.GetDescendantBounds(child));
            bounds.Offset(offset);
            var brush = new VisualBrush(child) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds };
            yield return (brush, new Rect(origin.X + bounds.X, origin.Y + bounds.Y, bounds.Width, bounds.Height));
        }
    }

    private static int Pixels(double dips) => Math.Max(1, (int)Math.Round(dips * Scale));

    private static void StopAnimations(DependencyObject root)
    {
        foreach (var element in Descendants(root).Prepend(root))
        {
            if (element is IAnimatable { HasAnimatedProperties: true } animated)
            {
                foreach (var property in AnimatableProperties(element))
                    animated.BeginAnimation(property, null);
            }
        }
    }

    // The properties set on the element, and its opacity, that an animation may run on.
    private static IEnumerable<DependencyProperty> AnimatableProperties(DependencyObject element)
    {
        var properties = new List<DependencyProperty>();
        var local = element.GetLocalValueEnumerator();
        while (local.MoveNext())
            properties.Add(local.Current.Property);
        return properties.Append(UIElement.OpacityProperty).Distinct()
            .Where(property => !property.ReadOnly && property.GetMetadata(element) is not UIPropertyMetadata { IsAnimationProhibited: true });
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            var child = VisualTreeHelper.GetChild(root, index);
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    private static void Flush(Window window)
    {
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
