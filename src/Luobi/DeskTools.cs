using System;
using System.Windows;

namespace Luobi;

internal static class DeskTools
{
    internal static void ShowBeside(this Window tool, Window? anchor, bool compact = false)
    {
        tool.Topmost |= anchor?.Topmost == true;
        if (!tool.IsVisible) tool.Show();
        if (anchor is not { IsVisible: true, WindowState: not WindowState.Minimized } ||
            !Native.GetWindowRect(anchor.Handle(), out var home) || !Native.GetWindowRect(tool.Handle(), out var frame)) return;
        var area = System.Windows.Forms.Screen.FromHandle(anchor.Handle()).WorkingArea;
        int left = home.Left - area.Left, right = area.Right - home.Right;
        int width = frame.Right - frame.Left, height = frame.Bottom - frame.Top;
        if (compact)
        {
            int minimum = (int)Math.Ceiling(390 * System.Windows.Media.VisualTreeHelper.GetDpi(tool).DpiScaleX);
            width = Math.Min(width, Math.Max(minimum, Math.Max(left, right)));
        }
        int x = right >= left ? home.Right : home.Left - width;
        int y = (home.Top + home.Bottom - height) / 2;
        if (Math.Max(left, right) < width && Math.Max(home.Top - area.Top, area.Bottom - home.Bottom) >= height)
        {
            x = (home.Left + home.Right - width) / 2;
            y = area.Bottom - home.Bottom >= height ? home.Bottom : home.Top - height;
        }
        Native.SetWindowPos(tool.Handle(), 0,
            Math.Clamp(x, area.Left, Math.Max(area.Left, area.Right - width)),
            Math.Clamp(y, area.Top, Math.Max(area.Top, area.Bottom - height)), width, height, compact ? 0x14u : 0x15u);
    }

    internal static void BringForward(this Window tool)
    {
        if (tool.WindowState == WindowState.Minimized) tool.WindowState = WindowState.Normal;
        tool.Activate();
    }
}
