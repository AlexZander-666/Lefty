using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Luobi.Screen;

namespace Luobi;

public partial class Desk
{
    private void ShowIndependentWords(BitmapSource image, string message) =>
        new IndependentWords(this, appearance, image, message, () => Shortcuts, Clipboard.SetText,
            CaptureFiles.CopyImage, source => PinImage(source) != null).Show();
}

// An independent capture may be over a recorder, an unfinished annotation or
// a settings field. No result in this window has a draft insertion target.
internal sealed class IndependentWords : Window
{
    private static readonly Feature[] Outputs = [Feature.CopyCapture, Feature.PinCapture, Feature.CopyFull];
    private readonly bool english;
    private readonly Func<KeyMap> shortcuts;
    private readonly Action<string> copy;
    private readonly Action<BitmapSource> copyImage;
    private readonly Func<BitmapSource, bool> pin;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) };
    private readonly ScrollViewer scroll = new()
    {
        Margin = new Thickness(0, 10, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
    };
    private readonly Button selectAll;
    private readonly SemaphoreSlim searchLock = new(1, 1);
    private CancellationTokenSource? pending;
    private ScreenReader.Search? search;
    private BitmapSource? image;
    private string original, firstMatch = "";
    internal TextBox Query { get; } = new() { MaxLength = 128 };
    internal OcrTiles? Tiles { get; private set; }
    internal Button CopySelection { get; }
    internal Task Filtered { get; private set; } = Task.CompletedTask;

    private string L(string zh, string en) => english ? en : zh;

    internal IndependentWords(Desk host, Appearance style, BitmapSource picture, string text, Func<KeyMap> shortcuts,
        Action<string> copy, Action<BitmapSource> copyImage, Func<BitmapSource, bool> pin)
    {
        english = style.English;
        this.shortcuts = shortcuts;
        this.copy = copy;
        this.copyImage = copyImage;
        this.pin = pin;
        image = picture;
        original = text;
        search = new ScreenReader.Search(text);
        CaptureEditor.SetSymbolTitle(this, Feature.Ocr, L("涂抹选择文字 · 左助", "Select text · Lefty"));
        Width = 544;
        Height = 386;
        MinWidth = 336;
        MinHeight = 302;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Topmost = UseLayoutRounding = true;
        FontFamily = host.FontFamily;
        FontSize = 14;
        Palette.Apply(this, style);
        Background = (Brush)Resources["Paper"];
        Foreground = (Brush)Resources["Ink"];
        Resources[typeof(Button)] = host.Resources[typeof(Button)];
        Resources[typeof(TextBox)] = host.Resources[typeof(TextBox)];
        var filter = L("筛选原文、英文片段或拼音首字母", "Filter by text or pinyin initials");
        AutomationProperties.SetName(Query, filter);
        AutomationProperties.SetAcceleratorKey(Query, "Ctrl+F");
        Query.ToolTip = filter + "  ·  Ctrl+F";
        var hint = new TextBlock
        {
            Text = filter, Margin = new Thickness(10, 0, 10, 0), Foreground = (Brush)Resources["Secondary"],
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false, TextTrimming = TextTrimming.CharacterEllipsis
        };
        var header = new Grid { Children = { Query, hint } };
        var actions = new WrapPanel();
        Button Add(string caption, Action run)
        {
            var button = new Button { Content = caption, Background = (Brush)Resources["Layer"],
                Margin = new Thickness(0, 4, 6, 0), Padding = new Thickness(9, 5, 9, 5) };
            button.Click += (_, _) => run();
            actions.Children.Add(button);
            return button;
        }
        selectAll = Add("", () => Tiles?.ToggleAll());
        CopySelection = Add(L("复制所选", "Copy selection"), CopySelected);
        var selectionName = (string)CopySelection.Content;
        FeatureIcons.Apply(CopySelection, Feature.Copy, selectionName, selectionName, "");
        CopySelection.ToolTip = selectionName + "  Ctrl+C";
        AutomationProperties.SetAcceleratorKey(selectAll, "Ctrl+A");
        AutomationProperties.SetAcceleratorKey(CopySelection, "Ctrl+C");
        var map = shortcuts();
        foreach (var feature in Outputs)
        {
            if (!map.Enabled(feature)) continue;
            var button = Add(Features.Name(feature, english), () => Run(feature));
            var description = Features.Description(feature, english);
            FeatureIcons.Apply(button, feature, Features.Name(feature, english), description, "");
            button.ToolTip = (description + "  " + map.Hint(feature)).TrimEnd();
            AutomationProperties.SetAcceleratorKey(button, map.Hint(feature));
        }
        var footer = new StackPanel { Children = { status, actions } };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        Content = new DockPanel { Margin = new Thickness(14), Children = { header, footer, scroll } };
        WheelScroll.Attach(scroll);
        Tiles = new OcrTiles(new OcrSelection(text), scroll, english);
        Tiles.Changed += SelectionChanged;
        Tiles.CopyRequested += CopySelected;
        Tiles.InsertRequested += CopySelected;
        scroll.Content = Tiles;
        SelectionChanged();
        Query.TextChanged += (_, _) =>
        {
            hint.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            if (image != null) Filtered = FilterAsync(Query.Text.Trim());
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && e.OriginalSource is Button) return;
            e.Handled = HandleKey(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers, e.IsRepeat);
        };
        SourceInitialized += (_, _) => CaptureFrame.Exclude(this.Handle());
        Loaded += (_, _) => { if (IsActive) Tiles?.Focus(); };
        Closed += (_, _) =>
        {
            pending?.Cancel();
            image = null;
            search = null;
            original = firstMatch = "";
            Tiles?.EndGesture();
            Tiles = null;
            scroll.Content = Content = null;
            Query.IsUndoEnabled = false;
            Query.Clear();
        };
    }

    private void SelectionChanged()
    {
        if (Tiles == null) return;
        var model = Tiles.Selection;
        bool all = model.SelectedCount == model.Count;
        string title = all ? L("取消全选", "Clear selection") : L("全选", "Select all");
        if (AutomationProperties.GetName(selectAll) != title)
        {
            SymbolButtons.Set(selectAll, all ? "×" : "✓", title);
            selectAll.ToolTip = title + "  Ctrl+A";
        }
        CopySelection.IsEnabled = model.SelectedCount != 0;
        status.Text = model.SelectedCount == 0 ? L("拖选文字，或用方向键和空格选择。", "Drag over words or use arrows and Space.")
            : L($"已选 {model.SelectedCount} 个文字块", $"{model.SelectedCount} selected");
    }

    private void CopySelected()
    {
        if (Tiles != null && scroll.Content == Tiles && Tiles.Selection.SelectedCount != 0)
            Copy(Tiles.Selection.SelectedText);
    }

    private void Copy(string text)
    {
        if (image == null || text.Length == 0) return;
        try { copy(text); status.Text = L("已复制", "Copied"); }
        catch (Exception) { status.Text = L("剪贴板忙，请重试。", "Clipboard busy. Try again."); }
    }

    private void Run(Feature command)
    {
        if (image == null || !shortcuts().Enabled(command)) return;
        try
        {
            if (command == Feature.CopyFull) Copy(original);
            else if (command == Feature.PinCapture)
                status.Text = pin(image) ? L("已贴在桌面", "Pinned to desktop") : L("最多保留 5 张贴图。", "Up to five pins can be open.");
            else if (command == Feature.CopyCapture) { copyImage(image); status.Text = L("已复制", "Copied"); }
        }
        catch (Exception) { status.Text = L("操作未完成，请重试。", "Action failed. Try again."); }
    }

    internal bool HandleKey(Key key, ModifierKeys modifiers, bool repeat = false)
    {
        if (image == null) return false;
        if (key == Key.Escape && modifiers == ModifierKeys.None) { if (!repeat) Close(); return true; }
        if (key == Key.Enter && modifiers == ModifierKeys.None && !string.IsNullOrWhiteSpace(Query.Text))
        {
            if (!repeat) Copy(firstMatch);
            return true;
        }
        if ((modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0) return false;
        var map = shortcuts();
        foreach (var feature in Outputs)
            if (map.Enabled(feature) && map.KeysFor(feature) is [var chord] && chord == new Chord(key, modifiers))
            {
                if (!repeat) Run(feature);
                return true;
            }
        if (key != Key.F || modifiers != ModifierKeys.Control) return false;
        Query.Focus();
        Query.SelectAll();
        return true;
    }

    private async Task FilterAsync(string query)
    {
        pending?.Cancel();
        firstMatch = "";
        scroll.ScrollToTop();
        Tiles?.EndGesture();
        selectAll.Visibility = CopySelection.Visibility = query.Length > 0 ? Visibility.Collapsed : Visibility.Visible;
        if (query.Length == 0)
        {
            scroll.Content = Tiles;
            SelectionChanged();
            return;
        }
        scroll.Content = null;
        status.Text = L("正在筛选…", "Searching…");
        using var job = pending = new CancellationTokenSource();
        try
        {
            // The pinyin cache belongs to this panel and is not thread safe.
            // Serialize lookups off the dispatcher and drop outdated answers.
            await Task.Delay(100, job.Token);
            await searchLock.WaitAsync(job.Token);
            try
            {
                if (search is not { } index) return;
                var matches = await Task.Run(() => index.Suggest(query), job.Token);
                if (job.IsCancellationRequested || image == null) return;
                if (matches.Count == 0) { status.Text = L("没有匹配文字", "No matching text"); return; }
                firstMatch = matches[0];
                var list = new StackPanel();
                foreach (string value in matches)
                {
                    var item = new Button { HorizontalContentAlignment = HorizontalAlignment.Left,
                        Content = new TextBlock { Text = value, TextTrimming = TextTrimming.CharacterEllipsis } };
                    item.Click += (_, _) => { if (scroll.Content == list) Copy(value); };
                    list.Children.Add(item);
                }
                scroll.Content = list;
                status.Text = L("点击复制，或按回车复制首项。", "Click to copy or press Enter to copy the first match.");
            }
            finally { searchLock.Release(); }
        }
        catch (OperationCanceledException) when (job.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!job.IsCancellationRequested) status.Text = L("筛选失败，请清空后重试。", "Clear the filter and try again.");
        }
        finally { if (pending == job) pending = null; }
    }
}
