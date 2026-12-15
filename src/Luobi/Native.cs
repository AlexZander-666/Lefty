using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Luobi;

internal static class Native
{
    [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] internal static extern bool GetCursorPos(out System.Drawing.Point position);
    [DllImport("user32.dll")] internal static extern bool RegisterHotKey(nint hwnd,int id,uint mods,uint vk);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint hwnd,int id);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint hwnd,out WinRect rect);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint hwnd,nint after,int x,int y,int w,int h,uint flags);
    [DllImport("kernel32.dll")] internal static extern bool AttachConsole(uint processId);

    [StructLayout(LayoutKind.Sequential)]
    internal struct WinRect { public int Left,Top,Right,Bottom; }

    internal static nint Handle(this Window window) => new WindowInteropHelper(window).Handle;
    internal static bool IsOurWindow(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        return pid == Environment.ProcessId;
    }

    // Read only the button state during the user-initiated target selection interval.
    internal static bool LeftDown => (GetAsyncKeyState(1) & 0x8000) != 0;
}
