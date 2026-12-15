using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Luobi;

public partial class Desk
{
    private Point dragAnchor;
    internal readonly DualCursor followTimer = new();

    private void DragStart(object sender, MouseButtonEventArgs e) => dragAnchor = e.GetPosition(DragText);
    private void ExplainDrag(object sender, RoutedEventArgs e)
        => Inform("按住「拖出文字」拖到输入框后松开。");

    internal static DataObject DragPayload(string text)
    {
        int start = 0;
        for (int i = 0; i < text.Length && char.IsWhiteSpace(text[i]); i++)
            if (text[i] is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029') start = i + 1;
        return new DataObject(DataFormats.UnicodeText, text[start..]);
    }

    internal DataObject DragPayload() => DragPayload(Editor.Text);

    private void DragTextMove(object sender, MouseEventArgs e)
        => DragDraft(DragText, Editor.Text, dragAnchor, e, StopFollowing, Inform, ClearStatus);

    internal static void DragDraft(Button button, string text, Point anchor, MouseEventArgs e,
        Action stop, Action<string, bool> inform, Action clear)
    {
        if (e.LeftButton != MouseButtonState.Pressed || !button.IsMouseCaptured) return;
        var distance = e.GetPosition(button) - anchor;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        button.ReleaseMouseCapture();
        var payload = DragPayload(text);
        if (string.IsNullOrWhiteSpace((string)payload.GetData(DataFormats.UnicodeText))) return;
        stop();
        try
        {
            var effect = DragDrop.DoDragDrop(button, payload, DragDropEffects.Copy);
            if (effect == DragDropEffects.None) inform("目标未接收文字。", true);
            else clear();
        }
        catch (Exception) { inform("拖放未完成，请尝试复制。", true); }
    }

    internal void FollowClick(object? sender, RoutedEventArgs? e)
    {
        if (followTimer.IsEnabled) { StopFollowing(); return; }
        if (waiting) EndPick();
        CancelTyping();
        CloseDrawer();
        ClearStatus();
        followTimer.Start(this, Editor, reason =>
        {
            UpdateToggleIcons();
            if (reason != null) Inform(reason);
        });
        UpdateToggleIcons();
    }

    private void StopFollowing() => followTimer.StopFollowing();
    internal Task<bool> ResumeAfterClick(nint window) => followTimer.ResumeAfterClick(window);
}

// Only the currently visible editor may own the process-wide mouse registration.
internal sealed class DualCursor
{
    private static DualCursor? active;
    private readonly DispatcherTimer followTimer = new() { Interval = TimeSpan.FromMilliseconds(35) };
    private long lastClick;
    private bool pressed, checking;
    private nint reference, releasedWindow, hwnd;
    private HwndSource? mouseSource;
    private volatile int followGeneration;
    private Window owner = null!;
    private TextBox field = null!;
    private Action<string?> stopped = null!;
    internal bool IsEnabled => followTimer.IsEnabled;

    internal void Start(Window window, TextBox editor, Action<string?> onStop)
    {
        if (!editor.IsVisible || window.Handle() == 0) return;
        active?.StopFollowing();
        active = this;
        owner = window;
        field = editor;
        stopped = onStop;
        hwnd = window.Handle();
        owner.Topmost = true;
        field.Focus();
        field.IsVisibleChanged += VisibilityChanged;
        if (!Program.Testing) followTimer.Tick += OnFollowTick;
        if (!Program.Testing && hwnd != 0 && HwndSource.FromHwnd(hwnd) is { } source && Native.WatchMouse(hwnd))
        {
            mouseSource = source;
            source.AddHook(FollowInput);
        }
        followTimer.Start();
    }

    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs args)
    {
        if (!field.IsVisible) StopFollowing();
    }

    internal void StopFollowing(string? reason = null)
    {
        if (!followTimer.IsEnabled) return;
        followTimer.Stop();
        followTimer.Tick -= OnFollowTick;
        field.IsVisibleChanged -= VisibilityChanged;
        active = null;
        if (mouseSource != null)
        {
            Native.WatchMouse(0);
            if (!mouseSource.IsDisposed) mouseSource.RemoveHook(FollowInput);
            mouseSource = null;
        }
        ++followGeneration;
        reference = releasedWindow = 0;
        lastClick = 0;
        pressed = checking = false;
        stopped(reason);
    }

    // A short click can start and end between dispatcher ticks. Do not mark
    // WM_INPUT handled: Windows still needs its default message processing.
    private nint FollowInput(nint handle, int message, nint w, nint l, ref bool handled)
    {
        const int wmInput = 0x00ff;
        if (message != wmInput) return 0;
        var buttons = Native.LeftTransitions(l);
        if (buttons != 0) FollowMouse(buttons, Native.GetForegroundWindow());
        return 0;
    }

    internal void FollowMouse(ushort buttons, nint window)
    {
        if (!followTimer.IsEnabled) return;
        if ((buttons & 1) != 0)
        {
            if (checking) { ++followGeneration; checking = false; }
            pressed = true;
            releasedWindow = 0;
        }
        if ((buttons & 2) != 0 && pressed)
        {
            pressed = false;
            releasedWindow = Native.IsOurWindow(window) ? 0 : window;
            lastClick = Environment.TickCount64;
        }
    }

    private async void OnFollowTick(object? sender, EventArgs e)
    {
        // These paths are exclusive. Poll only when registration failed.
        if (mouseSource == null && Native.LeftDown != pressed)
            FollowMouse(pressed ? (ushort)2 : (ushort)1, Native.GetForegroundWindow());
        if (releasedWindow != 0) await CheckFollowClick();
    }

    internal async Task<bool> CheckFollowClick()
    {
        if (releasedWindow == 0 || Environment.TickCount64 - lastClick < 140) return false;
        nint window = releasedWindow;
        releasedWindow = 0;
        if (window != Native.GetForegroundWindow() || (reference != 0 && window != reference))
        {
            StopFollowing("参考窗口已切换，双光标已暂停。");
            return false;
        }
        return await ResumeAfterClick(window);
    }

    internal async Task<bool> ResumeAfterClick(nint window)
    {
        if (!followTimer.IsEnabled || !field.IsVisible || checking || window == 0 || Native.IsOurWindow(window) ||
            Native.GetForegroundWindow() != window || Native.LeftDown) return false;
        int generation = followGeneration;
        checking = true;
        bool allowed;
        try
        {
            allowed = await Task.Run(() =>
            {
                Native.GetWindowThreadProcessId(window, out var pid);
                var control = AutomationElement.FocusedElement;
                if (control == null) return false;
                var info = control.Current;
                if (info.ProcessId != pid || info.IsPassword || !info.IsEnabled) return false;
                var kind = info.ControlType;
                if (kind == ControlType.ComboBox ||
                    kind == ControlType.Menu || kind == ControlType.MenuItem || kind == ControlType.Spinner) return false;
                // A read-only reference viewer can expose a native Edit control.
                // Never treat an absent read-only property as proof of safety.
                if (kind == ControlType.Edit &&
                    control.GetCurrentPropertyValue(ValuePattern.IsReadOnlyProperty, true) is not true) return false;
                if (control.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) &&
                    pattern is ValuePattern value && !value.Current.IsReadOnly) return false;
                // A Document may be editable even when it has no ValuePattern.
                if (kind == ControlType.Document &&
                    (!control.TryGetCurrentPattern(TextPattern.Pattern, out var text) ||
                     text is not TextPattern document ||
                     document.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is not true))
                    return false;
                bool readable = kind == ControlType.Edit || kind == ControlType.Button || kind == ControlType.Hyperlink ||
                    kind == ControlType.TabItem || kind == ControlType.ListItem ||
                    kind == ControlType.Document || kind == ControlType.Text || kind == ControlType.List ||
                    kind == ControlType.TreeItem || kind == ControlType.RadioButton || kind == ControlType.CheckBox;
                return readable && Automation.Compare(control, AutomationElement.FocusedElement);
            }).WaitAsync(TimeSpan.FromMilliseconds(850));
        }
        catch (Exception) { allowed = false; }
        if (generation != followGeneration) return false;
        if (window != Native.GetForegroundWindow())
        {
            StopFollowing("参考窗口已切换，双光标已暂停。");
            return false;
        }
        if (Native.LeftDown) { checking = false; return false; }
        if (!allowed || !field.IsVisible)
        {
            StopFollowing("双光标已暂停。");
            return false;
        }
        // Activation can finish asynchronously even after Activate returns
        // true. Check the actual foreground before falling back to UIA.
        if (owner.Activate() && Native.GetForegroundWindow() != hwnd) await Task.Delay(45);
        if (generation != followGeneration) return false;
        if (Native.GetForegroundWindow() == window && !Native.LeftDown)
        {
            try
            {
                var mine = hwnd;
                long until = Environment.TickCount64 + 350;
                await Task.Run(() =>
                {
                    var draftWindow = AutomationElement.FromHandle(mine);
                    if (generation == followGeneration && Environment.TickCount64 < until &&
                        Native.GetForegroundWindow() == window && !Native.LeftDown)
                        draftWindow.SetFocus();
                }).WaitAsync(TimeSpan.FromMilliseconds(400));
            }
            catch (Exception) { /* Check actual focus below. */ }
        }
        if (Native.GetForegroundWindow() == window) await Task.Delay(45);
        await Dispatcher.Yield(DispatcherPriority.Input);
        if (generation != followGeneration) return false;
        checking = false;
        if (!field.IsVisible || Native.GetForegroundWindow() != hwnd || !field.Focus() || !field.IsKeyboardFocused)
        {
            StopFollowing("双光标已暂停。");
            return false;
        }
        reference = window;
        return true;
    }
}
