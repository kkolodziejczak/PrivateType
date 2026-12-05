using Xunit;
using PrivateType.App.Bubble;
using PrivateType.App.Interop;

namespace PrivateType.App.Tests.Bubble;

public sealed class BubblePlacementTests
{
    [Fact]
    public void Pins_the_win32_low_level_mouse_hook_id()
    {
        Assert.Equal(14, NativeMethods.WhMouseLl);
    }

    [Fact]
    public void Follows_the_window_being_dictated_into()
    {
        Assert.True(DictationBubble.FollowsForegroundWindow(0x1234, 42, 7, "Chrome_WidgetWin_1"));
    }

    [Theory]
    [InlineData(0, 42u, "Chrome_WidgetWin_1")]
    [InlineData(0x1234, 0u, "Chrome_WidgetWin_1")]
    [InlineData(0x1234, 7u, "HwndWrapper")]
    [InlineData(0x1234, 42u, "Progman")]
    [InlineData(0x1234, 42u, "WorkerW")]
    public void Falls_back_to_the_pointer_without_a_dictation_window(long foreground, uint processId, string className)
    {
        Assert.False(DictationBubble.FollowsForegroundWindow((nint)foreground, processId, 7, className));
    }

    [Fact]
    public void Classifies_the_complete_bubble_drag_lifecycle_from_native_mouse_messages()
    {
        Assert.Equal(DictationBubble.DragHookAction.Start, DictationBubble.ClassifyDragHookAction(false, 0x0201));
        Assert.Equal(DictationBubble.DragHookAction.None, DictationBubble.ClassifyDragHookAction(false, 0x0200));
        Assert.Equal(DictationBubble.DragHookAction.Move, DictationBubble.ClassifyDragHookAction(true, 0x0200));
        Assert.Equal(DictationBubble.DragHookAction.End, DictationBubble.ClassifyDragHookAction(true, 0x0202));
        Assert.Equal(DictationBubble.DragHookAction.None, DictationBubble.ClassifyDragHookAction(true, 0x0203));
        // A press while a drag is still recorded means the release was missed; recover instead of moving.
        Assert.Equal(DictationBubble.DragHookAction.Recover, DictationBubble.ClassifyDragHookAction(true, 0x0201));
    }

    [Fact]
    public void Dismisses_the_bubble_menu_only_on_a_button_press_outside_it()
    {
        Assert.True(DictationBubble.DismissesMenu(menuOpen: true, 0x0201, overMenu: false));
        Assert.True(DictationBubble.DismissesMenu(menuOpen: true, 0x0204, overMenu: false));
        Assert.False(DictationBubble.DismissesMenu(menuOpen: true, 0x0200, overMenu: false));
        Assert.False(DictationBubble.DismissesMenu(menuOpen: true, 0x0201, overMenu: true));
        Assert.False(DictationBubble.DismissesMenu(menuOpen: false, 0x0201, overMenu: false));
    }

    [Fact]
    public void Detects_a_bubble_that_no_longer_overlaps_any_display()
    {
        var displays = new[]
        {
            new DictationBubble.DisplayWorkArea(0, 0, 1920, 1032),
            new DictationBubble.DisplayWorkArea(-1920, 0, 1920, 1032)
        };

        Assert.True(DictationBubble.IntersectsAnyWorkArea(100, 900, 64, 64, displays));
        Assert.True(DictationBubble.IntersectsAnyWorkArea(-1000, 500, 330, 90, displays));
        Assert.True(DictationBubble.IntersectsAnyWorkArea(1890, 900, 64, 64, displays));
        Assert.False(DictationBubble.IntersectsAnyWorkArea(1910, 900, 64, 64, displays));
        Assert.False(DictationBubble.IntersectsAnyWorkArea(2200, 500, 64, 64, displays));
        Assert.False(DictationBubble.IntersectsAnyWorkArea(100, 1100, 64, 64, displays));
        Assert.False(DictationBubble.IntersectsAnyWorkArea(double.NaN, double.NaN, 64, 64, displays));
    }

    [Fact]
    public void Places_the_bubble_against_work_areas_measured_in_the_same_units_as_its_position()
    {
        var workArea = DictationBubble.WorkAreaInDips(new System.Drawing.Rectangle(-1920, 0, 1920, 1032), 1.5, 1.5);

        Assert.Equal(new DictationBubble.DisplayWorkArea(-1280, 0, 1280, 688), workArea);
    }

    // Measured placements of a 64-pixel bubble held 45,32 from its corner on a 100% primary with a
    // 125% monitor to its right. At 125% the bubble is 80 physical pixels, so the offset scales too.
    [Theory]
    [InlineData(1935, 949, 1880, 909, 80, true)] // Scaled on the 125% monitor, spot under the cursor.
    [InlineData(1931, 949, 1887, 917, 64, true)] // At full size on the 100% monitor.
    [InlineData(1934, 949, 1887, 727, 64, false)] // Placed for 125% but Windows moved it to 100%.
    [InlineData(1934, 949, 1882, 1146, 80, false)] // Placed for 100% but Windows kept it at 125%.
    public void Recognizes_whether_a_placed_bubble_still_holds_the_grabbed_spot(int cursorX, int cursorY, int left, int top, int physicalSize, bool expected)
    {
        var holds = DictationBubble.HoldsGrabbedSpot(
            new DictationBubble.PointInt(cursorX, cursorY),
            new DictationBubble.PointInt(45, 32),
            new NativeMethods.NativeRect { Left = left, Top = top, Right = left + physicalSize, Bottom = top + physicalSize },
            new NativeMethods.NativeRect { Left = 0, Top = 0, Right = 64, Bottom = 64 });

        Assert.Equal(expected, holds);
    }

    // A 125% monitor right of a 100% primary: the hook reports physical pixels, the bubble lives
    // in the system-DPI space where that monitor is 1536x864.
    [Theory]
    [InlineData(1920, 0, 1920, 0)]
    [InlineData(2800, 900, 2624, 720)]
    [InlineData(3839, 1079, 3455, 863)]
    public void Maps_hook_pixels_on_a_differently_scaled_monitor_into_the_bubbles_coordinates(int physicalX, int physicalY, int expectedX, int expectedY)
    {
        var point = DictationBubble.MapToWindowSpace(
            new DictationBubble.PointInt(physicalX, physicalY),
            new NativeMethods.NativeRect { Left = 1920, Top = 0, Right = 3840, Bottom = 1080 },
            new NativeMethods.NativeRect { Left = 1920, Top = 0, Right = 3456, Bottom = 864 });

        Assert.Equal(new DictationBubble.PointInt(expectedX, expectedY), point);
    }

    [Fact]
    public void Leaves_hook_pixels_unchanged_on_a_monitor_at_the_system_scale()
    {
        var monitor = new NativeMethods.NativeRect { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };

        Assert.Equal(new DictationBubble.PointInt(700, 1000), DictationBubble.MapToWindowSpace(new DictationBubble.PointInt(700, 1000), monitor, monitor));
    }

    [Fact]
    public void Decodes_negative_screen_coordinates_for_monitors_left_or_above_the_primary_display()
    {
        var cursor = DictationBubble.CursorScreenPosition(unchecked((nint)0x00000000FFE2FFECL));

        Assert.Equal(-20, cursor.X);
        Assert.Equal(-30, cursor.Y);
    }

    [Fact]
    public void Keeps_the_bubble_center_fixed_when_its_width_changes()
    {
        Assert.Equal(217, DictationBubble.CenteredLeft(350, 64, 330));
        Assert.Equal(350, DictationBubble.CenteredLeft(217, 330, 64));
    }

    [Fact]
    public void Maps_the_bubble_to_the_same_relative_position_on_the_pointer_monitor()
    {
        Assert.Equal(4416, DictationBubble.MapCoordinateToWorkArea(
            coordinate: 1856,
            bubbleLength: 64,
            sourceStart: 0,
            sourceLength: 1920,
            targetStart: 1920,
            targetLength: 2560));
    }

    // Shown only while dictating, the bubble sits centred above the taskbar of the screen being dictated into,
    // and its bottom stays put as the words make it taller.
    [Fact]
    public void A_bubble_shown_only_while_dictating_sits_at_the_bottom_centre_and_grows_upwards()
    {
        var screen = new DictationBubble.DisplayWorkArea(Left: 1920, Top: 0, Width: 2560, Height: 1400);

        Assert.Equal((3020, 1248), DictationBubble.BottomCentre(screen, width: 360, height: 120));
        Assert.Equal((3020, 1168), DictationBubble.BottomCentre(screen, width: 360, height: 200));
    }

    [Fact]
    public void Moves_an_expanded_bubble_only_far_enough_to_clear_the_taskbar()
    {
        Assert.Equal(620, DictationBubble.BoundedTop(700, 0, 800, 180));
        Assert.Equal(320, DictationBubble.BoundedTop(320, 0, 800, 180));
    }
}
