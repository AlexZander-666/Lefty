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
    private OcrTiles? ocrTiles;
    private int ocrRevision;
    private ScreenReader.Search? search;
    private BitmapSource? capture;
    private CancellationTokenSource? captureOcr;
    private readonly List<CapturePin> pins = new();
    internal bool HasPassThroughPins => pins.Any(pin => pin.ClickThrough);

    internal void RestorePinInteraction()
    {
        foreach (var pin in pins.Where(pin => pin.ClickThrough)) pin.SetClickThrough(false);
    }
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
        ocrTiles?.EndGesture();
        ocrTiles = null;
        SelectionActions.Visibility = FindOcr.Visibility = Visibility.Collapsed;
        Drawer.SetResourceReference(Border.BackgroundProperty, "Layer");
        Drawer.BorderThickness = new Thickness(0);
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

    private void ShowDrawer(string title)
    {
        Voice.FinishRecording();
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
        foreach (var feature in MenuFeatures())
        {
            string hint = Shortcuts.Hint(feature);
            var item = new MenuItem
            {
                Tag = feature, Header = Label(feature), Template = (ControlTemplate)Resources["MoreAction"],
                InputGestureText = KeyLabel(feature),
                Foreground = menu.Foreground, Background = (Brush)Resources["Hover"],
                Icon = new System.Windows.Shapes.Path
                {
                    Style = null, Data = FeatureIcons.For(feature), Stroke = menu.Foreground,
                    StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round,
                    StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                    Width = 24, Height = 24, LayoutTransform = new ScaleTransform(.75, .75)
                }
            };
            string help = Features.Description(feature, appearance.English);
            if (feature == Feature.StartTyping)
            {
                item.IsEnabled = TypingRow.Visibility != Visibility.Visible;
                if (!item.IsEnabled) item.Opacity = .5;
                var confirm = Shortcuts.Hint(Feature.Simulate);
                help = confirm.Length == 0
                    ? (appearance.English ? "Assign a confirmation key in Hotkeys." : "请先在「一键搞定」中设置确认按键。")
                    : (appearance.English ? $"Choose an editable field in another app, then press {confirm} to confirm typing."
                        : $"选择其他应用中允许模拟输入的文本框，再按 {confirm} 确认。");
            }
            else if (Features.Context(feature) == KeyScope.History) help += " · " + Features.Scope(feature, appearance.English);
            System.Windows.Automation.AutomationProperties.SetHelpText(item, help);
            System.Windows.Automation.AutomationProperties.SetAcceleratorKey(item, hint);
            menu.Items.Add(item);
        }
        if (!menu.HasItems) menu.Items.Add(new MenuItem
        {
            Header = appearance.English ? "Drag icons onto … to add them here" : "拖动图标到「…」即可收纳",
            IsEnabled = false, Foreground = menu.Foreground
        });
        EnableMenuDrag(menu);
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
            Note("已移除未选功能。打开托盘菜单中的「好喜欢」，重新标星并应用即可恢复。使用时如缺组件会提示下载。");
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
        Note("在「好喜欢」中标星或排列工具。「一键搞定」中每个功能只能设置一个快捷键，也可以清空。");
        if (Enabled(Feature.Desk)) Note("{desk}   显示或收起工作台。左击托盘图标可回到工作台。拖动标题栏可移动窗口。");
        if (Enabled(Feature.Appearance)) Note(Enabled(Feature.ResetAppearance)
            ? "{appearance}   语言与主题。可在托盘菜单恢复默认外观，不影响草稿。"
            : "{appearance}   更改界面语言或主题。");
#if !LEFTY_LITE
        if (Enabled(Feature.Translate)) AddNote(appearance.English
            ? "Translate   Pause after typing to preview a local translation. Choose the target language for mixed text."
            : "中英互译   停笔后在本机翻译。中英混合时可选译为中文或英文，原稿保持不变。");
#endif
        if (Enabled(Feature.Voice))
            AddNote((Shortcuts.Voice is { } key ? key + "   " : "") + (appearance.English
                ? "Select the microphone to dictate. Select again or leave the window to transcribe offline. Esc cancels."
                : "点麦克风开始听写，再点一次或切换窗口后在本机转写。按 Esc 取消。"));
        if (Enabled(Feature.Pick, Feature.Deliver))
            AddNote(appearance.English
                ? $"Pick target{KeyHint(Feature.Pick)}   Verify the selected field, then confirm with Insert{KeyHint(Feature.Deliver)} in the draft."
                : $"选择落点{KeyHint(Feature.Pick)}   核对目标输入框后，在草稿框确认写入{KeyHint(Feature.Deliver)}。");
        if (Enabled(Feature.StartTyping, Feature.Simulate))
            Note(Shortcuts.Simulate.Valid
                ? "模拟手动输入   选择允许自动输入的文本框后按 {simulate} 确认。原生多行框可保留换行，切换焦点可停止。"
                : "模拟手动输入   请先在「一键搞定」中设置「真敲了啊」。");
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
        Note("右击左上角标志可恢复托盘图标或退出。");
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
    internal bool SelectingScreen => selectingScreen;
    internal async void BeginScan(CaptureMode initial = CaptureMode.Region, Quick? quick = null,
        Func<System.Drawing.Rectangle, BitmapSource>? read = null)
    {
        if (initial == CaptureMode.Region && (TypingActive || quick?.TypingActive == true ||
            Voice.Active || quick?.Voice.Active == true || IndependentScanActive || IsModal))
        {
            await BeginIndependentScan(quick);
            return;
        }
        if (busy || quitting || IndependentScanActive || !Shortcuts.Enabled(Features.Capture(initial))) return;
        var active = TypingActive ? typing : quick?.ActiveTyping;
        if (active != null) await active.DuringCapture(() => CaptureWorkspace(initial, quick, read));
        else await CaptureWorkspace(initial, quick, read);
    }

    private async Task CaptureWorkspace(CaptureMode initial, Quick? quick,
        Func<System.Drawing.Rectangle, BitmapSource>? read)
    {
        independentOcr?.Cancel();
        bool returnToDesk = IsVisible;
        Window? original = returnToDesk ? this : quick;
        CapturePin? newPin = null;
        var focus = original == null ? null : System.Windows.Input.FocusManager.GetFocusedElement(original);
        Voice.FinishRecording();
        if (quick?.TypingActive != true) quick?.PrepareForTool();
        busy = true;
        selectingScreen = true;
        if (waiting) EndPick();
        bool resumed = false;
        var hiddenAvatar = Application.Current.Windows.OfType<AvatarWindow>().FirstOrDefault(w => w.IsVisible);
        hiddenAvatar?.ProtectCapture();
        void FinishSelection()
        {
            if (!quitting && hiddenAvatar != null && Application.Current.Windows.OfType<AvatarWindow>().Contains(hiddenAvatar))
                hiddenAvatar.RestoreAfterCapture();
            hiddenAvatar = null;
            selectingScreen = false;
            busy = false;
            RefreshTarget();
        }
        try
        {
            if (Program.Testing) await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            if (quitting) return;
            CaptureArea selected;
            BitmapSource? image;
            bool scrolling, reselecting = false;
            while (true)
            {
                var area = await Snip.ChooseAsync(appearance.English, initial, Shortcuts, original, editorHidden: reselecting);
                if (quitting || area == null) return;
                selected = area.Value;
                if (selected.Mode is CaptureMode.Scroll or CaptureMode.Record && hiddenAvatar == null)
                {
                    hiddenAvatar = Application.Current.Windows.OfType<AvatarWindow>().FirstOrDefault(w => w.IsVisible);
                    hiddenAvatar?.ProtectCapture();
                }
                if (selected.Mode == CaptureMode.Record)
                {
                    RegionRecorder.Start(this, selected.Area, appearance, selected.StartRecording);
                    return;
                }
                scrolling = selected.Mode == CaptureMode.Scroll;
                bool again = false;
                image = scrolling
                    ? await ScrollCapture.RunAsync(selected.Area, appearance, read, reselect: () => again = true)
                    : selected.Frozen ?? (read ?? Snip.Read)(selected.Area);
                if (!again || quitting) break;
                initial = CaptureMode.Scroll;
                reselecting = true;
            }
            if (image == null || quitting) return;
            independentOcr?.Cancel();
            if (scrolling)
            {
                // Keep the previous drawer and draft intact. Only an explicit
                // OCR request hands a flattened image back to the workbench.
                var canvas = new CaptureEditor(this, image, appearance, scrollArea: selected.Area,
                    pinImage: rendered => (newPin = PinImage(rendered)) != null);
                var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                canvas.Closed += (_, _) => done.TrySetResult();
                canvas.Show();
                await done.Task;
                if (quitting || canvas.Output is not { } edited) return;
                image = edited;
            }
            if (selected.Action == Feature.CopyCapture)
            {
                string failure;
                try
                {
                    if (await CaptureFiles.CopyImageAsync(image)) return;
                    failure = appearance.English ? "Clipboard changed. Image not copied." : "剪贴板已更新，本次未覆盖。";
                }
                catch (Exception) { failure = "剪贴板正忙，请稍后重试。"; }
                if (quitting) return;
                quick?.Hide();
                FinishSelection();
                resumed = true;
                Show();
                ShowWords("", image, failure);
                Activate();
                return;
            }
            if (selected.Action == Feature.PinCapture)
            {
                newPin = PinImage(image);
                if (newPin == null) returnToDesk = true;
                return;
            }
            quick?.Hide();
            Show();
            Activate();
            Editor.Focus();
            // OCR can finish after another region selection has begun. Give
            // up this session's overlay state before the asynchronous handoff.
            FinishSelection();
            resumed = true;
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
            if (!resumed) FinishSelection();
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
            DrawerTitle.Text = Label(Feature.Scroll) +
                $"  ·  {image.PixelWidth} × {image.PixelHeight}";
        if (!recognizeText) return;
        uint clipboardBefore = copyText == null ? 0 : CaptureFiles.GetClipboardSequenceNumber();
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
            failure = appearance.English ? "No text recognized. The full image is still available." : "未识别到文字，完整长图已保留。";
        ShowRecognition(result, failure, !selectingScreen && IsActive && CaptureActions.IsKeyboardFocused, scrolling);
        if (copyText != null && Shortcuts.Enabled(Feature.CopyFull) && IsActive)
        {
            if (clipboardBefore == CaptureFiles.GetClipboardSequenceNumber()) CopyRecognized(copyText);
            else Inform(appearance.English ? "Clipboard changed. Text not copied." : "剪贴板已更新，本次未覆盖。", true);
        }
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
        if (!scrolling) DrawerTitle.Text = appearance.English ? "Swipe to select text" : "涂抹选择文字";
        Drawer.SetResourceReference(Border.BackgroundProperty, "Paper");
        Drawer.SetResourceReference(Border.BorderBrushProperty, "Edge");
        Drawer.BorderThickness = new Thickness(1);
        FindOcr.Visibility = Visibility.Visible;
        ocrRevision = revision;
        ocrTiles = new OcrTiles(new OcrSelection(text), ResultScroll, appearance.English);
        ocrTiles.Changed += RefreshOcrActions;
        ocrTiles.CopyRequested += () => CopySelected(Clipboard.SetText);
        ocrTiles.InsertRequested += InsertSelected;
        Query.ToolTip = Resources["Text.Filter"];
        ShowOptions();
        if (focus) ocrTiles.Focus();
        ClearStatus();
    }

    private void ToggleOcrFilter(object sender, RoutedEventArgs e)
    {
        if (Query.IsVisible)
        {
            Query.Clear();
            Query.Visibility = Visibility.Collapsed;
            ocrTiles?.Focus();
        }
        else
        {
            Query.Visibility = Visibility.Visible;
            Query.Focus();
        }
        FitEditor();
    }

    private void RefreshOcrActions()
    {
        if (ocrTiles == null) return;
        var model = ocrTiles.Selection;
        bool all = model.SelectedCount == model.Count;
        SymbolButtons.Set(SelectOcrAll, all ? "×" : "✓",
            appearance.English ? (all ? "Clear selection" : "Select all") : (all ? "取消全选" : "全选"));
        SymbolButtons.Set(InsertSelection, "↩", appearance.English ? "Insert selection" : "插入所选");
        SymbolButtons.Set(CopySelection, "⧉", appearance.English ? "Copy selection" : "复制所选");
        CopySelection.IsEnabled = InsertSelection.IsEnabled = model.SelectedCount != 0;
    }

    private void SelectOcrAllClick(object sender, RoutedEventArgs e) => ocrTiles?.ToggleAll();
    private void CopySelectionClick(object sender, RoutedEventArgs e) => CopySelected(Clipboard.SetText);
    private void InsertSelectionClick(object sender, RoutedEventArgs e) => InsertSelected();

    internal void CopySelected(Action<string> write)
    {
        if (ocrTiles?.IsVisible != true || ocrTiles.Selection.SelectedCount == 0) return;
        try
        {
            write(ocrTiles.Selection.SelectedText);
            SymbolButtons.Set(CopySelection, "✓", appearance.English ? "Copied" : "已复制");
            ClearStatus();
        }
        catch (Exception) { Inform("剪贴板正忙，请稍后重试。", true); }
    }

    private void InsertSelected()
    {
        if (ocrTiles?.IsVisible != true || ocrTiles.Selection.SelectedCount == 0) return;
        AcceptRecognition(ocrTiles.Selection.SelectedText);
    }

    private void AcceptRecognition(string choice)
    {
        if (revision != ocrRevision) { CloseDrawer(); Inform("草稿已变，请重新取词。", true); return; }
        Editor.Select(from, to);
        Insert(choice);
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

    private void AnnotateCaptureClick(object sender, RoutedEventArgs e)
    {
        if (capture is { } image) EditPicture(image);
    }

    private void SaveCaptureClick(object sender, RoutedEventArgs e)
    {
        if (capture == null || busy || quitting) return;
        try
        {
            busy = true;
            if (CaptureFiles.Save(this, capture)) Inform(appearance.English ? "PNG saved." : "已保存 PNG。");
        }
        catch (Exception) { Inform(appearance.English ? "Could not save PNG. Check the folder." : "无法保存 PNG，请检查目标文件夹。", true); }
        finally { busy = false; }
    }

    private void CopyCaptureClick(object sender, RoutedEventArgs e) => CopyCapture(CaptureFiles.CopyImage);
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
        if (!IsInitialized || ocrTiles == null) return;
        if (Query.Text.Length > 0) Query.Visibility = Visibility.Visible;
        ShowOptions();
        FitEditor();
    }

    private readonly SemaphoreSlim filterLock = new(1,1);
    internal Task FilterCompleted { get; private set; } = Task.CompletedTask;

    private void ShowOptions()
    {
        ++toolVersion;
        Results.Children.Clear();
        ResultScroll.ScrollToTop();
        if (ocrTiles != null && Query.Text.Length == 0)
        {
            Results.Children.Add(ocrTiles);
            SelectionActions.Visibility = Visibility.Visible;
            RefreshOcrActions();
            return;
        }
        SelectionActions.Visibility = Visibility.Collapsed;
        if (recognized.Length > 2048 && search is { } index)
        {
            FilterCompleted = FilterLargeResult(index, Query.Text, toolVersion);
            return;
        }
        DisplayMatches(search?.Suggest(Query.Text) ?? Array.Empty<string>());
    }

    private async Task FilterLargeResult(ScreenReader.Search index, string query, int version)
    {
        // Coalesce queued edits. Only one worker may populate the pinyin cache.
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
        if (version != toolVersion) return;
        await filterLock.WaitAsync();
        try
        {
            if (version != toolVersion) return;
            var candidates = await Task.Run(() => index.Suggest(query));
            if (version != toolVersion || quitting) return;
            DisplayMatches(candidates);
            FitEditor();
        }
        catch (Exception)
        {
            if (version == toolVersion && !quitting)
                Note(appearance.English ? "Clear the filter and try again." : "筛选失败，请清空后重试。");
        }
        finally { filterLock.Release(); }
    }

    private void DisplayMatches(IReadOnlyList<string> candidates)
    {
        foreach (var value in candidates) Option(value, () => AcceptRecognition(value));
        if (Results.Children.Count == 0) Note("没有匹配项，试试更短的关键词。");
    }
}
