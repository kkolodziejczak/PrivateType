using System.Runtime.InteropServices;
using System.Windows.Interop;
using PrivateType.App.Bubble;
using PrivateType.App.Interop;
using PrivateType.App;
using PrivateType.Core.Settings;
using Forms = System.Windows.Forms;

// Drags a real bubble between the real monitors by feeding cursor positions to its mouse hook, then
// asks Windows where the window ended up. The hook's cursor and this measurement are physical pixels,
// so the check holds whatever scale each monitor has. The user's own pointer is not moved.
internal static class BubbleDragProbe
{
    private const double RoundingPixels = 3;

    public static void Run()
    {
        VerifyDragRestoresRestingKey();

        var screens = Forms.Screen.AllScreens;
        if (screens.Length < 2)
        {
            Console.WriteLine("SKIP: The bubble drag probe needs two monitors.");
            return;
        }

        foreach (var (source, target) in MonitorPairs(screens))
            VerifyDrags(source, target);

        foreach (var (source, target) in MonitorPairs(screens))
            VerifyJumpsAcrossBorder(source, target);
    }

    // The resting key is the drag handle: grabbing it moves the bubble, and after release the key is drawn exactly as
    // it was before the drag.
    private static void VerifyDragRestoresRestingKey()
    {
        foreach (var modelLoaded in new[] { true, false })
        {
            var bubble = new DictationBubble();
            bubble.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded);
            Flush(bubble);
            var before = Drawing.Of(bubble);
            var handle = new WindowInteropHelper(bubble).Handle;
            var start = PhysicalRect(handle);
            var x = (start.Left + start.Right) / 2;
            var y = (start.Top + start.Bottom) / 2;
            var grabbed = Inject(bubble, NativeMethods.WmLButtonDown, x, y) == 1;
            Inject(bubble, NativeMethods.WmMouseMove, x + 30, y);
            Inject(bubble, NativeMethods.WmLButtonUp, x + 30, y);
            var moved = PhysicalRect(handle).Left != start.Left;
            Flush(bubble);
            var after = Drawing.Of(bubble);
            bubble.Close();

            var model = modelLoaded ? "with" : "without";
            if (!grabbed || !moved)
                throw new InvalidOperationException($"The drag from the resting key did not run {model} a model: grabbed {grabbed}, moved {moved}.");
            if (!after.LooksLike(before))
                throw new InvalidOperationException($"After a drag {model} a model, the resting key is drawn differently from before the drag.");
        }

        Console.WriteLine("PASS: A drag from the resting key moves the bubble, and after release the key is drawn exactly as before, with and without a model.");
    }

    private static void Flush(System.Windows.Window window)
    {
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        window.UpdateLayout();
    }

    // Every ordered pair of two different monitors.
    private static IEnumerable<(Forms.Screen Source, Forms.Screen Target)> MonitorPairs(Forms.Screen[] screens) =>
        screens.SelectMany(source => screens.Where(screen => screen != source).Select(target => (source, target)));

    private static void VerifyDrags(Forms.Screen source, Forms.Screen target)
    {
        foreach (var grabFraction in new[] { 0.3, 0.5, 0.7 })
        foreach (var followsTargetCenter in new[] { true, false })
        foreach (var startsAtTop in new[] { false, true })
        foreach (var pixelsPerStep in new[] { 1, 37 })
        foreach (var regrabsAtBorder in RegrabChoices(pixelsPerStep))
            VerifyDrag(source, target, grabFraction, followsTargetCenter, startsAtTop, pixelsPerStep, regrabsAtBorder);
    }

    // Only the one-pixel drag also regrabs at the border.
    private static bool[] RegrabChoices(int pixelsPerStep) => pixelsPerStep == 1 ? [false, true] : [false];

    private static void VerifyJumpsAcrossBorder(Forms.Screen source, Forms.Screen target)
    {
        foreach (var grabFraction in new[] { 0.3, 0.5, 0.7 })
        foreach (var startsAtTop in new[] { false, true })
            VerifyJumpsAcrossBorder(source, target, grabFraction, startsAtTop);
    }

    // A fast mouse lands anywhere near the border from outside the bubble. The bubble may leave the
    // grabbed spot for a moment there, but it must stay under the pointer and keep a saved position.
    private static void VerifyJumpsAcrossBorder(Forms.Screen source, Forms.Screen target, double grabFraction, bool startsAtTop)
    {
        const int JumpPixels = 40;
        const int BorderZonePixels = 60;
        var (bubble, handle, start, targetMonitor) = PlaceOnSource(source, target, startsAtTop);
        var startX = start.Left + (int)((start.Right - start.Left) * grabFraction);
        var startY = (start.Top + start.Bottom) / 2;
        var endX = (targetMonitor.Left + targetMonitor.Right) / 2;
        Inject(bubble, NativeMethods.WmLButtonDown, startX, startY);

        var direction = Math.Sign(endX - startX);
        var border = direction > 0 ? targetMonitor.Left : targetMonitor.Right;
        var jumps = 0;
        for (var x = border - BorderZonePixels; x <= border + BorderZonePixels; x++)
        foreach (var from in new[] { x - direction * JumpPixels, x + direction * JumpPixels })
        {
            Inject(bubble, NativeMethods.WmMouseMove, from, startY);
            Inject(bubble, NativeMethods.WmMouseMove, x, startY);
            jumps++;
            var rect = PhysicalRect(handle);
            if (!IsUnder(rect, x, startY))
            {
                bubble.Close();
                throw new InvalidOperationException($"A jump from {from} to {x},{startY} left the bubble at {rect.Left},{rect.Top} ({rect.Right - rect.Left} wide), away from the pointer, grabbed at {grabFraction:P0}.");
            }
        }

        Inject(bubble, NativeMethods.WmLButtonUp, border, startY);
        bubble.Close();
        Console.WriteLine($"PASS: The bubble stayed under the pointer through {jumps} jumps across the border from {source.DeviceName}, grabbed at {grabFraction:P0}, from the {Edge(startsAtTop)}.");
    }

    private static bool IsUnder(NativeMethods.NativeRect window, int x, int y) =>
        x >= window.Left && x < window.Right && y >= window.Top && y < window.Bottom;

    private static string Edge(bool startsAtTop) => startsAtTop ? "top" : "bottom";

    // A ready bubble on the source monitor, at its top or bottom, with its physical rectangle and the target monitor's.
    private static (DictationBubble Bubble, nint Handle, NativeMethods.NativeRect Start, NativeMethods.NativeRect TargetMonitor) PlaceOnSource(
        Forms.Screen source, Forms.Screen target, bool startsAtTop)
    {
        var bubble = new DictationBubble();
        bubble.ShowReady(ProbeSettings.BubbleAlwaysShown, modelLoaded: true);
        var handle = new WindowInteropHelper(bubble).Handle;
        bubble.MoveToScreen(target);
        bubble.UpdateLayout();
        var targetMonitor = PhysicalMonitorOf(handle);
        bubble.MoveToScreen(source);
        if (startsAtTop)
            bubble.Top = source.WorkingArea.Top / System.Windows.Media.VisualTreeHelper.GetDpi(bubble).DpiScaleY;
        bubble.UpdateLayout();
        return (bubble, handle, PhysicalRect(handle), targetMonitor);
    }

    // One pixel per step finds narrow bands at the monitor border; a fast mouse jumps across them.
    // Near the top of the screen the monitors' coordinates almost agree, hiding a wrong placement.
    // Regrabbing drops the bubble and picks it up again at every position straddling the border.
    private static void VerifyDrag(Forms.Screen source, Forms.Screen target, double grabFraction, bool followsTargetCenter, bool startsAtTop, int pixelsPerStep, bool regrabsAtBorder)
    {
        var (bubble, handle, start, targetMonitor) = PlaceOnSource(source, target, startsAtTop);
        var startX = start.Left + (int)((start.Right - start.Left) * grabFraction);
        var startY = (start.Top + start.Bottom) / 2;
        var endX = (targetMonitor.Left + targetMonitor.Right) / 2;
        var endY = followsTargetCenter ? (targetMonitor.Top + targetMonitor.Bottom) / 2 : Math.Clamp(startY, targetMonitor.Top, targetMonitor.Bottom - 1);

        if (Inject(bubble, NativeMethods.WmLButtonDown, startX, startY) != 1)
        {
            bubble.Close();
            throw new InvalidOperationException($"The bubble did not start a drag at {startX},{startY}.");
        }

        var trace = Drag(bubble, handle, targetMonitor, start.Right - start.Left, (startX, startY), (endX, endY), grabFraction, pixelsPerStep, regrabsAtBorder);
        Inject(bubble, NativeMethods.WmLButtonUp, endX, endY);
        var endRect = PhysicalRect(handle);
        var positionOutOfStep = PositionOutOfStep(bubble, handle);
        bubble.Close();
        if (positionOutOfStep > 1)
            throw new InvalidOperationException($"The bubble's Left and Top are {positionOutOfStep:F0} pixels from its real window after a drag, so its saved position would be wrong.");

        var route = Route(source, target, grabFraction, followsTargetCenter, startsAtTop, pixelsPerStep, regrabsAtBorder);
        // An off-center grab waits at the border for as long as the two sizes disagree about the monitor.
        var allowedDrift = RoundingPixels + (trace.LargestWidth - trace.SmallestWidth) * Math.Abs(grabFraction - 0.5);
        if (trace.WorstDrift > allowedDrift)
            throw new InvalidOperationException($"The bubble drifted {trace.WorstDrift:F0} physical pixels from the pointer at {trace.WorstAt.X},{trace.WorstAt.Y} dragging {route}; it ended at {endRect.Left},{endRect.Top}.");

        Console.WriteLine($"PASS: The bubble stayed within {trace.WorstDrift:F1} physical pixels of the pointer dragging {route}.");
    }

    // How far the pointer got from the grabbed spot on the way, and how wide the window was drawn meanwhile.
    private readonly record struct DragTrace(double WorstDrift, (int X, int Y) WorstAt, int SmallestWidth, int LargestWidth);

    // Moves the held bubble from start to end in steps, regrabbing it on the monitor border when asked.
    private static DragTrace Drag(DictationBubble bubble, nint handle, NativeMethods.NativeRect targetMonitor, int startWidth, (int X, int Y) start, (int X, int Y) end,
        double grabFraction, int pixelsPerStep, bool regrabsAtBorder)
    {
        var steps = Math.Max(Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y)) / pixelsPerStep;
        var trace = new DragTrace(0, start, startWidth, startWidth);
        var heldX = grabFraction;
        var heldY = 0.5;
        for (var step = 1; step <= steps; step++)
        {
            var x = start.X + (end.X - start.X) * step / steps;
            var y = start.Y + (end.Y - start.Y) * step / steps;
            Inject(bubble, NativeMethods.WmMouseMove, x, y);
            var rect = PhysicalRect(handle);
            trace = Record(trace, rect, x, y, GrabDrift(rect, x, y, heldX, heldY));

            // Picking it up takes hold of whatever spot is now under the pointer. Waiting at the border
            // walks that spot a little with every regrab, so stop before it reaches the icon's edge.
            var spotX = (x - rect.Left) / (double)(rect.Right - rect.Left);
            var spotY = (y - rect.Top) / (double)(rect.Bottom - rect.Top);
            if (regrabsAtBorder && IsNearCenter(spotX, spotY) && StraddlesBorder(rect, targetMonitor))
            {
                Regrab(bubble, rect, x, y);
                heldX = spotX;
                heldY = spotY;
            }
        }

        return trace;
    }

    private static DragTrace Record(DragTrace trace, NativeMethods.NativeRect window, int x, int y, double drift) => trace with
    {
        WorstDrift = Math.Max(trace.WorstDrift, drift),
        WorstAt = drift > trace.WorstDrift ? (x, y) : trace.WorstAt,
        SmallestWidth = Math.Min(trace.SmallestWidth, window.Right - window.Left),
        LargestWidth = Math.Max(trace.LargestWidth, window.Right - window.Left)
    };

    private static bool IsNearCenter(double spotX, double spotY) => spotX is > 0.3 and < 0.7 && spotY is > 0.3 and < 0.7;

    // Partly on the target monitor and partly off it.
    private static bool StraddlesBorder(NativeMethods.NativeRect window, NativeMethods.NativeRect monitor) =>
        window.Left < monitor.Right && window.Right > monitor.Left && (window.Left < monitor.Left || window.Right > monitor.Right);

    private static void Regrab(DictationBubble bubble, NativeMethods.NativeRect window, int x, int y)
    {
        Inject(bubble, NativeMethods.WmLButtonUp, x, y);
        if (Inject(bubble, NativeMethods.WmLButtonDown, x, y) != 1)
        {
            bubble.Close();
            throw new InvalidOperationException($"The bubble dropped at {window.Left},{window.Top} ({window.Right - window.Left} wide) on the monitor border could not be picked up again at {x},{y}.");
        }
    }

    // How far the bubble's Left and Top are from its real window, in the window's own pixels.
    private static double PositionOutOfStep(DictationBubble bubble, nint handle)
    {
        NativeMethods.GetWindowRect(handle, out var windowSpaceRect);
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(bubble);
        return Math.Max(Math.Abs(bubble.Left * dpi.DpiScaleX - windowSpaceRect.Left), Math.Abs(bubble.Top * dpi.DpiScaleY - windowSpaceRect.Top));
    }

    private static string Route(Forms.Screen source, Forms.Screen target, double grabFraction, bool followsTargetCenter, bool startsAtTop, int pixelsPerStep, bool regrabsAtBorder) =>
        $"{source.DeviceName} to {target.DeviceName}, grabbed at {grabFraction:P0}, {(followsTargetCenter ? "diagonal" : "level")} from the {Edge(startsAtTop)}, {pixelsPerStep}px per step{(regrabsAtBorder ? ", regrabbed at the border" : "")}";

    // How far the spot the user grabbed has moved from the pointer. The window's physical size
    // changes with the monitor it is on, so the spot is a fraction of its current size.
    private static double GrabDrift(NativeMethods.NativeRect window, int cursorX, int cursorY, double heldX, double heldY)
    {
        var grabbedX = window.Left + (window.Right - window.Left) * heldX;
        var grabbedY = window.Top + (window.Bottom - window.Top) * heldY;
        return Math.Max(Math.Abs(grabbedX - cursorX), Math.Abs(grabbedY - cursorY));
    }

    private static nint Inject(DictationBubble bubble, int message, int x, int y)
    {
        var hookData = Marshal.AllocHGlobal(Marshal.SizeOf<NativeMethods.NativePoint>());
        try
        {
            Marshal.StructureToPtr(new NativeMethods.NativePoint { X = x, Y = y }, hookData, false);
            return bubble.OnMouseHook(0, message, hookData);
        }
        finally
        {
            Marshal.FreeHGlobal(hookData);
        }
    }

    private static NativeMethods.NativeRect PhysicalRect(nint window)
    {
        var previous = NativeMethods.SetThreadDpiAwarenessContext(NativeMethods.DpiAwarenessContextPerMonitorAwareV2);
        try
        {
            if (!NativeMethods.GetWindowRect(window, out var rect))
                throw new InvalidOperationException("Could not read the bubble's window rectangle.");
            return rect;
        }
        finally
        {
            NativeMethods.SetThreadDpiAwarenessContext(previous);
        }
    }

    private static NativeMethods.NativeRect PhysicalMonitorOf(nint window)
    {
        var info = new NativeMethods.MonitorInfo { Size = Marshal.SizeOf<NativeMethods.MonitorInfo>() };
        var previous = NativeMethods.SetThreadDpiAwarenessContext(NativeMethods.DpiAwarenessContextPerMonitorAwareV2);
        try
        {
            if (!NativeMethods.GetMonitorInfoW(NativeMethods.MonitorFromWindow(window, NativeMethods.MonitorDefaultToNearest), ref info))
                throw new InvalidOperationException("Could not read the bubble's monitor.");
            return info.Monitor;
        }
        finally
        {
            NativeMethods.SetThreadDpiAwarenessContext(previous);
        }
    }
}
