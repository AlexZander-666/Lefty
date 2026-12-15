using System;
using System.Linq;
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
    private readonly Func<string, CancellationToken, Task<string[]>>? search;
    private readonly Action<string> reveal;
    private CancellationTokenSource? pending;
    private bool closed, refreshing;
    private string? chosen;
    private string L(string zh, string en) => english ? en : zh;

    internal FileSearchWindow(Appearance style, Func<string, CancellationToken, Task<string[]>>? search = null,
        Action<string>? reveal = null)
    {
        english = style.English;
        this.search = search;
        this.reveal = reveal ?? FileSearch.Reveal;
        InitializeComponent();
        Palette.Apply(this, style);
        Heading.Text = Title = Features.Name(Feature.FileSearch, english);
        Prompt.Text = L("按文件名搜索本机", "Search this PC by file name");
        Dismiss.Content = L("关闭", "Close");
        Locate.Content = L("定位文件", "Show in folder");
        AutomationProperties.SetName(Filter, Prompt.Text);
        AutomationProperties.SetName(Matches, L("匹配的文件", "Matching files"));
        InputMethod.SetPreferredImeState(Filter, english ? InputMethodState.Off : InputMethodState.DoNotCare);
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
            chosen = null;
            Filter.IsUndoEnabled = false;
            Filter.Clear();
            Matches.ItemsSource = null;
        };
    }

    private void CancelSearch()
    {
        var old = pending;
        pending = null;
        old?.Cancel();
    }

    private async void FilterChanged(object sender, TextChangedEventArgs e)
    {
        if (closed) return;
        CancelSearch();
        chosen = null;
        Matches.ItemsSource = null;
        Message.Text = "";
        Prompt.Visibility = Filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        string query = Filter.Text.Trim();
        if (query.Length == 0) return;

        using var request = pending = new CancellationTokenSource();
        bool Current() => !closed && pending == request && !request.IsCancellationRequested;
        try
        {
            await Task.Delay(140, request.Token);
            if (!Current()) return;
            Message.Text = L("正在查找…", "Searching…");
            var paths = search != null ? await search(query, request.Token) :
                await FileSearch.FindAsync(query, request.Token, new Progress<string[]>(snapshot =>
                {
                    if (Current()) Display(snapshot);
                }));
            if (!Current()) return;
            Display(paths);
            Message.Text = paths.Length == 0 ? L("已查位置没有找到匹配的文件。", "No matching files in the locations searched.") :
                L("↑ ↓ 选择，回车定位", "↑ ↓ Select · Enter to locate");
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception)
        {
            if (Current()) Message.Text = L("查找中断，请重试。", "Search interrupted. Try again.");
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
            Matches.ItemsSource = paths.Select(path => new FileRow(path)).ToArray();
            Matches.SelectedIndex = FileSearch.Selection(paths, chosen);
            if (Matches.SelectedItem != null) Matches.ScrollIntoView(Matches.SelectedItem);
        }
        finally { refreshing = false; }
    }

    private void MatchSelected(object sender, SelectionChangedEventArgs e)
    {
        Locate.IsEnabled = Matches.SelectedItem != null;
        if (!closed && !refreshing && Matches.SelectedItem is FileRow row) chosen = row.Path;
    }

    private void FilePressed(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: FileRow row }) chosen = row.Path;
    }

    private void LocateSelected()
    {
        if (closed || Matches.SelectedItem is not FileRow row) return;
        try { reveal(row.Path); }
        catch (Exception)
        {
            Message.Text = L("无法定位该文件，请重新查找。", "Could not locate this file. Search again.");
            return;
        }
        Close();
    }

    private void FileDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || sender is not ListBoxItem { IsSelected: true }) return;
        e.Handled = true;
        LocateSelected();
    }

    private void WindowKey(object sender, KeyEventArgs e)
    {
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
