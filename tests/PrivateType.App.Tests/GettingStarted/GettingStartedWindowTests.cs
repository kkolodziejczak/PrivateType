using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Xunit;
using PrivateType.App.Audio;
using PrivateType.App.GettingStarted;
using PrivateType.App.Tests.Licenses;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;

namespace PrivateType.App.Tests.GettingStarted;

// The window is built on the app's test UI thread, which OpenedLinks owns.
[Collection(OpenedLinksCollection.Name)]
public sealed class GettingStartedWindowTests
{
    private static readonly IReadOnlyList<MicrophoneOption> Microphones = [new("default", "System default"), new("usb", "USB microphone")];

    [Fact]
    public void Walks_through_five_pages_trying_each_step_and_closes_on_start_dictating()
    {
        var steps = new List<(int Page, Visibility Back, object Next)>();
        var closed = false;
        OnShownWindow(new Fixture(), window =>
        {
            window.Closed += (_, _) => closed = true;
            for (var step = 0; step < 5; step++)
            {
                steps.Add((window.Page, window.BackButton.Visibility, window.NextButton.Content));
                TryStep(window);
                Click(window.NextButton);
                Flush(window);
            }
        });

        Assert.Equal(
            [(0, Visibility.Collapsed, "Next"), (1, Visibility.Visible, "Next"), (2, Visibility.Visible, "Next"), (3, Visibility.Visible, "Next"),
             (4, Visibility.Visible, "Start dictating")],
            steps);
        Assert.True(closed);
    }

    // Each hands-on page unlocks Next only once its step was tried; a page with nothing to try is open at once.
    [Fact]
    public void Next_unlocks_on_each_page_only_after_its_step_was_tried()
    {
        var unlocked = OnShownWindow(new Fixture(), window =>
        {
            var shown = new List<(int Page, bool Before, bool After)>();
            for (var step = 0; step < 5; step++)
            {
                var before = window.NextButton.IsEnabled;
                TryStep(window);
                shown.Add((window.Page, before, window.NextButton.IsEnabled));
                Click(window.NextButton);
            }
            return shown;
        });

        Assert.Equal([(0, false, true), (1, false, true), (2, true, true), (3, false, true), (4, true, true)], unlocked);
    }

    [Fact]
    public void A_practice_dictation_says_it_worked_and_stays_tried_after_going_back()
    {
        var (worked, backAgain) = OnShownWindow(new Fixture(), window =>
        {
            window.ShowLastDictation(new("Testing one two three."));
            var text = window.PracticeHint.Text;
            Click(window.NextButton);
            Click(window.BackButton);
            return (text, window.NextButton.IsEnabled);
        });

        Assert.Equal("Nice, that worked.", worked);
        Assert.True(backAgain);
    }

    [Fact]
    public void The_second_page_says_when_recent_dictations_opened()
    {
        var done = OnShownWindow(new Fixture(), window =>
        {
            window.ShowLastDictation(new("Testing."));
            Click(window.NextButton);
            window.RecentDictationsOpened();
            return window.RecentDone.Visibility;
        });

        Assert.Equal(Visibility.Visible, done);
    }

    // With Recent dictations off its shortcut does nothing, so there is nothing to try on that page.
    [Fact]
    public void With_recent_dictations_off_the_second_page_is_open_at_once()
    {
        var fixture = new Fixture { Settings = PortableSettings.Default with { DictationHistory = DictationHistoryRetentions.Off } };
        var open = OnShownWindow(fixture, window =>
        {
            window.ShowLastDictation(new("Testing."));
            Click(window.NextButton);
            return window.NextButton.IsEnabled;
        });

        Assert.True(open);
    }

    // Page 4 shows the sentence Teach would open on, asks the app for the real Teach window, and confirms a saved fix.
    [Fact]
    public void The_fix_page_opens_teach_on_the_last_dictation_and_confirms_what_was_saved()
    {
        var asked = new List<string>();
        var (sentence, teachEnabled, saved) = OnShownWindow(new Fixture(), window =>
        {
            window.TeachRequested += () => asked.Add("teach");
            window.VocabularyRequested += () => asked.Add("vocabulary");
            window.ShowLastDictation(new("The app uses model view model for the settings screen."));
            window.RecentDictationsOpened();
            for (var step = 0; step < 3; step++)
                Click(window.NextButton);
            var shown = (window.TeachSentence.Text, window.OpenTeachButton.IsEnabled);
            Click(window.OpenTeachButton);
            window.TeachOpened();
            window.ShowTaught(new TaughtTerms([new("MVVM")], [new("model view model", "MVVM")]));
            Click(window.OpenVocabularyButton);
            return (shown.Text, shown.IsEnabled, window.TaughtText.Text);
        });

        Assert.Equal("The app uses model view model for the settings screen.", sentence);
        Assert.True(teachEnabled);
        Assert.Equal("Saved: MVVM replaces “model view model”.", saved);
        Assert.Equal(["teach", "vocabulary"], asked);
    }

    // Teach discards the sentence when it closes; the page then asks for another instead of for a first one.
    [Fact]
    public void After_teach_closes_the_fix_page_asks_for_another_sentence()
    {
        var sentence = OnShownWindow(new Fixture(), window =>
        {
            window.ShowLastDictation(new("Testing."));
            window.TeachOpened();
            window.ShowLastDictation(null);
            return window.TeachSentence.Text;
        });

        Assert.Equal("Teach is done with that sentence. Dictate another to try it again.", sentence);
    }

    // A microphone chosen in Settings, opened over the walkthrough, is the one the meter listens to.
    [Fact]
    public void A_microphone_saved_in_settings_restarts_the_check_on_the_first_page()
    {
        var fixture = new Fixture();
        OnShownWindow(fixture, window =>
        {
            window.ShowSaved(PortableSettings.Default with { MicrophoneId = "usb" }, Microphones);
            Flush(window);
        });

        Assert.Equal(["default", "usb"], fixture.Microphones.Select(microphone => microphone.Id));
    }

    // A new dictation starts by discarding the last one.
    [Fact]
    public void Without_a_sentence_teach_cannot_be_opened()
    {
        var (sentence, enabled) = OnShownWindow(new Fixture(), window =>
        {
            window.ShowLastDictation(new("Testing."));
            window.ShowLastDictation(null);
            return (window.TeachSentence.Text, window.OpenTeachButton.IsEnabled);
        });

        Assert.Equal("Dictate a sentence first. It appears here.", sentence);
        Assert.False(enabled);
    }

    // Teaching a phrase Vocabulary already has saves nothing new, so the line says it is there, not that it was added.
    [Fact]
    public void A_phrase_taught_without_a_replaced_wording_is_named_as_in_vocabulary()
    {
        var saved = OnShownWindow(new Fixture(), window =>
        {
            window.ShowTaught(new TaughtTerms([new("Kubernetes")], []));
            return window.TaughtText.Text;
        });

        Assert.Equal("Saved: Kubernetes is in Vocabulary.", saved);
    }

    // Many long fixes saved at once must not push Next and Skip tour out of the window.
    [Fact]
    public void A_long_list_of_saved_fixes_keeps_the_window_its_size()
    {
        var (before, after) = OnShownWindow(new Fixture(), window =>
        {
            var height = window.ActualHeight;
            var fixes = Enumerable.Range(0, 16).Select(index => new VocabularyCorrection($"a rather long misheard wording number {index}", $"Phrase{index}")).ToList();
            window.ShowTaught(new TaughtTerms(fixes.Select(fix => new VocabularyEntry(fix.Phrase)).ToList(), fixes));
            Flush(window);
            return (height, window.ActualHeight);
        });

        Assert.Equal(before, after);
    }

    // The bubble says when a dictation couldn't be typed; the practice box stayed empty, so the step wasn't tried.
    [Fact]
    public void A_practice_dictation_that_could_not_be_typed_does_not_unlock_next()
    {
        var (open, sentence) = OnShownWindow(new Fixture(), window =>
        {
            window.ShowLastDictation(new("Testing.") { Inserted = false });
            return (window.NextButton.IsEnabled, window.TeachSentence.Text);
        });

        Assert.False(open);
        Assert.Equal("Testing.", sentence);
    }

    // A passed page stays passed: turning Recent dictations on later doesn't lock page 2 again.
    [Fact]
    public void A_page_already_passed_stays_open_when_settings_change_later()
    {
        var fixture = new Fixture { Settings = PortableSettings.Default with { DictationHistory = DictationHistoryRetentions.Off } };
        var open = OnShownWindow(fixture, window =>
        {
            TryStep(window);
            Click(window.NextButton);
            Click(window.NextButton);
            window.ShowSaved(PortableSettings.Default, Microphones);
            Click(window.BackButton);
            return window.NextButton.IsEnabled;
        });

        Assert.True(open);
    }

    // A microphone connected while the walkthrough was open and chosen in Settings shows in its picker.
    [Fact]
    public void Settings_saved_over_the_walkthrough_show_in_its_pickers()
    {
        var shown = OnShownWindow(new Fixture(), window =>
        {
            window.ShowSaved(PortableSettings.Default with { MicrophoneId = "new" }, [.. Microphones, new("new", "New microphone")]);
            return window.MicrophoneBox.SelectedValue;
        });

        Assert.Equal("new", shown);
    }

    [Fact]
    public void A_new_shortcut_is_saved_at_once_and_the_practice_hint_names_it()
    {
        var fixture = new Fixture();
        var (hint, notice) = OnShownWindow(fixture, window =>
        {
            window.ChooseDictationKey(0x52);
            return (window.PracticeHint.Text, window.NoticeText.Visibility);
        });

        Assert.Equal(0x52, Assert.Single(fixture.Applied).DictationKey);
        Assert.Equal("Hold Ctrl+Shift+R and say something to continue.", hint);
        Assert.Equal(Visibility.Collapsed, notice);
    }

    // The app keeps the old shortcut when another program holds the new one; the walkthrough shows what was kept, and why.
    [Fact]
    public void A_shortcut_another_program_holds_keeps_the_old_one_and_says_why()
    {
        var fixture = new Fixture { Refuse = "The chosen shortcut is in use by another program." };
        var (keys, notice) = OnShownWindow(fixture, window =>
        {
            window.ChooseDictationKey(0x52);
            return (window.DictationKeyBox.Text, window.NoticeText.Text);
        });

        Assert.Equal("Ctrl+Shift+E", keys);
        Assert.Equal("The chosen shortcut is in use by another program.", notice);
    }

    [Fact]
    public void Microphone_picker_and_bubble_choices_are_saved_as_they_change()
    {
        var fixture = new Fixture();
        OnShownWindow(fixture, window =>
        {
            window.MicrophoneBox.SelectedValue = "usb";
            window.ShowBubbleBox.SelectedValue = BubbleVisibilities.Always;
            window.RecordHistoryShortcut(new KeyChord(Control: true, Shift: true, Alt: false, Windows: false, 0x48));
            return 0;
        });

        Assert.Equal(["usb", "usb", "usb"], fixture.Applied.Select(saved => saved.MicrophoneId));
        Assert.Equal(BubbleVisibilities.Always, fixture.Applied[^1].ShowBubble);
        Assert.Equal("Ctrl+Shift+H", fixture.Applied[^1].HistoryShortcut.Label);
    }

    // The update check is the walkthrough's one opt-in: off as it opens, saved the moment it is switched.
    [Fact]
    public void The_update_check_starts_off_and_is_saved_as_it_is_switched()
    {
        var fixture = new Fixture();
        var shownOff = OnShownWindow(fixture, window =>
        {
            var off = window.CheckForUpdatesCheckBox.IsChecked == false;
            window.CheckForUpdatesCheckBox.IsChecked = true;
            window.CheckForUpdatesCheckBox.IsChecked = false;
            return off;
        });

        Assert.True(shownOff);
        Assert.Equal([true, false], fixture.Applied.Select(saved => saved.CheckForUpdates));
    }

    // Teach can save phrases while the walkthrough is open; a later change there must not take them away again.
    [Fact]
    public void A_change_keeps_what_was_saved_elsewhere_while_the_walkthrough_was_open()
    {
        var fixture = new Fixture();
        OnShownWindow(fixture, window =>
        {
            fixture.ChangeElsewhere(settings => settings with { Vocabulary = [new("Kubernetes")] });
            window.ShowBubbleBox.SelectedValue = BubbleVisibilities.Always;
        });

        var saved = Assert.Single(fixture.Applied);
        Assert.Equal(BubbleVisibilities.Always, saved.ShowBubble);
        Assert.Equal("Kubernetes", Assert.Single(saved.Vocabulary).Phrase);
    }

    [Fact]
    public void A_picker_shortcut_that_clashes_with_dictation_is_refused_with_a_reason()
    {
        var fixture = new Fixture();
        var notice = OnShownWindow(fixture, window =>
        {
            window.RecordHistoryShortcut(new KeyChord(Control: true, Shift: true, Alt: false, Windows: false, 0x45));
            return window.NoticeText.Text;
        });

        Assert.Empty(fixture.Applied);
        Assert.Equal("Ctrl+Shift+E is already the dictation shortcut.", notice);
    }

    // The microphone is open only on the first page, and each frame is wiped once its level is measured.
    [Fact]
    public void The_microphone_check_listens_only_on_the_first_page_and_keeps_no_audio()
    {
        var fixture = new Fixture();
        var frame = Enumerable.Repeat((byte)0x40, DefaultMicrophoneCapture.ChunkBytes).ToArray();
        var (openedId, checkText) = OnShownWindow(fixture, window =>
        {
            var microphone = Assert.Single(fixture.Microphones);
            Assert.True(microphone.Started);
            microphone.Deliver(frame);
            Flush(window);
            var shown = (microphone.Id, window.MicrophoneCheckText.Text);
            window.ShowLastDictation(new("Testing."));
            Click(window.NextButton);
            Flush(window);
            Assert.True(microphone.Closed);
            return shown;
        });

        Assert.Equal("default", openedId);
        Assert.Equal(GettingStartedWindow.SpeakToCheck, checkText);
        Assert.All(frame, sample => Assert.Equal(0, sample));
    }

    // Choosing another microphone restarts the check; leaving the page before the old one has closed opens nothing.
    [Fact]
    public void Leaving_the_page_while_the_old_microphone_closes_opens_no_new_one()
    {
        var fixture = new Fixture { SlowToClose = true };
        OnShownWindow(fixture, window =>
        {
            window.MicrophoneBox.SelectedValue = "usb";
            window.ShowLastDictation(new("Testing."));
            Click(window.NextButton);
            fixture.Microphones[0].FinishClosing();
            Flush(window);
        });

        Assert.Single(fixture.Microphones);
    }

    // A choice that couldn't be saved is shown as it is, so the check and dictation use what the picker shows.
    [Fact]
    public void A_microphone_choice_that_was_not_saved_puts_the_picker_back()
    {
        var fixture = new Fixture { Refuse = "Settings were not saved." };
        var shown = OnShownWindow(fixture, window =>
        {
            window.MicrophoneBox.SelectedValue = "usb";
            return window.MicrophoneBox.SelectedValue;
        });

        Assert.Equal("default", shown);
    }

    // The second page shows no dictation itself: pressing the shortcut opens the real Recent dictations window.
    [Fact]
    public void The_second_page_asks_to_press_the_picker_shortcut_now()
    {
        var hint = OnShownWindow(new Fixture(), window => window.RecentHint.Text);

        Assert.Equal("Press Win+Shift+V now. Recent dictations opens with what you just said: press Enter to paste it, or Esc to close it.", hint);
    }

    [Fact]
    public void With_recent_dictations_off_the_second_page_says_so()
    {
        var fixture = new Fixture { Settings = PortableSettings.Default with { DictationHistory = DictationHistoryRetentions.Off } };
        var hint = OnShownWindow(fixture, window => window.RecentHint.Text);

        Assert.Equal("Recent dictations are off, so nothing is kept. Turn them on in Settings, under Recent dictations.", hint);
    }

    // What the app tells the walkthrough when the person tries the step on the page shown.
    private static void TryStep(GettingStartedWindow window)
    {
        switch (window.Page)
        {
            case 0:
                window.ShowLastDictation(new("Testing one two three."));
                break;
            case 1:
                window.RecentDictationsOpened();
                break;
            case 3:
                window.TeachOpened();
                break;
        }
    }

    private static void OnShownWindow(Fixture fixture, Action<GettingStartedWindow> act) =>
        OnShownWindow(fixture, window => { act(window); return 0; });

    // Shown off screen, so Loaded runs and the first page opens as it does for the person.
    private static T OnShownWindow<T>(Fixture fixture, Func<GettingStartedWindow, T> act)
    {
        T result = default!;
        OpenedLinks.While(() =>
        {
            var window = new GettingStartedWindow(fixture.Settings, Microphones, fixture.Apply, fixture.Open)
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = -32000,
                Top = -32000,
                ShowActivated = false,
                ShowInTaskbar = false
            };
            window.Show();
            Flush(window);
            try
            {
                result = act(window);
            }
            finally
            {
                window.Close();
            }
        });
        return result;
    }

    private static void Flush(Window window) => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    // Only what a person could click: an enabled button on the page shown.
    private static void Click(ButtonBase button)
    {
        Assert.True(button.IsEnabled && button.IsVisible, $"{button.Content} can't be clicked now.");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    // The app's side: what was saved, a refusal when asked for, and the microphones the check opened.
    private sealed class Fixture
    {
        private PortableSettings? saved;

        // What the app holds when the walkthrough opens.
        public PortableSettings Settings { get; init; } = PortableSettings.Default;
        public List<PortableSettings> Applied { get; } = [];
        public List<FakeMicrophone> Microphones { get; } = [];
        public string? Refuse { get; init; }
        // Microphones that finish closing only when the test says so.
        public bool SlowToClose { get; init; }

        // Each change is made to what the app holds now, which may differ from what the walkthrough opened with.
        public (PortableSettings Saved, string? Notice) Apply(Func<PortableSettings, PortableSettings> change)
        {
            if (Refuse is not null)
                return (saved ?? Settings, Refuse);
            saved = change(saved ?? Settings);
            Applied.Add(saved);
            return (saved, null);
        }

        public void ChangeElsewhere(Func<PortableSettings, PortableSettings> change) => saved = change(saved ?? Settings);

        public IAudioCapture Open(string id)
        {
            var microphone = new FakeMicrophone(id, SlowToClose);
            Microphones.Add(microphone);
            return microphone;
        }
    }

    private sealed class FakeMicrophone(string id, bool slowToClose = false) : IAudioCapture
    {
        private readonly TaskCompletionSource closing = new();

        public string Id => id;

        public void FinishClosing() => closing.TrySetResult();
        public bool Started { get; private set; }
        public bool Closed { get; private set; }

        public event Func<ReadOnlyMemory<byte>, ValueTask>? PcmAvailable;
        // This microphone never fails.
        public event Action<Exception>? Faulted { add { } remove { } }

        public void Deliver(byte[] frame) => PcmAvailable?.Invoke(frame).AsTask().GetAwaiter().GetResult();

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Started = true;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => slowToClose ? closing.Task : Task.CompletedTask;

        public ValueTask DisposeAsync()
        {
            Closed = true;
            return ValueTask.CompletedTask;
        }
    }
}
