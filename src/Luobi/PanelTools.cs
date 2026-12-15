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

    private void CloseDrawer(bool reopening = false)
    {
        captureOcr?.Cancel();
        captureOcr = null;
        CancelImageJob();
        bool resize = !reopening && !quitting && Drawer.IsVisible;
        if (Drawer.IsVisible) ClearStatus();
        ++toolVersion;
        Drawer.Visibility = Query.Visibility = Tools.Visibility = Visibility.Collapsed;
        ResultScroll.Visibility = Visibility.Visible;
        Viewport.ScrollToTop();
        recognized = "";
        CopyFull.IsEnabled = false;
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
        // Fit before the first collapsed frame, while retaining a manual size.
        if (resize) SizeWorkspace(ShapeLayout.WorkArea(this));
    }

    private void ShowDrawer(string title, bool stopFollowing = true)
    {
        Voice.Cancel();
        CancelTyping();
        if (stopFollowing) StopFollowing();
        CloseDrawer(reopening: true);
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

    private static readonly Feature[] MoreTools =
    [
        Feature.VoiceSettings, Feature.FileSearch, Feature.Tutorial,
        Feature.Uninstall, Feature.Updates, Feature.ResetAppearance, Feature.CopyNote, Feature.ClearRecent
    ];

    private void MoreClick(object sender, RoutedEventArgs e)
    {
        if (More.ContextMenu is { IsOpen: true } current)
        {
            current.IsOpen = false;
            return;
        }
        var menu = new ContextMenu
        {
            PlacementTarget = More, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
            Template = (ControlTemplate)Resources["MorePopup"], FontFamily = FontFamily, FontSize = FontSize,
            Background = (Brush)Resources["Paper"], Foreground = (Brush)Resources["Ink"],
            BorderBrush = (Brush)Resources["Edge"], MaxHeight = ShapeLayout.WorkArea(this).Height - 16, MinWidth = 148, VerticalOffset = 3
        };
        foreach (var feature in MoreTools.Where(Shortcuts.Enabled))
        {
            string hint = Shortcuts.Hint(feature);
            var item = new MenuItem
            {
                Tag = feature, Header = Label(feature), Template = (ControlTemplate)Resources["MoreAction"],
                InputGestureText = KeyLabel(feature),
                ToolTip = hint.Length == 0 ? null : Features.Context(feature) == KeyScope.History
                    ? Features.Scope(feature, appearance.English) + "  " + hint : hint,
                Foreground = menu.Foreground, Background = (Brush)Resources["Hover"],
                Icon = new System.Windows.Shapes.Path
                {
                    Style = null, Data = FeatureIcons.For(feature), Stroke = menu.Foreground,
                    StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round,
                    Width = 24, Height = 24, LayoutTransform = new ScaleTransform(.75, .75)
                }
            };
            System.Windows.Automation.AutomationProperties.SetAcceleratorKey(item, hint);
            item.Click += (_, _) =>
            {
                menu.IsOpen = false;
                ActivateFavorite(feature);
            };
            menu.Items.Add(item);
        }
        if (!menu.HasItems) return;
        menu.Closed += (_, _) => { if (More.ContextMenu == menu) More.ContextMenu = null; };
        More.ContextMenu = menu;
        menu.IsOpen = true;
    }

    private void Note(string template) => AddNote(HintKeys(this.T(template)).TrimStart());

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
        ShowDrawer("左助   /   使用指南");
        bool Enabled(params Feature[] tools) => tools.All(Shortcuts.Enabled);
        string KeyHint(Feature feature) => Shortcuts.KeysFor(feature) is [var chord, ..] ? $" ({chord})" : "";
        if (Shortcuts.Removed)
            Note("已移除未选功能。打开托盘菜单中的「常用功能」，重新勾选并应用即可恢复。已卸载的组件请先在「功能下载」中重新安装。");
        Feature[] quick = [Feature.Entry, Feature.Save, Feature.Recent, Feature.CopyNote];
        if (Enabled(quick))
            AddNote(appearance.English
                ? $"Quick entry{KeyHint(Feature.Entry)}   Save{KeyHint(Feature.Save)} copies the note for Ctrl+V. Recent{KeyHint(Feature.Recent)} keeps up to {Quick.HistoryLimit} notes. Scroll to select, Enter copies. Quit clears all notes."
                : $"快写{KeyHint(Feature.Entry)}   保存{KeyHint(Feature.Save)}后按 Ctrl+V 粘贴。最近记录{KeyHint(Feature.Recent)}保留最近 {Quick.HistoryLimit} 条，滚轮选择，回车复制。退出清除记录。");
        else if (Enabled(Feature.Entry) || Enabled(Feature.Recent))
        {
            var active = quick.Where(Shortcuts.Enabled).Where(f => Features.Context(f) switch
            {
                KeyScope.Quick => Enabled(Feature.Entry),
                KeyScope.History => Enabled(Feature.Recent),
                _ => true
            });
            AddNote(string.Join("   ·   ", active.Select(f => Features.Name(f, appearance.English) + KeyHint(f))));
        }
        Note("在「常用功能」中添加、移除或排列工具。「快捷键」允许为同一操作设置多组按键，也可以清空。");
        if (Enabled(Feature.Desk)) Note("{desk}   显示或收起工作台。左击托盘图标可回到工作台。拖动标题栏可移动窗口。");
        if (Enabled(Feature.Appearance)) Note(Enabled(Feature.ResetAppearance)
            ? "{appearance}   语言与主题。可在托盘菜单恢复默认外观，不影响草稿。"
            : "{appearance}   更改界面语言或主题。");
        if (Enabled(Feature.Translate)) AddNote(appearance.English
            ? "Translate   Pause after typing to preview a local translation. Choose the target language for mixed text."
            : "中英互译   停笔后在本机翻译。中英混合时可选译为中文或英文，原稿保持不变。");
        if (Enabled(Feature.Voice))
            AddNote((Shortcuts.Voice is { } key ? key + "   " : "") + (appearance.English
                ? "Select the microphone to dictate for up to one minute. Select again to transcribe offline. Esc or leaving the window cancels."
                : "点麦克风开始听写，最长一分钟，再点一次在本机转写。按 Esc 或切换窗口取消。"));
        if (Enabled(Feature.Follow)) Note("双光标   打开后在一个参考窗口浏览，鼠标松开时尝试把键盘交还草稿。进入其他编辑框时自动暂停。");
        if (Enabled(Feature.Pick, Feature.Deliver))
            AddNote(appearance.English
                ? $"Pick target{KeyHint(Feature.Pick)}   Verify the selected field, then confirm with Insert{KeyHint(Feature.Deliver)} in the draft."
                : $"选择落点{KeyHint(Feature.Pick)}   核对目标输入框后，在草稿框确认写入{KeyHint(Feature.Deliver)}。");
        if (Enabled(Feature.Drag)) Note("拖出文字   按住此按钮拖进支持文字拖放的网页或文档。");
        if (Enabled(Feature.StartTyping, Feature.Simulate))
            Note(Shortcuts.Simulate.Valid
                ? "模拟手动输入   选择允许自动输入的普通文本框后按 {simulate} 确认。仅输入单行文字，切换焦点可停止。"
                : "模拟手动输入   请先在「快捷键」中设置「确认模拟输入」。");
        if (Enabled(Feature.Scan))
        {
            Note("{scan}   按 O 取词，输入缩写筛选，点选插入。");
            if (Enabled(Feature.Scroll, Feature.Record))
                AddNote(appearance.English
                    ? "Click a window or drag an area. Before selecting, press S to scroll or R to record. B hides or shows Lefty."
                    : "单击选择窗口，拖动框选区域。选取前按 S 截长图、R 录屏。按 B 隐藏或显示左助。");
        }
        if (Enabled(Feature.PinCapture)) AddNote(appearance.English
            ? "Press P to pin a selection. Scroll to zoom and press Esc to close."
            : "选取后按 P 贴图，滚轮缩放，Esc 关闭。");
        if (Enabled(Feature.Search)) Note("搜索会把选中文字或整份草稿交给必应。");
        if (Enabled(Feature.Copy)) Note("复制会替换系统剪贴板。");
        Note("退出请右击托盘图标。");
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
        ShowDrawer("回改");
        Tools.Visibility = Visibility.Visible;
        Old.Text = Editor.SelectedText;
        New.Focus();
        ClearStatus();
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
            ClearStatus();
        });
    }

    private void ScanClick(object sender, RoutedEventArgs e) => BeginScan(
        Shortcuts.Enabled(Feature.Scan) ? CaptureMode.Region :
        Shortcuts.Enabled(Feature.Scroll) ? CaptureMode.Scroll : CaptureMode.Record);
    private bool CanRecognizeCapture => Shortcuts.Enabled(Feature.Scan) || Shortcuts.Enabled(Feature.Ocr) ||
        Shortcuts.Enabled(Feature.CopyFull);
    private bool CanUseCaptureImage => Shortcuts.Enabled(Feature.CopyCapture) || Shortcuts.Enabled(Feature.PinCapture);
    private bool selectingScreen;
    internal async void BeginScan(CaptureMode initial = CaptureMode.Region, Quick? quick = null,
        Func<System.Drawing.Rectangle, BitmapSource>? read = null)
    {
        if (busy || quitting || studio != null || !Shortcuts.Enabled(Features.Capture(initial))) return;
        bool returnToDesk = IsVisible;
        Window? original = returnToDesk ? this : quick;
        CapturePin? newPin = null;
        var focus = original == null ? null : System.Windows.Input.FocusManager.GetFocusedElement(original);
        CancelTyping();
        StopFollowing();
        Voice.Cancel();
        quick?.PrepareForTool();
        busy = true;
        selectingScreen = true;
        if (waiting) EndPick();
        bool resumed = false;
        try
        {
            await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            if (quitting) return;
            var area = Snip.Choose(appearance.English, initial, Shortcuts, original);
            if (quitting || area is not { } selected) return;
            if (selected.Mode == CaptureMode.Record)
            {
                if (!FeaturePackages.Installed(Feature.Record))
                {
                    returnToDesk = true;
                    Inform(appearance.English ? "Install the recording component in Favorites → Downloads." :
                        "请在「常用功能 → 功能下载」中安装录屏组件。", true);
                    return;
                }
                RegionRecorder.Start(this,selected.Area,appearance);
                return;
            }
            bool scrolling = selected.Mode == CaptureMode.Scroll;
            if (scrolling && !CanUseCaptureImage && !CanRecognizeCapture)
            {
                returnToDesk = true;
                Inform(appearance.English ? "Enable Copy capture or Pin capture in Favorites from the tray menu before a scrolling capture." :
                    "请先在托盘菜单的「常用功能」中恢复复制截图或置顶截图，再截长图。", true);
                return;
            }
            var image = scrolling
                ? await ScrollCapture.RunAsync(selected.Area, appearance, (Style)Resources[typeof(Button)], read)
                : (read ?? Snip.Read)(selected.Area);
            if (image == null || quitting) return;
            if (selected.Action == Feature.CopyCapture)
            {
                try { Clipboard.SetImage(image); return; }
                catch (Exception)
                {
                    quick?.Hide();
                    resumed = true;
                    busy = false;
                    RefreshTarget();
                    Show();
                    ShowWords("", image, "剪贴板正忙，请稍后重试。");
                    Activate();
                    return;
                }
            }
            if (selected.Action == Feature.PinCapture)
            {
                newPin = PinImage(image);
                if (newPin == null) returnToDesk = true;
                return;
            }
            quick?.Hide();
            Show();
            resumed = true;
            selectingScreen = false;
            Activate();
            Editor.Focus();
            busy = false;
            RefreshTarget();
            await ReadCapture(image, copyText: selected.Action == Feature.CopyFull ? Clipboard.SetText : null,
                scrolling: scrolling);
        }
        catch (Exception ex)
        {
            returnToDesk = true;
            Inform(ex is InvalidOperationException ? ex.Message : "无法读取该区域，请重新框选。", true);
        }
        finally
        {
            selectingScreen = false;
            if (!resumed) { busy = false; RefreshTarget(); }
            if (!quitting && !resumed && (returnToDesk || quick != null))
            {
                Window restore = returnToDesk ? this : quick!;
                if (returnToDesk) quick?.Hide();
                if (!restore.IsVisible) restore.Show();
                if (newPin != null) newPin.Activate();
                else
                {
                    restore.Activate();
                    if (restore == original && focus is UIElement { IsVisible: true } field) field.Focus();
                    else Editor.Focus();
                }
                if (returnToDesk) { FitEditor(); KeepOnScreen(); }
            }
        }
    }

    internal Task ReadPng(byte[] png) => ReadCapture(CapturePin.Decode(png));

    internal async Task ReadCapture(BitmapSource image, Func<BitmapSource, bool, CancellationToken, Task<string>>? recognize = null,
        Action<string>? copyText = null, bool scrolling = false)
    {
        // Make the pixels useful immediately. An OCR completion may update
        // this drawer, but never reopen a dismissed one or activate a window.
        bool recognizeText = CanRecognizeCapture;
        ShowWords("", image, recognizeText ? "正在本机识别…" : appearance.English ? "Capture ready." : "截图已就绪。");
        if (scrolling)
            DrawerTitle.Text = (appearance.English ? "Scrolling capture" : "滚动截图") +
                $"  ·  {image.PixelWidth} × {image.PixelHeight}";
        if (!recognizeText) return;
        using var job = captureOcr = new CancellationTokenSource();
        int version = toolVersion;
        int initialRevision = revision, start = Editor.SelectionStart, length = Editor.SelectionLength;
        string result = "", failure = "没有识别到文字。";
        try { result = await (recognize ?? Snip.RecognizeAsync)(image, appearance.English, job.Token); }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { return; }
        catch (InvalidOperationException ex) { failure = ex.Message; }
        catch (Exception) { failure = "未能处理图片，请检查尺寸、文件或剪贴板。"; }
        finally { if (captureOcr == job) captureOcr = null; }
        if (version != toolVersion || quitting) return;
        if ((!IsVisible && !selectingScreen) || initialRevision != revision || start != Editor.SelectionStart || length != Editor.SelectionLength)
        {
            CloseDrawer();
            Inform("焦点或草稿已变，本次取词已取消。");
            return;
        }
        Results.Children.Clear();
        if (scrolling && string.IsNullOrWhiteSpace(result))
            failure = CanUseCaptureImage
                ? (appearance.English ? "No text recognized. The full image is still available." : "未识别到文字，完整长图已保留。")
                : (appearance.English ? "No text recognized. Enable Copy capture or Pin capture in Favorites from the tray menu." :
                    "未识别到文字。请在托盘菜单的「常用功能」中恢复复制截图或置顶截图。");
        ShowRecognition(result, failure, !selectingScreen && IsActive && CaptureActions.IsKeyboardFocused, scrolling);
        if (copyText != null && Shortcuts.Enabled(Feature.CopyFull) && IsActive) CopyRecognized(copyText);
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

    private void ShowRecognition(string text, string? failure, bool focus, bool scrolling = false)
    {
        bool hasText = !string.IsNullOrWhiteSpace(text);
        recognized = text;
        search = hasText ? new ScreenReader.Search(text) : null;
        CopyFull.IsEnabled = hasText && capture != null;
        if (!hasText)
        {
            if (focus) CaptureActions.Focus();
            Note(failure ?? "没有识别到文字。");
            ClearStatus();
            return;
        }
        if (!scrolling) DrawerTitle.Text = this.T("屏幕取词");
        Query.ToolTip = Resources["Text.Filter"];
        Query.Visibility = Visibility.Visible;
        if (focus) Query.Focus();
        ShowOptions();
        ClearStatus();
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
        try { write(capture); ClearStatus(); }
        catch (Exception) { Inform("剪贴板正忙，请稍后重试。", true); }
    }

    internal void CopyRecognized(Action<string> write)
    {
        if (string.IsNullOrWhiteSpace(recognized) || !CaptureActions.IsVisible) return;
        try { write(recognized); ClearStatus(); }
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
            ClearStatus();
        }
        var candidates = search?.Suggest(Query.Text) ?? Array.Empty<string>();
        if (string.IsNullOrEmpty(Query.Text) && recognized.Contains('\n'))
            Option(this.T("插入全部识别文字"), () => Accept(recognized));
        foreach (var value in candidates) Option(value, () => Accept(value));
        if (Results.Children.Count == 0) Note("没有匹配项，试试更短的关键词。");
    }
}
