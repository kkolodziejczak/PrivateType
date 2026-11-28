using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using Xunit;
using PrivateType.App.Speech;
using PrivateType.App.Tests.Licenses;

namespace PrivateType.App.Tests.Speech;

[Collection(OpenedLinksCollection.Name)]
public sealed class ModelSetupWindowTests
{
    [Fact]
    public void Read_the_terms_opens_the_model_license_over_https_in_the_default_browser()
    {
        var opened = OpenedLinks.While(() =>
        {
            var window = new ModelSetupWindow();
            ((IInvokeProvider)new HyperlinkAutomationPeer(window.ModelTermsLink)).Invoke();
            window.Close();
        });

        var link = Assert.Single(opened);
        Assert.Equal("https://creativecommons.org/licenses/by/4.0/", link.FileName);
        Assert.True(link.UseShellExecute);
    }

    [Fact]
    public void Each_step_shows_its_heading_footer_note_and_keys()
    {
        var steps = new List<(string Heading, string Footer, Visibility Download, Visibility DownloadAgain, string NextStep)>();
        OpenedLinks.While(() =>
        {
            var window = new ModelSetupWindow();
            void Record() => steps.Add((window.HeadingText.Text, window.FooterNoteText.Text, window.DownloadButton.Visibility, window.DownloadAgainButton.Visibility, window.NextStepText.Text));
            Record();
            window.ShowProgress(1, 10);
            Record();
            window.ShowProgress(10, 10);
            Record();
            window.ShowFailure("detail", SetupFailure.CheckFailed);
            Record();
            window.ShowFailure("detail", SetupFailure.DiskFull);
            Record();
            window.ShowFailure("detail", SetupFailure.ConnectionDropped);
            Record();
            window.ShowFailure("detail", SetupFailure.Unfinished);
            Record();
            window.CloseAfterSuccess();
        });

        Assert.Equal(
        new[]
        {
            (ModelSetupWindow.ReviewHeading, ModelSetupWindow.LocalProcessingNote, Visibility.Visible, Visibility.Collapsed, ModelSetupWindow.StartsOverNotice),
            (ModelSetupWindow.DownloadingHeading, ModelSetupWindow.QuitStopsDownloadNote, Visibility.Collapsed, Visibility.Collapsed, ModelSetupWindow.StartsOverNotice),
            (ModelSetupWindow.CheckingHeading, string.Empty, Visibility.Collapsed, Visibility.Collapsed, ModelSetupWindow.StartsOverNotice),
            (ModelSetupWindow.CheckFailedHeading, string.Empty, Visibility.Collapsed, Visibility.Visible, ModelSetupWindow.StartsOverNotice),
            (ModelSetupWindow.DiskFullHeading, string.Empty, Visibility.Collapsed, Visibility.Visible, ModelSetupWindow.DiskFullStep),
            (ModelSetupWindow.FailureHeading, string.Empty, Visibility.Collapsed, Visibility.Visible, ModelSetupWindow.StartsOverNotice),
            (ModelSetupWindow.FailureHeading, string.Empty, Visibility.Collapsed, Visibility.Visible, ModelSetupWindow.StartsOverNotice)
        }, steps);
    }

    [Fact]
    public void Each_step_shows_only_its_own_pane()
    {
        var panes = new List<(Visibility Review, Visibility Progress, Visibility Stopped, Visibility Bar, Visibility Checking)>();
        OpenedLinks.While(() =>
        {
            var window = new ModelSetupWindow();
            void Record() => panes.Add((window.ReviewPane.Visibility, window.ProgressPane.Visibility, window.StoppedPane.Visibility, window.ProgressBar.Visibility, window.CheckingPanel.Visibility));
            Record();
            window.ShowProgress(1, 10);
            Record();
            window.ShowProgress(10, 10);
            Record();
            window.ShowFailure("detail", SetupFailure.Unfinished);
            Record();
            window.CloseAfterSuccess();
        });

        const Visibility Shown = Visibility.Visible, Hidden = Visibility.Collapsed;
        Assert.Equal(
        new[]
        {
            (Shown, Hidden, Hidden, Hidden, Hidden),
            (Hidden, Shown, Hidden, Shown, Hidden),
            (Hidden, Shown, Hidden, Hidden, Shown),
            (Hidden, Hidden, Shown, Hidden, Hidden)
        }, panes);
    }
}
