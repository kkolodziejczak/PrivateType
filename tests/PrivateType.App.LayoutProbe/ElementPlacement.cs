using System.Windows;

// Whether a window draws an element where a person can see it.
internal static class ElementPlacement
{
    // Visible, with a size, and inside the window.
    public static bool Shows(Window window, FrameworkElement element) => HasSize(element) && LiesInside(window, element);

    private static bool HasSize(FrameworkElement element) =>
        element.IsVisible && element.ActualWidth > 0 && element.ActualHeight > 0;

    // Within a pixel of the window's edges, so rounding doesn't count as overflow.
    private static bool LiesInside(Window window, FrameworkElement element)
    {
        var origin = element.TranslatePoint(new Point(), window);
        return origin.X >= 0 && origin.Y >= 0
            && origin.X + element.ActualWidth <= window.ActualWidth + 1
            && origin.Y + element.ActualHeight <= window.ActualHeight + 1;
    }
}
