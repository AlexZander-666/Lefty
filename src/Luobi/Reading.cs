using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Threading;

namespace Luobi;

public partial class Desk
{
    private Point dragAnchor;
    private readonly DispatcherTimer followTimer = new() { Interval = TimeSpan.FromMilliseconds(35) };
    private long lastClick;
    private bool pressed, checking;
    private nint reference;
    private volatile int followGeneration;

    private void DragStart(object sender, MouseButtonEventArgs e) => dragAnchor = e.GetPosition(DragText);
    private void ExplainDrag(object sender, RoutedEventArgs e)
        => Inform("按住「拖出文字」拖到输入框后松开。");

    private string DragContent()
    {
        string text = Editor.Text;
        int start = 0;
        for (int i = 0; i < text.Length && char.IsWhiteSpace(text[i]); i++)
            if (text[i] is '\r' or '\n' or '\u0085' or '\u2028' or '\u2029') start = i + 1;
        return text[start..];
    }

    internal DataObject DragPayload() => new(DataFormats.UnicodeText, DragContent());

    private void DragTextMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || !DragText.IsMouseCaptured) return;
        var distance = e.GetPosition(DragText) - dragAnchor;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        DragText.ReleaseMouseCapture();
        var payload = DragPayload();
        if (string.IsNullOrWhiteSpace((string)payload.GetData(DataFormats.UnicodeText))) return;
        StopFollowing();
        try
        {
            var effect = DragDrop.DoDragDrop(DragText, payload, DragDropEffects.Copy);
            if (effect == DragDropEffects.None) Inform("目标未接收文字。", true);
            else ClearStatus();
        }
        catch (Exception) { Inform("拖放未完成，请尝试复制。", true); }
    }

    internal void FollowClick(object? sender, RoutedEventArgs? e)
    {
        if (followTimer.IsEnabled) { StopFollowing(); return; }
        if (waiting) EndPick();
        CloseDrawer();
        Topmost = true;
        Editor.Focus();
        ClearStatus();
        followTimer.Start();
        UpdateToggleIcons();
    }

    private void StopFollowing(string? reason = null)
    {
        if (!followTimer.IsEnabled) return;
        followTimer.Stop();
        ++followGeneration;
        reference = 0;
        lastClick = 0;
        pressed = checking = false;
        UpdateToggleIcons();
        if (reason != null) Inform(reason);
    }

    // Only watch left-button transitions during this explicit mode. No keyboard
    // hook, input forwarding, clipboard access or capture of reference text.
    private async void OnFollowTick(object? sender, EventArgs e)
    {
        if (Native.LeftDown)
        {
            if (checking) { ++followGeneration; checking = false; }
            pressed = true;
            lastClick = 0;
            return;
        }
        if (checking) return;
        if (pressed)
        {
            pressed = false;
            if (!IsActive) lastClick = Environment.TickCount64;
            return;
        }
        if (lastClick == 0 || Environment.TickCount64 - lastClick < 140) return;
        lastClick = 0;
        nint window = Native.GetForegroundWindow();
        if (window == 0 || Native.IsOurWindow(window)) return;
        if (reference != 0 && window != reference)
        {
            StopFollowing("参考窗口已切换，双光标已暂停。");
            return;
        }
        await ResumeAfterClick(window);
    }

    internal async Task<bool> ResumeAfterClick(nint window)
    {
        if (!followTimer.IsEnabled || Native.GetForegroundWindow() != window) return false;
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
                if (kind == ControlType.Edit || kind == ControlType.ComboBox ||
                    kind == ControlType.Menu || kind == ControlType.MenuItem || kind == ControlType.Spinner) return false;
                if (control.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) &&
                    pattern is ValuePattern value && !value.Current.IsReadOnly) return false;
                // A Document may be editable even when it has no ValuePattern.
                if (kind == ControlType.Document &&
                    (!control.TryGetCurrentPattern(TextPattern.Pattern, out var text) ||
                     text is not TextPattern document ||
                     document.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is not true))
                    return false;
                bool readable = kind == ControlType.Button || kind == ControlType.Hyperlink ||
                    kind == ControlType.TabItem || kind == ControlType.ListItem ||
                    kind == ControlType.Document || kind == ControlType.Text || kind == ControlType.List ||
                    kind == ControlType.TreeItem || kind == ControlType.RadioButton || kind == ControlType.CheckBox;
                return readable && Automation.Compare(control, AutomationElement.FocusedElement);
            }).WaitAsync(TimeSpan.FromMilliseconds(850));
        }
        catch (Exception) { allowed = false; }
        if (generation != followGeneration) return false;
        if (window != Native.GetForegroundWindow() || Native.LeftDown) { checking = false; return false; }
        bool requested = allowed && Activate();
        if (!requested && allowed && Native.GetForegroundWindow() == window)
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
                requested = Native.GetForegroundWindow() == hwnd;
            }
            catch (Exception) { requested = false; }
        }
        if (requested && Native.GetForegroundWindow() != hwnd) await Task.Delay(45);
        if (generation != followGeneration) return false;
        checking = false;
        if (!requested || Native.GetForegroundWindow() != hwnd)
        {
            StopFollowing("双光标已暂停。");
            return false;
        }
        reference = window;
        Editor.Focus();
        ClearStatus();
        return true;
    }
}
