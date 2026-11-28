using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PrivateType.App.Bubble;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;

// What the bubble shows in each state, read from the drawn window and its visible elements.
internal static class BubbleStateProbe
{
    public static void Run()
    {
        VerifyReadyOpacity();
        VerifyColdStartCopy();
        VerifyRecordingFromReady();
    }

    // Without a model the outline key is drawn fully opaque. With one the resting key is dimmed, and only the key:
    // the card that replaces it when dictation starts is drawn fully opaque again.
    private static void VerifyReadyOpacity()
    {
        var unloaded = OpaquestPixel(bubble => bubble.ShowReady(PortableSettings.Default, modelLoaded: false));
        var loaded = OpaquestPixel(bubble => bubble.ShowReady(PortableSettings.Default, modelLoaded: true));
        var card = OpaquestPixel(bubble =>
        {
            bubble.ShowReady(PortableSettings.Default, modelLoaded: true);
            bubble.ShowRecording();
        });

        Require(unloaded == 255, $"The resting key without a model is drawn at alpha {unloaded}, not opaque.");
        Require(loaded < 255, $"The resting key with a model is drawn at alpha {loaded}, not dimmed.");
        Require(card == 255, $"After a dimmed resting key, the recording card is drawn at alpha {card}, not opaque.");
        Console.WriteLine($"PASS: The resting key is drawn opaque without a model and dimmed (alpha {loaded}) with one, and the card that follows the dimmed key is opaque.");
    }

    private static byte OpaquestPixel(Action<DictationBubble> show)
    {
        var bubble = new DictationBubble();
        try
        {
            show(bubble);
            Flush(bubble);
            return Drawing.Of(bubble).OpaquestAlpha();
        }
        finally
        {
            bubble.Close();
        }
    }

    // A first dictation while the model loads names the wait; holding the shortcut is asked for only in hold mode.
    private static void VerifyColdStartCopy()
    {
        foreach (var toggleMode in new[] { false, true })
        {
            var bubble = new DictationBubble();
            try
            {
                bubble.ShowReady(PortableSettings.Default, modelLoaded: false);
                bubble.ShowModelLoading(toggleMode);
                Flush(bubble);
                var mode = toggleMode ? "toggle" : "hold";
                var title = StateLine(bubble);
                Require(title == "Loading the model", $"The cold-start card in {mode} mode reads '{title}'.");
                var hint = Find<TextBlock>(bubble, "Hint");
                Require(Shows(bubble, hint), $"The cold-start hint in {mode} mode is not visible.");
                Require(hint.Text.Contains("Keep holding", StringComparison.Ordinal) != toggleMode && hint.Text.Contains("Listening starts", StringComparison.Ordinal),
                    $"The cold-start hint in {mode} mode reads '{hint.Text}'.");
            }
            finally
            {
                bubble.Close();
            }
        }

        Console.WriteLine("PASS: A cold start shows 'Loading the model' with a visible 'Keep holding' hint in hold mode and a hint without it in toggle mode.");
    }

    // The ready key is up when dictation starts; a recording presentation with a preview replaces it with the card,
    // as the app applies it.
    private static void VerifyRecordingFromReady()
    {
        const string Preview = "Send the release notes to the team.";
        var bubble = new DictationBubble();
        try
        {
            bubble.ShowReady(PortableSettings.Default, modelLoaded: true);
            Flush(bubble);
            Require(Shows(bubble, Find<FrameworkElement>(bubble, "RestLayer")), "The ready key must be up before dictation starts.");

            var shown = BubblePresentationMapper.Map(new DictationPresentation(DictationState.Recording, Preview, null, 0.4));
            Require(shown.Kind == BubblePresentationKind.Recording, $"A recording presentation maps to {shown.Kind}.");
            bubble.ShowRecording();
            bubble.ShowTranscript(shown.Text);
            Flush(bubble);

            var transcript = Find<TextBlock>(bubble, "Transcript");
            Require(!Find<FrameworkElement>(bubble, "RestLayer").IsVisible, "The ready key stays up while recording.");
            Require(StateLine(bubble) == "Listening" && Shows(bubble, Find<FrameworkElement>(bubble, "WaveformBars")),
                $"The recording card reads '{StateLine(bubble)}' and must show Listening beside the meter.");
            Require(Shows(bubble, transcript) && transcript.Text == Preview, $"The preview is not visible: '{transcript.Text}', visible {transcript.IsVisible}.");
        }
        finally
        {
            bubble.Close();
        }

        Console.WriteLine("PASS: A recording presentation over the ready key shows the Listening card, the meter, and the preview text.");
    }

    // The slim state line over the card's words, with the card itself visible.
    private static string StateLine(DictationBubble bubble)
    {
        var word = (System.Windows.Documents.Run)bubble.FindName("StateWord");
        var line = (TextBlock)word.Parent;
        return Shows(bubble, Find<FrameworkElement>(bubble, "Card")) && Shows(bubble, line) ? word.Text : "(hidden)";
    }

    // Visible, with a size, and inside the window.
    private static bool Shows(Window window, FrameworkElement element)
    {
        if (!element.IsVisible || element.ActualWidth <= 0 || element.ActualHeight <= 0)
            return false;
        var origin = element.TranslatePoint(new Point(), window);
        return origin.X >= 0 && origin.Y >= 0 && origin.X + element.ActualWidth <= window.ActualWidth + 1 && origin.Y + element.ActualHeight <= window.ActualHeight + 1;
    }

    private static T Find<T>(Window window, string name) where T : FrameworkElement =>
        window.FindName(name) as T ?? throw new InvalidOperationException($"Missing element {name}.");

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

// A window as it is drawn, pixel by pixel (premultiplied BGRA at 96 dpi).
internal sealed record Drawing(int Width, int Height, byte[] Pixels)
{
    public static Drawing Of(Window window)
    {
        var width = Math.Max(1, (int)Math.Ceiling(window.ActualWidth));
        var height = Math.Max(1, (int)Math.Ceiling(window.ActualHeight));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        return new Drawing(width, height, pixels);
    }

    public byte OpaquestAlpha()
    {
        byte alpha = 0;
        for (var index = 3; index < Pixels.Length; index += 4)
            alpha = Math.Max(alpha, Pixels[index]);
        return alpha;
    }

    public bool LooksLike(Drawing other) => Width == other.Width && Height == other.Height && Pixels.AsSpan().SequenceEqual(other.Pixels);
}
