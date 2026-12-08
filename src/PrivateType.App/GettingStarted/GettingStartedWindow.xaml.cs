using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Shapes;
using PrivateType.App.Audio;
using PrivateType.App.Hotkeys;
using PrivateType.App.Settings;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;
using Input = System.Windows.Input;

namespace PrivateType.App.GettingStarted;

// The walkthrough shown once after the model is ready, and again from Settings → Getting started…. Each page lets
// the person set something up and try it at once: every change is saved as it is made, through apply. It gets only
// the one change, made to the app's own current settings (Teach may have saved phrases meanwhile), and hands back
// what was saved and why a choice was refused. A page with something to try unlocks Next once the app says it was
// tried; Skip tour always works, so a missing microphone or a taken shortcut never traps anyone.
public partial class GettingStartedWindow : Window
{
    internal const string SpeakToCheck = "Speak to check the bars move.";
    internal const string MicrophoneUnavailable = "This microphone can't be opened. Check that it's connected, or choose another.";
    internal const string NoSentence = "Dictate a sentence first. It appears here.";
    internal const string TeachDone = "Teach is done with that sentence. Dictate another to try it again.";
    private const int SetUp = 0;
    private const int Recent = 1;
    private const int Fix = 3;

    private readonly StackPanel[] pages;
    private readonly Func<Func<PortableSettings, PortableSettings>, (PortableSettings Saved, string? Notice)> apply;
    private readonly Func<string, IAudioCapture> openMicrophone;
    private readonly bool ready;
    private PortableSettings current;
    private int page;
    // The furthest page reached: every page before it was passed.
    private int furthest;
    private ShortcutRecorderHook? historyShortcutRecorder;
    private IAudioCapture? microphoneCheck;
    // Each check started counts up, so a check that finishes opening after a newer one began is closed again.
    private int microphoneCheckNumber;
    private bool closed;
    private bool dictated;
    private bool openedRecent;
    private bool openedTeach;

    internal GettingStartedWindow(
        PortableSettings settings,
        IReadOnlyList<MicrophoneOption> microphones,
        Func<Func<PortableSettings, PortableSettings>, (PortableSettings Saved, string? Notice)> apply,
        Func<string, IAudioCapture>? openMicrophone = null)
    {
        InitializeComponent();
        pages = [SetUpPage, RecentPage, MenuPage, FixPage, PrivacyPage];
        current = settings;
        this.apply = apply;
        this.openMicrophone = openMicrophone ?? (id => new DefaultMicrophoneCapture(id));
        MicrophoneBox.ItemsSource = microphones;
        MicrophoneBox.SelectedValue = microphones.Any(microphone => microphone.Id == settings.MicrophoneId) ? settings.MicrophoneId : "default";
        ShowBubbleBox.ItemsSource = ChoiceOption.BubbleVisibilities;
        ShowSettings();
        ShowLastDictation(null);
        // The drawn taskbar corner shows the time, like the real one beside it.
        TrayClock.Text = DateTime.Now.ToShortTimeString();
        ready = true;
        // The practice box has the cursor, so a first dictation lands in it.
        Loaded += (_, _) =>
        {
            ShowPage(0);
            PracticeBox.Focus();
        };
        // As in Settings: leaving the window stops recording, so the shortcut works everywhere else.
        Deactivated += (_, _) => StopRecordingHistoryShortcut();
        Closed += (_, _) =>
        {
            closed = true;
            microphoneCheckNumber++;
            StopRecordingHistoryShortcut();
            _ = StopMicrophoneCheckAsync();
        };
    }

    internal event Action? TeachRequested;
    internal event Action? VocabularyRequested;

    internal int Page => page;

    // The app's last dictation, or null once it was discarded. A dictation typed in during the tour tries page 1; one
    // that couldn't be typed left the practice box empty, and the bubble says why.
    internal void ShowLastDictation(FinalizedDictation? dictation)
    {
        // Teach discards the sentence when it closes, so after it the page asks for another.
        TeachSentence.Text = dictation?.Text ?? (openedTeach ? TeachDone : NoSentence);
        TeachSentence.SetResourceReference(TextBlock.ForegroundProperty, dictation is null ? "ColorNeutral400" : "ColorText");
        OpenTeachButton.IsEnabled = dictation is not null;
        if (dictation is { Inserted: true })
            Tried(ref dictated, PracticeHint);
    }

    internal void RecentDictationsOpened() => Tried(ref openedRecent, RecentDoneText);

    internal void TeachOpened() => Tried(ref openedTeach, announced: null);

    internal void ShowTaught(TaughtTerms taught)
    {
        TaughtText.Text = $"Saved: {string.Join("; ", TaughtParts(taught))}.";
        TaughtText.ToolTip = TaughtText.Text;
        TaughtDone.Visibility = Visibility.Visible;
        Announce(TaughtText);
    }

    // A phrase that replaces a wording says which; one taught on its own may have been in Vocabulary already.
    private static IEnumerable<string> TaughtParts(TaughtTerms taught) =>
        taught.Entries.Select(entry => TaughtPart(entry.Phrase, taught.Corrections.Where(correction => correction.Phrase == entry.Phrase)));

    private static string TaughtPart(string phrase, IEnumerable<VocabularyCorrection> replaced)
    {
        var heard = string.Join(", ", replaced.Select(correction => $"“{correction.Heard}”"));
        return heard.Length == 0 ? $"{phrase} is in Vocabulary" : $"{phrase} replaces {heard}";
    }

    // What Settings saved while Vocabulary was open over the walkthrough, with the microphones connected now.
    // The microphone check follows a microphone changed there. Quitting while Settings was open closed this window.
    internal void ShowSaved(PortableSettings settings, IReadOnlyList<MicrophoneOption> microphones)
    {
        if (closed)
            return;

        var microphoneChanged = settings.MicrophoneId != current.MicrophoneId;
        current = settings;
        MicrophoneBox.ItemsSource = microphones;
        ShowSettings();
        ShowProgress();
        if (microphoneChanged && page == SetUp)
            StartMicrophoneCheck();
    }

    private void Tried(ref bool step, TextBlock? announced)
    {
        step = true;
        ShowProgress();
        if (announced is not null)
            Announce(announced);
    }

    // Says the change aloud to a screen reader: the focus stays where the person was.
    private static void Announce(TextBlock line)
    {
        System.Windows.Automation.AutomationProperties.SetLiveSetting(line, System.Windows.Automation.AutomationLiveSetting.Polite);
        (UIElementAutomationPeer.FromElement(line) ?? UIElementAutomationPeer.CreatePeerForElement(line))
            .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    // A page passed once stays open, whatever changes later.
    private bool CanContinue(int index) => index < furthest || StepTried(index);

    private bool StepTried(int index) => index switch
    {
        SetUp => dictated,
        Recent => openedRecent || current.DictationHistory == DictationHistoryRetentions.Off,
        Fix => openedTeach,
        _ => true
    };

    private void ShowProgress()
    {
        NextButton.IsEnabled = CanContinue(page);
        ShowPracticeHint();
        RecentDone.Visibility = openedRecent ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenTeach(object sender, RoutedEventArgs e) => TeachRequested?.Invoke();

    private void OpenVocabulary(object sender, RoutedEventArgs e) => VocabularyRequested?.Invoke();

    private void Next(object sender, RoutedEventArgs e)
    {
        if (page == pages.Length - 1)
            Close();
        else
            ShowPage(page + 1);
    }

    private void Back(object sender, RoutedEventArgs e) => ShowPage(page - 1);

    // Skipping, closing and finishing all end the walkthrough for good; it stays one click away in Settings.
    private void Skip(object sender, RoutedEventArgs e) => Close();

    private void ShowPage(int index)
    {
        page = index;
        furthest = Math.Max(furthest, index);
        for (var each = 0; each < pages.Length; each++)
        {
            // Hidden, not collapsed: every page keeps its space, so the window stays one size as the pages turn.
            pages[each].Visibility = each == index ? Visibility.Visible : Visibility.Hidden;
            ((Ellipse)Dots.Children[each]).SetResourceReference(Shape.FillProperty, each == index ? "ColorAccent" : "ColorNeutral600");
        }

        System.Windows.Automation.AutomationProperties.SetName(Dots, $"Page {index + 1} of {pages.Length}");
        BackButton.Visibility = index == 0 ? Visibility.Collapsed : Visibility.Visible;
        NextButton.Content = index == pages.Length - 1 ? "Start dictating" : "Next";
        NoticeText.Visibility = Visibility.Collapsed;
        var nextHadFocus = NextButton.IsKeyboardFocused;
        ShowProgress();
        KeepKeyboardFocus(nextHadFocus);
        FollowMicrophoneCheck();
    }

    // Next pressed from the keyboard is locked on a page still to try, which would drop the focus: it moves to the
    // page's Open Teach, or to Back.
    private void KeepKeyboardFocus(bool nextHadFocus)
    {
        if (NextButton.IsEnabled || !nextHadFocus)
            return;
        if (page == Fix && OpenTeachButton.IsEnabled)
            OpenTeachButton.Focus();
        else
            BackButton.Focus();
    }

    // The microphone is open only while its check is on screen.
    private void FollowMicrophoneCheck()
    {
        if (page == 0)
        {
            StartMicrophoneCheck();
            return;
        }

        // Also cancels a check still waiting for the previous microphone to close.
        microphoneCheckNumber++;
        _ = StopMicrophoneCheckAsync();
    }

    // Applies one change, keeps what was actually saved, and says why when a choice was refused.
    private void Change(Func<PortableSettings, PortableSettings> change)
    {
        // A shortcut recorded just before the window closed arrives after it; the walkthrough is over by then.
        if (closed)
            return;

        var (saved, notice) = apply(change);
        current = saved;
        ShowSettings();
        NoticeText.Text = notice ?? string.Empty;
        NoticeText.Visibility = notice is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // Shows what is saved, so a refused save puts the pickers back too and the microphone check uses what they show.
    private void ShowSettings()
    {
        if (MicrophoneBox.Items.Cast<MicrophoneOption>().Any(microphone => microphone.Id == current.MicrophoneId))
            MicrophoneBox.SelectedValue = current.MicrophoneId;
        ShowBubbleBox.SelectedValue = current.ShowBubble;
        CheckForUpdatesCheckBox.IsChecked = current.CheckForUpdates;
        DictationKeyBox.Text = DictationHotkey.Dictation(current.DictationKey).Label;
        ShowPracticeHint();
        HistoryShortcutBox.Text = current.HistoryShortcut.Label;
        ShowRecentHint();
        ShowBubbleHint.Text = ChoiceOption.BubbleHint(current.ShowBubble);
    }

    // What to try until a dictation arrives, then that it worked.
    private void ShowPracticeHint()
    {
        var dictation = DictationHotkey.Dictation(current.DictationKey).Label;
        PracticeHint.Text = dictated
            ? "Nice, that worked."
            : current.ShortcutMode == DictationShortcutModes.Toggle
                ? $"Press {dictation}, say something, then press it again to continue."
                : $"Hold {dictation} and say something to continue.";
        PracticeIcon.Text = dictated ? "" : "";
        var color = dictated ? "ColorSuccess" : "ColorNeutral400";
        PracticeIcon.SetResourceReference(TextBlock.ForegroundProperty, color);
        PracticeHint.SetResourceReference(TextBlock.ForegroundProperty, color);
    }

    // Page 2 shows no dictation itself: pressing the shortcut opens the real Recent dictations window with it.
    private void ShowRecentHint()
    {
        var kept = current.DictationHistory != DictationHistoryRetentions.Off;
        RecentHint.Text = kept
            ? $"Press {current.HistoryShortcut.Label} now. Recent dictations opens with what you just said: press Enter to paste it, or Esc to close it."
            : "Recent dictations are off, so nothing is kept. Turn them on in Settings, under Recent dictations.";
        RecentNote.Visibility = kept ? Visibility.Visible : Visibility.Collapsed;
    }

    private void MicrophoneChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!ready || MicrophoneBox.SelectedValue is not string id || id == current.MicrophoneId)
            return;

        Change(settings => settings with { MicrophoneId = id });
        if (page == 0)
            StartMicrophoneCheck();
    }

    private void ShowBubbleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ready && ShowBubbleBox.SelectedValue is string choice && choice != current.ShowBubble)
            Change(settings => settings with { ShowBubble = choice });
    }

    private void CheckForUpdatesChanged(object sender, RoutedEventArgs e)
    {
        var on = CheckForUpdatesCheckBox.IsChecked == true;
        if (ready && on != current.CheckForUpdates)
            Change(settings => settings with { CheckForUpdates = on });
    }

    // The same keys Settings accepts; Tab and Esc move on.
    private void RecordDictationKey(object sender, Input.KeyEventArgs e)
    {
        var (input, virtualKey) = SettingsWindow.ReadDictationKey(e.Key == Input.Key.System ? e.SystemKey : e.Key, Input.Keyboard.Modifiers);
        if (input == DictationKeyInput.PassThrough)
            return;

        e.Handled = true;
        if (input == DictationKeyInput.Rejected)
        {
            NoticeText.Text = "Use Ctrl+Shift plus a letter, number, or function key.";
            NoticeText.Visibility = Visibility.Visible;
            return;
        }

        ChooseDictationKey(virtualKey);
        // Back to the practice box, so the next dictation is pasted there and not into the keys.
        PracticeBox.Focus();
    }

    internal void ChooseDictationKey(int virtualKey)
    {
        if (virtualKey != current.DictationKey)
            Change(settings => settings with { DictationKey = virtualKey });
    }

    private void StartRecordingHistoryShortcut(object sender, Input.KeyboardFocusChangedEventArgs e)
    {
        if (historyShortcutRecorder is not null)
            return;
        try
        {
            historyShortcutRecorder = new ShortcutRecorderHook(RecordHistoryShortcut);
            HistoryShortcutBox.Text = "Press the new shortcut…";
        }
        catch (Exception)
        {
            NoticeText.Text = "Couldn't listen for the new shortcut. Close this window and change it in Settings.";
            NoticeText.Visibility = Visibility.Visible;
        }
    }

    private void StopRecordingHistoryShortcut(object sender, Input.KeyboardFocusChangedEventArgs e) => StopRecordingHistoryShortcut();

    private void StopRecordingHistoryShortcut()
    {
        historyShortcutRecorder?.Dispose();
        historyShortcutRecorder = null;
        HistoryShortcutBox.Text = current.HistoryShortcut.Label;
    }

    // Keeps the previous shortcut when the new one can't be used, and says why.
    internal void RecordHistoryShortcut(KeyChord chord)
    {
        if (HistoryShortcutRules.Validate(chord, current.DictationKey) is { } error)
        {
            HistoryShortcutBox.Text = current.HistoryShortcut.Label;
            NoticeText.Text = error;
            NoticeText.Visibility = Visibility.Visible;
            return;
        }

        if (chord != current.HistoryShortcut)
            Change(settings => settings with { HistoryShortcut = chord });
        // Stop recording, so pressing the shortcut again, as the page asks, opens Recent dictations.
        Input.Keyboard.ClearFocus();
    }

    // Only the level of each 100 ms frame is used, to move the meter; the frame is cleared at once and never kept.
    private async void StartMicrophoneCheck()
    {
        var number = ++microphoneCheckNumber;
        await StopMicrophoneCheckAsync();
        // A newer check began, or the window closed, while the old microphone was closing: open nothing.
        if (number != microphoneCheckNumber || closed)
            return;

        MicrophoneMeter.Reset();
        var capture = openMicrophone(current.MicrophoneId);
        capture.PcmAvailable += pcm =>
        {
            var meter = AudioSpectrumAnalyzer.Analyze(pcm.Span);
            MemoryMarshal.AsMemory(pcm).Span.Clear();
            Dispatcher.BeginInvoke(() => MicrophoneMeter.Show(meter));
            return ValueTask.CompletedTask;
        };
        capture.Faulted += _ => Dispatcher.BeginInvoke(() => MicrophoneCheckText.Text = MicrophoneUnavailable);
        try
        {
            await capture.StartAsync(CancellationToken.None);
        }
        catch (Exception)
        {
            await CloseCaptureAsync(capture);
            MicrophoneCheckText.Text = MicrophoneUnavailable;
            return;
        }

        if (number != microphoneCheckNumber || closed)
        {
            await CloseCaptureAsync(capture);
            return;
        }

        microphoneCheck = capture;
        MicrophoneCheckText.Text = SpeakToCheck;
    }

    private async Task StopMicrophoneCheckAsync()
    {
        var capture = microphoneCheck;
        microphoneCheck = null;
        if (capture is not null)
            await CloseCaptureAsync(capture);
    }

    // A microphone that fails while closing has nothing left to give back, and the check must never take the app down.
    private static async Task CloseCaptureAsync(IAudioCapture capture)
    {
        try
        {
            await capture.StopAsync(CancellationToken.None);
        }
        catch (Exception)
        {
        }

        try
        {
            await capture.DisposeAsync();
        }
        catch (Exception)
        {
        }
    }

    private void DragWindow(object sender, Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton == Input.MouseButton.Left)
            DragMove();
    }
}
