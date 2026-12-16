using System;
using System.Windows;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal static partial class Checks
{
    internal static void CheckCaptureFrame()
    {
        var work = new Rectangle(-1920, -100, 1920, 1080);
        var area = new Rectangle(-1600, 0, 960, 680);
        var outer = CaptureFrame.OuterBounds(area, work);
        Expect(outer.Left == area.Left - 3 && outer.Top == area.Top - 3 &&
            outer.Right == area.Right + 3 && outer.Bottom == area.Bottom + 3,
            "the frame surrounds the physical selection on a negative-coordinate display");
        Expect(CaptureFrame.OuterBounds(work, work) == work, "whole-screen edges remain visible");
        var bar = new Rectangle(-1440, 20, 330, 260);
        var moved = ScrollCapture.PlaceControls(area, work, bar, true);
        Expect(work.Contains(moved) && !area.IntersectsWith(moved), "the dragged controller clears the selection");
        Expect(ScrollCapture.PlaceControls(area, work, moved, true) == moved,
            "a safe user position survives a second layout pass");

        // Synthetic geometry only. Never sample the screen, move the pointer or send input.
        var screen = Forms.Screen.PrimaryScreen!.WorkingArea;
        var region = new Rectangle(screen.Left + 50, screen.Top + 55, 240, 120);
        nint foreground = Native.GetForegroundWindow();
        using var frame = CaptureFrame.Show(region);
        frame.Update(Colors.SeaGreen, "Fixture");
        Expect(frame.IsPassive && Native.GetForegroundWindow() == foreground,
            "border ignores pointer input and does not activate");
        Expect(Native.GetWindowRect(frame.Handle, out var rect) &&
            Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom) ==
            CaptureFrame.OuterBounds(region, Forms.Screen.FromRectangle(region).Bounds),
            "native frame matches the selected pixels");
        frame.Dispose();
        Expect(!Native.GetWindowRect(frame.Handle, out _), "the frame releases its window on disposal");
    }
}
