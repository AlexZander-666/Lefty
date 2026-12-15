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
    private const string Unsupported = "无法安全写入这个控件，请换一个输入框或手动复制。";
    private readonly uint pid, thread;
    private readonly nint focus;
    private readonly string title, className;
    private readonly bool rich;
    private readonly AutomationElement? element;
    private readonly int[]? id;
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
            // Only permit a known plain WPF TextBox. ValuePattern replaces the entire value.
            if (!className.StartsWith("HwndWrapper[", StringComparison.Ordinal)
                || pid == Environment.ProcessId) throw new Refusal(Unsupported);
            (element, id) = OnMta(() =>
            {
                var field = AutomationElement.FocusedElement ?? throw new Refusal(Changed);
                CheckField(field, true);
                return (field, field.GetRuntimeId());
            });
        }
        using var process = Process.GetProcessById((int)pid);
        string caption = title.Length == 0 ? "" : " · " + title;
        Label = process.ProcessName + " · " + (element != null ? "WPF 文本框" : rich ? "富文本框" : "文本框") + caption;
        EnglishLabel = process.ProcessName + " · " + (element != null ? "WPF text field" : rich ? "Rich text" : "Text field") + caption;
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
            // A newly foreground WPF window can still be processing activation.
            // WM_NULL waits for its queue without sending input. A timeout fails
            // closed. Recheck every window and field invariant afterwards.
            if (RequiresForeground && GetForegroundWindow() == WindowHandle)
                Query(WindowHandle, 0);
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
        if ((style & 0x20) != 0 || Query(focus, 0x00D2) != 0) throw new Refusal("不能向密码框写入。");
        if ((style & 0x800) != 0) throw new Refusal("该输入框为只读。");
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

    private ValuePattern CheckField(AutomationElement field, bool requireEmpty)
    {
        var info = field.Current;
        if (info.IsPassword) throw new Refusal("不能向密码框写入。");
        if (info.ProcessId != pid || info.ControlType != ControlType.Edit || info.FrameworkId != "WPF"
            || info.ClassName != "TextBox" || !info.IsEnabled || info.IsOffscreen || !info.IsKeyboardFocusable
            || !info.HasKeyboardFocus
            || (id != null && !id.SequenceEqual(field.GetRuntimeId())))
            throw new Refusal(Changed);
        var parent = field;
        for (int i = 0; i < 32 && parent.Current.NativeWindowHandle == 0; ++i)
            parent = TreeWalker.RawViewWalker.GetParent(parent) ?? throw new Refusal(Changed);
        if (parent.Current.NativeWindowHandle != focus) throw new Refusal(Changed);
        if (!field.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)
            || pattern is not ValuePattern value || value.Current.IsReadOnly)
            throw new Refusal("该输入框只读或不支持写入。");
        if (requireEmpty && value.Current.Value != "")
            throw new Refusal("此类输入框仅支持空白时写入，已有内容将保留。");
        return value;
    }

    private void WriteField(string text)
    {
        if (text.ReplaceLineEndings("").Length != text.Length)
            throw new Refusal("此类输入框仅支持单行文本，请手动复制。");
        OnMta(() =>
        {
            var value = CheckField(element!, true);
            VerifyWindow(false);
            attempted = true;
            value.SetValue(text);
            if (CheckField(element!, false).Current.Value != text) throw new Refusal(Uncertain);
            return true;
        });
    }
}
