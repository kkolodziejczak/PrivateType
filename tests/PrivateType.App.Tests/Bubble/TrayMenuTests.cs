using System.Windows;
using System.Windows.Controls;
using Xunit;
using PrivateType.App.Bubble;
using PrivateType.App.Tests.Licenses;

namespace PrivateType.App.Tests.Bubble;

// The menu is built on the app's test UI thread, which OpenedLinks owns.
[Collection(OpenedLinksCollection.Name)]
public sealed class TrayMenuTests
{
    // The bubble's entries, in the bubble's look, around the version and status that only the tray shows.
    [Fact]
    public void Lists_the_bubble_menu_entries_between_the_version_and_quit()
    {
        var rows = new List<(string Header, bool Enabled)>();
        OpenedLinks.While(() =>
        {
            var tray = NewMenu(new List<string>());
            rows.AddRange(tray.Menu.Items.OfType<MenuItem>().Where(item => item.Visibility == Visibility.Visible)
                .Select(item => ((string)item.Header, item.IsEnabled)));
        });

        Assert.Equal(
            [("PrivateType 2.0.0", false), ("Starting…", false), ("Recent dictations…", false), ("Teach from last dictation…", false),
             ("Vocabulary…", false), ("Settings…", false), ("Quit", true)],
            rows);
    }

    [Fact]
    public void Without_a_status_the_row_is_gone()
    {
        var rows = new List<string>();
        OpenedLinks.While(() =>
        {
            var tray = NewMenu(new List<string>());
            tray.ShowStatus(null);
            rows.AddRange(tray.Menu.Items.OfType<MenuItem>().Where(item => item.Visibility == Visibility.Visible).Select(item => (string)item.Header));
        });

        Assert.Equal(["PrivateType 2.0.0", "Recent dictations…", "Teach from last dictation…", "Vocabulary…", "Settings…", "Quit"], rows);
    }

    [Fact]
    public void Each_entry_does_what_it_says()
    {
        var chosen = new List<string>();
        OpenedLinks.While(() =>
        {
            var tray = NewMenu(chosen);
            foreach (var item in new[] { tray.History, tray.Teach, tray.Vocabulary, tray.Settings, tray.CopyHeld })
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            tray.Menu.Items.OfType<MenuItem>().Last().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        });

        Assert.Equal(["history", "teach", "vocabulary", "settings", "copy", "quit"], chosen);
    }

    private static TrayMenu NewMenu(List<string> chosen) => new("PrivateType 2.0.0",
        () => chosen.Add("history"), () => chosen.Add("teach"), () => chosen.Add("vocabulary"),
        () => chosen.Add("settings"), () => chosen.Add("copy"), () => chosen.Add("quit"));
}
