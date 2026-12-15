using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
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
    private CancellationTokenSource? typing;
    private bool armed;
    private readonly System.Collections.Generic.HashSet<int> confirmationKeys = new();

    private void ReleaseConfirmationKeys()
    {
        foreach (int id in confirmationKeys) Native.UnregisterHotKey(hwnd, id);
        confirmationKeys.Clear();
    }

    private async void SimulateClick(object sender, RoutedEventArgs e)
    {
        StopFollowing();
        EndPick();
        CloseDrawer();
        if (SimulatedTyping.Rejection(Editor.Text) is { } error)
        {
            Inform(error, true);
            return;
        }
        if (typing != null || busy) return;
        if (!Shortcuts.Enabled(Feature.Simulate) || !Shortcuts.Simulate.Valid)
        {
            Inform(appearance.English ? "Assign a confirmation key in Shortcuts." : "请先在「快捷键」中设置确认模拟输入的按键。", true);
            return;
        }
        foreach (var chord in Shortcuts.KeysFor(Feature.Simulate))
        {
            int id = 300 + confirmationKeys.Count;
            if (!chord.Register(hwnd, id))
            {
                ReleaseConfirmationKeys();
                string message = appearance.English
                    ? $"Shortcut conflict. {chord} is unavailable. Typing did not start. Change “Confirm typing” in Keyboard shortcuts."
                    : $"快捷键冲突，{chord} 已被占用，未开始模拟输入。请在「快捷键」中修改「确认模拟输入」。";
                Inform(message, true);
                bool edit;
                busy = true;
                try { edit = Confirmation.Ask(this, appearance, message, appearance.English ? "Edit shortcuts" : "修改快捷键"); }
                finally { busy = false; }
                if (edit) CommandRequested?.Invoke(Feature.Shortcuts);
                return;
            }
            confirmationKeys.Add(id);
        }
        // Tests exercise registration conflicts but never arm a real typing session.
        if (Program.Testing) { ReleaseConfirmationKeys(); return; }
        armed = true;
        target = null;
        RefreshTarget();
        ClearStatus();
        var request = typing = new CancellationTokenSource();
        TypingRow.Visibility = Visibility.Visible;
        FitEditor();
        TypingGuide.Text = HintKeys(this.T("30 秒内点选允许模拟输入的文本框，按 {simulate} 确认。"));
        TypingRow.BringIntoView();
        try { await Task.Delay(TimeSpan.FromSeconds(30), request.Token); }
        catch (OperationCanceledException) { return; }
        if (typing == request && armed) CancelTyping();
    }

    private async void ConfirmTyping()
    {
        if (!armed || typing is not { } request) return;
        armed = false;
        ReleaseConfirmationKeys();
        var window = Native.GetForegroundWindow();
        string text = Editor.Text;
        var token = request.Token;
        var operation = SimulatedTyping.Run(text, window, token);
        TypingGuide.Text = HintKeys(this.T("正在逐字输入，按 {desk} 停止。"));
        var result = await operation;
        if (typing != request) return;
        CancelTyping();
        if (result.Length > 0) Inform(result, true);
        else ClearStatus();
    }

    private void CancelTypingClick(object sender, RoutedEventArgs e) => CancelTyping();
    private bool CancelTyping()
    {
        if (typing == null) return false;
        if (armed) ReleaseConfirmationKeys();
        armed = false;
        var request = typing;
        typing = null;
        request.Cancel();
        request.Dispose();
        TypingRow.Visibility = Visibility.Collapsed;
        if (!quitting) Inform("已取消模拟输入。");
        return true;
    }
}
