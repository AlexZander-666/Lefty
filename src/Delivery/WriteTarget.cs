using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Automation;
using static Luobi.Delivery.Native;

namespace Luobi.Delivery;

public sealed class WriteTarget : IDisposable
{
    private const string Changed = "目标、焦点或选区已变，请重新选择输入框。";
    private const string Uncertain = "无法确认写入结果，请先检查目标，避免重复输入。";
    private const string Unsupported = "此应用未提供可核验的文本写入接口。";
    private const string NotEdit = "未检测到可编辑文本框，请点入文字输入区域。";
    private const string Password = "不能向密码框写入。";
    private const string ReadOnlyField = "该输入框为只读。";
    private readonly uint pid, thread;
    private readonly nint focus;
    private readonly string title, className;
    private readonly bool rich;
    private readonly AutomationElement? element;
    private readonly int[]? id;
    private readonly string? fieldClass, framework;
    private readonly Snapshot snapshot;
    private readonly FocusWatch? watch;
    private bool attempted;
    private bool disposed;

    public string Label { get; }
    public string EnglishLabel { get; }
    public nint WindowHandle { get; }
    public bool RequiresForeground => element != null;

    private readonly record struct Snapshot(string Text, int Start, int End, int Style, int Limit);
    private sealed class Refusal(string message) : Exception(message);

    private WriteTarget(nint window)
    {
        WindowHandle = window;
        thread = GetWindowThreadProcessId(window, out pid);
        focus = Focus(thread);
        if (focus == 0 || window == 0) throw new Refusal(Changed);
        className = Class(focus);
        title = Title(window);
        VerifyWindow(true);
        string kind = className.ToUpperInvariant();
        if (kind.StartsWith("WINDOWSFORMS10.", StringComparison.Ordinal))
            kind = kind.Split('.')[1];
        rich = kind is "RICHEDIT50W" or "RICHEDIT20W" or "RICHEDITD2DPT";
        if (kind == "EDIT" || rich) snapshot = ReadSnapshot();
        else
        {
            // A browser or custom widget may share its HWND with many fields.
            // Require the focused UIA Edit itself to prove identity, ownership,
            // password state and an empty, writable value. Never set a parent.
            if (pid == Environment.ProcessId) throw new Refusal(Changed);
            (element, id, fieldClass, framework) = OnMta(() =>
            {
                var field = AutomationElement.FocusedElement ?? throw new Refusal(Changed);
                var state = CheckField(field, true);
                return (field, state.Id, state.Class, state.Framework);
            });
        }
        using var process = Process.GetProcessById((int)pid);
        string caption = title.Length == 0 ? "" : " · " + title;
        Label = process.ProcessName + " · " + (element != null ? "空白文本框 · 单行" : rich ? "富文本框" : "文本框") + caption;
        EnglishLabel = process.ProcessName + " · " + (element != null ? "Empty field · One line" : rich ? "Rich text" : "Text field") + caption;
        if (element == null) watch = new FocusWatch(pid, thread, focus);
        try { VerifyWindow(true); }
        catch { Dispose(); throw; }
    }

    public void Dispose()
    {
        disposed = true;
        watch?.Dispose();
    }

    public static WriteTarget? Capture(out string reason, nint expectedWindow = 0)
    {
        reason = "";
        try
        {
            nint window = GetForegroundWindow();
            if (window == 0 || (expectedWindow != 0 && window != expectedWindow)) throw new Refusal(Changed);
            return new WriteTarget(window);
        }
        catch (Refusal e) { reason = e.Message; }
        catch (Exception) { reason = Unsupported; }
        return null;
    }

    public bool Contains(int x, int y)
    {
        try
        {
            VerifyWindow(true);
            if (!HitTest(focus, x, y)) return false;
            if (element == null) return true;
            return OnMta(() =>
            {
                if (!element.Current.BoundingRectangle.Contains(x, y)) return false;
                var hit = AutomationElement.FromPoint(new System.Windows.Point(x, y));
                for (int i = 0; i < 8 && hit != null && hit.Current.ProcessId == pid; ++i)
                {
                    if (Automation.Compare(element, hit)) return true;
                    if (hit.Current.NativeWindowHandle != 0) break;
                    hit = TreeWalker.RawViewWalker.GetParent(hit);
                }
                return false;
            });
        }
        catch (Exception) { return false; }
    }

    public bool TryWrite(string text, out string reason)
    {
        reason = "";
        try
        {
            if (attempted || disposed) throw new Refusal(Changed);
            if (string.IsNullOrEmpty(text) || text.Length > MaxLength || text.Contains('\0'))
                throw new Refusal("草稿为空、过长或含有不支持的字符。");
            _ = new UnicodeEncoding(false, false, true).GetByteCount(text);
            // A newly foreground UIA host can still be processing activation.
            // WM_NULL waits for its queue without sending input. A timeout fails
            // closed. Recheck every window and field invariant afterwards.
            if (RequiresForeground)
            {
                if (GetWindowThreadProcessId(WindowHandle, out uint owner) != thread || owner != pid)
                    throw new Refusal(Changed);
                Query(WindowHandle, 0);
            }
            VerifyWindow(false);
            if (element != null) WriteField(text);
            else WriteNative(text);
            return true;
        }
        catch (Refusal e) { reason = attempted ? Uncertain : e.Message; }
        catch (Exception) { reason = attempted ? Uncertain : Unsupported; }
        return false;
    }

    private void VerifyWindow(bool capture)
    {
        nint foreground = GetForegroundWindow();
        GetWindowThreadProcessId(foreground, out var foregroundPid);
        if ((foreground != WindowHandle && (capture || RequiresForeground || foregroundPid != Environment.ProcessId))
            || disposed || watch?.Changed == true
            || GetWindowThreadProcessId(WindowHandle, out var currentPid) != thread || currentPid != pid
            || GetWindowThreadProcessId(focus, out var focusPid) != thread || focusPid != pid
            || GetAncestor(focus, 2) != WindowHandle || Class(focus) != className
            || (Focus(thread) != focus && (capture || foreground == WindowHandle || !Inactive(thread)))
            || !IsWindowEnabled(WindowHandle) || !IsWindowEnabled(focus) || !IsWindowVisible(focus)
            || IsIconic(WindowHandle) || Title(WindowHandle) != title)
            throw new Refusal(Changed);
    }

    private Snapshot ReadSnapshot()
    {
        int style = GetWindowLongW(focus, -16);
        if (!IsWindowUnicode(focus) || style == 0) throw new Refusal(Unsupported);
        if ((style & 0x20) != 0 || Query(focus, 0x00D2) != 0) throw new Refusal(Password);
        if ((style & 0x800) != 0) throw new Refusal(ReadOnlyField);
        if ((style & 0x2018) != 0) throw new Refusal("不支持限制数字或强制转换大小写的输入框。");
        int limit = Query(focus, 0x00D5); // EM_GETLIMITTEXT
        string text = Text(focus);
        // Modern RichEdit selection offsets count paragraph separators as one UTF-16 unit.
        if (rich) text = text.ReplaceLineEndings("\r");
        int selection = Query(focus, 0x00B0); // EM_GETSEL, packed offsets fit MaxLength
        int start = selection & 0xffff, end = selection >>> 16;
        if (limit <= 0 || start > end || end > text.Length || Splits(text, start) || Splits(text, end))
            throw new Refusal(Unsupported);
        return new Snapshot(text, start, end, style, limit);
    }

    private static bool Splits(string text, int index) => index > 0 && index < text.Length
        && (char.IsLowSurrogate(text[index]) || (text[index - 1] == '\r' && text[index] == '\n'));

    // A typing session owns this one snapshot until the last grapheme. Only
    // paragraph separators use EM_REPLACESEL. Never synthesize a Return key.
    public sealed class LineSession : IDisposable
    {
        private readonly WriteTarget target;
        private readonly string draft;
        private int nextBreak, addedCarriages;
        private bool ended;
        public bool IsRich => target.rich;
        // RichEdit toggles these presentation bits when inserted paragraphs
        // change the scroll range. All edit, access and input flags must match.
        private bool SameStyle(int style) => ((style ^ target.snapshot.Style) & ~(0x00100000 | 0x00200000)) == 0;

        internal LineSession(WriteTarget target, string draft)
        {
            this.target = target;
            this.draft = draft;
            nextBreak = draft.IndexOf('\n');
        }

        private bool Matches(int length)
        {
            target.VerifyWindow(true);
            var before = target.snapshot;
            var now = target.ReadSnapshot();
            if (length == 0) return now == before;
            string delta = draft[..length].ReplaceLineEndings(target.rich ? "\r" : "\r\n");
            return SameStyle(now.Style) && before.Limit == now.Limit &&
                now.Start == before.Start + delta.Length && now.End == now.Start &&
                now.Text.Length == now.Start + before.Text.Length - before.End &&
                now.Text.AsSpan(0,before.Start).SequenceEqual(before.Text.AsSpan(0,before.Start)) &&
                now.Text.AsSpan(before.Start,delta.Length).SequenceEqual(delta) &&
                now.Text.AsSpan(now.Start).SequenceEqual(before.Text.AsSpan(before.End));
        }

        public bool CanTypeAt(int offset)
        {
            if (ended || offset < 0 || offset >= draft.Length || nextBreak >= 0 && offset > nextBreak) return false;
            try
            {
                if (offset == 0) return Matches(0);
                target.VerifyWindow(true);
                int caret = target.snapshot.Start + offset + addedCarriages;
                int selection = Query(target.focus,0x00B0);
                return (selection & 0xffff) == caret && (selection >>> 16) == caret &&
                    SameStyle(GetWindowLongW(target.focus,-16)) &&
                    Query(target.focus,0x00D2) == 0 && Query(target.focus,0x00D5) == target.snapshot.Limit;
            }
            catch (Exception) { return false; }
        }

        public bool InsertBreak(int offset, Func<bool> stillConfirmed)
        {
            if (ended || offset < 0 || offset != nextBreak) return false;
            ended = true;
            try
            {
                if (!Matches(offset) || !stillConfirmed()) return false;
                target.VerifyWindow(true);
                if (!Replace(target.focus,target.rich ? "\r" : "\r\n") || !Matches(offset+1)) return false;
                if (!target.rich) addedCarriages++;
                nextBreak = draft.IndexOf('\n',offset+1);
                ended = false;
                return true;
            }
            catch (Exception) { return false; }
        }

        public bool Complete()
        {
            if (ended || nextBreak >= 0) return false;
            ended = true;
            try { return Matches(draft.Length); }
            catch (Exception) { return false; }
        }

        public void Dispose() { ended = true; target.Dispose(); }
    }

    public static LineSession? BeginLines(nint window, string draft, out string reason)
    {
        reason = "无法确认目标支持多行，请选择 Windows 多行文本框。";
        if (window == 0 || draft.Length is 0 or > 4096 || !draft.Contains('\n') ||
            draft.Any(c => c != '\n' && (char.IsControl(c) || c is '\u2028' or '\u2029'))) return null;
        var target = Capture(out _,window);
        if (target == null) return null;
        try
        {
            var before = target.snapshot;
            if (target.pid != Environment.ProcessId && target.element == null && (before.Style & 4) != 0)
            {
                int after = before.Text.Length - (before.End - before.Start) +
                    (target.rich ? draft.Length : draft.ReplaceLineEndings("\r\n").Length);
                if (after <= before.Limit && after + (target.rich ? draft.Count(c => c == '\n') +
                    before.Text.Count(c => c == '\r') : 0) <= MaxLength)
                {
                    target.VerifyWindow(true);
                    return new LineSession(target,draft);
                }
                reason = "写入后将超过输入框或安全核验的长度限制。";
            }
        }
        catch (Exception) { reason = Changed; }
        target.Dispose();
        return null;
    }

    private void WriteNative(string text)
    {
        if ((snapshot.Style & 4) == 0 && text.ReplaceLineEndings("").Length != text.Length)
            throw new Refusal("单行输入框不能接收换行，请选择多行输入框。");
        string insertion = text.ReplaceLineEndings(rich ? "\r" : "\r\n");
        string expected = snapshot.Text[..snapshot.Start] + insertion + snapshot.Text[snapshot.End..];
        if (expected.Length > snapshot.Limit || expected.ReplaceLineEndings("\r\n").Length > MaxLength)
            throw new Refusal("写入后将超过输入框或安全核验的长度限制。");
        if (ReadSnapshot() != snapshot) throw new Refusal(Changed);
        VerifyWindow(false);
        attempted = true;
        if (!Replace(focus, insertion) || ReadSnapshot().Text != expected) throw new Refusal(Uncertain);
    }

    private static T OnMta<T>(Func<T> work) => Task.Run(work).GetAwaiter().GetResult();

    private readonly record struct FieldState(ValuePattern Pattern, string Value, int[] Id, string Class, string Framework);

    private FieldState CheckField(AutomationElement field, bool requireEmpty)
    {
        var info = field.Current;
        if (info.ProcessId != pid) throw new Refusal(Changed);
        if (info.IsPassword) throw new Refusal(Password);
        if (info.ControlType != ControlType.Edit) throw new Refusal(element == null ? NotEdit : Changed);
        // A missing provider property otherwise looks like the UIA default false.
        if (field.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty, true) is not false)
            throw new Refusal("无法核实该输入框是否为密码框，已停止写入。");
        var runtimeId = field.GetRuntimeId();
        string kind = info.ClassName, provider = info.FrameworkId;
        if (!info.IsEnabled || info.IsOffscreen || !info.IsKeyboardFocusable || !info.HasKeyboardFocus
            || runtimeId is not { Length: > 0 } || info.BoundingRectangle.IsEmpty
            || (element != null && (id == null || !id.SequenceEqual(runtimeId) || !Automation.Compare(element, field)
                || fieldClass != kind || framework != provider)))
            throw new Refusal(Changed);
        var parent = field;
        for (int i = 0; i < 32 && parent.Current.NativeWindowHandle == 0; ++i)
        {
            parent = TreeWalker.RawViewWalker.GetParent(parent) ?? throw new Refusal(Changed);
            if (parent.Current.ProcessId != pid) throw new Refusal(Changed);
        }
        if (parent.Current.NativeWindowHandle != focus) throw new Refusal(Changed);
        if (!field.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)
            || pattern is not ValuePattern value) throw new Refusal(Unsupported);
        if (value.Current.IsReadOnly) throw new Refusal(ReadOnlyField);
        if (field.GetCurrentPropertyValue(ValuePattern.IsReadOnlyProperty, true) is not false
            || field.GetCurrentPropertyValue(ValuePattern.ValueProperty, true) is not string current)
            throw new Refusal(Unsupported);
        if (requireEmpty && current.Length != 0)
            throw new Refusal("此类输入框仅支持空白时写入，已有内容将保留。");
        return new FieldState(value, current, runtimeId, kind, provider);
    }

    private void WriteField(string text)
    {
        if (text.ReplaceLineEndings("").Length != text.Length)
            throw new Refusal("此类输入框仅支持单行文本，请手动复制。");
        OnMta(() =>
        {
            var before = CheckField(AutomationElement.FocusedElement ?? throw new Refusal(Changed), true);
            VerifyWindow(false);
            attempted = true;
            before.Pattern.SetValue(text);
            var after = CheckField(AutomationElement.FocusedElement ?? throw new Refusal(Uncertain), false);
            if (after.Value != text) throw new Refusal(Uncertain);
            VerifyWindow(false);
            return true;
        });
    }
}
