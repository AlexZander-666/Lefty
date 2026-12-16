using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Luobi.Delivery;

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    private struct GuiInfo
    {
        public int Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [StructLayout(LayoutKind.Sequential)] private readonly record struct Point(int X, int Y);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }

    internal static bool HitTest(nint hwnd, int x, int y) => GetWindowRect(hwnd, out var rect)
        && x >= rect.Left && x < rect.Right && y >= rect.Top && y < rect.Bottom
        && WindowFromPoint(new Point(x, y)) == hwnd;

    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] internal static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindowEnabled(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsWindowUnicode(nint hwnd);
    [DllImport("user32.dll")] internal static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] internal static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hwnd, StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder title, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeout(
        nint hwnd, uint message, nuint wParam, nint lParam, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeout(
        nint hwnd, uint message, nuint wParam, StringBuilder lParam, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint SendMessageTimeout(
        nint hwnd, uint message, nuint wParam, string lParam, uint flags, uint timeout, out nint result);

    // SMTO_BLOCK | SMTO_ABORTIFHUNG | SMTO_ERRORONEXIT. Only system messages below WM_USER.
    private const uint Flags = 0x23, Timeout = 350;
    internal const int MaxLength = 32767;

    internal static nint Focus(uint thread)
    {
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        // GUI_CARETBLINKING is expected in an edit field. Reject menu and move/size modes.
        return thread != 0 && GetGUIThreadInfo(thread, ref info) && (info.Flags & ~1) == 0 ? info.Focus : 0;
    }

    internal static bool Inactive(uint thread)
    {
        var info = new GuiInfo { Size = Marshal.SizeOf<GuiInfo>() };
        return thread != 0 && GetGUIThreadInfo(thread, ref info) && info.Focus == 0 && info.Active == 0 && info.Flags == 0;
    }

    internal static string Class(nint hwnd)
    {
        var name = new StringBuilder(256);
        GetClassName(hwnd, name, name.Capacity);
        return name.ToString();
    }

    internal static string Title(nint hwnd)
    {
        var title = new StringBuilder(1024);
        if (GetWindowText(hwnd, title, title.Capacity) == title.Capacity - 1)
            throw new InvalidOperationException();
        return title.ToString();
    }

    internal static int Query(nint hwnd, uint message)
    {
        if (SendMessageTimeout(hwnd, message, 0, 0, Flags, Timeout, out var value) == 0)
            throw new InvalidOperationException();
        return (int)value;
    }

    internal static string Text(nint hwnd)
    {
        int length = Query(hwnd, 0x000E); // WM_GETTEXTLENGTH
        if (length < 0 || length > MaxLength) throw new InvalidOperationException();
        var value = new StringBuilder(length + 2);
        if (SendMessageTimeout(hwnd, 0x000D, (nuint)value.Capacity, value, Flags, Timeout, out var count) == 0
            || count != length || value.Length != length)
            throw new InvalidOperationException();
        return value.ToString();
    }

    internal static bool Replace(nint hwnd, string text) =>
        SendMessageTimeout(hwnd, 0x00C2, 1, text, Flags, Timeout, out _) != 0; // EM_REPLACESEL + undo
}
