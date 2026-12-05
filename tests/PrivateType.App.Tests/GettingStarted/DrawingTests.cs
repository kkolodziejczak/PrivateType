using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Xunit;
using PrivateType.App.GettingStarted;
using PrivateType.App.Tests.Licenses;

namespace PrivateType.App.Tests.GettingStarted;

// The walkthrough's drawn menus look like menus; a screen reader must not offer their rows as things to read or click.
[Collection(OpenedLinksCollection.Name)]
public sealed class DrawingTests
{
    [Fact]
    public void A_screen_reader_skips_a_drawing_and_its_rows()
    {
        var (children, isControl, isContent) = (default(List<AutomationPeer>?), true, true);
        OpenedLinks.While(() =>
        {
            var drawing = new Drawing { Children = { new TextBlock { Text = "Teach from last dictation…" } } };
            var peer = UIElementAutomationPeer.CreatePeerForElement(drawing);
            (children, isControl, isContent) = (peer.GetChildren(), peer.IsControlElement(), peer.IsContentElement());
        });

        Assert.Null(children);
        Assert.False(isControl);
        Assert.False(isContent);
    }
}
