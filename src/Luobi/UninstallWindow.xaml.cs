using System;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal partial class UninstallWindow : Window
{
    private enum Page { Loading, Apps, Review, Waiting, Busy, Result }
    private readonly Appearance style;
    private readonly Func<InstalledProgram[]> list;
    private readonly Func<InstalledProgram, CancellationToken, Task<UninstallResult>> run;
    private CancellationTokenSource? waiting;
    private readonly Func<InstalledProgram, string[]> find;
    private readonly Func<InstalledProgram, string[], int> clean;
    private InstalledProgram[] apps = [];
    private InstalledProgram? selected;
    private Page page;
    private bool closed;
    private string L(string zh, string en) => style.English ? en : zh;

    internal UninstallWindow(Appearance style) : this(style, new UninstallService()) { }

    private UninstallWindow(Appearance style, UninstallService session) : this(style, UninstallService.List,
        session.RunAsync, session.FindLeftovers, session.Clean) { }

    internal UninstallWindow(Appearance style, Func<InstalledProgram[]> list,
        Func<InstalledProgram, CancellationToken, Task<UninstallResult>> run,
        Func<InstalledProgram, string[]> find, Func<InstalledProgram, string[], int> clean)
    {
        this.style = style;
        this.list = list;
        this.run = run;
        this.find = find;
        this.clean = clean;
        InitializeComponent();
        Palette.Apply(this, style);
        Title = Features.Name(Feature.Uninstall, style.English);
        Reload.Content = L("刷新", "Refresh");
        Prompt.Text = L("搜索名称、版本或发布者", "Search name, version or publisher");
        AutomationProperties.SetName(Filter, Prompt.Text);
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(Owner ?? this);
            MaxWidth = area.Width;
            MaxHeight = area.Height;
        };
        Loaded += async (_, _) => await LoadAsync();
        Closed += (_, _) => { closed = true; waiting?.Cancel(); };
    }

    private void ShowPage(Page next, string heading, string guide, string message)
    {
        page = next;
        Heading.Text = heading;
        Guide.Text = guide;
        Message.Text = message;
        bool review = page == Page.Review;
        SearchBar.Visibility = page is Page.Loading or Page.Apps ? Visibility.Visible : Visibility.Collapsed;
        SearchBar.IsEnabled = page == Page.Apps;
        Proceed.Visibility = page is Page.Apps or Page.Result ? Visibility.Visible : Visibility.Collapsed;
        Proceed.IsEnabled = page == Page.Result;
        Proceed.Content = page == Page.Apps ? L("卸载…", "Uninstall…") : Reload.Content;
        Confirm.Visibility = review ? Visibility.Visible : Visibility.Collapsed;
        Confirm.Content = L("确认卸载", "Confirm uninstall");
        Cancel.IsEnabled = page != Page.Busy;
        Cancel.Content = review ? Resources["Text.Cancel"] : page == Page.Waiting
            ? L("停止等待", "Stop waiting") : L("关闭", "Close");
        ListScroll.ScrollToTop();
        if (review || page is Page.Waiting or Page.Result) Cancel.Focus();
    }

    private async void ReloadClick(object sender, RoutedEventArgs e) => await LoadAsync();

    internal async Task LoadAsync()
    {
        if (closed || page is not (Page.Loading or Page.Apps or Page.Result)) return;
        selected = null;
        Rows.Children.Clear();
        ShowPage(Page.Loading, Title, "", L("正在读取已安装的软件…", "Loading installed apps…"));
        try { apps = await Task.Run(list); }
        catch (Exception)
        {
            if (!closed) Finish(L("无法读取软件列表，请检查访问权限后刷新。", "Could not load the list. Check access permissions and refresh."));
            return;
        }
        if (closed) return;
        ShowApps();
    }

    private void ShowApps()
    {
        Rows.Children.Clear();
        foreach (var app in apps)
        {
            string details = (string.IsNullOrWhiteSpace(app.Publisher) ? L("未知发布者", "Unknown publisher") : app.Publisher)
                + "  ·  " + (string.IsNullOrWhiteSpace(app.Version) ? L("版本未知", "Unknown version") : L("版本 ", "Version ") + app.Version);
            var subtitle = new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap, FontSize = 12 };
            subtitle.SetResourceReference(ForegroundProperty, "Secondary");
            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = app.Name, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
            info.Children.Add(subtitle);
            var choice = new RadioButton { Content = info };
            AutomationProperties.SetName(choice, app.Name + " " + details);
            choice.Checked += (_, _) => { selected = app; Proceed.IsEnabled = true; };
            choice.IsChecked = ReferenceEquals(app, selected);
            Rows.Children.Add(choice);
        }
        ShowPage(Page.Apps, Title, L("选择一个软件，下一步核对卸载程序和清理范围。", "Choose an app to review the uninstaller and cleanup options."), "");
        Filter.Focus();
        ApplyFilter();
    }

    private void FilterChanged(object sender, TextChangedEventArgs e)
    {
        Prompt.Visibility = Filter.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (page == Page.Apps) ApplyFilter();
    }

    private void ApplyFilter()
    {
        string query = Filter.Text.Trim();
        bool Matches(string text) => text.Contains(query, StringComparison.OrdinalIgnoreCase);
        int count = 0;
        for (int i = 0; i < apps.Length; i++)
        {
            var app = apps[i];
            var choice = (RadioButton)Rows.Children[i];
            bool show = Matches(app.Name) || Matches(app.Version) || Matches(app.Publisher);
            choice.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show) ++count;
            else if (choice.IsChecked == true) { choice.IsChecked = false; selected = null; }
        }
        Proceed.IsEnabled = selected != null;
        ListScroll.ScrollToTop();
        Message.Text = apps.Length == 0 ? L("未找到可卸载的软件。", "No uninstallable apps found.") :
            L($"找到 {count} 项", $"{count} matches");
    }

    private async void ProceedClick(object sender, RoutedEventArgs e)
    {
        if (page == Page.Result) await LoadAsync();
        else await ReviewAsync();
    }

    internal async Task ReviewAsync()
    {
        var app = selected;
        if (page != Page.Apps || app == null || closed) return;
        Rows.Children.Clear();
        ShowPage(Page.Loading, Title, "", L("正在检查残留…", "Checking for leftovers…"));
        string[] paths;
        bool failed = false;
        try { paths = await Task.Run(() => find(app)); }
        catch (Exception) { paths = []; failed = true; }
        if (closed) return;
        string executable = UninstallService.ExecutablePath(app);
        string details = app.Name + "  ·  " + app.Version + "  ·  " + app.Publisher + "\n" + app.Id;
        if (executable.Length > 0) details += "\n" + L("卸载程序  ", "Uninstaller  ") + executable;
        Rows.Children.Add(new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(5, 4, 5, 10) });
        foreach (string path in paths)
        {
            var row = new CheckBox { Tag = path, IsChecked = true, Content = new TextBlock { Text = path, TextWrapping = TextWrapping.Wrap } };
            AutomationProperties.SetName(row, path);
            row.Checked += (_, _) => UpdateCount();
            row.Unchecked += (_, _) => UpdateCount();
            Rows.Children.Add(row);
        }
        ShowPage(Page.Review, L("确认卸载此软件？", "Uninstall this app?"),
            paths.Length == 0 ? L("卸载可能删除应用数据，请先保存工作。", "Uninstalling may remove app data. Save your work.") :
            L("卸载成功后，左助将永久删除勾选的文件夹和注册表项，不进回收站，不保留备份。请核对路径，取消勾选不想清理的项目。",
              "After uninstalling, Lefty permanently deletes checked folders and registry keys without a backup or the Recycle Bin. Uncheck items to skip cleanup."),
            failed ? L("无法检查残留，本次仅运行卸载程序。", "Scan failed. Only the uninstaller will run.") :
            L("未发现可清理的残留，仅运行卸载程序。", "No eligible leftovers found. Only the uninstaller will run."));
        if (paths.Length > 0) UpdateCount();
    }

    private string[] CheckedPaths() => Rows.Children.OfType<CheckBox>()
        .Where(row => row.IsChecked == true).Select(row => (string)row.Tag).ToArray();

    private void UpdateCount()
    {
        int count = CheckedPaths().Length;
        Message.Text = count == 0 ? L("仅运行卸载程序。", "Only the uninstaller will run.") :
            L($"将永久删除 {count} 项。", $"{count} selected for permanent deletion.");
    }

    private async void ConfirmClick(object sender, RoutedEventArgs e) => await ConfirmAsync();

    internal async Task ConfirmAsync()
    {
        var app = selected;
        if (closed || app == null || page != Page.Review) return;
        var paths = CheckedPaths();
        Rows.Children.Clear();
        using var request = waiting = new CancellationTokenSource();
        ShowPage(Page.Waiting, Title, app.Name,
            L("请按卸载程序提示操作。关闭此窗口将跳过清理，已启动的卸载程序会继续运行。",
              "Follow the uninstaller prompts. Closing this window skips cleanup and leaves the uninstaller running."));
        UninstallResult result;
        try { result = await run(app, request.Token); }
        catch (Exception) { result = UninstallResult.Failed; }
        finally { waiting = null; }
        if (closed || request.IsCancellationRequested) return;
        if (result != UninstallResult.Removed)
        {
            Finish(result switch
            {
                UninstallResult.Cancelled => L("已取消卸载。", "Uninstall cancelled."),
                UninstallResult.Changed => L("安装信息已更改，请刷新后重试。", "Installation details changed. Refresh and retry."),
                UninstallResult.StillInstalled => L("软件仍在列表中，请核对卸载结果。", "Still listed. Check the uninstall result."),
                UninstallResult.RestartRequired => L("请重启 Windows 后核对卸载结果。", "Restart Windows and verify the uninstall."),
                _ => L("卸载失败，请检查权限或使用 Windows 设置。", "Uninstall failed. Check permissions or use Windows Settings.")
            } + L(" 未清理残留。", " No cleanup performed."));
            return;
        }
        if (paths.Length == 0) { Finish(L("已卸载，未额外清理残留。", "Uninstalled without additional cleanup.")); return; }
        ShowPage(Page.Busy, Title, app.Name, L("已卸载，正在清理残留…", "Uninstalled. Cleaning up…"));
        int done;
        try { done = await Task.Run(() => clean(app, paths)); }
        catch (Exception) { Finish(L("已卸载，清理中断，请检查所选项目。", "Uninstalled. Cleanup interrupted. Check the selected items.")); return; }
        Finish(L($"已卸载。已清理 {done} 项，共 {paths.Length} 项。", $"Uninstalled. Cleaned {done} of {paths.Length} items.") +
            (done == paths.Length ? "" : L(" 部分项目未清理，请检查权限。", " Some items could not be cleaned. Check permissions.")));
    }

    private void Finish(string message) => ShowPage(Page.Result, Title, selected?.Name ?? "", message);

    private void CancelClick(object sender, RoutedEventArgs e)
    {
        if (page == Page.Review) ShowApps();
        else if (page != Page.Busy) Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (page == Page.Busy) e.Cancel = true;
        base.OnClosing(e);
    }

    private void WindowKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (!e.IsRepeat) CancelClick(sender, e);
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
