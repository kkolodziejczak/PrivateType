using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Media = System.Windows.Media;

namespace PrivateType.App.Bubble;

// The tray menu drawn like the bubble's right-click menu: the app's surface, hover, divider and text colours,
// roomy rows and rounded corners, instead of Windows' light default menu.
internal static class TrayMenuStyle
{
    // The bubble menu's look in GDI terms; disabled rows are drawn at the bubble menu's 45% strength.
    private const double DisabledStrength = 0.45;
    private const int DwmWindowCornerPreference = 33;
    private const int DwmBorderColor = 34;
    private const int DwmRoundCorners = 2;

    public static void Apply(ContextMenuStrip menu)
    {
        var surface = ThemeColor("ColorSurface");
        var text = ThemeColor("ColorText");
        var colors = new TrayMenuColors(
            Surface: surface,
            Text: text,
            DisabledText: Blend(text, surface, DisabledStrength),
            Hover: ThemeColor("ColorNeutral900"),
            Divider: Blend(ThemeColor("ColorDivider"), surface));
        var renderer = new Renderer(colors);
        menu.Renderer = renderer;
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = false;
        menu.BackColor = colors.Surface;
        menu.ForeColor = colors.Text;
        menu.Font = new Font("Segoe UI", 9.75f);
        menu.Padding = new Padding(0, 4, 0, 4);
        foreach (ToolStripItem item in menu.Items)
            item.Padding = item is ToolStripSeparator ? Padding.Empty : new Padding(8, 7, 16, 7);
        // Windows 11 rounds the menu and draws its edge in the divider colour; elsewhere the renderer draws a square edge.
        menu.Opened += (_, _) => renderer.DrawsBorder = !RoundCorners(menu.Handle, colors.Divider);
    }

    private static bool RoundCorners(nint window, Color border)
    {
        var round = DwmRoundCorners;
        var colorRef = border.R | (border.G << 8) | (border.B << 16);
        return DwmSetWindowAttribute(window, DwmWindowCornerPreference, ref round, sizeof(int)) == 0
            && DwmSetWindowAttribute(window, DwmBorderColor, ref colorRef, sizeof(int)) == 0;
    }

    private static Color ThemeColor(string key)
    {
        var color = ((Media.SolidColorBrush)System.Windows.Application.Current.Resources[key]).Color;
        return Color.FromArgb(color.A, color.R, color.G, color.B);
    }

    // A translucent theme colour as it looks over the opaque surface.
    private static Color Blend(Color top, Color under) => Blend(Color.FromArgb(255, top), under, top.A / 255d);

    private static Color Blend(Color top, Color under, double strength) => Color.FromArgb(
        (int)Math.Round(under.R + (top.R - under.R) * strength),
        (int)Math.Round(under.G + (top.G - under.G) * strength),
        (int)Math.Round(under.B + (top.B - under.B) * strength));

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    private sealed record TrayMenuColors(Color Surface, Color Text, Color DisabledText, Color Hover, Color Divider);

    private sealed class Renderer(TrayMenuColors colors) : ToolStripRenderer
    {
        public bool DrawsBorder { get; set; } = true;

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) => e.Graphics.Clear(colors.Surface);

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (!DrawsBorder)
                return;
            using var pen = new Pen(colors.Divider);
            e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled)
                return;
            using var hover = new SolidBrush(colors.Hover);
            e.Graphics.FillRectangle(hover, new Rectangle(Point.Empty, e.Item.Size));
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? colors.Text : colors.DisabledText;
            base.OnRenderItemText(e);
        }

        // A thin divider inset from both sides, like the bubble menu's.
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(colors.Divider);
            var middle = e.Item.Height / 2;
            e.Graphics.DrawLine(pen, 8, middle, e.Item.Width - 8, middle);
        }
    }
}
