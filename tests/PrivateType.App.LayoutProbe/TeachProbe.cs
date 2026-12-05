using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PrivateType.App.Bubble;
using PrivateType.App.Vocabulary;
using PrivateType.App;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;

// Uses a synthetic sentence only; never real dictated content.
internal static class TeachProbe
{
    private const string Sentence = "The app uses model view model for the settings screen.";

    public static void Run(string outputDirectory)
    {
        VerifyBubbleMenu(outputDirectory);
        VerifyDialogStates(outputDirectory);
        VerifyRetryAndSave();
        Console.WriteLine("PASS: Teach is disabled until a result exists; the dialog has no language picker, selects words by mouse and keyboard, collects several non-overlapping fixes, keeps the fixes on save failure, saves only the typed phrases, and offers to open Vocabulary.");
    }

    private static void VerifyBubbleMenu(string outputDirectory)
    {
        var bubble = new DictationBubble();
        bubble.Show();
        try
        {
            bubble.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
            Flush(bubble);
            var menu = (ContextMenu)((FrameworkElement)bubble.FindName("BubbleShell")).ContextMenu;
            var teach = (MenuItem)bubble.FindName("TeachMenuItem");
            Require(!teach.IsEnabled && !bubble.IsTeachAvailable, "Teach must start disabled.");
            Require(menu.Items.OfType<MenuItem>().All(item => item.Header is string header && !header.Contains(Sentence, StringComparison.Ordinal)),
                "The menu must never show transcript text.");
            // Open once so the popup is realized before capturing.
            menu.IsOpen = true;
            Flush(bubble);
            menu.UpdateLayout();
            Capture(menu, outputDirectory, "bubble-menu-teach-disabled.png");
            menu.IsOpen = false;

            bubble.SetTeachAvailable(true);
            menu.IsOpen = true;
            Flush(bubble);
            Require(teach.IsEnabled, "Teach must enable once a result exists.");
            menu.UpdateLayout();
            Capture(menu, outputDirectory, "bubble-menu-teach-enabled.png");
            menu.IsOpen = false;
        }
        finally
        {
            bubble.Close();
        }
    }

    private static void VerifyDialogStates(string outputDirectory)
    {
        var window = new TeachWindow(new FinalizedDictation(Sentence), _ => null) { ShowInTaskbar = false };
        window.Show();
        try
        {
            Flush(window);
            var chips = VerifyOpening(window, outputDirectory);
            VerifyMouseSelection(window, chips, outputDirectory);
            VerifyKeyboardSelection(window, chips);
            VerifySeveralFixes(window, chips, outputDirectory);
            VerifyOverlapAndRemoval(window, chips, outputDirectory);
        }
        finally
        {
            window.Close();
        }
    }

    // Before any selection: every word as a chip, no language, nothing to save yet. Returns the chips.
    private static List<ToggleButton> VerifyOpening(TeachWindow window, string outputDirectory)
    {
        Require(window.Words.Count == 10, "The dialog must show every word.");
        Require(!((Button)window.FindName("SaveButton")).IsEnabled, "The dialog must wait for a selection.");
        Require(window.FindName("ScopeBox") is null, "Teach asks for no language: a fix applies in every language.");
        var chips = Descendants((ItemsControl)window.FindName("WordList")).OfType<ToggleButton>().ToList();
        Require(chips.Count == 10, "Every word must be a chip.");
        Require(chips.All(chip => chip.Focusable && AutomationPeer(chip).GetName().Length > 0), "Every word must be a focusable, named chip.");
        Capture(window, outputDirectory, "teach-no-selection.png");
        return chips;
    }

    private static void VerifyMouseSelection(TeachWindow window, List<ToggleButton> chips, string outputDirectory)
    {
        var save = (Button)window.FindName("SaveButton");
        var desired = (TextBox)window.FindName("DesiredBox");
        Click(chips[3]);
        Require(window.Words.Count(word => word.IsSelected) == 1, "One click must select one word.");
        Require(desired.Text == "model" && save.IsEnabled, "One click must prefill the selected word.");
        Capture(window, outputDirectory, "teach-one-word.png");

        Click(chips[5]);
        Require(Selection(window).SequenceEqual([3, 4, 5]), "A second click must select the contiguous range.");
        Require(desired.Text == "model view model", "A second click must prefill the contiguous range.");
        Require(chips.Select(chip => chip.IsChecked == true).SequenceEqual(window.Words.Select(word => word.IsSelected)), "Chips must mirror the selection.");
        desired.Text = "MVVM";
        Flush(window);
        Require((string)save.Content == "Save fix", "One pending fix must offer to save one fix.");
        Capture(window, outputDirectory, "teach-range-edited.png");

        Click(chips[4]);
        Require(Selection(window).SequenceEqual([4]), "A click inside the range must restart the selection.");
        Require(desired.Text == "MVVM", "A click inside the range must not overwrite a typed correction.");
        Click(chips[5]);
        Click(chips[6]);
        Click(chips[7]);
        Require(Selection(window).SequenceEqual([4, 5, 6, 7]), "Clicking word after word must keep growing the range.");
        Click(chips[7]);
        Require(Selection(window).SequenceEqual([4, 5, 6]), "Clicking an end word must remove it.");
        Capture(window, outputDirectory, "teach-long-range.png");
    }

    private static void VerifyKeyboardSelection(TeachWindow window, List<ToggleButton> chips)
    {
        PressEscape(window);
        Click(chips[1]);
        window.ExtendSelection(2);
        window.ExtendSelection(3);
        Require(Selection(window).SequenceEqual([1, 2, 3]), "Keyboard extension must grow the range.");

        PressEscape(window);
        Require(window.IsVisible, "Escape must clear the selection before closing.");
        Require(window.Words.All(word => !word.IsSelected), "Escape must clear the selection.");
        Require(!((Button)window.FindName("SaveButton")).IsEnabled, "Escape must leave nothing to save.");
    }

    // Several fixes for one sentence.
    private static void VerifySeveralFixes(TeachWindow window, List<ToggleButton> chips, string outputDirectory)
    {
        var save = (Button)window.FindName("SaveButton");
        var desired = (TextBox)window.FindName("DesiredBox");
        var add = (Button)window.FindName("AddFixButton");
        Click(chips[3]);
        Click(chips[5]);
        desired.Text = "MVVM";
        Flush(window);
        Click(add);
        const string Added = "Adding a fix must mark its words, clear the selection and spelling, and keep Save available.";
        Require(window.Fixes.Count == 1, $"{Added} There are {window.Fixes.Count} fixes.");
        Require(window.Words.Where(word => word.IsFixed).Select(word => word.Index).SequenceEqual([3, 4, 5]) && !chips[4].IsEnabled, $"{Added} Its words are not marked.");
        Require(desired.Text.Length == 0 && window.Words.All(word => !word.IsSelected), $"{Added} The selection or spelling stayed.");
        Require(save.IsEnabled && (string)save.Content == "Save fix", $"{Added} Save shows '{save.Content}' (enabled {save.IsEnabled}).");
        Capture(window, outputDirectory, "teach-one-fix.png");

        Click(chips[1]);
        Require(desired.Text == "app", "The next selection must prefill again after a fix was added.");
        desired.Text = "App";
        Flush(window);
        Require((string)save.Content == "Save 2 fixes", "A pending fix must count toward the fixes to save.");
        Click(add);
        Require(window.Fixes.Select(fix => fix.Entry).SequenceEqual([new VocabularyEntry("App"), new VocabularyEntry("MVVM")]),
            "Fixes must stay in sentence order.");
        Require(((ItemsControl)window.FindName("FixList")).Items.Count == 2, "Added fixes must be listed.");
        Require(((FrameworkElement)window.FindName("FixesPanel")).IsVisible, "Added fixes must be shown.");
        Capture(window, outputDirectory, "teach-two-fixes.png");
    }

    private static void VerifyOverlapAndRemoval(TeachWindow window, List<ToggleButton> chips, string outputDirectory)
    {
        var hint = (TextBlock)window.FindName("SelectionHint");
        window.ActivateWord(0);
        window.ActivateWord(4);
        Flush(window);
        Require(!((Button)window.FindName("AddFixButton")).IsEnabled, "A selection over fixed words must not be addable.");
        Require(hint.Text.Length > 0, "A selection over fixed words must say why it can't be added.");
        Capture(window, outputDirectory, "teach-overlap.png");
        PressEscape(window);
        Require(hint.Text.Length == 0, "Clearing the selection must clear the hint.");

        var remove = Descendants((ItemsControl)window.FindName("FixList")).OfType<Button>().ToList();
        Require(remove.Count == 2, "Every fix needs a remove button.");
        Require(remove.All(button => AutomationPeer(button).GetName().StartsWith("Remove fix", StringComparison.Ordinal)), "Every fix needs a named remove button.");
        Click(remove[0]);
        Require(window.Fixes.Count == 1, "Removing a fix must take it off the list.");
        Require(chips[1].IsEnabled && !window.Words[1].IsFixed, "Removing a fix must free its words.");
        Require((string)((Button)window.FindName("SaveButton")).Content == "Save fix", "Removing a fix must leave one fix to save.");
    }

    // The indexes of the selected words, in sentence order.
    private static IEnumerable<int> Selection(TeachWindow window) =>
        window.Words.Where(word => word.IsSelected).Select(word => word.Index);

    private static void VerifyRetryAndSave()
    {
        var attempts = new List<TaughtTerms>();
        var window = new TeachWindow(new FinalizedDictation(Sentence), taught =>
        {
            attempts.Add(taught);
            return attempts.Count == 1 ? "The phrases could not be saved. Check that the PrivateType folder is writable, then try again." : null;
        }) { ShowInTaskbar = false };
        Exception? failure = null;
        var outputDirectory = Path.Combine(Path.GetTempPath(), "live-dictation-layout-probe");
        window.ContentRendered += (_, _) => window.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                SaveTwiceThenOpenVocabulary(window, outputDirectory);
            }
            catch (Exception exception)
            {
                failure = exception;
                window.Close();
            }
        }, DispatcherPriority.ApplicationIdle);
        var result = window.ShowDialog();
        if (failure is not null)
            throw failure;
        Require(result == true, "A successful save must close the dialog with success.");
        Require(attempts.Count == 2, $"The failed save and the retry must each try to save once, not {attempts.Count} times in all.");
        Require(attempts.All(taught => taught.Entries.SequenceEqual([new VocabularyEntry("App"), new VocabularyEntry("MVVM")])),
            "Retry must save only the typed phrases.");
        // "app" -> "App" differs only in case, so only the MVVM fix keeps its heard wording.
        Require(attempts.All(taught => taught.Corrections.SequenceEqual([new VocabularyCorrection("model", "MVVM")])),
            "Each fix must remember the words it replaced, unless they differ only in case.");
        Require(window.OpensVocabularyAfterClose, "Open vocabulary must ask for the Vocabulary page.");
    }

    // The first save fails and the second succeeds, then the saved page opens Vocabulary.
    private static void SaveTwiceThenOpenVocabulary(TeachWindow window, string outputDirectory)
    {
        var desired = (TextBox)window.FindName("DesiredBox");
        var editPanel = (FrameworkElement)window.FindName("EditPanel");
        window.ActivateWord(3);
        desired.Text = "MVVM";
        Flush(window);
        Click((Button)window.FindName("AddFixButton"));

        // The second fix is still pending when Save is pressed, so Save adds it first.
        window.ActivateWord(1);
        desired.Text = "App";
        Flush(window);
        Click((Button)window.FindName("SaveButton"));
        var error = ((TextBlock)window.FindName("ErrorText")).Text;
        Require(window.IsVisible && editPanel.IsVisible, "A failed save must keep the dialog and the sentence.");
        Require(window.Fixes.Count == 2, "A failed save must keep the fixes.");
        Require(error.Length > 0 && !error.Contains("model", StringComparison.Ordinal), "A failed save must show a content-free error.");
        Capture(window, outputDirectory, "teach-save-error.png");
        Click((Button)window.FindName("SaveButton"));

        Require(((FrameworkElement)window.FindName("SavedPanel")).IsVisible && !editPanel.IsVisible, "A successful save must show the saved page.");
        Require(((TextBlock)window.FindName("SavedText")).Text == "Saved 2 fixes.", "A successful save must confirm how many fixes were saved.");
        Capture(window, outputDirectory, "teach-saved.png");
        Click((Button)window.FindName("OpenVocabularyButton"));
    }

    private static void PressEscape(Window window)
    {
        window.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, System.Windows.Input.Key.Escape)
        {
            RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent
        });
        Flush(window);
    }

    private static FrameworkElement Root(ContextMenu menu)
    {
        DependencyObject node = menu;
        while (VisualTreeHelper.GetParent(node) is { } parent)
            node = parent;
        return (FrameworkElement)node;
    }

    private static AutomationPeer AutomationPeer(UIElement element) =>
        UIElementAutomationPeer.CreatePeerForElement(element) ?? throw new InvalidOperationException("Missing automation peer.");

    private static void Click(ButtonBase button)
    {
        // A real click flips the toggle and then raises Click, which is where selection happens.
        if (button is ToggleButton toggle)
        {
            toggle.IsChecked = toggle.IsChecked != true;
            toggle.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        else
            ((IInvokeProvider)new ButtonAutomationPeer((Button)button).GetPattern(PatternInterface.Invoke)).Invoke();
        if (Window.GetWindow(button) is { } window)
            Flush(window);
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

    private static void Capture(FrameworkElement element, string directory, string name)
    {
        var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(element.ActualWidth)),
            Math.Max(1, (int)Math.Ceiling(element.ActualHeight)), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine(directory, name));
        encoder.Save(output);
    }

    private static void Flush(Window window)
    {
        window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
