using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Xunit;
using PrivateType.App.Audio;
using PrivateType.App.Settings;
using PrivateType.App.Speech;
using PrivateType.App.Tests.Licenses;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;

namespace PrivateType.App.Tests.Settings;

// The window is built on the app's test UI thread, which OpenedLinks owns.
[Collection(OpenedLinksCollection.Name)]
public sealed class SettingsWindowTests
{
    private static readonly string HistoryLabel = KeyChord.DefaultHistory.Label;

    [Fact]
    public void Kept_dictations_offer_the_picker_shortcut()
    {
        var (text, enabled, labelOpacity, boxOpacity) = OnWindow(PortableSettings.Default, window =>
            (window.HistoryHint.Text, window.HistoryShortcutBox.IsEnabled, window.HistoryShortcutLabel.Opacity, ShownOpacity(window.HistoryShortcutBox)));

        Assert.Equal($"Press {HistoryLabel} to pick a recent dictation and paste it into the active window. Kept in memory only, never saved to disk.", text);
        Assert.True(enabled);
        Assert.Equal(1, labelOpacity);
        Assert.Equal(1, boxOpacity);
    }

    [Fact]
    public void Turning_recent_dictations_off_dims_the_picker_shortcut_and_says_it_is_left_to_windows()
    {
        var (text, enabled, labelOpacity, boxOpacity) = OnWindow(PortableSettings.Default, window =>
        {
            window.HistoryRetentionBox.SelectedValue = DictationHistoryRetentions.Off;
            return (window.HistoryHint.Text, window.HistoryShortcutBox.IsEnabled, window.HistoryShortcutLabel.Opacity, ShownOpacity(window.HistoryShortcutBox));
        });

        Assert.Equal($"No dictations are kept, and {HistoryLabel} is left to Windows and other apps.", text);
        Assert.False(enabled);
        Assert.Equal(0.45, labelOpacity);
        Assert.Equal(0.45, boxOpacity);
    }

    [Fact]
    public void The_github_mark_opens_the_project_page_in_the_default_browser()
    {
        var opened = OpenedLinks.While(() =>
        {
            var window = NewWindow(PortableSettings.Default);
            Click(window.GitHubButton);
            window.Close();
        });

        var link = Assert.Single(opened);
        Assert.Equal("https://github.com/kkolodziejczak/privatetype", link.FileName);
        Assert.True(link.UseShellExecute);
    }

    [Theory]
    [InlineData(Key.R, ModifierKeys.Control | ModifierKeys.Shift, 0x52)]
    [InlineData(Key.D5, ModifierKeys.Control | ModifierKeys.Shift, 0x35)]
    [InlineData(Key.F5, ModifierKeys.Control | ModifierKeys.Shift, 0x74)]
    public void The_dictation_key_records_a_letter_number_or_function_key_with_ctrl_shift(Key key, ModifierKeys modifiers, int virtualKey)
    {
        Assert.Equal((DictationKeyInput.Recorded, virtualKey), SettingsWindow.ReadDictationKey(key, modifiers));
    }

    [Theory]
    [InlineData(Key.OemSemicolon, ModifierKeys.Control | ModifierKeys.Shift)]
    [InlineData(Key.LWin, ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Windows)]
    [InlineData(Key.LeftAlt, ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Alt)]
    [InlineData(Key.LeftShift, ModifierKeys.Control | ModifierKeys.Shift)]
    [InlineData(Key.R, ModifierKeys.Control)]
    [InlineData(Key.R, ModifierKeys.None)]
    public void The_dictation_key_refuses_other_keys(Key key, ModifierKeys modifiers)
    {
        Assert.Equal(DictationKeyInput.Rejected, SettingsWindow.ReadDictationKey(key, modifiers).Input);
    }

    // Keyboard users can still leave the shortcut box and close Settings.
    [Theory]
    [InlineData(Key.Tab, ModifierKeys.None)]
    [InlineData(Key.Tab, ModifierKeys.Shift)]
    [InlineData(Key.Escape, ModifierKeys.None)]
    public void Tab_and_escape_leave_the_dictation_key_box(Key key, ModifierKeys modifiers)
    {
        Assert.Equal(DictationKeyInput.PassThrough, SettingsWindow.ReadDictationKey(key, modifiers).Input);
    }

    [Fact]
    public void Typing_leaves_clipboard_history_off_limits()
    {
        var settings = PortableSettings.Default with { InsertionMode = TextInsertionModes.Type };
        var (text, enabled) = OnWindow(settings, window => (window.ClipboardHistoryHint.Text, window.ClipboardHistoryCheckBox.IsEnabled));

        Assert.Equal("Applies only when text is inserted by pasting.", text);
        Assert.False(enabled);
    }

    [Fact]
    public void Pasting_explains_what_clipboard_history_keeps_as_the_switch_changes()
    {
        var settings = PortableSettings.Default with { InsertionMode = TextInsertionModes.Paste, IncludeInClipboardHistory = false };
        var (off, enabled, on) = OnWindow(settings, window =>
        {
            var before = window.ClipboardHistoryHint.Text;
            window.ClipboardHistoryCheckBox.IsChecked = true;
            return (before, window.ClipboardHistoryCheckBox.IsEnabled, window.ClipboardHistoryHint.Text);
        });

        Assert.Equal("Off keeps dictated text out of clipboard history, cloud clipboard, and clipboard tools.", off);
        Assert.True(enabled);
        Assert.Equal("Windows keeps them in clipboard history until you clear it or restart, and clipboard tools can read them. Cloud clipboard still skips them.", on);
    }

    [Fact]
    public void Save_returns_the_choices_made_in_the_window()
    {
        var settings = PortableSettings.Default with
        {
            InsertionMode = TextInsertionModes.Paste,
            StartWithWindows = false,
            Vocabulary = [new VocabularyEntry("Kubernetes")],
            VocabularyPacks = [new VocabularyPack("Dev", true, ["Nginx"])],
            VocabularyCorrections = [new VocabularyCorrection("kuber netes", "Kubernetes")]
        };
        var (result, saved) = OnWindow(settings with { ShowBubble = BubbleVisibilities.Always }, window =>
        {
            Assert.Equal(BubbleVisibilities.Always, window.ShowBubbleBox.SelectedValue);
            Assert.StartsWith("The bubble stays where you drag it.", window.ShowBubbleHint.Text);
            window.ShowBubbleBox.SelectedValue = BubbleVisibilities.WhileDictating;
            Assert.StartsWith("The bubble appears at the bottom of the screen", window.ShowBubbleHint.Text);
            window.HistoryRetentionBox.SelectedValue = DictationHistoryRetentions.Off;
            window.InsertionModeBox.SelectedValue = TextInsertionModes.Type;
            window.IdleTimeoutBox.SelectedValue = 30;
            window.StartWithWindowsCheckBox.IsChecked = true;
            return SaveAsDialog(window);
        });

        Assert.True(result);
        // The lists are compared by content: the window hands back its own copies.
        Assert.Equal(settings.Vocabulary, saved!.Vocabulary);
        var pack = Assert.Single(saved.VocabularyPacks);
        Assert.Equal(("Dev", true), (pack.Name, pack.IsEnabled));
        Assert.Equal(["Nginx"], pack.Phrases);
        Assert.Equal(settings.VocabularyCorrections, saved.VocabularyCorrections);
        Assert.Equal(settings with
        {
            DictationHistory = DictationHistoryRetentions.Off,
            ShowBubble = BubbleVisibilities.WhileDictating,
            InsertionMode = TextInsertionModes.Type,
            ModelIdleTimeoutMinutes = 30,
            StartWithWindows = true,
            Vocabulary = saved.Vocabulary,
            VocabularyPacks = saved.VocabularyPacks,
            VocabularyCorrections = saved.VocabularyCorrections
        }, saved);
    }

    // Takes the choices from the list itself, so a new one is covered as soon as it is offered.
    [Theory]
    [InlineData("ShortcutModeBox")]
    [InlineData("InsertionModeBox")]
    [InlineData("HistoryRetentionBox")]
    [InlineData("ShowBubbleBox")]
    [InlineData("IdleTimeoutBox")]
    [InlineData("SpokenCueVoiceBox")]
    public void Every_choice_a_list_offers_is_saved_and_shown_again(string list)
    {
        var folder = Directory.CreateTempSubdirectory("privatetype-choices-").FullName;
        try
        {
            var store = new PortableSettingsStore(folder);
            var count = OnWindow(PortableSettings.Default, window => List(window).Items.Count);
            Assert.True(count > 1);
            for (var index = 0; index < count; index++)
            {
                var (chosen, saved) = OnWindow(PortableSettings.Default, window =>
                {
                    List(window).SelectedIndex = index;
                    return (List(window).SelectedValue, SaveAsDialog(window).Saved);
                });
                store.Save(saved!);
                var loaded = store.Load();

                Assert.Null(loaded.Warning);
                Assert.Equal(chosen, OnWindow(loaded.Settings, window => List(window).SelectedValue));
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        System.Windows.Controls.ComboBox List(SettingsWindow window) => (System.Windows.Controls.ComboBox)window.FindName(list);
    }

    [Fact]
    public void Save_with_invalid_corrections_says_why_and_shows_the_vocabulary_page()
    {
        var settings = PortableSettings.Default with
        {
            VocabularyCorrections = [new VocabularyCorrection("kuber netes", "Kubernetes"), new VocabularyCorrection("kuber netes", "Kubectl")]
        };
        var (message, vocabularyShown, saved) = OnWindow(settings, window =>
        {
            Click(window.SaveSettingsButton);
            return (window.ValidationText.Text, window.VocabularyTab.IsChecked, window.SavedSettings);
        });

        Assert.Equal("The same heard wording appears twice.", message);
        Assert.True(vocabularyShown);
        Assert.Null(saved);
    }

    [Fact]
    public void Save_with_another_invalid_setting_stays_on_the_current_page()
    {
        var (message, vocabularyShown, saved) = OnWindow(PortableSettings.Default with { CustomReadySoundPath = null }, window =>
        {
            window.ReadySoundBox.SelectedValue = ReadySounds.Custom;
            Click(window.SaveSettingsButton);
            return (window.ValidationText.Text, window.VocabularyTab.IsChecked, window.SavedSettings);
        });

        Assert.Equal("Choose a custom ready sound file.", message);
        Assert.NotEqual(true, vocabularyShown);
        Assert.Null(saved);
    }

    [Fact]
    public void Save_refuses_a_newly_chosen_custom_sound_that_cannot_be_read()
    {
        var unreadable = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.wav");
        var settings = PortableSettings.Default with { ReadySound = ReadySounds.Ping, CustomReadySoundPath = unreadable };
        var (message, saved) = OnWindow(settings, window =>
        {
            window.ReadySoundBox.SelectedValue = ReadySounds.Custom;
            Click(window.SaveSettingsButton);
            return (window.ValidationText.Text, window.SavedSettings);
        });

        Assert.Equal("Choose a readable WAV or MP3 file for the custom ready sound.", message);
        Assert.Null(saved);
    }

    [Fact]
    public void Save_keeps_an_already_saved_custom_sound_without_reading_it_again()
    {
        var unreadable = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.wav");
        var settings = PortableSettings.Default with { ReadySound = ReadySounds.Custom, CustomReadySoundPath = unreadable };
        var (result, saved) = OnWindow(settings, SaveAsDialog);

        Assert.True(result);
        Assert.Equal(unreadable, saved?.CustomReadySoundPath);
    }

    // How dim the keycaps look: the box's own opacity times its frame's, which the template dims when disabled.
    private static double ShownOpacity(System.Windows.Controls.Control box)
    {
        box.ApplyTemplate();
        return box.Opacity * ((UIElement)box.Template.FindName("Frame", box)).Opacity;
    }

    private static T OnWindow<T>(PortableSettings settings, Func<SettingsWindow, T> act)
    {
        T result = default!;
        OpenedLinks.While(() =>
        {
            var window = NewWindow(settings);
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

    private static SettingsWindow NewWindow(PortableSettings settings) =>
        new(settings, [new MicrophoneOption("default", "Default microphone")], [], ModelDeviceStatus.Of(null, false, settings.ModelDevice, []));

    // Save closes the window through DialogResult, which only a dialog has; it is shown off screen.
    private static (bool? Result, PortableSettings? Saved) SaveAsDialog(SettingsWindow window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = -32000;
        window.Top = -32000;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            Click(window.SaveSettingsButton);
            // A save that refuses leaves the dialog open; close it so the test fails instead of waiting forever.
            if (window.DialogResult is null)
                window.Close();
        }));
        var result = window.ShowDialog();
        return (result, window.SavedSettings);
    }

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
}
