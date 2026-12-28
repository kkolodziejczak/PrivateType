using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PrivateType.App.Bubble;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;
using static ElementPlacement;

// What the bubble shows in each state, read from the drawn window and its visible elements.
internal static class BubbleStateProbe
{
    public static void Run()
    {
        VerifyReadyOpacity();
        VerifyColdStartCopy();
        VerifyRecordingFromReady();
        VerifyShownOnlyWhileDictating();
    }

    // With Show bubble "Only while dictating" nothing is on screen at rest; a dictation brings the card up centred
    // above the taskbar, its bottom edge staying put as the words make it taller, and it goes away again at rest.
    private static void VerifyShownOnlyWhileDictating()
    {
        var bubble = new DictationBubble();
        try
        {
            bubble.ShowReady(PortableSettings.Default, modelLoaded: true);
            Flush(bubble);
            Require(!bubble.IsVisible, "Shown only while dictating, the bubble is on screen at rest.");
            Require(!bubble.WatchesMouse, "Hidden, the bubble still watches every mouse move in Windows.");

            bubble.ShowRecording();
            bubble.ShowTranscript("Send the release notes.");
            Flush(bubble);
            var area = WorkArea(bubble);
            var bottom = bubble.Top + bubble.ActualHeight;
            var centre = bubble.Left + bubble.ActualWidth / 2;
            Require(bubble.IsVisible, "Shown only while dictating, the bubble did not appear for a dictation.");
            Require(bubble.WatchesMouse, "On screen, the bubble can't be dragged: it doesn't watch the mouse.");
            Require(Math.Abs(centre - (area.Left + area.Width / 2)) < 1, $"The dictating bubble's centre is {centre}, not the work area's {area.Left + area.Width / 2}.");
            Require(Math.Abs(bottom - (area.Bottom - 32)) < 1, $"The dictating bubble's bottom is {bottom}, not 32 above the work area's {area.Bottom}.");

            var shortHeight = bubble.ActualHeight;
            bubble.ShowTranscript(string.Join(' ', Enumerable.Repeat("Quick update on the release before the weekend.", 4)));
            Flush(bubble);
            Require(bubble.ActualHeight > shortHeight, "A longer transcript did not make the card taller.");
            Require(Math.Abs(bubble.Top + bubble.ActualHeight - bottom) < 1, $"The card grew downwards: its bottom moved from {bottom} to {bubble.Top + bubble.ActualHeight}.");

            bubble.ShowReady(PortableSettings.Default, modelLoaded: true);
            Flush(bubble);
            Require(!bubble.IsVisible, "Shown only while dictating, the bubble stayed on screen after returning to rest.");
            Require(!bubble.WatchesMouse, "Hidden again after a dictation, the bubble still watches every mouse move in Windows.");

            // A second dictation is placed from the bubble's own size, not the last card's left over while hidden.
            bubble.ShowRecording();
            Flush(bubble);
            Require(Math.Abs(bubble.Left + bubble.ActualWidth / 2 - (area.Left + area.Width / 2)) < 1,
                $"The second dictation's bubble is centred at {bubble.Left + bubble.ActualWidth / 2}, not {area.Left + area.Width / 2}.");
            bubble.ShowReady(PortableSettings.Default, modelLoaded: true);
            Flush(bubble);

            // Back to Always, the round bubble sits where it rests by default: its own height, 32 above the taskbar.
            bubble.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
            Flush(bubble);
            Require(bubble.IsVisible && bubble.ActualHeight < 100, $"Back to Always, the bubble is {bubble.ActualHeight} tall, not the round bubble.");
            Require(Math.Abs(bubble.Top + bubble.ActualHeight - (area.Bottom - 32)) < 1,
                $"Back to Always, the round bubble's bottom is {bubble.Top + bubble.ActualHeight}, not 32 above the taskbar at {area.Bottom}.");
        }
        finally
        {
            bubble.Close();
        }

        Console.WriteLine("PASS: Shown only while dictating, the bubble is hidden at rest, appears centred 32 px above the taskbar while dictating, grows upwards, and hides again.");
    }

    // The work area of the screen the bubble is on, in the bubble's own units.
    private static Rect WorkArea(Window window)
    {
        var screen = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(window).Handle).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(window);
        return new Rect(screen.Left / dpi.DpiScaleX, screen.Top / dpi.DpiScaleY, screen.Width / dpi.DpiScaleX, screen.Height / dpi.DpiScaleY);
    }

    // Without a model the outline key is drawn fully opaque. With one the resting key is dimmed, and only the key:
    // the card that replaces it when dictation starts is drawn fully opaque again.
    private static void VerifyReadyOpacity()
    {
        var unloaded = OpaquestPixel(bubble => bubble.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: false));
        var loaded = OpaquestPixel(bubble => bubble.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true));
        var card = OpaquestPixel(bubble =>
        {
            bubble.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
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
                bubble.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: false);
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
            bubble.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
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
