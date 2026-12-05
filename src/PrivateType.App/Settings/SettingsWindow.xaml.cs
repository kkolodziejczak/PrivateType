using System.IO;
using System.Windows;
using PrivateType.App.Audio;
using PrivateType.App.Hotkeys;
using PrivateType.App.Speech;
using PrivateType.App.Vocabulary;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;
using Input = System.Windows.Input;

namespace PrivateType.App.Settings;

// What a key press in the dictation shortcut box does: nothing, a refusal, or a new dictation key.
internal enum DictationKeyInput
{
    PassThrough,
    Rejected,
    Recorded
}

public partial class SettingsWindow : Window
{
    private readonly PortableSettings originalSettings;
    private readonly DictationCues soundPreview = new();
    private readonly VocabularyEditor vocabulary;
    private int dictationKey;
    private string? customSoundPath;
    private KeyChord historyShortcut;
    private ShortcutRecorderHook? historyShortcutRecorder;

    internal SettingsWindow(PortableSettings settings, IReadOnlyList<MicrophoneOption> microphones, IReadOnlyList<GraphicsAdapter> adapters, ModelDeviceStatus deviceStatus,
        bool openVocabulary = false, string? notice = null, bool canChangeStartup = true)
    {
        InitializeComponent();
        if (notice is not null)
            ValidationText.Text = notice;
        ModelDeviceBox.ItemsSource = ModelDeviceStatus.Choices(adapters, settings.ModelDevice).Select(choice => new ChoiceOption(choice.Value, choice.Label)).ToArray();
        ModelDeviceBox.SelectedValue = settings.ModelDevice;
        ShowDeviceStatus(deviceStatus);
        vocabulary = new VocabularyEditor(settings.Vocabulary, settings.VocabularyPacks, settings.VocabularyCorrections, settings.CorrectAfterDictation);
        VocabularyPage.DataContext = vocabulary;
        ChoosePackFile = PickPackFile;
        ConfirmPackRemoval = AskToRemovePack;
        ChooseCopyFolder = PickCopyFolder;
        ConfirmImport = copy => new ImportSettingsPromptWindow(copy) { Owner = this }.ShowDialog() == true;
        if (openVocabulary)
            VocabularyTab.IsChecked = true;
        FitToWorkArea(SystemParameters.WorkArea.Height);
        var version = ApplicationVersion.Current;
        Title = $"{ApplicationVersion.Label(version)} settings";
        SettingsHeaderText.Text = HeaderText(version);
        originalSettings = settings;
        MicrophoneBox.ItemsSource = microphones;
        MicrophoneBox.SelectedValue = microphones.Any(microphone => microphone.Id == settings.MicrophoneId)
            ? settings.MicrophoneId
            : "default";
        dictationKey = settings.DictationKey;
        DictationKeyBox.Text = DictationHotkey.Dictation(dictationKey).Label;
        StartWithWindowsCheckBox.IsChecked = settings.StartWithWindows;
        StartWithWindowsCheckBox.IsEnabled = canChangeStartup;
        StartWithWindowsHint.Visibility = canChangeStartup ? Visibility.Collapsed : Visibility.Visible;
        CheckForUpdatesCheckBox.IsChecked = settings.CheckForUpdates;
        ShortcutModeBox.ItemsSource = ChoiceOption.ShortcutModes;
        ShortcutModeBox.SelectedValue = settings.ShortcutMode;
        InsertionModeBox.ItemsSource = ChoiceOption.InsertionModes;
        InsertionModeBox.SelectedValue = settings.InsertionMode;
        HistoryRetentionBox.ItemsSource = ChoiceOption.HistoryRetentions;
        HistoryRetentionBox.SelectedValue = settings.DictationHistory;
        ClipboardHistoryCheckBox.IsChecked = settings.IncludeInClipboardHistory;
        ShowBubbleBox.ItemsSource = ChoiceOption.BubbleVisibilities;
        ShowBubbleBox.SelectedValue = settings.ShowBubble;
        UpdateShowBubbleHint();
        historyShortcut = settings.HistoryShortcut;
        HistoryShortcutBox.Text = historyShortcut.Label;
        UpdateHistoryHints();
        IdleTimeoutBox.ItemsSource = IdleTimeoutOption.Supported;
        IdleTimeoutBox.SelectedValue = settings.ModelIdleTimeoutMinutes;
        customSoundPath = settings.CustomReadySoundPath;
        ReadySoundBox.ItemsSource = ReadySoundOption.Supported;
        ReadySoundBox.SelectedValue = settings.ReadySound;
        ReadyVolumeSlider.Value = settings.ReadySoundVolume;
        SpokenCueVoiceBox.ItemsSource = ChoiceOption.SpokenCueVoices;
        SpokenCueVoiceBox.SelectedValue = settings.SpokenCueVoice;
        UpdateSoundControls();
        // Previews start from their first syllable, as they do while dictating.
        try
        {
            soundPreview.KeepOutputAwake();
        }
        catch (Exception)
        {
        }
        // A recorder left running after the user switches apps would swallow their shortcuts.
        Deactivated += (_, _) => StopRecordingHistoryShortcut();
        Closed += (_, _) =>
        {
            soundPreview.Dispose();
            StopRecordingHistoryShortcut();
        };
    }

    private void ShowDeviceStatus(ModelDeviceStatus status)
    {
        ModelDeviceStatusText.Text = status.Text;
        ModelDeviceStatusText.Opacity = status.State == ModelDeviceState.NotLoaded ? 0.6 : 1;
        ModelDeviceStatusDot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, status.State switch
        {
            ModelDeviceState.Running => "ColorSuccess",
            ModelDeviceState.FellBack => "ColorWarning",
            _ => "ColorNeutral400"
        });
    }

    internal static string HeaderText(Version? version) => ApplicationVersion.Number(version);

    public PortableSettings? SavedSettings { get; private set; }

    // Set when the user imports another copy's settings: Settings closes, and reopens showing them unsaved.
    internal PortableSettings? ImportedSettings { get; private set; }
    internal EarlierCopy? ImportedFrom { get; private set; }
    internal string? ImportWarning { get; private set; }
    internal Func<string?> ChooseCopyFolder { get; set; }
    internal Func<EarlierCopy, bool> ConfirmImport { get; set; }
    public event Action? DiagnosticsRequested;
    public event Action? GettingStartedRequested;
    public event Action? LicensesRequested;

    internal VocabularyEditor Vocabulary => vocabulary;

    internal void ShowVocabularyPage() => VocabularyTab.IsChecked = true;

    // A short work area clamps the window, and the page scrolls inside it.
    internal void FitToWorkArea(double workAreaHeight)
    {
        MaxHeight = Math.Max(320, workAreaHeight - 24);
        Height = Math.Min(800, MaxHeight);
    }

    // The fade says "more below"; at the end of the page it goes, so the page visibly stops.
    private void ShowScrollFade(object sender, System.Windows.Controls.ScrollChangedEventArgs e)
    {
        ScrollFade.Visibility = SettingsScrollViewer.VerticalOffset < SettingsScrollViewer.ScrollableHeight - 1 ? Visibility.Visible : Visibility.Hidden;
        ScrollFadeTop.Visibility = SettingsScrollViewer.VerticalOffset > 1 ? Visibility.Visible : Visibility.Hidden;
    }

    private void PageChanged(object sender, RoutedEventArgs e)
    {
        if (GeneralPage is null || VocabularyPage is null)
            return;

        GeneralPage.Visibility = GeneralTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        VocabularyPage.Visibility = VocabularyTab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsScrollViewer.ScrollToTop();
    }

    // Ctrl+Tab and Ctrl+Shift+Tab cycle through the pages.
    private void SwitchPageWithKeyboard(object sender, Input.KeyEventArgs e)
    {
        if (e.Key != Input.Key.Tab || (Input.Keyboard.Modifiers & Input.ModifierKeys.Control) == 0)
            return;

        System.Windows.Controls.RadioButton[] tabs = [GeneralTab, VocabularyTab];
        var current = Array.FindIndex(tabs, tab => tab.IsChecked == true);
        var step = (Input.Keyboard.Modifiers & Input.ModifierKeys.Shift) != 0 ? tabs.Length - 1 : 1;
        var target = tabs[(current + step) % tabs.Length];
        target.IsChecked = true;
        target.Focus();
        e.Handled = true;
    }

    private void AddVocabularyPhrase(object sender, RoutedEventArgs e)
    {
        var row = vocabulary.Add();
        ValidationText.Text = string.Empty;
        Dispatcher.BeginInvoke(() =>
        {
            if (VocabularyList.ItemContainerGenerator.ContainerFromItem(row) is FrameworkElement container)
            {
                container.BringIntoView();
                FindChild<System.Windows.Controls.TextBox>(container)?.Focus();
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void RemoveVocabularyPhrase(object sender, RoutedEventArgs e)
    {
        vocabulary.Remove((VocabularyPhraseEditor)((FrameworkElement)sender).Tag);
        ValidationText.Text = string.Empty;
    }

    private void AddCorrection(object sender, RoutedEventArgs e)
    {
        var row = vocabulary.AddCorrection();
        ValidationText.Text = string.Empty;
        Dispatcher.BeginInvoke(() =>
        {
            if (CorrectionList.ItemContainerGenerator.ContainerFromItem(row) is FrameworkElement container)
            {
                container.BringIntoView();
                FindChild<System.Windows.Controls.TextBox>(container)?.Focus();
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void RemoveCorrection(object sender, RoutedEventArgs e)
    {
        vocabulary.RemoveCorrection((VocabularyCorrectionEditor)((FrameworkElement)sender).Tag);
        ValidationText.Text = string.Empty;
    }

    // Test seams: the layout probe replaces the file picker and confirmation.
    internal Func<string?> ChoosePackFile { get; set; }
    internal Func<string, bool> ConfirmPackRemoval { get; set; }

    private string? PickPackFile()
    {
        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Import vocabulary pack",
            Filter = $"PrivateType vocabulary pack (*{VocabularyPackCodec.Extension})|*{VocabularyPackCodec.Extension}|JSON files (*.json)|*.json",
            CheckFileExists = true,
            Multiselect = false
        };
        return picker.ShowDialog(this) == true ? picker.FileName : null;
    }

    private void ImportFromCopy(object sender, RoutedEventArgs e)
    {
        if (ChooseCopyFolder() is not { } folder)
            return;
        var copy = EarlierCopyFinder.FromChosenFolder(folder);
        if (copy is null)
        {
            ValidationText.Text = "No PrivateType settings were found in that folder. Choose the folder you unpacked PrivateType into.";
            return;
        }
        if (string.Equals(Path.GetFullPath(copy.DataDirectory), Path.GetFullPath(PortablePaths.SettingsDirectory), StringComparison.OrdinalIgnoreCase))
        {
            ValidationText.Text = "That folder holds the settings PrivateType already uses. Choose another copy.";
            return;
        }
        if (!ConfirmImport(copy))
            return;

        try
        {
            var imported = SettingsImport.Read(copy, originalSettings.StartWithWindows);
            ImportedSettings = imported.Settings;
            ImportWarning = imported.Warning;
        }
        catch (IOException)
        {
            ValidationText.Text = "That copy's settings could not be read. Nothing was changed.";
            return;
        }
        ImportedFrom = copy;
        DialogResult = false;
    }

    private string? PickCopyFolder()
    {
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Choose another PrivateType copy" };
        return picker.ShowDialog(this) == true ? picker.FolderName : null;
    }

    private bool AskToRemovePack(string name) =>
        System.Windows.MessageBox.Show(this,
            $"Remove the vocabulary pack \"{name}\"?\n\nIt is removed when you save Settings. The file you imported it from is not changed.",
            "Remove vocabulary pack", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void ImportPack(object sender, RoutedEventArgs e)
    {
        if (ChoosePackFile() is not { } path)
            return;

        IReadOnlyList<string> phrases;
        try
        {
            phrases = VocabularyPackCodec.Read(path);
        }
        catch (VocabularyPackFormatException exception)
        {
            ValidationText.Text = $"That pack could not be imported. {exception.Message}";
            return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ValidationText.Text = "That pack file could not be read.";
            return;
        }

        var dialog = new ImportPackWindow(System.IO.Path.GetFileName(path), phrases, vocabulary) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Result is { } pack)
        {
            vocabulary.AddPack(pack);
            ValidationText.Text = string.Empty;
        }
    }

    private void EditPack(object sender, RoutedEventArgs e)
    {
        var item = (VocabularyPackItem)((FrameworkElement)sender).Tag;
        var dialog = new PackEditorWindow(item, vocabulary) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Result is { } pack)
            vocabulary.ReplacePack(item, pack);
    }

    private void ExportPack(object sender, RoutedEventArgs e)
    {
        var item = (VocabularyPackItem)((FrameworkElement)sender).Tag;
        new ExportPhrasesWindow(item.Name, item.Phrases, item.Name) { Owner = this }.ShowDialog();
    }

    private void ExportPersonalPhrases(object sender, RoutedEventArgs e) =>
        new ExportPhrasesWindow("Your phrases", vocabulary.Phrases, "My phrases") { Owner = this }.ShowDialog();

    private void RemovePack(object sender, RoutedEventArgs e)
    {
        var item = (VocabularyPackItem)((FrameworkElement)sender).Tag;
        if (ConfirmPackRemoval(item.Name))
            vocabulary.RemovePack(item);
    }

    private static T? FindChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var index = 0; index < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, index);
            if (child is T match)
                return match;
            if (FindChild<T>(child) is { } nested)
                return nested;
        }
        return null;
    }

    private void InsertionModeChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        InsertionModeHint.Text = InsertionModeBox.SelectedValue as string == TextInsertionModes.Paste
            ? "Text arrives in one step, so pressing Enter right away cannot send half of it. Your clipboard is restored afterwards."
            : "Typing sends each character and never touches the clipboard. Use it where Ctrl+V does not paste, such as Vim or PuTTY.";
        UpdateHistoryHints();
    }

    private void HistoryOptionChanged(object sender, RoutedEventArgs e) => UpdateHistoryHints();

    // Both are also called while InitializeComponent is still wiring events, so each skips until its controls exist.
    private void UpdateHistoryHints()
    {
        UpdateHistoryShortcutHint();
        UpdateClipboardHistoryHint();
    }

    private void UpdateHistoryShortcutHint()
    {
        if (HistoryRetentionBox is null || HistoryHint is null || HistoryShortcutBox is null || HistoryShortcutLabel is null)
            return;

        var kept = HistoryRetentionBox.SelectedValue as string != DictationHistoryRetentions.Off;
        // The keycaps' own template dims them when disabled; the label matches it.
        HistoryShortcutBox.IsEnabled = kept;
        HistoryShortcutLabel.Opacity = kept ? 1 : 0.45;
        HistoryHint.Text = HistoryHintText(kept, historyShortcut);
    }

    // Before the constructor reads the saved shortcut, show the default.
    private static string HistoryHintText(bool kept, KeyChord? shortcut)
    {
        var label = (shortcut ?? KeyChord.DefaultHistory).Label;
        return kept
            ? $"Press {label} to pick a recent dictation and paste it into the active window. Kept in memory only, never saved to disk."
            : $"No dictations are kept, and {label} is left to Windows and other apps.";
    }

    private void UpdateClipboardHistoryHint()
    {
        if (ClipboardHistoryHint is null || ClipboardHistoryCheckBox is null || InsertionModeBox is null)
            return;

        var pasting = InsertionModeBox.SelectedValue as string == TextInsertionModes.Paste;
        ClipboardHistoryCheckBox.IsEnabled = pasting;
        ClipboardHistoryHint.Text = ClipboardHistoryHintText(pasting, ClipboardHistoryCheckBox.IsChecked == true);
    }

    private static string ClipboardHistoryHintText(bool pasting, bool included) => (pasting, included) switch
    {
        (false, _) => "Applies only when text is inserted by pasting.",
        (true, true) => "Windows keeps them in clipboard history until you clear it or restart, and clipboard tools can read them. Cloud clipboard still skips them.",
        (true, false) => "Off keeps dictated text out of clipboard history, cloud clipboard, and clipboard tools."
    };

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
            ValidationText.Text = "Couldn't listen for the new shortcut. Close Settings and try again.";
        }
    }

    private void StopRecordingHistoryShortcut(object sender, Input.KeyboardFocusChangedEventArgs e) => StopRecordingHistoryShortcut();

    private void StopRecordingHistoryShortcut()
    {
        historyShortcutRecorder?.Dispose();
        historyShortcutRecorder = null;
        HistoryShortcutBox.Text = historyShortcut.Label;
    }

    // Keeps the previous shortcut when the new one can't be used, and says why.
    internal void RecordHistoryShortcut(KeyChord chord)
    {
        if (HistoryShortcutRules.Validate(chord, dictationKey) is { } error)
        {
            ValidationText.Text = error;
            HistoryShortcutBox.Text = historyShortcut.Label;
            return;
        }

        historyShortcut = chord;
        HistoryShortcutBox.Text = chord.Label;
        ValidationText.Text = string.Empty;
        UpdateHistoryHints();
    }

    private void ReadySoundChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (CustomSoundPathText is null)
            return;

        soundPreview.Stop();
        UpdateSoundControls();
    }

    private void UpdateSoundControls()
    {
        var custom = ReadySoundBox.SelectedValue as string == ReadySounds.Custom;
        BrowseSoundButton.IsEnabled = custom;
        CustomSoundPathText.IsEnabled = custom;
        CustomSoundPathText.Text = string.IsNullOrWhiteSpace(customSoundPath)
            ? "Choose a WAV or MP3 file"
            : Path.GetFileName(customSoundPath);
        CustomSoundPathText.ToolTip = customSoundPath;
        SoundStatusText.Text = custom && string.IsNullOrWhiteSpace(customSoundPath)
            ? "Choose a file with Browse before previewing or saving."
            : string.Empty;
        ReadyVolumeText.Text = $"{ReadyVolumeSlider.Value:0}%";
    }

    private void ReadyVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ReadyVolumeText is null)
            return;

        soundPreview.Stop();
        ReadyVolumeText.Text = $"{e.NewValue:0}%";
        SoundStatusText.Text = string.Empty;
    }

    private void BrowseSound(object sender, RoutedEventArgs e)
    {
        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose a ready sound",
            Filter = "Audio files (*.wav;*.mp3)|*.wav;*.mp3",
            CheckFileExists = true,
            Multiselect = false
        };
        if (picker.ShowDialog(this) != true)
            return;

        SelectCustomSound(picker.FileName);
    }

    internal bool SelectCustomSound(string path)
    {
        try
        {
            ReadySoundStorage.Validate(path);
            soundPreview.Stop();
            customSoundPath = path;
            UpdateSoundControls();
            return true;
        }
        catch (Exception)
        {
            SoundStatusText.Text = "Couldn't read that sound. Choose a valid WAV or MP3 file.";
            SoundStatusText.BringIntoView();
            return false;
        }
    }

    private void PreviewSound(object sender, RoutedEventArgs e)
    {
        try
        {
            soundPreview.Preview(PendingSoundSettings());
            SoundStatusText.Text = ReadyVolumeSlider.Value == 0
                ? "Sound is muted. Increase the volume to hear a preview."
                : "Preview started. Playback lasts up to 3 seconds.";
        }
        catch (Exception)
        {
            SoundStatusText.Text = "Couldn't play the sound. Check your audio output or choose a valid WAV or MP3 file.";
        }
        SoundStatusText.BringIntoView();
    }

    private void SpokenCueVoiceChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (PreviewSpokenCueButton is null)
            return;

        soundPreview.Stop();
        PreviewSpokenCueButton.IsEnabled = SpokenCueVoiceBox.SelectedValue as string != SpokenCueVoices.Off;
    }

    private void PreviewSpokenCue(object sender, RoutedEventArgs e)
    {
        try
        {
            soundPreview.Announce(SpokenCue.LoadingModel, PendingSoundSettings());
            SoundStatusText.Text = ReadyVolumeSlider.Value == 0
                ? "Sound is muted. Increase the volume to hear a preview."
                : "Preview started.";
        }
        catch (Exception)
        {
            SoundStatusText.Text = "Couldn't play the spoken cue. Check your audio output.";
        }
        SoundStatusText.BringIntoView();
    }

    private PortableSettings PendingSoundSettings() => originalSettings with
    {
        ReadySound = ReadySoundBox.SelectedValue as string ?? ReadySounds.Ping,
        ReadySoundVolume = (int)Math.Round(ReadyVolumeSlider.Value),
        CustomReadySoundPath = customSoundPath,
        SpokenCueVoice = SpokenCueVoiceBox.SelectedValue as string ?? PortableSettings.Default.SpokenCueVoice
    };

    private void RecordShortcut(object sender, Input.KeyEventArgs e)
    {
        var (input, virtualKey) = ReadDictationKey(e.Key == Input.Key.System ? e.SystemKey : e.Key, Input.Keyboard.Modifiers);
        if (input == DictationKeyInput.PassThrough)
            return;

        e.Handled = true;
        if (input == DictationKeyInput.Rejected)
        {
            ValidationText.Text = "Use Ctrl+Shift plus a letter, number, or function key.";
            return;
        }

        dictationKey = virtualKey;
        DictationKeyBox.Text = DictationHotkey.Dictation(dictationKey).Label;
        ValidationText.Text = string.Empty;
    }

    // Tab and Esc without Ctrl+Shift move on and close Settings, as in the picker shortcut box. Saved
    // settings from 1.x may hold other keys; only a new choice is held to what the message asks for.
    internal static (DictationKeyInput Input, int VirtualKey) ReadDictationKey(Input.Key key, Input.ModifierKeys modifiers)
    {
        const Input.ModifierKeys CtrlShift = Input.ModifierKeys.Control | Input.ModifierKeys.Shift;
        if ((modifiers & CtrlShift) != CtrlShift)
            return (key is Input.Key.Tab or Input.Key.Escape ? DictationKeyInput.PassThrough : DictationKeyInput.Rejected, 0);

        var virtualKey = Input.KeyInterop.VirtualKeyFromKey(key);
        return KeyNames.IsLetterNumberOrFunctionKey(virtualKey) ? (DictationKeyInput.Recorded, virtualKey) : (DictationKeyInput.Rejected, 0);
    }

    private void Save(object sender, RoutedEventArgs e)
    {
        var settings = PendingSettings();
        if (PortableSettingsValidator.Validate(settings) is { } validationError)
        {
            ShowValidationError(validationError, settings);
            return;
        }

        if (CustomReadySound.IsNewlyChosen(originalSettings, settings) && !IsReadableSound(settings.CustomReadySoundPath!))
        {
            ValidationText.Text = "Choose a readable WAV or MP3 file for the custom ready sound.";
            return;
        }

        SavedSettings = settings;
        DialogResult = true;
    }

    private PortableSettings PendingSettings() => PendingSoundSettings() with
    {
        MicrophoneId = SelectedId(MicrophoneBox, "default"),
        DictationKey = dictationKey,
        StartWithWindows = StartWithWindowsCheckBox.IsChecked == true,
        CheckForUpdates = CheckForUpdatesCheckBox.IsChecked == true,
        ShortcutMode = SelectedId(ShortcutModeBox, DictationShortcutModes.Hold),
        InsertionMode = SelectedId(InsertionModeBox, PortableSettings.Default.InsertionMode),
        DictationHistory = SelectedId(HistoryRetentionBox, PortableSettings.Default.DictationHistory),
        ShowBubble = SelectedId(ShowBubbleBox, BubbleVisibilities.Always),
        IncludeInClipboardHistory = ClipboardHistoryCheckBox.IsChecked == true,
        HistoryShortcut = historyShortcut,
        Vocabulary = vocabulary.Entries,
        VocabularyPacks = vocabulary.Packs,
        VocabularyCorrections = vocabulary.Corrections,
        CorrectAfterDictation = vocabulary.CorrectAfterDictation,
        ModelIdleTimeoutMinutes = IdleTimeoutBox.SelectedValue is int minutes ? minutes : PortableSettings.Default.ModelIdleTimeoutMinutes,
        ModelDevice = SelectedId(ModelDeviceBox, PortableSettings.Default.ModelDevice)
    };

    private static string SelectedId(System.Windows.Controls.Primitives.Selector box, string fallback) => box.SelectedValue as string ?? fallback;

    // A vocabulary error is fixed on the Vocabulary page, so that page opens to show it.
    private void ShowValidationError(string error, PortableSettings settings)
    {
        ValidationText.Text = error;
        if (VocabularyRules.Validate(settings.Vocabulary, settings.VocabularyPacks) is not null
            || VocabularyCorrectionRules.Validate(settings.VocabularyCorrections) is not null)
            VocabularyTab.IsChecked = true;
    }

    private static bool IsReadableSound(string path)
    {
        try
        {
            ReadySoundStorage.Validate(path);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    private void OpenDiagnostics(object sender, RoutedEventArgs e) => DiagnosticsRequested?.Invoke();
    private void OpenLicenses(object sender, RoutedEventArgs e) => LicensesRequested?.Invoke();

    // Settings closes without saving, like ×, and the walkthrough opens in its place.
    private void OpenGettingStarted(object sender, RoutedEventArgs e) => GettingStartedRequested?.Invoke();

    private void OpenRepository(object sender, RoutedEventArgs e) => Licenses.ProjectLinks.OpenRepository();

    private void ShowBubbleChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => UpdateShowBubbleHint();

    private void UpdateShowBubbleHint()
    {
        if (ShowBubbleHint is not null)
            ShowBubbleHint.Text = ChoiceOption.BubbleHint(ShowBubbleBox.SelectedValue as string);
    }

    private void DragWindow(object sender, Input.MouseButtonEventArgs e)
    {
        if (e.LeftButton == Input.MouseButtonState.Pressed)
            DragMove();
    }
}
