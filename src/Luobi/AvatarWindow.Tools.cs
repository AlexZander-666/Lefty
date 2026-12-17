using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace Luobi;

internal sealed partial class AvatarWindow
{
    private const int ExtendedStyle = -20, PassiveFlags = 0x20 | 0x08000000;
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint window, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLongW(nint window, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);

    internal Func<nint,bool> ExcludeFromCapture { get; init; } = CaptureFrame.Exclude;
    private int captureDepth, savedPassiveFlags;
    private bool overTools, excluded, hideForCapture, temporary;
    private double savedOpacity;
    private Window? activeTool;

    private static Window? CurrentTool() => Application.Current.Windows.Cast<Window>()
        .FirstOrDefault(w => w.IsVisible && w is Snip or CaptureEditor or ScrollCapture.Session or RegionRecorder);

    // A shuffle can create the buddy after recording has already started.
    // Protect its HWND before the first visible frame, including on drivers
    // which reject display affinity for a layered window.
    private void OnToolStartup()
    {
        if (CurrentTool() is not { } tool) return;
        temporary = !options.Visible;
        WatchTool(tool);
        BeginOverlay(starting: true);
    }

    private void WatchTool(Window? tool)
    {
        if (activeTool == tool) return;
        if (activeTool != null) activeTool.Closed -= ToolClosed;
        activeTool = tool;
        if (tool != null) tool.Closed += ToolClosed;
    }

    private void ToolClosed(object? sender, EventArgs e)
    {
        WatchTool(null);
        // Wait for the selector to hand off to its recorder or long editor.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(EndOverlayIfIdle));
    }

    internal void ProtectCapture()
    {
        if (this.Handle() == 0) return;
        ++captureDepth;
        BeginOverlay(starting: false);
    }

    private void BeginOverlay(bool starting)
    {
        if (overTools) return;
        overTools = true;
        PauseChat();
        EndPress();
        var handle = this.Handle();
        savedPassiveFlags = GetWindowLongW(handle, ExtendedStyle) & PassiveFlags;
        LaunchSplash.MakePassive(handle);
        excluded = ExcludeFromCapture(handle);
        hideForCapture = !excluded || !LaunchSplash.IsPassive(handle);
        if (!hideForCapture) return;
        savedOpacity = Opacity;
        if (starting) Opacity = 0;
        else Hide();
    }

    internal void RestoreAfterCapture()
    {
        if (captureDepth == 0) return;
        --captureDepth;
        EndOverlayIfIdle();
    }

    private void EndOverlayIfIdle()
    {
        if (!overTools || captureDepth > 0 || this.Handle() == 0) return;
        WatchTool(CurrentTool());
        if (activeTool != null) return;
        if (temporary) { Close(); return; }
        var handle = this.Handle();
        if (excluded) SetWindowDisplayAffinity(handle, 0);
        int flags = GetWindowLongW(handle, ExtendedStyle);
        SetWindowLongW(handle, ExtendedStyle, (flags & ~PassiveFlags) | savedPassiveFlags);
        overTools = false;
        if (hideForCapture)
        {
            hideForCapture = false;
            Opacity = savedOpacity;
            if (!IsVisible) Show();
        }
    }

    internal void ShuffleOverTools()
    {
        if (CurrentTool() is { } tool)
        {
            WatchTool(tool);
            BeginOverlay(starting: false);
        }
        if (hideForCapture || !IsVisible) return;
        if (overTools)
        {
            // HWND_TOPMOST, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE.
            Native.SetWindowPos(this.Handle(), -1, 0, 0, 0, 0, 0x13);
        }
        ShufflePet();
    }
}
