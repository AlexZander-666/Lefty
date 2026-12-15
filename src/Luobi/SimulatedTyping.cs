using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using GregsStack.InputSimulatorStandard;
using Luobi.Delivery;

namespace Luobi;

internal static class SimulatedTyping
{
    internal static string? Rejection(string text)
    {
        if (text.Length is 0 or > 4096) return "请先写下 1 至 4096 个字符。";
        if (text.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029'))
            return "仅模拟单行文字，请先移除换行、制表符和控制字符。";
        try { _ = new UnicodeEncoding(false, false, true).GetByteCount(text); }
        catch (EncoderFallbackException) { return "草稿含有无效字符，请修改后重试。"; }
        return null;
    }

    private static bool Modified() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(
        key => (Native.GetAsyncKeyState(key) & 0x8000) != 0);

    internal static bool Writable(object password, object readOnly) => password is false && readOnly is false;

    private static int[]? FocusedField(nint window)
    {
        if (window == 0 || Native.GetForegroundWindow() != window || Native.IsOurWindow(window)) return null;
        Native.GetWindowThreadProcessId(window, out uint pid);
        var field = AutomationElement.FocusedElement;
        if (field == null) return null;
        var info = field.Current;
        if (info.ProcessId != pid || info.ControlType != ControlType.Edit ||
            !info.HasKeyboardFocus || !info.IsEnabled || info.IsOffscreen ||
            !field.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) ||
            pattern is not ValuePattern ||
            !Writable(field.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true),
                field.GetCurrentPropertyValue(ValuePattern.IsReadOnlyProperty, true))) return null;
        return field.GetRuntimeId();
    }

    // Capture focus synchronously on confirmation. Keep all UI Automation on an MTA worker.
    internal static async Task<string> Run(string text, nint window, CancellationToken token)
    {
        if (Rejection(text) is { } why) return why;
        const string interrupted = "模拟输入已停止，请核对目标内容。";
        try
        {
            token.ThrowIfCancellationRequested();
            using var guard = FocusWatch.Capture(window);
            if (guard == null) return "无法核实目标，请选择其他应用中的普通可编辑文本框。";
            return await Task.Run(() => Type(guard), token);
        }
        catch (Exception) { return interrupted; }

        async Task<string> Type(FocusWatch guard)
        {
            if (!guard.StillFocused) return interrupted;
            int[]? initial = FocusedField(window);
            if (initial is not { Length: > 0 }) return "无法核实目标，请选择其他应用中的普通可编辑文本框。";
            for (int i = 0; Modified() && i < 50; ++i) await Task.Delay(30, token);
            var keyboard = new InputSimulator().Keyboard;
            var elements = StringInfo.GetTextElementEnumerator(text);
            while (elements.MoveNext())
            {
                await Task.Delay(45, token);
                if (FocusedField(window) is not { } current || !current.SequenceEqual(initial) ||
                    Modified() || Native.LeftDown || !guard.StillFocused) return interrupted;
                token.ThrowIfCancellationRequested();
                keyboard.TextEntry(elements.GetTextElement());
            }
            return "";
        }
    }
}

public partial class Desk
{
    private TypingSession? typing;

    private void SimulateClick(object sender, RoutedEventArgs e)
    {
        if (busy || quitting) return;
        if (Voice.Active)
        {
            Inform(appearance.English ? "Finish or cancel dictation first." : "请先完成或取消听写。", true);
            return;
        }
        StopFollowing();
        EndPick();
        CloseDrawer();
        typing ??= new TypingSession(this, Editor, TypingRow, TypingGuide, (message, error) =>
        {
            if (quitting) return;
            if (message.Length == 0) ClearStatus();
            else Inform(message, error);
        });
        if (!typing.Start(Shortcuts, appearance.English, EditConfirmationShortcut)) return;
        target = null;
        RefreshTarget();
        FitEditor();
        TypingRow.BringIntoView();
    }

    private void EditConfirmationShortcut(string message)
    {
        bool edit;
        busy = true;
        try { edit = Confirmation.Ask(this, appearance, message, appearance.English ? "Edit shortcuts" : "修改快捷键"); }
        finally { busy = false; }
        if (edit) CommandRequested?.Invoke(Feature.Shortcuts);
    }

    private void CancelTypingClick(object sender, RoutedEventArgs e) => CancelTyping();
    private bool CancelTyping() => typing?.Cancel() == true;
}

// Keep confirmation bound to the editor that initiated it. Switching surfaces,
// changing the text or hiding the editor must disarm the pending operation.
internal sealed class TypingSession(Window owner, TextBox editor, DockPanel row, TextBlock guide,
    Action<string, bool> notify)
{
    private CancellationTokenSource? typing;
    private HwndSource? source;
    private readonly System.Collections.Generic.HashSet<int> confirmationKeys = new();
    private string stopKey = "";

    private void ReleaseConfirmationKeys()
    {
        if (source is { IsDisposed: false } window)
        {
            foreach (int id in confirmationKeys) Native.UnregisterHotKey(window.Handle, id);
            window.RemoveHook(Hotkey);
        }
        confirmationKeys.Clear();
        source = null;
    }

    internal bool Start(KeyMap map, bool english, Action<string>? conflict = null)
    {
        if (typing != null || !editor.IsVisible || !map.Enabled(Feature.StartTyping)) return false;
        if (SimulatedTyping.Rejection(editor.Text) is { } error)
        {
            notify(error, true);
            return false;
        }
        if (!map.Enabled(Feature.Simulate) || !map.Simulate.Valid)
        {
            notify(english ? "Assign a confirmation key in Shortcuts." : "请先在「快捷键」中设置确认模拟输入的按键。", true);
            return false;
        }
        source = HwndSource.FromHwnd(owner.Handle());
        if (source == null) return false;
        source.AddHook(Hotkey);
        foreach (var chord in map.KeysFor(Feature.Simulate))
        {
            int id = 300 + confirmationKeys.Count;
            if (!chord.Register(source.Handle, id))
            {
                ReleaseConfirmationKeys();
                string message = english
                    ? $"Shortcut conflict. {chord} is unavailable. Typing did not start. Change “Confirm typing” in Keyboard shortcuts."
                    : $"快捷键冲突，{chord} 已被占用，未开始模拟输入。请在「快捷键」中修改「确认模拟输入」。";
                notify(message, true);
                conflict?.Invoke(message);
                return false;
            }
            confirmationKeys.Add(id);
        }
        // Tests exercise registration conflicts but never arm a real typing session.
        if (Program.Testing) { ReleaseConfirmationKeys(); return false; }
        stopKey = map.Enabled(Feature.Desk) && map.Desk.Valid ? map.Desk.ToString() :
            (english ? "the tray icon" : "托盘图标");
        typing = new CancellationTokenSource();
        editor.TextChanged += Changed;
        editor.IsVisibleChanged += VisibilityChanged;
        notify("", false);
        guide.Text = owner.T("30 秒内点选允许模拟输入的文本框，按 {simulate} 确认。").Replace("{simulate}", map.Simulate.ToString());
        row.Visibility = Visibility.Visible;
        Expire(typing);
        return true;
    }

    private void Changed(object sender, TextChangedEventArgs e) => Cancel();
    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!editor.IsVisible) Cancel();
    }

    private async void Expire(CancellationTokenSource request)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), request.Token); }
        catch (OperationCanceledException) { return; }
        if (typing == request && source != null) Cancel();
    }

    private nint Hotkey(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x0312 && !Program.Testing && typing != null && confirmationKeys.Contains((int)w))
        {
            handled = true;
            ConfirmTyping(typing);
        }
        return 0;
    }

    private async void ConfirmTyping(CancellationTokenSource request)
    {
        ReleaseConfirmationKeys();
        var operation = SimulatedTyping.Run(editor.Text, Native.GetForegroundWindow(), request.Token);
        guide.Text = owner.T("正在逐字输入，按 {desk} 停止。").Replace("{desk}", stopKey);
        var result = await operation;
        if (typing != request) return;
        Cancel();
        notify(result, result.Length > 0);
    }

    internal bool Cancel()
    {
        if (typing == null) return false;
        ReleaseConfirmationKeys();
        editor.TextChanged -= Changed;
        editor.IsVisibleChanged -= VisibilityChanged;
        var request = typing;
        typing = null;
        request.Cancel();
        request.Dispose();
        row.Visibility = Visibility.Collapsed;
        if (editor.IsVisible) notify("已取消模拟输入。", false);
        return true;
    }
}
