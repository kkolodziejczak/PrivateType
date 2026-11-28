using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PrivateType.App.Settings;
using PrivateType.App;
using PrivateType.Core.Settings;
using PrivateType.Core.Vocabulary;

internal static class ImportProbe
{
    public static void Run(string outputDirectory)
    {
        var root = Path.Combine(Path.GetTempPath(), $"privatetype-import-probe-{Guid.NewGuid():N}");
        try
        {
            var release = Path.Combine(root, "PrivateType 1.3.0");
            new PortableSettingsStore(Path.Combine(release, "app", "data")).Save(PortableSettings.Default with
            {
                Vocabulary = [new VocabularyEntry("WireGuard")],
                StartWithWindows = true
            });
            var empty = Path.Combine(root, "Photos");
            Directory.CreateDirectory(empty);

            VerifyPrompt(outputDirectory, release);
            VerifySettingsImport(outputDirectory, release, empty);
            VerifyNotice(outputDirectory);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }

        Console.WriteLine("PASS: The import prompt names the earlier copy and its folder, opens with Import focused so Enter imports, and answers Start fresh to Esc and ×; Settings imports a chosen copy for review, refuses a folder without settings, and shows the review notice.");
    }

    private static void VerifyPrompt(string outputDirectory, string release)
    {
        var copy = EarlierCopyFinder.FromChosenFolder(release) ?? throw new InvalidOperationException("The probe copy must be found.");
        var prompt = new ImportSettingsPromptWindow(copy) { ShowInTaskbar = false, ShowActivated = false };
        prompt.Show();
        try
        {
            Flush(prompt);
            var source = (TextBlock)prompt.FindName("SourceText");
            Require(source.Text == $"Found PrivateType (version unknown) in {release}.", $"The prompt must name the copy and its folder; got '{source.Text}'.");
            Require(source.TranslatePoint(new Point(source.ActualWidth, 0), prompt).X <= prompt.ActualWidth, "The source line must fit.");
            Capture(prompt, outputDirectory, "import-prompt.png");
        }
        finally
        {
            prompt.Close();
        }

        // Each answer on a fresh prompt, as the user gives it: Enter on the key that has focus when it opens, Esc, and ×.
        Require(Answer(copy, prompt => Press(prompt, VkReturn)) == true, "Enter on the prompt as it opens must import.");
        Require(Answer(copy, prompt => Press(prompt, VkEscape)) == false, "Esc must mean Start fresh.");
        Require(Answer(copy, prompt => Click(prompt, TitleBarClose(prompt))) == false, "The title bar's × must mean Start fresh.");
    }

    // Shows a fresh prompt as a dialog, checks Import has keyboard focus once it is up, then answers it.
    private static bool? Answer(EarlierCopy copy, Action<ImportSettingsPromptWindow> answer)
    {
        var prompt = new ImportSettingsPromptWindow(copy) { ShowInTaskbar = false };
        Exception? failure = null;
        prompt.ContentRendered += (_, _) => prompt.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                prompt.Activate();
                Flush(prompt);
                Require(((Button)prompt.FindName("ImportButton")).IsKeyboardFocused, "Import settings must have keyboard focus when the prompt opens.");
                answer(prompt);
                Flush(prompt);
                Require(!prompt.IsVisible, "The prompt stayed open after the answer.");
            }
            catch (Exception exception)
            {
                failure = exception;
                prompt.Close();
            }
        }, DispatcherPriority.ApplicationIdle);
        var result = prompt.ShowDialog();
        if (failure is not null)
            throw failure;
        return result;
    }

    private const int VkReturn = 0x0D, VkEscape = 0x1B, WmKeyDown = 0x0100;

    // Through the window's message queue, so the key takes the same route as a real key press: to the focused key,
    // and to the access keys that make a cancel button answer Esc.
    private static void Press(Window window, int virtualKey)
    {
        if (!PostMessageW(new System.Windows.Interop.WindowInteropHelper(window).Handle, WmKeyDown, virtualKey, 1))
            throw new InvalidOperationException("Could not post the key press to the prompt.");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool PostMessageW(nint window, int message, nint wParam, nint lParam);

    // The × in the title bar, not the Start fresh key in the footer.
    private static Button TitleBarClose(Window window) =>
        Descendants(window).OfType<Button>().Single(button => (string)button.Content == "×");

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

    private static void VerifySettingsImport(string outputDirectory, string release, string empty)
    {
        var window = Create(notice: null);
        var folders = new Queue<string?>([empty, release]);
        window.ChooseCopyFolder = () => folders.Dequeue();
        EarlierCopy? confirmed = null;
        window.ConfirmImport = copy => { confirmed = copy; return true; };
        Exception? failure = null;
        window.ContentRendered += (_, _) => window.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                var scroll = (ScrollViewer)window.FindName("SettingsScrollViewer");
                scroll.ScrollToBottom();
                Flush(window);
                var button = (Button)window.FindName("ImportFromCopyButton");
                Require(button.IsVisible, "Other copies must offer the import button at the bottom of General.");
                Capture(window, outputDirectory, "settings-other-copies.png");

                Click(window, button);
                Require(((TextBlock)window.FindName("ValidationText")).Text.StartsWith("No PrivateType settings were found", StringComparison.Ordinal) && window.IsVisible,
                    "A folder without settings must be refused with a reason.");
                Click(window, button);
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
        Require(result == false && confirmed is not null && window.ImportedFrom == confirmed, "Confirming must close Settings with the chosen copy.");
        Require(window.ImportedSettings is { StartWithWindows: false } imported && imported.Vocabulary.Single().Phrase == "WireGuard",
            "The imported settings must carry the copy's vocabulary and keep this copy's Windows startup choice.");
    }

    private static void VerifyNotice(string outputDirectory)
    {
        var window = Create("Showing settings from PrivateType 1.3. Choose Save changes to use them.");
        window.ShowActivated = false;
        window.Show();
        try
        {
            Flush(window);
            Require(((TextBlock)window.FindName("ValidationText")).Text.StartsWith("Showing settings from PrivateType 1.3", StringComparison.Ordinal),
                "Reopened Settings must say the values came from the earlier copy.");
            Capture(window, outputDirectory, "settings-import-review.png");
        }
        finally
        {
            window.Close();
        }
    }

    private static SettingsWindow Create(string? notice) => ProbeSettings.Window(PortableSettings.Default, notice: notice);

    private static void Click(Window window, Button button)
    {
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();
        Flush(window);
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
