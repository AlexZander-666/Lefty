using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using Luobi.Screen;
using Luobi.Thought;

namespace Luobi;

public partial class Desk
{
    private string recognized = "";
    private int toolVersion;
    private int from, to;

    private void CloseDrawer()
    {
        bool resize = Drawer.Visibility == Visibility.Visible && appearance.Outline.Length != 0;
        if (Drawer.IsVisible) ClearStatus();
        ++toolVersion;
        Drawer.Visibility = Extra.Visibility = Query.Visibility = Tools.Visibility = Visibility.Collapsed;
        Modes.Visibility = InkPad.Visibility = PinyinPad.Visibility = LatinPad.Visibility = Symbols.Visibility = Visibility.Collapsed;
        DrawerTitle.Visibility = ResultScroll.Visibility = Visibility.Visible;
        PinyinPad.Reset();
        LatinPad.Reset();
        Viewport.ScrollToTop();
        recognized = "";
        foreach (var field in new[] { Query, Old, New })
        {
            field.Clear();
            field.IsUndoEnabled = false;
            field.IsUndoEnabled = true;
        }
        Results.Children.Clear();
        ResultScroll.ScrollToTop();
        if (resize) ApplyAppearance(appearance);
    }

    private void ShowDrawer(string title, bool stopFollowing = true)
    {
        CancelTyping();
        if (stopFollowing) StopFollowing();
        CloseDrawer();
        DrawerTitle.Text = this.T(title);
        Drawer.Visibility = Visibility.Visible;
        if (appearance.Outline.Length > 0)
        {
            ApplyAppearance(appearance);
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!Drawer.IsVisible || Viewport.ScrollableHeight < 1) return;
                Viewport.ScrollToVerticalOffset(Math.Min(Viewport.ScrollableHeight,
                    Drawer.TranslatePoint(new Point(), Body).Y));
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private void MoreClick(object sender, RoutedEventArgs e)
    {
        if (Extra.IsVisible) { CloseDrawer(); Editor.Focus(); return; }
        ShowDrawer("更多", false);
        Extra.Visibility = Visibility.Visible;
        ResultScroll.Visibility = Visibility.Collapsed;
        Customize.Focus();
    }

    private void Note(string template) => AddNote(HintKeys(this.T(template)));

    private void AddNote(string text) => Results.Children.Add(new TextBlock
    {
        Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 5, 4, 3)
    });

    private void Option(string text, Action accept)
    {
        int generation = toolVersion;
        var item = new Button
        {
            HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(2,2,2,1),
            Padding = new Thickness(8,6,8,6),
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }
        };
        item.SetResourceReference(BackgroundProperty, "Paper");
        item.Click += (_, _) => { if (generation == toolVersion) accept(); };
        Results.Children.Add(item);
    }

    internal void ShowHelp()
    {
        ShowDrawer("纸波纹   /   使用指南");
        AddNote(appearance.English
            ? $"{Shortcuts.Entry} Quick entry. {Shortcuts.Save} or Ctrl+Enter saves and hides. {Shortcuts.Recent} shows up to {Quick.HistoryLimit} notes. Scroll to select, Enter copies. Quit clears all notes."
            : $"{Shortcuts.Entry} 快写，{Shortcuts.Save} 或 Ctrl+Enter 保存并隐藏。{Shortcuts.Recent} 查看最近 {Quick.HistoryLimit} 条记录，滚轮选择，回车复制。退出清除记录。");
        Note("Ctrl+Alt+L   唤起、续写或收起。拖动标题栏可挪开小窗。");
        Note("Ctrl+,   外观与形状。可在托盘菜单恢复默认外观，不影响草稿。");
        Note("Ctrl+Shift+1 拼音，Ctrl+Shift+2 手写，Ctrl+Shift+3 符号，Ctrl+Shift+4 英文。按 Esc 返回草稿。");
        Note("拼音支持全拼和首字母。空格选首项、数字选词，减号与等号翻页，回车输入原拼写。");
        Note("双光标   打开后在一个参考窗口浏览，鼠标松开时尝试把键盘交还草稿。进入其他编辑框时自动暂停。");
        Note("Ctrl+Alt+V   在目标输入框按此键选定落点。回到纸波纹核对后按 Ctrl+Enter 写入。");
        Note("拖出文字   按住此按钮拖进支持文字拖放的网页或文档。");
        Note("模拟键盘输入   选择允许自动输入的普通文本框后按 Ctrl+Alt+K 确认。仅输入单行文字，切换焦点或按 Ctrl+Alt+L 停止。");
        Note("Ctrl+Alt+O   框选取词，输入缩写筛选，点选插入。");
        Note("Ctrl+E   改词或给停顿补标点。Ctrl+Z 撤销。Esc 返回或收起。");
        Note("搜索会把选中文字或整份草稿交给必应。复制会替换系统剪贴板。退出请右击托盘图标。");
        if (Conflicts.Length > 0) AddNote((appearance.English ? "Unavailable shortcuts: " : "以下快捷键被占用：") + Conflicts);
    }

    internal void Insert(string value)
    {
        CloseDrawer();
        Editor.Focus();
        Replace(Editor.SelectionStart, Editor.SelectionLength, value, false);
    }

    private void Replace(int start, int length, string value, bool keepCaret)
    {
        int previous = Editor.CaretIndex;
        int oldLength = Editor.Text.Length;
        Editor.BeginChange();
        try
        {
            Editor.Select(start, length);
            Editor.SelectedText = value;
            int delta = Editor.Text.Length - oldLength;
            int end = start + length + delta;
            Editor.CaretIndex = Math.Clamp(!keepCaret ? end :
                previous >= start + length ? previous + delta :
                previous < start ? previous : end, 0, Editor.Text.Length);
        }
        finally { Editor.EndChange(); }
        Editor.Focus();
    }

    private void EditClick(object sender, RoutedEventArgs e) => ShowTools();
    internal void ShowTools()
    {
        ShowDrawer("回改   /   点预览确认修改");
        Tools.Visibility = Visibility.Visible;
        Old.Text = Editor.SelectedText;
        New.Focus();
        Inform("停顿约 0.8 秒可留下分句位置。");
    }

    private void OpClick(object sender, RoutedEventArgs e) => Propose((string)((Button)sender).Tag);
    internal void Propose(string operation)
    {
        ++toolVersion;
        ResultScroll.ScrollToTop();
        Results.Children.Clear();
        if (draft.Propose(operation, appearance.English) is { } edit) OfferEdit(edit);
        else Note("没有匹配的停顿或末段，草稿未变。");
    }

    private void CorrectionChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsInitialized || !Tools.IsVisible) return;
        ++toolVersion;
        ResultScroll.ScrollToTop();
        Results.Children.Clear();
        if (New.Text.Length == 0) return;
        var edits = draft.Find(New.Text, Old.Text);
        foreach (var edit in edits.Take(30)) OfferEdit(edit);
        if (edits.Count == 0) Note("未找到可替换的词。可以在左侧填写确切原文。");
        if (edits.Count > 30) Note("仅显示前 30 处，可填写更长的原文缩小范围。");
    }

    private void OfferEdit(Edit edit)
    {
        if (draft.Preview(edit) is not { } preview) return;
        int version = revision;
        string before = Editor.Text;
        static string Around(string s, int at, int len)
        {
            int a = Math.Max(0, at - 12), b = Math.Min(s.Length, at + len + 12);
            if (a > 0 && char.IsLowSurrogate(s[a])) a--;
            if (b < s.Length && char.IsLowSurrogate(s[b])) b++;
            string content = s[a..b].Replace("\r", "").Replace("\n", "↵");
            return (a > 0 ? "…" : "") + (content.Length > 110 ? content[..108] + "…" : content) + (b < s.Length ? "…" : "");
        }
        string line = Around(preview, edit.Start, edit.Replacement.Length);
        string at = appearance.English ? $"Position {edit.Start + 1}" : $"第 {edit.Start + 1} 位";
        string blank = appearance.English ? "(empty)" : "（空白）";
        Option($"{at}   {Around(before, edit.Start, edit.Length)}\n→   {(line.Length == 0 ? blank : line)}", () =>
        {
            if (version != revision) { CloseDrawer(); Inform("草稿已变，请重新预览。", true); return; }
            CloseDrawer();
            Replace(edit.Start, edit.Length, edit.Replacement, true);
            Inform("已回改。Ctrl+Z 可撤销。");
        });
    }

    private void ScanClick(object sender, RoutedEventArgs e) => BeginScan();
    private async void BeginScan()
    {
        if (busy || quitting || studio != null) return;
        CancelTyping();
        StopFollowing();
        busy = true;
        EndPick();
        CloseDrawer();
        Hide();
        byte[]? png = null;
        try
        {
            await Task.Delay(145);
            if (quitting) return;
            var area = Snip.Choose(appearance.English);
            if (area is not { } region) { Inform("已取消取词。"); return; }
            await Task.Delay(120);
            png = Snip.Read(region);
            Show();
            Activate();
            Editor.Focus();
            Inform("正在本机识别…");
            await ReadPng(png);
        }
        catch (Exception ex)
        {
            Inform(ex is InvalidOperationException ? ex.Message : "无法读取该区域，请重新框选。", true);
        }
        finally
        {
            if (png != null) Array.Clear(png);
            busy = false;
            RefreshTarget();
            if (!quitting && !IsVisible && png == null)
            {
                Reveal();
            }
        }
    }

    internal async Task ReadPng(byte[] png)
    {
        int version = toolVersion;
        int initialRevision = revision, start = Editor.SelectionStart, length = Editor.SelectionLength;
        var result = await ScreenReader.RecognizeAsync(png, appearance.English);
        if (version != toolVersion || quitting) return;
        if (!IsActive || !IsVisible || initialRevision != revision || start != Editor.SelectionStart || length != Editor.SelectionLength)
        {
            Inform("焦点或草稿已变，本次取词已取消。");
            return;
        }
        if (string.IsNullOrWhiteSpace(result)) { Inform("没有识别到文字，请缩小范围。", true); return; }
        ShowWords(result);
    }

    internal void ShowWords(string text)
    {
        from = Editor.SelectionStart;
        to = Editor.SelectionLength;
        ShowDrawer("屏幕取词   /   输入原文、英文或拼音首字母");
        recognized = text;
        Query.Visibility = Visibility.Visible;
        Query.Focus();
        ShowOptions();
        Inform("点选插入，回车取首项，Esc 取消。");
    }

    private void FilterChanged(object sender, TextChangedEventArgs e)
    {
        if (IsInitialized && Query.IsVisible) ShowOptions();
    }

    private void ShowOptions()
    {
        ++toolVersion;
        Results.Children.Clear();
        ResultScroll.ScrollToTop();
        int stamp = revision;
        void Accept(string choice)
        {
            if (revision != stamp) { CloseDrawer(); Inform("草稿已变，请重新取词。", true); return; }
            Editor.Select(from, to);
            Insert(choice);
            Inform("已插入，请核对识别结果。");
        }
        var candidates = ScreenReader.Suggest(recognized, Query.Text);
        if (string.IsNullOrEmpty(Query.Text) && recognized.Contains('\n'))
            Option(this.T("插入全部识别文字"), () => Accept(recognized));
        foreach (var value in candidates) Option(value, () => Accept(value));
        if (Results.Children.Count == 0) Note("没有匹配项，试试更短的关键词。");
    }
}
