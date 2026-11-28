using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Navigation;
using PrivateType.Core;

namespace PrivateType.App;

// First run: accept the model's terms and download it, then wait while the file is checked.
public partial class ModelSetupWindow : Window
{
    internal const string ReviewHeading = "Download the speech model";
    internal const string DownloadingHeading = "Downloading the speech model";
    internal const string CheckingHeading = "Checking the download";
    internal const string QuitAction = "Quit PrivateType";
    internal const string FailureHeading = "Download interrupted";
    internal const string DroppedConnectionCause = "The connection dropped before the model finished downloading.";
    internal const string UnfinishedDownloadCause = "The model didn't finish downloading.";
    internal const string StartsOverNotice = "Nothing was kept, so the download starts from the beginning.";
    // The whole file arrived but isn't the published model: it failed the check.
    internal const string CheckFailedHeading = "The download didn't pass the check";
    internal const string CheckFailedCause = "The file arrived, but it doesn't match the published model, so it wasn't used.";
    // A full disk: downloading again can't help until there is room.
    internal const string DiskFullHeading = "Not enough free space";
    internal const string DiskFullStep = "Free up space, then download again.";
    internal const string CheckingFileName = "Checking the file";
    internal const string SharedStorageNotice = "The model file stays on this computer and is shared by PrivateType versions on this Windows account.";
    internal const string PortableStorageNotice = "The model file stays in this copy's app\\models folder and isn't shared with other PrivateType versions.";
    internal const string LocalProcessingNote = "Your voice is processed on this computer.";
    internal const string QuitStopsDownloadNote = "Quitting stops the download.";
    private static readonly SpeechModelDefinition Model = SpeechModelCatalog.Parakeet;
    private SetupView? shownView;
    private SetupFailure failure;
    private string failureCause = string.Empty;
    private bool completed;

    public ModelSetupWindow() : this(ModelStorageMode.Shared)
    {
    }

    internal ModelSetupWindow(ModelStorageMode storageMode)
    {
        InitializeComponent();
        StorageNoticeText.Text = StorageNotice(storageMode);
        SizeText.Text = Size;
        LicenseNameText.Text = Model.LicenseName;
        ModelTermsLink.NavigateUri = Model.LicenseUri;
        ModelTermsLink.ToolTip = $"Open the {Model.LicenseName} terms in your default browser";
        ModelIdText.Text = Model.DisplayName;
        ProgressModelText.Text = Model.DisplayName;
        TermsText.Text = $"I accept the {Model.LicenseName} terms for Parakeet";
        CheckingText.SetValue(AutomationProperties.NameProperty, CheckingFileName);
        ShowView(SetupView.Review);
        Closing += (_, _) => { if (!completed) CancelRequested?.Invoke(); };
    }

    public event Action? CancelRequested;
    public event Action? DownloadRequested;

    // The download size as a table value: "681 MiB".
    internal static string Size => $"{Model.Manifest.ExpectedBytes / 1024d / 1024d:F0} MiB";

    internal static string StorageNotice(ModelStorageMode mode)
        => mode == ModelStorageMode.Portable ? PortableStorageNotice : SharedStorageNotice;

    internal static ProcessStartInfo ModelTermsBrowserStartInfo() => new(Model.LicenseUri.AbsoluteUri) { UseShellExecute = true };

    public void ShowProgress(long downloaded, long total)
    {
        // One phase at a time: the download counts up, then the finished file is checked before first use.
        var checking = total > 0 && downloaded >= total;
        ShowView(checking ? SetupView.Checking : SetupView.Downloading);
        ProgressAmountText.Text = $"{Mebibytes(downloaded)} of {Mebibytes(total)} MiB";
        // Checking has no measurable progress, so it has no bar: what is done, with a tick, and what is under way, in words.
        DownloadedText.Text = $"{Mebibytes(total)} MiB downloaded";
        ProgressBar.Value = total == 0 ? 0 : Math.Min(100, downloaded * 100d / total);
        ProgressBar.SetValue(AutomationProperties.NameProperty, checking ? CheckingFileName : ProgressAmountText.Text);
    }

    private static string Mebibytes(long bytes) => $"{bytes / 1024d / 1024d:F0}";

    // A dropped connection is told apart from other failures by the network exceptions in the chain.
    internal static bool IsDroppedConnection(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is System.Net.Sockets.SocketException or System.Net.Http.HttpRequestException or System.Net.Http.HttpIOException)
                return true;
        }

        return false;
    }

    // The provisioner throws InvalidDataException for a file that doesn't match the pinned size and hash.
    internal static SetupFailure Classify(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is InvalidDataException)
                return SetupFailure.CheckFailed;
            if (current is IOException { HResult: DiskFullHResult or HandleDiskFullHResult })
                return SetupFailure.DiskFull;
        }

        return IsDroppedConnection(exception) ? SetupFailure.ConnectionDropped : SetupFailure.Unfinished;
    }

    // ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL as HRESULTs.
    private const int DiskFullHResult = unchecked((int)0x80070070);
    private const int HandleDiskFullHResult = unchecked((int)0x80070027);

    // The drive is where the model is kept ("C:\"), named when the disk is full as "drive C".
    public void ShowFailure(Exception exception, string? drive = null) => ShowFailure(exception.Message, Classify(exception), drive);

    // The plain cause and what Download again does lead; the system's message follows as a quieter, selectable detail.
    internal void ShowFailure(string message, SetupFailure kind, string? drive = null)
    {
        failure = kind;
        failureCause = kind switch
        {
            SetupFailure.ConnectionDropped => DroppedConnectionCause,
            SetupFailure.CheckFailed => CheckFailedCause,
            SetupFailure.DiskFull => string.IsNullOrEmpty(drive) ? $"The model needs {Size} of free space." : $"The model needs {Size} on drive {drive.TrimEnd('\\').TrimEnd(':')}.",
            _ => UnfinishedDownloadCause
        };
        FailureDetailText.Text = message;
        // A different failure is a new heading, announced again.
        shownView = null;
        ShowView(SetupView.Failed);
    }

    // The one place that decides what each view shows: the heading, the pane, and the footer.
    private void ShowView(SetupView view)
    {
        var changed = shownView != view;
        shownView = view;
        HeadingText.Text = view switch
        {
            SetupView.Review => ReviewHeading,
            SetupView.Downloading => DownloadingHeading,
            SetupView.Checking => CheckingHeading,
            _ => failure switch
            {
                SetupFailure.CheckFailed => CheckFailedHeading,
                SetupFailure.DiskFull => DiskFullHeading,
                _ => FailureHeading
            }
        };
        ReviewPane.Visibility = Shown(view == SetupView.Review);
        ProgressPane.Visibility = Shown(view is SetupView.Downloading or SetupView.Checking);
        StoppedPane.Visibility = Shown(view == SetupView.Failed);
        ProgressAmountText.Visibility = Shown(view == SetupView.Downloading);
        ProgressBar.Visibility = Shown(view == SetupView.Downloading);
        ProgressNextText.Visibility = Shown(view == SetupView.Downloading);
        CheckingPanel.Visibility = Shown(view == SetupView.Checking);
        StatusText.Text = failureCause;
        NextStepText.Text = failure == SetupFailure.DiskFull ? DiskFullStep : StartsOverNotice;
        FooterNoteText.Text = view switch
        {
            SetupView.Review => LocalProcessingNote,
            SetupView.Downloading => QuitStopsDownloadNote,
            _ => string.Empty
        };
        DownloadButton.Visibility = Shown(view == SetupView.Review);
        DownloadAgainButton.Visibility = Shown(view == SetupView.Failed);
        // Alone in the footer, Quit's text ends where a key's face would, so the right edge holds still between steps.
        var quitIsLast = view is SetupView.Downloading or SetupView.Checking;
        QuitButton.Margin = new Thickness(0, 0, quitIsLast ? -QuitButton.Padding.Right : 0, 0);
        ShowDownloadReadiness();
        if (!changed)
            return;
        UIElementAutomationPeer.CreatePeerForElement(HeadingText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        // Work under way breathes: the bar while it fills, the words while the file is checked. Nothing moves with animations off.
        if (view == SetupView.Downloading)
            CalmMotion.Breathe(ProgressBar, full: 1, low: 0.75);
        else
            CalmMotion.Still(ProgressBar, 1);
        if (view == SetupView.Checking)
            CalmMotion.Breathe(CheckingText, full: 1, low: 0.6);
        else
            CalmMotion.Still(CheckingText, 1);
    }

    private static Visibility Shown(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    public void CloseAfterSuccess() { completed = true; Close(); }

    // Download again needs no new consent: the terms were accepted before the failed download.
    private void Download(object sender, RoutedEventArgs e) => DownloadRequested?.Invoke();
    private void TermsChanged(object sender, RoutedEventArgs e) => ShowDownloadReadiness();

    // Download waits for the ticked terms, and says so under the box while it waits.
    private void ShowDownloadReadiness()
    {
        DownloadButton.IsEnabled = TermsCheckBox.IsChecked == true;
        DownloadReasonText.Visibility = Shown(!DownloadButton.IsEnabled);
    }

    private void OpenModelTerms(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(ModelTermsBrowserStartInfo());
        e.Handled = true;
    }

    private void Quit(object sender, RoutedEventArgs e) => CancelRequested?.Invoke();
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
    private void DragWindow(object sender, System.Windows.Input.MouseButtonEventArgs e) { if (e.LeftButton == System.Windows.Input.MouseButtonState.Pressed) DragMove(); }
}

internal enum SetupView
{
    Review,
    Downloading,
    Checking,
    Failed
}

internal enum SetupFailure
{
    Unfinished,
    ConnectionDropped,
    CheckFailed,
    DiskFull
}
