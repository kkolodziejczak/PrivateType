using System.IO;
using System.Windows;
using System.Windows.Media;
using Xunit;
using PrivateType.App.Styles;

namespace PrivateType.App.Tests.Styles;

public sealed class MonoFontTests
{
    // Looked up by name, Cascadia Mono can come from Windows Terminal's app folder, which an update of Terminal deletes.
    [Fact]
    public void The_theme_never_looks_Cascadia_up_by_name()
    {
        var theme = (ResourceDictionary)Application.LoadComponent(new Uri("/PrivateType;component/Styles/Theme.xaml", UriKind.Relative));

        var names = ((FontFamily)theme["MonoFont"]).Source.Split(',', StringSplitOptions.TrimEntries);

        var windowsCopy = new Uri(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "CascadiaMono.ttf")).AbsoluteUri;
        Assert.Equal([$"{windowsCopy}#Cascadia Mono", "Consolas"], names);
    }

    [Fact]
    public void Text_is_drawn_in_Consolas_where_Windows_has_no_Cascadia_Mono()
    {
        var emptyFolder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        var typeface = new Typeface(MonoFont.From(emptyFolder), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

        Assert.True(typeface.TryGetGlyphTypeface(out var glyphs));
        Assert.Equal("consola.ttf", Path.GetFileName(glyphs.FontUri.LocalPath), ignoreCase: true);
    }
}
