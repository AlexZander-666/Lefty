using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using GregsStack.InputSimulatorStandard;

namespace Luobi;

internal static class SimulatedTyping
{
    internal static string? Rejection(string text, bool pro)
    {
        if (!pro) return "模拟键盘输入仅限 Pro。可在「外观与形状」开启 Pro 预览。";
        if (text.Length is 0 or > 4096) return "请先写下 1 至 4096 个字符。";
        if (text.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029'))
            return "仅模拟单行文字，请先移除换行、制表符和控制字符。";
        try { _ = new UnicodeEncoding(false, false, true).GetByteCount(text); }
        catch (EncoderFallbackException) { return "草稿含有无效字符，请修改后重试。"; }
        return null;
    }

    private static bool Modified() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(
        key => (Native.GetAsyncKeyState(key) & 0x8000) != 0);

    private static int[]? FocusedField(nint window)
    {
        if (window == 0 || Native.GetForegroundWindow() != window || Native.IsOurWindow(window)) return null;
        Native.GetWindowThreadProcessId(window, out uint pid);
        var field = AutomationElement.FocusedElement;
        if (field == null) return null;
        var info = field.Current;
        if (info.ProcessId != pid || info.ControlType != ControlType.Edit || info.IsPassword ||
            !info.HasKeyboardFocus || !info.IsEnabled || info.IsOffscreen ||
            !field.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) ||
            pattern is not ValuePattern value || value.Current.IsReadOnly) return null;
        return field.GetRuntimeId();
    }

    // Run UI Automation on an MTA worker. Only the confirmed field may receive text.
    internal static async Task<string> Run(string text, bool pro, nint window, CancellationToken token)
    {
        if (Rejection(text, pro) is { } why) return why;
        const string interrupted = "模拟输入已停止，请核对目标内容。";
        try
        {
            int[]? initial = FocusedField(window);
            if (initial is not { Length: > 0 }) return "无法核实目标，请选择其他应用中的普通可编辑文本框。";
            for (int i = 0; Modified() && i < 50; ++i) await Task.Delay(30, token);
            var keyboard = new InputSimulator().Keyboard;
            var elements = StringInfo.GetTextElementEnumerator(text);
            while (elements.MoveNext())
            {
                await Task.Delay(45, token);
                if (FocusedField(window) is not { } current || !current.SequenceEqual(initial) ||
                    Modified() || Native.LeftDown || Native.GetForegroundWindow() != window) return interrupted;
                token.ThrowIfCancellationRequested();
                keyboard.TextEntry(elements.GetTextElement());
            }
            return "模拟输入结束，请核对目标内容。";
        }
        catch (Exception) { return interrupted; }
    }
}

public partial class Desk
{
    private CancellationTokenSource? typing;
    private bool armed;

    private async void SimulateClick(object sender, RoutedEventArgs e)
    {
        StopFollowing();
        EndPick();
        CloseDrawer();
        if (SimulatedTyping.Rejection(Editor.Text, profile.ProPreview) is { } error)
        {
            Inform(error, true);
            return;
        }
        if (typing != null || busy || Program.Testing) return;
        if (!Shortcuts.Simulate.Register(hwnd, 'K'))
        {
            Inform("Ctrl+Alt+K 已被占用，未开始模拟输入。", true);
            return;
        }
        armed = true;
        target = null;
        RefreshTarget();
        ClearStatus();
        var request = typing = new CancellationTokenSource();
        TypingRow.Visibility = Visibility.Visible;
        FitEditor();
        TypingGuide.Text = HintKeys(this.T("30 秒内点选允许模拟输入的文本框，按 Ctrl+Alt+K 确认。"));
        TypingRow.BringIntoView();
        try { await Task.Delay(TimeSpan.FromSeconds(30), request.Token); }
        catch (OperationCanceledException) { return; }
        if (typing == request && armed) CancelTyping();
    }

    private async void ConfirmTyping()
    {
        if (!armed || typing is not { } request) return;
        armed = false;
        Native.UnregisterHotKey(hwnd, 'K');
        var window = Native.GetForegroundWindow();
        string text = Editor.Text;
        bool pro = profile.ProPreview;
        TypingGuide.Text = HintKeys(this.T("正在逐字输入，按 Ctrl+Alt+L 停止。"));
        var token = request.Token;
        var result = await Task.Run(() => SimulatedTyping.Run(text, pro, window, token));
        if (typing != request) return;
        CancelTyping();
        Inform(result);
    }

    private void CancelTypingClick(object sender, RoutedEventArgs e) => CancelTyping();
    private bool CancelTyping()
    {
        if (typing == null) return false;
        if (armed) Native.UnregisterHotKey(hwnd, 'K');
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
