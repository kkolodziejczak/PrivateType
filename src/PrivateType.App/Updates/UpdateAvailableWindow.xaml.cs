using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using PrivateType.Core.Updates;

namespace PrivateType.App.Updates;

internal enum UpdateChoice
{
    Later,
    Skip,
    OpenDownloadPage
}

// Offers a newer release with its notes. It opens on top but without taking focus, so it is seen yet never
// catches the keys of whatever the person is typing; closing it any other way counts as Later.
public partial class UpdateAvailableWindow : Window
{
    internal UpdateAvailableWindow(LatestRelease release, Version? running)
    {
        InitializeComponent();
        TitleBlock.Text = $"PrivateType {release.Number} is available";
        RunningVersionText.Text = ApplicationVersion.Label(running);
        ReleasedText.Text = ReleasedDate(release.Published);
        foreach (var block in ReleaseNotes.Parse(release.Notes))
            NotesPanel.Children.Add(NotesBlockView(block));
    }

    // In English like the rest of the window, on the person's own calendar day.
    internal static string ReleasedDate(DateTimeOffset published) =>
        published.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    internal UpdateChoice Choice { get; private set; } = UpdateChoice.Later;

    private static UIElement NotesBlockView(NotesBlock block)
    {
        var text = Inlines(block);
        return block.Kind switch
        {
            NotesBlockKind.Heading => Styled(text, new Thickness(0, 10, 0, 2), bold: true),
            NotesBlockKind.Paragraph => Styled(text, new Thickness(0, 2, 0, 2), bold: false),
            _ => ListItem(block.Kind == NotesBlockKind.Bullet ? "•" : block.Marker, text)
        };
    }

    private static TextBlock Inlines(NotesBlock block)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        foreach (var run in block.Runs)
            text.Inlines.Add(InlineRun(run));
        return text;
    }

    private static Run InlineRun(NotesRun notes)
    {
        var run = new Run(notes.Text);
        if (notes.Bold)
            run.FontWeight = FontWeights.SemiBold;
        if (notes.Code)
            run.SetResourceReference(TextElement.FontFamilyProperty, "MonoFont");
        return run;
    }

    private static TextBlock Styled(TextBlock text, Thickness margin, bool bold)
    {
        text.Margin = margin;
        text.FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal;
        text.FontSize = bold ? 13 : 12;
        text.SetResourceReference(TextBlock.ForegroundProperty, bold ? "ColorText" : "ColorNeutral400");
        return text;
    }

    private static DockPanel ListItem(string marker, TextBlock text)
    {
        var markerBlock = new TextBlock { Text = marker, MinWidth = 18, Margin = new Thickness(0, 0, 4, 0), FontSize = 12 };
        markerBlock.SetResourceReference(TextBlock.ForegroundProperty, "ColorNeutral400");
        text.SetResourceReference(TextBlock.ForegroundProperty, "ColorNeutral400");
        DockPanel.SetDock(markerBlock, Dock.Left);
        var item = new DockPanel { Margin = new Thickness(4, 2, 0, 2) };
        item.Children.Add(markerBlock);
        item.Children.Add(text);
        return item;
    }

    private void Skip(object sender, RoutedEventArgs e) => Close(UpdateChoice.Skip);

    private void Later(object sender, RoutedEventArgs e) => Close(UpdateChoice.Later);

    private void OpenDownloadPage(object sender, RoutedEventArgs e) => Close(UpdateChoice.OpenDownloadPage);

    private void Close(UpdateChoice choice)
    {
        Choice = choice;
        Close();
    }

    private void DragWindow(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
            DragMove();
    }
}
