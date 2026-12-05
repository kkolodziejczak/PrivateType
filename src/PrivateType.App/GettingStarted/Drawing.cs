using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace PrivateType.App.GettingStarted;

// A picture made of controls, such as the walkthrough's drawn menus. A screen reader skips it and everything in it:
// the text beside it says what it shows, and its menu rows can't be clicked.
internal sealed class Drawing : Grid
{
    protected override AutomationPeer OnCreateAutomationPeer() => new DrawingPeer(this);

    private sealed class DrawingPeer(Drawing owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override List<AutomationPeer>? GetChildrenCore() => null;

        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;
    }
}
