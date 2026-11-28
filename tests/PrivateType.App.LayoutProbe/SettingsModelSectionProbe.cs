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

// General's MODEL section (General 1 · v2): where the model runs, what it runs on now, and when it unloads.
internal static class SettingsModelSectionProbe
{
    public static void Run(string outputDirectory)
    {
        VerifySection(outputDirectory);
        VerifySavesTheChosenAdapter();
        Console.WriteLine("PASS: General's Model section lists Automatic, Processor, and each adapter by name, says where the model runs, unloads after each dictation by default, saves the chosen adapter, and Settings has no Model page.");
    }

    private static void VerifySection(string outputDirectory)
    {
        var window = ProbeSettings.Window(PortableSettings.Default);
        window.Show();
        try
        {
            Flush(window);
            Require(window.FindName("ModelTab") is null && window.FindName("ModelPage") is null, "Settings has no Model page any more.");
            var devices = Find<ComboBox>(window, "ModelDeviceBox");
            var labels = devices.Items.Cast<ChoiceOption>().Select(choice => choice.Label).ToArray();
            Require(labels.SequenceEqual(["Automatic (fastest available)", "Processor", "Intel(R) UHD Graphics", "NVIDIA GeForce MX450"]),
                $"Run model on lists {string.Join(", ", labels)}.");
            Require(devices.SelectedValue as string == ModelDevices.Automatic, "Automatic is chosen by default.");
            Require(Find<TextBlock>(window, "ModelDeviceStatusText").Text == "Now running on: NVIDIA GeForce MX450 graphics card", "The status names the card the model runs on.");
            Require(Find<ComboBox>(window, "IdleTimeoutBox").SelectedValue is ModelIdleTimeouts.EachDictation, "New settings unload the model after each dictation.");
            Capture(window, devices, outputDirectory, "settings-model-section.png");
        }
        finally
        {
            window.Close();
        }
    }

    private static void VerifySavesTheChosenAdapter()
    {
        var window = ProbeSettings.Window(PortableSettings.Default);
        Exception? failure = null;
        window.ContentRendered += (_, _) => window.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                Find<ComboBox>(window, "ModelDeviceBox").SelectedValue = ModelDevices.Adapter("Intel(R) UHD Graphics");
                var save = Find<Button>(window, "SaveSettingsButton");
                ((IInvokeProvider)new ButtonAutomationPeer(save).GetPattern(PatternInterface.Invoke)).Invoke();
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
        Require(result == true && window.SavedSettings?.ModelDevice == "gpu:Intel(R) UHD Graphics", "Saving keeps the chosen integrated graphics.");
    }

    private static void Capture(Window window, FrameworkElement control, string directory, string name)
    {
        control.BringIntoView();
        Flush(window);
        var bitmap = new RenderTargetBitmap(Math.Max(1, (int)Math.Ceiling(window.ActualWidth)),
            Math.Max(1, (int)Math.Ceiling(window.ActualHeight)), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine(directory, name));
        encoder.Save(output);
    }

    private static T Find<T>(Window window, string name) where T : FrameworkElement =>
        window.FindName(name) as T ?? throw new InvalidOperationException($"Missing control {name}.");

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
