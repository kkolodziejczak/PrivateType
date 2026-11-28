using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PrivateType.App.Settings;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;

// The Vocabulary page (Vocabulary 1 · v1): one list for every language, corrections, and packs.
internal static class SettingsVocabularyProbe
{
    public static void Run(string outputDirectory)
    {
        VerifyEmptyAndTabs(outputDirectory);
        VerifyPopulated(outputDirectory);
        VerifyValidationAndSave();
        Console.WriteLine("PASS: Settings tabs switch pages; Vocabulary opens directly, has no language, strength, or model banner, shows empty and populated lists, scrolls with fixed actions, and saves validated phrases and corrections.");
    }

    private static void VerifyEmptyAndTabs(string outputDirectory)
    {
        var window = ProbeSettings.Window(PortableSettings.Default);
        window.Show();
        try
        {
            Flush(window);
            var general = (FrameworkElement)window.FindName("GeneralPage");
            var vocabulary = (FrameworkElement)window.FindName("VocabularyPage");
            var tab = (RadioButton)window.FindName("VocabularyTab");
            Require(general.IsVisible && !vocabulary.IsVisible, "Settings must open on General by default.");
            Require(new RadioButtonAutomationPeer(tab).GetName() == "Vocabulary settings", "Tabs need accessible names.");

            tab.IsChecked = true;
            Flush(window);
            Require(!general.IsVisible && vocabulary.IsVisible, "The Vocabulary tab must show the vocabulary page.");
            Require(((Border)window.FindName("VocabularyEmptyState")).IsVisible, "An empty vocabulary must show the empty state.");
            foreach (var removed in new[] { "VocabularyScopeBox", "VocabularyStrengthBox", "BoostNoticeText", "ShowAllPacksBox" })
                Require(window.FindName(removed) is null, $"{removed} is gone: vocabulary is the same in every language.");
            Require(((TextBlock)window.FindName("VocabularyStoredText")).Text == "0 of 1,000 phrases stored.", "The footer counts stored phrases.");
            VerifyContained(window, (FrameworkElement)window.FindName("SaveSettingsButton"));
            Capture(window, outputDirectory, "settings-vocabulary-empty.png");
        }
        finally
        {
            window.Close();
        }
    }

    private static void VerifyPopulated(string outputDirectory)
    {
        var entries = new List<VocabularyEntry>
        {
            new("PrivateType"),
            new("Kubernetes"),
            new("Żółć i źdźbło w długiej frazie z polskimi znakami diakrytycznymi oraz nazwą produktu PostgreSQL"),
            new("Wiesław")
        };
        entries.AddRange(Enumerable.Range(1, 14).Select(index => new VocabularyEntry($"Term {index:D2}")));
        var settings = PortableSettings.Default with
        {
            Vocabulary = entries,
            VocabularyCorrections = [new("free the printing", "3D printing"), new("fusion tree sixty", "Fusion 360")],
            VocabularyPacks = [new("Software development", true, ["GitHub", "TypeScript", "pull request", "CI pipeline"])]
        };
        var window = ProbeSettings.Window(settings, openVocabulary: true);
        window.Show();
        try
        {
            Flush(window);
            Require(((FrameworkElement)window.FindName("VocabularyPage")).IsVisible, "Opening from the Vocabulary action must select the vocabulary page.");
            var list = (ItemsControl)window.FindName("VocabularyList");
            Require(list.Items.Count == 18, "Every phrase is listed.");
            var boxes = Descendants(list).OfType<TextBox>().ToList();
            Require(boxes.All(box => box.ActualWidth > 200 && AutomationPeer(box).GetName() == "Vocabulary phrase"), "Phrase boxes need width and accessible names.");
            var corrections = (ItemsControl)window.FindName("CorrectionList");
            Require(corrections.Items.Count == 2 && !((FrameworkElement)window.FindName("CorrectionsEmptyState")).IsVisible, "Corrections are listed.");
            var correctionBoxes = Descendants(corrections).OfType<TextBox>().ToList();
            Require(correctionBoxes.Count == 4 && correctionBoxes.All(box => box.ActualWidth > 120 && AutomationPeer(box).GetName() is "Heard as" or "Write as"),
                "Correction rows need two named, usefully wide boxes.");
            Require(window.Vocabulary.PackItems.Single().Summary == "4 phrases", "A pack's line shows only how many phrases it holds.");
            Require(((TextBlock)window.FindName("VocabularyStoredText")).Text == "22 of 1,000 phrases stored.", "The footer counts phrases and pack phrases.");
            var scroll = (ScrollViewer)window.FindName("SettingsScrollViewer");
            Require(scroll.ScrollableWidth < 1, "Vocabulary must not overflow horizontally.");
            Require(scroll.ScrollableHeight > 0, "A long vocabulary must scroll.");
            Capture(window, outputDirectory, "settings-vocabulary-populated.png");

            scroll.ScrollToBottom();
            Flush(window);
            VerifyContained(window, (FrameworkElement)window.FindName("SaveSettingsButton"));
            VerifyContained(window, (FrameworkElement)window.FindName("ImportPackButton"));
            Capture(window, outputDirectory, "settings-vocabulary-bottom.png");
        }
        finally
        {
            window.Close();
        }
    }

    private static void VerifyValidationAndSave()
    {
        var window = ProbeSettings.Window(PortableSettings.Default);
        Exception? failure = null;
        window.ContentRendered += (_, _) => window.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                EditPastErrorsAndSave(window);
            }
            catch (Exception exception)
            {
                failure = exception;
                window.Close();
            }
        }, DispatcherPriority.ApplicationIdle);
        window.ShowDialog();
        if (failure is not null)
            throw failure;
        var saved = window.SavedSettings ?? throw new InvalidOperationException("Saved settings must carry normalized phrases, corrections, and the correction switch; nothing was saved.");
        Require(saved.Vocabulary.SequenceEqual([new VocabularyEntry("Duplicate"), new VocabularyEntry("WireGuard")]), "Saved settings must carry normalized phrases.");
        Require(saved.VocabularyCorrections.SequenceEqual([new VocabularyCorrection("wire guard", "WireGuard")]), "Saved settings must carry the corrections.");
        Require(!saved.CorrectAfterDictation, "Saved settings must carry the correction switch.");
    }

    // A duplicate phrase and then a half-filled correction each block saving; fixed, the third save goes through.
    private static void EditPastErrorsAndSave(SettingsWindow window)
    {
        var editor = window.Vocabulary;
        var validation = (TextBlock)window.FindName("ValidationText");
        editor.Add().Phrase = "Duplicate";
        editor.Add().Phrase = " Duplicate ";
        Click(window, "SaveSettingsButton");
        Require(window.IsVisible && ((RadioButton)window.FindName("VocabularyTab")).IsChecked == true,
            "A vocabulary error must keep Settings open on the Vocabulary page.");
        Require(validation.Text.Contains("twice", StringComparison.Ordinal), "The error must explain the duplicate.");
        Require(!validation.Text.Contains("Duplicate", StringComparison.Ordinal), "The error must not quote the phrase.");

        editor.Remove(editor.Rows.Last());
        editor.Add().Phrase = "WireGuard";
        editor.Add();

        var half = editor.AddCorrection();
        half.Heard = "wire guard";
        Click(window, "SaveSettingsButton");
        Require(window.IsVisible, "A half-filled correction must block saving.");
        Require(validation.Text.StartsWith("Correction:", StringComparison.Ordinal), "A half-filled correction must say the correction is the problem.");
        Require(!validation.Text.Contains("wire", StringComparison.Ordinal), "A half-filled correction's error must not quote its words.");
        half.Phrase = "WireGuard";
        editor.AddCorrection();
        editor.CorrectAfterDictation = false;
        Click(window, "SaveSettingsButton");
    }

    private static AutomationPeer AutomationPeer(UIElement element) =>
        UIElementAutomationPeer.CreatePeerForElement(element) ?? throw new InvalidOperationException("Missing automation peer.");

    private static void Click(Window window, string name)
    {
        var button = (Button)window.FindName(name);
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
        Flush(window);
    }

    private static void VerifyContained(Window window, FrameworkElement control)
    {
        var origin = control.TranslatePoint(new Point(), window);
        Require(control.IsVisible && origin.X >= 0 && origin.Y >= 0
            && origin.X + control.ActualWidth <= window.ActualWidth + 1
            && origin.Y + control.ActualHeight <= window.ActualHeight + 1,
            $"{control.Name} must remain visible inside the window.");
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
