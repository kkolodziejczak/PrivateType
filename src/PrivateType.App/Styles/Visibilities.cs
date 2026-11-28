using System.Windows;

namespace PrivateType.App.Styles;

internal static class Visibilities
{
    // Hidden parts take no space, so the rest of the layout closes up around them.
    public static Visibility Shown(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
}
