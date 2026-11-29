using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PrivateType.App.Styles;

// The app's own icon in every window's title bar: the largest frame of PrivateType.ready.ico, which the
// AppMark style scales down smoothly, so it stays sharp at any display scale. The .ico is the one source.
public static class AppMark
{
    public static ImageSource Image { get; } = LargestFrame(new Uri("pack://application:,,,/PrivateType;component/Assets/PrivateType.ready.ico"));

    private static ImageSource LargestFrame(Uri icon)
    {
        var decoder = BitmapDecoder.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames.MaxBy(candidate => candidate.PixelWidth)!;
        frame.Freeze();
        return frame;
    }
}
