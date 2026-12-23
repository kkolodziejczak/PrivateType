using System.IO;
using FontFamily = System.Windows.Media.FontFamily;

namespace PrivateType.App.Styles;

// Cascadia Mono from Windows' own font file, or Consolas where Windows has none. Never by name alone: Windows Terminal
// shares its own Cascadia files from its app folder, and WPF keeps their paths from its first use of fonts. When an update
// of Terminal deleted that folder, the next window to draw a key legend ended the app.
public static class MonoFont
{
    public static FontFamily Family { get; } = From(Environment.GetFolderPath(Environment.SpecialFolder.Fonts));

    internal static FontFamily From(string fontsFolder) =>
        new($"{new Uri(Path.Combine(fontsFolder, "CascadiaMono.ttf")).AbsoluteUri}#Cascadia Mono, Consolas");
}
