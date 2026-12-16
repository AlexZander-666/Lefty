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
        if (text.Any(c => char.IsControl(c) && c is not ('\r' or '\n')))
            return "请先移除制表符和其他控制字符，换行可以保留。";
        try { _ = new UnicodeEncoding(false, false, true).GetByteCount(text); }
        catch (EncoderFallbackException) { return "草稿含有无效字符，请修改后重试。"; }
        return null;
    }

    private static bool Modified() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(
        key => (Native.GetAsyncKeyState(key) & 0x8000) != 0);

    internal static bool Writable(object password, object readOnly) => password is false && readOnly is false;

    private static int[]? FocusedField(nint window, bool nativeRich = false)
    {
        if (window == 0 || Native.GetForegroundWindow() != window || Native.IsOurWindow(window)) return null;
        Native.GetWindowThreadProcessId(window, out uint pid);
        var field = AutomationElement.FocusedElement;
        if (field == null) return null;
        var info = field.Current;
        if (info.ProcessId != pid || !(info.ControlType == ControlType.Edit ||
                nativeRich && info.ControlType == ControlType.Document) ||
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
            for (int i = 0; Modified() && i < 50; ++i) await Task.Delay(30, token);
            if (Modified() || !guard.StillFocused) return interrupted;
            string draft = text.ReplaceLineEndings("\n");
            string reason = "";
            using var lines = draft.Contains('\n') ? WriteTarget.BeginLines(window,draft,out reason) : null;
            int[]? initial = FocusedField(window, lines?.IsRich == true);
            if (initial is not { Length: > 0 }) return "无法核实目标，请选择其他应用中的普通可编辑文本框。";
            if (lines == null && reason.Length != 0) return reason;
            var keyboard = new InputSimulator().Keyboard;
            var elements = StringInfo.GetTextElementEnumerator(draft);
            bool Confirmed() => !token.IsCancellationRequested &&
                FocusedField(window, lines?.IsRich == true) is { } current && current.SequenceEqual(initial) &&
                !Modified() && !Native.LeftDown && guard.StillFocused;
            while (elements.MoveNext())
            {
                await Task.Delay(45, token);
                bool caret = lines?.CanTypeAt(elements.ElementIndex) != false;
                if (!caret || !Confirmed())
                {
                    if (Program.Testing) Console.WriteLine($"Synthetic target interrupted at {elements.ElementIndex}: caret={caret}, focus={guard.StillFocused}, modified={Modified()}, pointer={Native.LeftDown}");
                    return interrupted;
                }
                token.ThrowIfCancellationRequested();
                var character = elements.GetTextElement();
                if (character == "\n")
                {
                    if (lines == null || !lines.InsertBreak(elements.ElementIndex,Confirmed))
                    {
                        if (Program.Testing) Console.WriteLine($"Synthetic paragraph interrupted at {elements.ElementIndex}, focus={guard.StillFocused}");
                        return interrupted;
                    }
                }
                else keyboard.TextEntry(character);
            }
            if (lines != null)
            {
                await Task.Delay(45,token);
                if (!Confirmed() || !lines.Complete()) return interrupted;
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
        if (string.IsNullOrWhiteSpace(Editor.Text)) { ClearStatus(); Editor.Focus(); return; }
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
    private const int ConfirmationId = 300;
    private bool confirmationRegistered;
    private string stopKey = "";

    private void ReleaseConfirmationKeys()
    {
        if (source is { IsDisposed: false } window)
        {
            if (confirmationRegistered) Native.UnregisterHotKey(window.Handle, ConfirmationId);
            window.RemoveHook(Hotkey);
        }
        confirmationRegistered = false;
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
            notify(english ? "Assign a confirmation key in Hotkeys." : "请先在「一键搞定」中设置确认模拟输入的按键。", true);
            return false;
        }
        source = HwndSource.FromHwnd(owner.Handle());
        if (source == null) return false;
        source.AddHook(Hotkey);
        var chord = map.Simulate;
        confirmationRegistered = chord.Register(source.Handle, ConfirmationId);
        if (!confirmationRegistered)
        {
            ReleaseConfirmationKeys();
            string message = english
                ? $"Shortcut conflict. {chord} is unavailable. Typing did not start. Change “Go for It” in Hotkeys."
                : $"快捷键冲突，{chord} 已被占用，未开始模拟输入。请在「一键搞定」中修改「真敲了啊」。";
            notify(message, true);
            conflict?.Invoke(message);
            return false;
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
        if (msg == 0x0312 && !Program.Testing && typing != null && confirmationRegistered && (int)w == ConfirmationId)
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
