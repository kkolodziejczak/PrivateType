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
        });

        var link = Assert.Single(opened);
        Assert.Equal("https://creativecommons.org/licenses/by/4.0/", link.FileName);
        Assert.True(link.UseShellExecute);
    }
}
