using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using Luobi.Screen;
using Luobi.Thought;

namespace Luobi;

public partial class Desk
{
    private string recognized = "";
    private ScreenReader.Search? search;
    private BitmapSource? capture;
    private CancellationTokenSource? captureOcr;
    private readonly List<CapturePin> pins = new();
    private int toolVersion;
    private int from, to;

    private void CloseDrawer()
    {
        captureOcr?.Cancel();
        captureOcr = null;
        CancelImageJob();
        bool resize = !quitting && Drawer.Visibility == Visibility.Visible && appearance.Outline.Length != 0;
        if (Drawer.IsVisible) ClearStatus();
        ++toolVersion;
        Drawer.Visibility = Extra.Visibility = Query.Visibility = Tools.Visibility = Visibility.Collapsed;
        ResultScroll.Visibility = Visibility.Visible;
        Viewport.ScrollToTop();
        recognized = "";
        search = null;
        PicturePreview.Source = null;
        capture = null;
        CaptureActions.Visibility = Visibility.Collapsed;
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
        Voice.Cancel();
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
            ? $"{Shortcuts.Entry} Quick entry. {Shortcuts.Save} saves and hides. Ctrl+E opens the workspace. {Shortcuts.Recent} shows up to {Quick.HistoryLimit} notes. Scroll to select, Enter copies. Quit clears all notes."
            : $"{Shortcuts.Entry} 快写，{Shortcuts.Save} 保存并隐藏，Ctrl+E 打开工作台。{Shortcuts.Recent} 查看最近 {Quick.HistoryLimit} 条记录，滚轮选择，回车复制。退出清除记录。");
        Note("{desk}   唤起、续写或收起。拖动标题栏可挪开小窗。");
        Note("Ctrl+B   外观与形状。可在托盘菜单恢复默认外观，不影响草稿。");
        AddNote((Shortcuts.Voice is { } key ? key + "   " : "") + (appearance.English
            ? "Select the microphone to dictate for up to one minute. Select again to transcribe offline. Esc or leaving the window cancels."
            : "点麦克风开始听写，最长一分钟，再点一次在本机转写。按 Esc 或切换窗口取消。"));
        Note("双光标   打开后在一个参考窗口浏览，鼠标松开时尝试把键盘交还草稿。进入其他编辑框时自动暂停。");
        Note("{pick}   在目标输入框按此键选定落点。核对后在草稿框按 Ctrl+D 确认写入。");
        Note("拖出文字   按住此按钮拖进支持文字拖放的网页或文档。");
        Note("模拟键盘输入   选择允许自动输入的普通文本框后按 {simulate} 确认。仅输入单行文字，切换焦点或按 {desk} 停止。");
        Note("{scan}   框选取词，输入缩写筛选，点选插入。");
        Note("框选前按 W 选窗口、F 选屏幕、D 延时、S 截长图、R 录屏。更多工具可打开图片或画板。");
        Note("框选后可置顶贴图、复制原图或识别全文。拖动贴图移动，滚轮缩放，Esc 关闭。");
        Note("双击贴图可缩略或还原。Ctrl+C 复制原图，Ctrl+Shift+C 复制成功后关闭。");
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
        // One extra match is enough to report overflow.
        var edits = draft.Find(New.Text, Old.Text, 31);
        foreach (var edit in edits.Take(30)) OfferEdit(edit);
        if (edits.Count == 0) Note("未找到可替换的词。可以在左侧填写确切原文。");
        if (edits.Count > 30) Note("仅显示前 30 处，可填写更长的原文缩小范围。");
    }

    private void OfferEdit(Edit edit)
    {
        if (draft.Preview(edit, 12) is not { } preview) return;
        int version = revision;
        static string Around(string content)
        {
            content = content.Replace("\r", "").Replace("\n", "↵");
            if (content.Length <= 110) return content;
            return content[..(char.IsHighSurrogate(content[107]) ? 107 : 108)] + "…";
        }
        string line = Around(preview);
        string original = draft.Preview(edit, 12, original: true)!;
        string at = appearance.English ? $"Position {edit.Start + 1}" : $"第 {edit.Start + 1} 位";
        string blank = appearance.English ? "(empty)" : "（空白）";
        Option($"{at}   {Around(original)}\n→   {(line.Length == 0 ? blank : line)}", () =>
        {
            if (version != revision) { CloseDrawer(); Inform("草稿已变，请重新预览。", true); return; }
            CloseDrawer();
            Replace(edit.Start, edit.Length, edit.Replacement, true);
            Inform("已回改。Ctrl+Z 可撤销。");
        });
    }

    private void ScanClick(object sender, RoutedEventArgs e) => BeginScan();
    private async void BeginScan(CaptureMode initial = CaptureMode.Region)
    {
        if (busy || quitting || studio != null) return;
        CancelTyping();
        StopFollowing();
        Voice.Cancel();
        busy = true;
        EndPick();
        CloseDrawer();
        Hide();
        bool resumed = false;
        try
        {
            await Task.Delay(145);
            if (quitting) return;
            var area = Snip.Choose(appearance.English,initial);
            if (area is not { } selected) { Inform("已取消取词。"); return; }
            if (selected.Mode == CaptureMode.Delay && !CaptureDelay.Wait(appearance)) return;
            await Task.Delay(120);
            if (quitting) return;
            if (selected.Mode == CaptureMode.Record)
            {
                RegionRecorder.Start(this,selected.Area,appearance);
                return;
            }
            var image = selected.Mode == CaptureMode.Scroll
                ? await ScrollCapture.RunAsync(selected.Area,appearance,(Style)Resources[typeof(Button)])
                : Snip.Read(selected.Area);
            if (image == null || quitting) return;
            Show();
            resumed = true;
            Activate();
            Editor.Focus();
            busy = false;
            RefreshTarget();
            await ReadCapture(image);
        }
        catch (Exception ex)
        {
            Inform(ex is InvalidOperationException ? ex.Message : "无法读取该区域，请重新框选。", true);
        }
        finally
        {
            if (!resumed) { busy = false; RefreshTarget(); }
            if (!quitting && !IsVisible && !resumed)
            {
                Reveal();
            }
        }
    }

    internal Task ReadPng(byte[] png) => ReadCapture(CapturePin.Decode(png));

    internal async Task ReadCapture(BitmapSource image, Func<BitmapSource, bool, CancellationToken, Task<string>>? recognize = null)
    {
        // Make the pixels useful immediately. An OCR completion may update
        // this drawer, but never reopen a dismissed one or activate a window.
        ShowWords("", image, "正在本机识别…");
        using var job = captureOcr = new CancellationTokenSource();
        int version = toolVersion;
        int initialRevision = revision, start = Editor.SelectionStart, length = Editor.SelectionLength;
        string result = "", failure = "没有识别到文字，仍可置顶或复制截图。";
        try { result = await (recognize ?? Snip.RecognizeAsync)(image, appearance.English, job.Token); }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { return; }
        catch (InvalidOperationException ex) { failure = ex.Message; }
        catch (Exception) { failure = "未能处理图片，请检查尺寸、文件或剪贴板。"; }
        finally { if (captureOcr == job) captureOcr = null; }
        if (version != toolVersion || quitting) return;
        if (!IsVisible || initialRevision != revision || start != Editor.SelectionStart || length != Editor.SelectionLength)
        {
            CloseDrawer();
            Inform("焦点或草稿已变，本次取词已取消。");
            return;
        }
        Results.Children.Clear();
        ShowRecognition(result, failure, IsActive && CaptureActions.IsKeyboardFocused);
    }

    internal void ShowWords(string text, BitmapSource? image = null, string? failure = null)
    {
        from = Editor.SelectionStart;
        to = Editor.SelectionLength;
        ShowDrawer("截图");
        capture = image;
        PicturePreview.Source = image;
        CaptureActions.Visibility = image == null ? Visibility.Collapsed : Visibility.Visible;
        ShowRecognition(text, failure, true);
    }

    private void ShowRecognition(string text, string? failure, bool focus)
    {
        bool hasText = !string.IsNullOrWhiteSpace(text);
        recognized = text;
        search = hasText ? new ScreenReader.Search(text) : null;
        CopyFull.IsEnabled = hasText;
        if (!hasText)
        {
            if (focus) CaptureActions.Focus();
            Note(failure ?? "没有识别到文字，仍可置顶或复制截图。");
            ClearStatus();
            return;
        }
        DrawerTitle.Text = this.T("屏幕取词   /   输入原文、英文或拼音首字母");
        Query.Visibility = Visibility.Visible;
        if (focus) Query.Focus();
        ShowOptions();
        Inform("点选插入，回车取首项，Esc 取消。");
    }

    private void PinCaptureClick(object sender, RoutedEventArgs e)
    {
        try { PinCurrent(); }
        catch (Exception) { Inform("无法置顶贴图，请重试。", true); }
    }

    internal CapturePin? PinCurrent()
    {
        if (capture == null || quitting || !CaptureActions.IsVisible) return null;
        return PinImage(capture);
    }

    private CapturePin? PinImage(BitmapSource image)
    {
        if (pins.Count >= 5)
        {
            Inform("最多保留 5 张贴图，请先关闭一张。", true);
            return null;
        }
        var pin = new CapturePin(image, appearance, (Style)Resources[typeof(Button)], ShapeLayout.WorkArea(this));
        pin.Closed += (_, _) => pins.Remove(pin);
        pin.Show();
        pins.Add(pin);
        return pin;
    }

    private void CopyCaptureClick(object sender, RoutedEventArgs e) => CopyCapture(Clipboard.SetImage);
    private void CopyFullClick(object sender, RoutedEventArgs e) => CopyRecognized(Clipboard.SetText);

    internal void CopyCapture(Action<BitmapSource> write)
    {
        if (capture == null || !CaptureActions.IsVisible) return;
        try { write(capture); Inform("已复制截图"); }
        catch (Exception) { Inform("剪贴板正忙，请稍后重试。", true); }
    }

    internal void CopyRecognized(Action<string> write)
    {
        if (string.IsNullOrWhiteSpace(recognized) || !CaptureActions.IsVisible) return;
        try { write(recognized); Inform("已复制识别全文。"); }
        catch (Exception) { Inform("剪贴板正忙，请稍后重试。", true); }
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
        var candidates = search?.Suggest(Query.Text) ?? Array.Empty<string>();
        if (string.IsNullOrEmpty(Query.Text) && recognized.Contains('\n'))
            Option(this.T("插入全部识别文字"), () => Accept(recognized));
        foreach (var value in candidates) Option(value, () => Accept(value));
        if (Results.Children.Count == 0) Note("没有匹配项，试试更短的关键词。");
    }
}
