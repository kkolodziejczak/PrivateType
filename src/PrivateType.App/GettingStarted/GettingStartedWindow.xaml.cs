using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using PrivateType.App.Audio;
using PrivateType.App.Hotkeys;
using PrivateType.App.Settings;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;
using Input = System.Windows.Input;

namespace PrivateType.App.GettingStarted;

// The walkthrough shown once after the model is ready, and again from Settings → Getting started…. Each page lets
// the person set something up and try it at once: every change is saved as it is made, through apply. It gets only
// the one change, made to the app's own current settings (Teach may have saved phrases meanwhile), and hands back
// what was saved and why a choice was refused.
public partial class GettingStartedWindow : Window
{
    internal const string SpeakToCheck = "Speak to check the bars move.";
    internal const string MicrophoneUnavailable = "This microphone can't be opened. Check that it's connected, or choose another.";
    internal const string NothingDictatedYet = "Nothing yet. Go back a page and try a dictation.";

    private readonly StackPanel[] pages;
    private readonly Func<Func<PortableSettings, PortableSettings>, (PortableSettings Saved, string? Notice)> apply;
    private readonly DictationHistory history;
    private readonly Func<string, IAudioCapture> openMicrophone;
    private readonly bool ready;
    private PortableSettings current;
    private int page;
    private ShortcutRecorderHook? historyShortcutRecorder;
    private IAudioCapture? microphoneCheck;
    // Each check started counts up, so a check that finishes opening after a newer one began is closed again.
    private int microphoneCheckNumber;
    private bool closed;

    internal GettingStartedWindow(
        PortableSettings settings,
        IReadOnlyList<MicrophoneOption> microphones,
        DictationHistory history,
        Func<Func<PortableSettings, PortableSettings>, (PortableSettings Saved, string? Notice)> apply,
        Func<string, IAudioCapture>? openMicrophone = null)
    {
        InitializeComponent();
        pages = [SetUpPage, RecentPage, TeachPage, PrivacyPage];
        current = settings;
        this.apply = apply;
        this.history = history;
        this.openMicrophone = openMicrophone ?? (id => new DefaultMicrophoneCapture(id));
        MicrophoneBox.ItemsSource = microphones;
        MicrophoneBox.SelectedValue = microphones.Any(microphone => microphone.Id == settings.MicrophoneId) ? settings.MicrophoneId : "default";
        ShowBubbleBox.ItemsSource = ChoiceOption.BubbleVisibilities;
        history.Changed += HistoryChanged;
        ShowSettings();
        ready = true;
        // The practice box has the cursor, so a first dictation lands in it.
        Loaded += (_, _) =>
        {
            ShowPage(0);
            PracticeBox.Focus();
        };
        Closed += (_, _) =>
        {
            closed = true;
            microphoneCheckNumber++;
            history.Changed -= HistoryChanged;
            StopRecordingHistoryShortcut();
            _ = StopMicrophoneCheckAsync();
        };
    }

    internal int Page => page;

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
        ShowLatestDictation();
        FollowMicrophoneCheck();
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
        var dictation = DictationHotkey.Dictation(current.DictationKey).Label;
        DictationKeyBox.Text = dictation;
        PracticeHint.Text = current.ShortcutMode == DictationShortcutModes.Toggle
            ? $"Press {dictation}, speak, then press it again. Your words appear here."
            : $"Hold {dictation}, speak, and let go. Your words appear here.";
        HistoryShortcutBox.Text = current.HistoryShortcut.Label;
        RecentHint.Text = history.IsEnabled
            ? $"Press {current.HistoryShortcut.Label} now: what you just said is there. Kept in memory only, never saved to disk."
            : "Recent dictations are off, so nothing is kept. Turn them on in Settings, under Recent dictations.";
        ShowBubbleHint.Text = ChoiceOption.BubbleHint(current.ShowBubble);
    }

    private void HistoryChanged() => Dispatcher.BeginInvoke(ShowLatestDictation);

    private void ShowLatestDictation()
    {
        var latest = history.Snapshot().FirstOrDefault();
        LatestDictationText.Text = latest?.Text ?? NothingDictatedYet;
        LatestDictationText.Foreground = (System.Windows.Media.Brush)FindResource(latest is null ? "ColorNeutral600" : "ColorText");
        LatestDictationNote.Text = latest is null ? string.Empty : "Your latest dictation";
        LatestDictationNote.Visibility = latest is null ? Visibility.Collapsed : Visibility.Visible;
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
