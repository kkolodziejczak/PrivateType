using System.Windows;
using System.Windows.Automation;
using Xunit;
using PrivateType.App.History;
using PrivateType.App.Tests.Licenses;
using PrivateType.Core.Dictation;
using PrivateType.Core.Settings;

namespace PrivateType.App.Tests.History;

// The empty list: what it shows, and the one sentence a screen reader reads for it.
[Collection(OpenedLinksCollection.Name)]
public sealed class DictationHistoryWindowTests
{
    [Fact]
    public void Off_history_says_so_and_where_to_turn_it_on()
    {
        var shown = EmptyList(DictationHistoryRetentions.Off, settings: null);

        Assert.Equal(DictationHistoryWindow.OffText, shown.Title);
        Assert.Equal(Visibility.Collapsed, shown.Keys);
        Assert.Equal($"{DictationHistoryWindow.OffText}.  {DictationHistoryWindow.OffStep}", shown.Spoken);
    }

    [Fact]
    public void Off_history_names_no_shortcut_even_when_one_is_known()
    {
        var shown = EmptyList(DictationHistoryRetentions.Off, PortableSettings.Default);

        Assert.Equal($"{DictationHistoryWindow.OffText}.  {DictationHistoryWindow.OffStep}", shown.Spoken);
    }

    [Fact]
    public void Empty_history_says_how_to_dictate_without_naming_an_unknown_shortcut()
    {
        var shown = EmptyList(DictationHistoryRetentions.UntilExit, settings: null);

        Assert.Equal(DictationHistoryWindow.EmptyListText, shown.Title);
        Assert.Equal(Visibility.Visible, shown.Keys);
        Assert.Equal($"{DictationHistoryWindow.EmptyListText}. Hold your dictation shortcut and speak in any app.", shown.Spoken);
    }

    [Fact]
    public void Empty_history_names_the_toggle_shortcut_to_press()
    {
        var settings = PortableSettings.Default with { ShortcutMode = DictationShortcutModes.Toggle, DictationKey = 0x52 };

        var shown = EmptyList(DictationHistoryRetentions.UntilExit, settings);

        Assert.Equal($"{DictationHistoryWindow.EmptyListText}. Press Ctrl+Shift+R and speak, then press it again.", shown.Spoken);
    }

    private static (string? Title, Visibility Keys, string Spoken) EmptyList(string retention, PortableSettings? settings)
    {
        (string?, Visibility, string) shown = default;
        OpenedLinks.While(() =>
        {
            var history = new DictationHistory(TimeProvider.System) { Retention = retention };
            var window = new DictationHistoryWindow(history, TimeProvider.System, () => 100, settings);
            shown = (window.EmptyMessage, window.EmptyShortcutKeys.Visibility, AutomationProperties.GetName(window.EmptyPanel));
            window.Close();
        });
        return shown;
    }
}
