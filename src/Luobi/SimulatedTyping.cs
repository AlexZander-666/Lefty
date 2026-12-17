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
    // Owned by one confirmed request, never persisted. Only an explicit
    // confirmation on the original field may continue a suspended suffix.
    internal sealed class Progress
    {
        internal volatile bool PauseRequested;
        internal int Offset;
        internal volatile int Sent;
        internal nint Target;
        internal int[]? Field;
        internal bool Paused;
        private string? value;
        private int selectionStart, selectionEnd;

        private static bool ReadPosition(nint window, int[] field, out string value, out int start, out int end)
        {
            value = "";
            start = end = 0;
            if (Native.GetForegroundWindow() != window || Native.IsOurWindow(window)) return false;
            Native.GetWindowThreadProcessId(window, out uint pid);
            var element = AutomationElement.FocusedElement;
            if (element == null || element.Current.ProcessId != pid || !element.Current.HasKeyboardFocus ||
                !element.GetRuntimeId().SequenceEqual(field) || !Writable(element.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true),
                    element.GetCurrentPropertyValue(ValuePattern.IsReadOnlyProperty, true)) ||
                !element.TryGetCurrentPattern(ValuePattern.Pattern, out var v) || v is not ValuePattern text ||
                !element.TryGetCurrentPattern(TextPattern.Pattern, out var t) || t is not TextPattern range ||
                range.GetSelection() is not [var selection]) return false;
            value = text.Current.Value;
            if (value.Length > 65536) return false;
            var prefix = range.DocumentRange;
            prefix.MoveEndpointByRange(System.Windows.Automation.Text.TextPatternRangeEndpoint.End,
                selection, System.Windows.Automation.Text.TextPatternRangeEndpoint.Start);
            start = prefix.GetText(65537).Length;
            end = start + selection.GetText(65537).Length;
            return end <= 65536;
        }

        internal bool Suspend(nint window, int[] field, int offset)
        {
            if (!ReadPosition(window, field, out var text, out selectionStart, out selectionEnd)) return false;
            value = text;
            Target = window;
            Field = field;
            Offset += offset;
            Paused = true;
            return true;
        }

        internal bool Matches(nint window, int[] current) => Field == null ||
            (Target == window && Field.SequenceEqual(current) && ReadPosition(window, current, out var text, out int a, out int b)
                && value == text && a == selectionStart && b == selectionEnd);
    }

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
    internal static async Task<string> Run(string text, nint window, CancellationToken token, Progress? progress = null)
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
            string draft = text.ReplaceLineEndings("\n")[(progress?.Offset ?? 0)..];
            string reason = "";
            using var lines = draft.Contains('\n') ? WriteTarget.BeginLines(window,draft,out reason) : null;
            int[]? initial = FocusedField(window, lines?.IsRich == true);
            if (initial is not { Length: > 0 }) return "无法核实目标，请选择其他应用中的普通可编辑文本框。";
            if (progress != null && !progress.Matches(window, initial)) return interrupted;
            if (lines == null && reason.Length != 0) return reason;
            var keyboard = new InputSimulator().Keyboard;
            var elements = StringInfo.GetTextElementEnumerator(draft);
            bool Confirmed() => !token.IsCancellationRequested &&
                FocusedField(window, lines?.IsRich == true) is { } current && current.SequenceEqual(initial) &&
                !Modified() && !Native.LeftDown && guard.StillFocused;
            while (elements.MoveNext())
            {
                await Task.Delay(45, token);
                // The modifier can arrive before the capture hotkey message.
                // Never send text with a modifier held or through an overlay.
                for (int n = 0; progress != null && !progress.PauseRequested && Modified() && n < 30; ++n)
                    await Task.Delay(20, token);
                bool caret = lines?.CanTypeAt(elements.ElementIndex) != false;
                if (progress?.PauseRequested == true)
                {
                    if (!caret || !guard.StillFocused || FocusedField(window, lines?.IsRich == true) is not { } field ||
                        !field.SequenceEqual(initial) || !progress.Suspend(window, initial, elements.ElementIndex) ||
                        !guard.StillFocused) return interrupted;
                    return "";
                }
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
                if (progress != null) progress.Sent = progress.Offset + elements.ElementIndex + character.Length;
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
    internal bool CancelTyping() => typing?.Cancel() == true;
    internal void PreviewTypingForTest()
    {
        if (!Program.Testing) throw new InvalidOperationException();
        typing ??= new TypingSession(this, Editor, TypingRow, TypingGuide, (_, _) => { });
        typing.PreviewForTest(Shortcuts, appearance.English);
    }

    internal bool TypingActive => typing?.Active == true;
}

// Keep confirmation bound to the editor that initiated it. Switching surfaces,
// changing the text or hiding the editor must disarm the pending operation.
internal sealed class TypingSession(Window owner, TextBox editor, DockPanel row, TextBlock guide,
    Action<string, bool> notify)
{
    private CancellationTokenSource? typing;
    private HwndSource? source;
    private const int ConfirmationId = 300;
    private Chord? confirmation;
    private KeyMap shortcuts = KeyMap.Default;
    private bool english, suspended;
    private int generation;
    private SimulatedTyping.Progress? progress;
    private Task? worker;
    internal bool Active => typing != null;
    internal static string Prompt(Chord key, bool english) =>
        english ? $"Press {key} to type" : $"按 {key} 进行输入";

    private void ReleaseConfirmationKeys()
    {
        if (source is { IsDisposed: false } window)
        {
            if (confirmation != null) Native.UnregisterHotKey(window.Handle, ConfirmationId);
            window.RemoveHook(Hotkey);
        }
        confirmation = null;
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
        shortcuts = map;
        this.english = english;
        if (!Arm(conflict)) return false;
        // A test window never accepts a physical confirmation hotkey.
        if (Program.Testing) { ReleaseConfirmationKeys(); return false; }
        BeginWaiting();
        return true;
    }

    private bool Arm(Action<string>? conflict = null)
    {
        source = HwndSource.FromHwnd(owner.Handle());
        if (source == null) return false;
        source.AddHook(Hotkey);
        var chord = shortcuts.Simulate;
        if (!chord.Register(source.Handle, ConfirmationId))
        {
            ReleaseConfirmationKeys();
            string message = english
                ? $"Shortcut conflict. {chord} is unavailable. Typing did not start. Change “Go for It” in Hotkeys."
                : $"快捷键冲突，{chord} 已被占用，未开始模拟输入。请在「一键搞定」中修改「真敲了啊」。";
            notify(message, true);
            conflict?.Invoke(message);
            return false;
        }
        confirmation = chord;
        return true;
    }

    internal void PreviewForTest(KeyMap map, bool en)
    {
        if (!Program.Testing || typing != null) throw new InvalidOperationException();
        shortcuts = map;
        english = en;
        BeginWaiting();
    }

    private void BeginWaiting()
    {
        progress = new();
        typing = new CancellationTokenSource();
        editor.TextChanged += Changed;
        editor.IsVisibleChanged += VisibilityChanged;
        notify("", false);
        guide.Text = Prompt(shortcuts.Simulate, english);
        row.Visibility = Visibility.Visible;
        Expire(typing, ++generation);
    }

    internal async Task DuringCapture(Func<Task> capture)
    {
        if (typing is not { } request || suspended) { await capture(); return; }
        suspended = true;
        ++generation;
        ReleaseConfirmationKeys();
        try
        {
            if (worker is { IsCompleted: false } pending && progress != null)
            {
                progress.PauseRequested = true;
                await pending;
            }
            await capture();
        }
        finally
        {
            suspended = false;
            if (typing == request)
            {
                if (!editor.IsVisible) Cancel();
                else if (!Program.Testing && !Arm()) Cancel(notifyCancel: false);
                else
                {
                    guide.Text = Prompt(shortcuts.Simulate, english);
                    Expire(request, ++generation);
                }
            }
        }
    }

    private void Changed(object sender, TextChangedEventArgs e) => Cancel();
    private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!editor.IsVisible && !suspended) Cancel();
    }

    private async void Expire(CancellationTokenSource request, int epoch)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(30), request.Token); }
        catch (OperationCanceledException) { return; }
        if (typing == request && epoch == generation && source != null) Cancel();
    }

    private nint Hotkey(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x0312 && !Program.Testing && typing != null && confirmation is { } chord && (int)w == ConfirmationId)
        {
            handled = true;
            if (chord.MatchesHotkey(l)) worker = ConfirmTyping(typing);
            else Cancel();
        }
        return 0;
    }

    private async Task ConfirmTyping(CancellationTokenSource request)
    {
        ReleaseConfirmationKeys();
        var checkpoint = progress!;
        checkpoint.PauseRequested = checkpoint.Paused = false;
        var operation = SimulatedTyping.Run(editor.Text, Native.GetForegroundWindow(), request.Token, checkpoint);
        guide.Text = english ? "Typing…" : "正在输入…";
        var result = await operation;
        if (typing != request) return;
        if (checkpoint.Paused && result.Length == 0) return;
        Cancel(notifyCancel: false);
        notify(result, result.Length > 0);
    }

    internal bool Cancel(bool notifyCancel = true)
    {
        if (typing == null) return false;
        ReleaseConfirmationKeys();
        editor.TextChanged -= Changed;
        editor.IsVisibleChanged -= VisibilityChanged;
        var request = typing;
        typing = null;
        progress = null;
        worker = null;
        request.Cancel();
        request.Dispose();
        row.Visibility = Visibility.Collapsed;
        if (notifyCancel && editor.IsVisible) notify("已取消模拟输入。", false);
        return true;
    }
}
