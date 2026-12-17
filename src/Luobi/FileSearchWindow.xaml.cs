using System;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal partial class FileSearchWindow : Window
{
    private sealed record FileRow(string Path)
    {
        public string Name => System.IO.Path.GetFileName(Path);
        public string? Folder => System.IO.Path.GetDirectoryName(Path);
    }

    private readonly bool english;
    private readonly Func<string, CancellationToken, IProgress<string[]>, Task<FileSearchResult>> search;
    private readonly Func<string, CancellationToken, Task> reveal;
    private readonly ObservableCollection<FileRow> rows = new();
    private CancellationTokenSource? pending, locating;
    private bool closed, refreshing, composing;
    private string? chosen;
    private string searchMessage = "";
    private string L(string zh, string en) => english ? en : zh;

    internal FileSearchWindow(Appearance style, Func<string, CancellationToken, IProgress<string[]>, Task<FileSearchResult>>? search = null,
        Func<string, CancellationToken, Task>? reveal = null)
    {
        english = style.English;
        this.search = search ?? FileSearch.FindAsync;
        this.reveal = reveal ?? FileSearch.RevealAsync;
        InitializeComponent();
        Palette.Apply(this, style);
        Title = Features.Name(Feature.FileSearch, english);
        FeatureIcons.SetHeading(Heading, Feature.FileSearch, Title);
        Prompt.Text = L("按文件名搜索本机", "Search this PC by file name");
        Dismiss.Content = L("关闭", "Close");
        Locate.Content = L("定位文件", "Show in folder");
        SymbolButtons.Show(Dismiss, "×");
        SymbolButtons.Show(Locate, "▱");
        AutomationProperties.SetAcceleratorKey(Dismiss, "Esc");
        AutomationProperties.SetAcceleratorKey(Locate, "Enter");
        AutomationProperties.SetName(Filter, Prompt.Text);
        AutomationProperties.SetAcceleratorKey(Filter, "Ctrl+F");
        AutomationProperties.SetHelpText(Filter, L("↑ ↓ 选择，回车定位", "↑ ↓ Select · Enter to locate"));
        Message.Visibility = Visibility.Collapsed;
        AutomationProperties.SetName(Matches, L("匹配的文件", "Matching files"));
        Matches.ItemsSource = rows;
        InputMethod.SetPreferredImeState(Filter, english ? InputMethodState.Off : InputMethodState.DoNotCare);
        TextCompositionManager.AddPreviewTextInputStartHandler(Filter, (_, e) =>
        {
            if (e.TextComposition.AutoComplete == TextCompositionAutoComplete.Off) SetComposing(true);
        });
        TextCompositionManager.AddPreviewTextInputUpdateHandler(Filter, (_, e) =>
            SetComposing(e.TextComposition.CompositionText.Length != 0));
        TextCompositionManager.AddPreviewTextInputHandler(Filter, (_, _) => SetComposing(false));
        Filter.LostKeyboardFocus += (_, _) => SetComposing(false);
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(Owner ?? this);
            MaxWidth = area.Width;
            MaxHeight = area.Height;
        };
        Loaded += (_, _) => Filter.Focus();
        Closed += (_, _) =>
        {
            closed = true;
            CancelSearch();
            CancelLocate();
            chosen = null;
            Filter.IsUndoEnabled = false;
            Filter.Clear();
            Matches.ItemsSource = null;
            rows.Clear();
        };
    }

    private void CancelSearch()
    {
        var old = pending;
        pending = null;
        old?.Cancel();
    }

    private void SetComposing(bool value)
    {
        if (composing == value) return;
        composing = value;
        QueryChanged();
    }

    private void FilterChanged(object sender, TextChangedEventArgs e) => QueryChanged();

    private void ShowMessage(string text)
    {
        searchMessage = text;
        RefreshMessage();
    }

    private void RefreshMessage()
    {
        string text = chosen != null && Matches.SelectedIndex < 0 && rows.Count > 0
            ? L("结果已更新，请重新选择。", "Results changed. Select a file.")
            : locating != null ? L("正在定位…", "Locating…") : searchMessage;
        Message.Text = text;
        Message.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void QueryChanged()
    {
        if (closed) return;
        CancelSearch();
        CancelLocate();
        chosen = null;
        if (rows.Count != 0) rows.Clear();
        ShowMessage("");
        Prompt.Visibility = Filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (composing) return;
        string query = Filter.Text.Trim();
        if (query.Length == 0) return;
        if (!FileSearch.ValidQuery(query))
        {
            ShowMessage(L("请输入文件名，不含路径或通配符。", "Use a name without paths or wildcards."));
            return;
        }

        using var request = pending = new CancellationTokenSource();
        bool Current() => !closed && pending == request && !request.IsCancellationRequested;
        try
        {
            await Task.Delay(140, request.Token);
            if (!Current()) return;
            ShowMessage(L("正在查找…", "Searching…"));
            var result = await search(query, request.Token, new Progress<string[]>(snapshot =>
            {
                if (Current()) Display(snapshot);
            }));
            if (!Current()) return;
            Display(result.Paths);
            ShowMessage(result.More ? L("仅显示前 50 项。", "Showing the top 50 matches.") :
                result.Paths.Length == 0 ? L("已查位置没有找到匹配的文件。", "No matching files in the locations searched.") : "");
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception)
        {
            if (Current()) ShowMessage(L("查找中断，请重试。", "Search interrupted. Try again."));
        }
        finally
        {
            // A queued progress report must not replace the final snapshot.
            if (pending == request) pending = null;
        }
    }

    private void Display(string[] paths)
    {
        // Prefer the highest ranked hit until the user selects a specific path.
        refreshing = true;
        try
        {
            // The provider streams at most 50 unique paths. Keep the same rows and
            // scroll position while new batches arrive, including the final batch.
            for (int i = 0; i < paths.Length; i++)
            {
                if (i < rows.Count && rows[i].Path == paths[i]) continue;
                var row = new FileRow(paths[i]);
                int old = rows.IndexOf(row);
                if (old < 0) rows.Insert(i, row);
                else rows.Move(old, i);
            }
            while (rows.Count > paths.Length) rows.RemoveAt(rows.Count - 1);
            Matches.SelectedIndex = FileSearch.Selection(paths, chosen);
        }
        finally { refreshing = false; }
        RefreshMessage();
    }

    private void MatchSelected(object sender, SelectionChangedEventArgs e)
    {
        Locate.IsEnabled = Matches.SelectedItem != null;
        if (closed || refreshing) return;
        CancelLocate();
        if (Matches.SelectedItem is FileRow row) chosen = row.Path;
        RefreshMessage();
    }

    private void FilePressed(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: FileRow row }) chosen = row.Path;
    }

    private void CancelLocate()
    {
        var old = locating;
        locating = null;
        old?.Cancel();
    }

    private async void LocateSelected()
    {
        if (closed || locating != null || Matches.SelectedItem is not FileRow row) return;
        // Freeze the results while validating the explicit choice. Editing
        // the query or selecting a different row cancels this request.
        CancelSearch();
        using var request = locating = new CancellationTokenSource();
        Locate.IsEnabled = false;
        ShowMessage("");
        try
        {
            await reveal(row.Path, request.Token);
            if (closed || locating != request) return;
            locating = null;
            Close();
        }
        catch (Exception)
        {
            if (closed || locating != request) return;
            locating = null;
            Locate.IsEnabled = Matches.SelectedItem != null;
            ShowMessage(L("无法定位该文件，请重新查找。", "Could not locate this file. Search again."));
        }
    }

    private void FileDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || sender is not ListBoxItem { IsSelected: true }) return;
        e.Handled = true;
        LocateSelected();
    }

    private void WindowKey(object sender, KeyEventArgs e)
    {
        if (composing) return;
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F)
        {
            e.Handled = true;
            Filter.Focus();
            Filter.SelectAll();
            return;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.Escape) { e.Handled = true; Close(); return; }
        if (e.OriginalSource is Button || Matches.Items.Count == 0) return;
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (!e.IsRepeat) LocateSelected();
        }
        else if (e.Key is Key.Up or Key.Down && !Matches.IsKeyboardFocusWithin)
        {
            e.Handled = true;
            Matches.SelectedIndex = Math.Clamp(Matches.SelectedIndex + (e.Key == Key.Down ? 1 : -1),
                0, Matches.Items.Count - 1);
            chosen = (Matches.SelectedItem as FileRow)?.Path;
            Matches.ScrollIntoView(Matches.SelectedItem);
        }
    }

    private void LocateClick(object sender, RoutedEventArgs e) => LocateSelected();
    private void CloseClick(object sender, RoutedEventArgs e) => Close();
    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
