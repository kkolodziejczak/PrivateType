using System.Windows;
using System.Windows.Controls;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using PrivateType.App.Interop;

namespace PrivateType.App.Bubble;

// The tray icon's menu: the bubble's own menu (FormStyles' AppMenu), opened where the pointer is, so the two look alike by
// construction. It has the bubble menu's entries too, since with Show bubble "Only while dictating" the bubble isn't there.
internal sealed class TrayMenu
{
    private static readonly ResourceDictionary Styles = new() { Source = new Uri("/PrivateType;component/Styles/FormStyles.xaml", UriKind.Relative) };
    private Window? anchor;

    public TrayMenu(string version, Action history, Action teach, Action vocabulary, Action settings, Action copyHeld, Action quit)
    {
        Menu = new ContextMenu { Style = (Style)Styles["AppMenu"], Placement = PlacementMode.MousePoint };
        Add(version, enabled: false);
        Status = Add("Starting…", enabled: false);
        Menu.Items.Add(new Separator());
        History = Add("Recent dictations…", enabled: false, history);
        Teach = Add("Teach from last dictation…", enabled: false, teach);
        Vocabulary = Add("Vocabulary…", enabled: false, vocabulary);
        Settings = Add("Settings…", enabled: false, settings);
        CopyHeld = Add(DictationApplication.CopyHeldTrayText, enabled: true, copyHeld);
        CopyHeld.Visibility = Visibility.Collapsed;
        Menu.Items.Add(new Separator());
        Add("Quit", enabled: true, quit);
        Menu.Closed += (_, _) => anchor?.Hide();
    }

    internal ContextMenu Menu { get; }
    private MenuItem Status { get; }
    public MenuItem History { get; }
    public MenuItem Teach { get; }
    public MenuItem Vocabulary { get; }
    public MenuItem Settings { get; }
    // The keyboard's way to the bubble's Copy, since the bubble never takes focus. It is there only while a notice holds the text.
    public MenuItem CopyHeld { get; }

    // A status worth reading (starting, model setup, a problem), or null to hide the row while dictation just works.
    public void ShowStatus(string? status)
    {
        Status.Header = status;
        System.Windows.Automation.AutomationProperties.SetName(Status, status ?? string.Empty);
        Status.Visibility = status is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // A menu opened from the tray belongs to a window of ours that has the focus, so a click elsewhere or Esc closes it
    // and the arrow keys move through it. The window is invisible and one pixel wide.
    public void Open()
    {
        anchor ??= new Window
        {
            Width = 1, Height = 1, Left = -32000, Top = -32000, WindowStyle = WindowStyle.None, AllowsTransparency = true,
            Background = System.Windows.Media.Brushes.Transparent, ShowInTaskbar = false, Topmost = true, Title = "PrivateType menu"
        };
        anchor.Show();
        NativeMethods.SetForegroundWindow(new WindowInteropHelper(anchor).Handle);
        Menu.PlacementTarget = anchor;
        Menu.IsOpen = true;
    }

    private MenuItem Add(string header, bool enabled, Action? click = null)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        System.Windows.Automation.AutomationProperties.SetName(item, header.TrimEnd('…'));
        if (click is not null)
            item.Click += (_, _) => click();
        Menu.Items.Add(item);
        return item;
    }
}
