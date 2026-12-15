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

    // Mouse only. RIDEV_INPUTSINK leaves normal mouse messages intact. The
    // registration is per process and owned by the single active workbench.
    [StructLayout(LayoutKind.Sequential)]
    private struct RawDevice { public ushort Page, Usage; public uint Flags; public nint Target; }
    [StructLayout(LayoutKind.Sequential)]
    private struct RawHeader { public uint Type, Size; public nint Device, Param; }
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct RawMouse { [FieldOffset(4)] public ushort Buttons; }
    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput { public RawHeader Header; public RawMouse Mouse; }

    [DllImport("user32.dll")]
    private static extern bool RegisterRawInputDevices(ref RawDevice device, uint count, uint size);
    [DllImport("user32.dll")]
    private static extern uint GetRawInputData(nint input, uint command, out MouseInput data, ref uint size, uint headerSize);

    internal static bool WatchMouse(nint target)
    {
        const uint remove = 1, inputSink = 0x100;
        var mouse = new RawDevice { Page = 1, Usage = 2, Flags = target == 0 ? remove : inputSink, Target = target };
        return RegisterRawInputDevices(ref mouse, 1, (uint)Marshal.SizeOf<RawDevice>());
    }

    internal static ushort LeftTransitions(nint input)
    {
        const uint readInput = 0x10000003;
        uint size = (uint)Marshal.SizeOf<MouseInput>();
        return GetRawInputData(input, readInput, out var data, ref size, (uint)Marshal.SizeOf<RawHeader>()) ==
            (uint)Marshal.SizeOf<MouseInput>() && data.Header.Type == 0 ? (ushort)(data.Mouse.Buttons & 3) : (ushort)0;
    }
}
