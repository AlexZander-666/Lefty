using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

internal partial class UninstallWindow : Window
{
    private enum Page { Loading, Apps, Review, Waiting, Busy, Result }
    private readonly Appearance style;
    private readonly double listHeight;
    private readonly Func<InstalledProgram[]> list;
    private readonly Func<InstalledProgram, CancellationToken, Task<UninstallResult>> run;
    private CancellationTokenSource? waiting;
    private readonly Func<InstalledProgram, string[]> find;
    private readonly Func<InstalledProgram, string[], int> clean;
    private InstalledProgram[] apps = [];
    private InstalledProgram? selected;
    private Page page;
    private bool closed;
    private bool scanFailed;
    private UninstallPlan plan;
    internal Func<UninstallPlan>? ReadPlan { private get; init; }
    internal Func<(UninstallCode? Code, string[] Pending)>? ReadOutcome { private get; init; }
    private string L(string zh, string en) => style.English ? en : zh;

    internal UninstallWindow(Appearance style) : this(style, new UninstallService()) { }

    private UninstallWindow(Appearance style, UninstallService session) : this(style, UninstallService.List,
        session.RunAsync, session.FindLeftovers, session.Clean)
    {
        ReadPlan = () => session.Plan;
        ReadOutcome = () => (session.LastCode, session.PendingPaths);
    }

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
        WheelScroll.Attach(ListScroll);
        listHeight = Height;
        Palette.Apply(this, style);
        Title = Features.Name(Feature.Uninstall, style.English) + L(" · 卸载软件", " · Uninstall software");
        Reload.Content = L("刷新", "Refresh");
        Settings.Content = L("打开 Windows 已安装的应用", "Open installed apps in Windows");
        CleanupLabel.Text = L("残留清理", "Leftover cleanup");
        Prompt.Text = L("搜索名称、版本或发布者", "Search name, version or publisher");
        AutomationProperties.SetName(Filter, Prompt.Text);
        AutomationProperties.SetHelpText(Filter, L("选择软件，下一步核对卸载与清理范围。",
            "Select an app to review removal and cleanup."));
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(Owner ?? this);
            MaxWidth = area.Width;
            MaxHeight = area.Height;
        };
        SizeChanged += (_, e) =>
        {
            if (e.HeightChanged && e.NewSize.Height > e.PreviousSize.Height)
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(KeepOnScreen));
        };
        Loaded += async (_, _) => await LoadAsync();
        Closed += (_, _) => { closed = true; waiting?.Cancel(); };
    }

    // Refreshing after the user moved a compact report to the bottom must keep the buttons reachable.
    private void KeepOnScreen()
    {
        if (!IsVisible || !Native.GetWindowRect(this.Handle(), out var r)) return;
        var work = System.Windows.Forms.Screen.FromHandle(this.Handle()).WorkingArea;
        int y = Math.Clamp(r.Top, work.Top, Math.Max(work.Top, work.Bottom - (r.Bottom - r.Top)));
        if (y != r.Top) Native.SetWindowPos(this.Handle(), 0, r.Left, y, 0, 0, 0x15);
    }

    private bool Compact => Math.Min(Width, MaxWidth) < 480 || MaxHeight < 500;

    private void ShowPage(Page next, string heading, string guide, string message)
    {
        page = next;
        bool report = page == Page.Result && selected != null;
        ResultCard.Visibility = ResultBadge.Visibility = report ? Visibility.Visible : Visibility.Collapsed;
        ListFrame.Visibility = report || page is Page.Apps or Page.Review ? Visibility.Visible : Visibility.Collapsed;
        WindowFrame.Padding = Compact ? new Thickness(14, 10, 14, 10) : new Thickness(20, 18, 20, 18);
        Actions.Margin = Message.Margin = new Thickness(0, Compact ? 6 : 10, 0, 0);
        SearchBar.Margin = new Thickness(0, 0, 0, Compact ? 6 : 10);
        Heading.FontSize = report ? 24 : Compact ? 18 : 20;
        Message.Visibility = report ? Visibility.Collapsed : Visibility.Visible;
        if (!report)
        {
            ResultApp.Text = ResultDetail.Text = ExitCode.Text = CleanupTitle.Text = CleanupDetail.Text = "";
            Settings.Visibility = Visibility.Collapsed;
            PendingRows.Children.Clear();
        }
        Heading.Text = heading;
        Guide.Text = guide;
        Guide.Visibility = guide.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Guide.MaxHeight = page is Page.Waiting or Page.Busy ? 72 : double.PositiveInfinity;
        Guide.TextTrimming = page is Page.Waiting or Page.Busy ? TextTrimming.CharacterEllipsis : TextTrimming.None;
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
        if (page is Page.Result or Page.Waiting or Page.Busy)
        {
            // Measure the fully populated card before constraining its scroll area. The
            // buttons stay outside the scroll viewer even with a long list of paths.
            var view = (FrameworkElement)Content;
            // A synchronous completion can replace the waiting page in the same dispatcher turn.
            view.UpdateLayout();
            view.Measure(new Size(Math.Min(Width, MaxWidth), double.PositiveInfinity));
            Height = Math.Min(listHeight, Math.Ceiling(view.DesiredSize.Height) + 2);
        }
        else Height = listHeight;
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
            if (!closed) ShowPage(Page.Result, Title, "",
                L("无法读取软件列表，请检查访问权限后刷新。", "Could not load the list. Check access permissions and refresh."));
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
        ShowPage(Page.Apps, Title, "", "");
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
        AutomationProperties.SetItemStatus(Filter, L($"找到 {count} 项", $"{count} matches"));
        Message.Text = count != 0 ? "" : apps.Length == 0 ? L("未找到可卸载的软件。", "No uninstallable apps found.") :
            L("没有找到匹配的软件。", "No matching apps.");
        Message.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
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
        ShowPage(Page.Loading, Title, "", L("正在核对卸载程序和残留…", "Checking the uninstaller and leftovers…"));
        string[] paths;
        scanFailed = false;
        try { paths = await Task.Run(() => find(app)); }
        catch (Exception) { paths = []; scanFailed = true; }
        if (closed) return;
        plan = ReadPlan?.Invoke() ?? new(UninstallRoute.Registered);
        if (!plan.CanLaunch)
        {
            ShowOutcome(app, UninstallResult.Blocked, [], 0, null);
            return;
        }
        string executable = UninstallService.ExecutablePath(app);
        string details = app.Name + "  ·  " + app.Version + "  ·  " + app.Publisher + "\n" + app.Id;
        if (executable.Length > 0) details += "\n" + L("卸载程序  ", "Uninstaller  ") + executable;
        if (WizardHint.Length > 0) details = WizardHint + "\n\n" + details;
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
            scanFailed ? L("无法检查残留，本次仅运行卸载程序。", "Scan failed. Only the uninstaller will run.") :
            L("未发现可清理的残留，仅运行卸载程序。", "No eligible leftovers found. Only the uninstaller will run."));
        if (paths.Length > 0) UpdateCount();
    }

    private string WizardHint => plan.Route switch
    {
        UninstallRoute.Nsis => L("已识别为 NSIS 卸载程序。选语言时可能显示“安装向导”。请核对软件名，只在明确显示“卸载”时继续。",
            "This NSIS uninstaller may say “Setup” when asking for a language. Check the app name and continue only if you see “Uninstall”."),
        UninstallRoute.Shared => L("厂商共用安装和卸载程序。左助会使用已登记的卸载参数。请核对软件名，只在明确显示“卸载”时继续。",
            "Lefty will use the vendor’s registered uninstall option in Setup. Check the app name and continue only if you see “Uninstall”."),
        _ => ""
    };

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
        int skipped = Rows.Children.OfType<CheckBox>().Count() - paths.Length;
        Rows.Children.Clear();
        using var request = waiting = new CancellationTokenSource();
        string hint = WizardHint.Length > 0 ? WizardHint : L("请按卸载程序提示操作。", "Follow the uninstaller prompts.");
        ShowPage(Page.Waiting, Title, app.Name, hint + "\n" +
            L("停止等待将跳过清理，已启动的卸载程序会继续运行。",
              "Stopping here skips cleanup and leaves the uninstaller running."));
        UninstallResult result;
        try { result = await run(app, request.Token); }
        catch (OperationCanceledException) { result = UninstallResult.Cancelled; }
        catch (Exception) { result = UninstallResult.Failed; }
        finally { waiting = null; }
        if (closed || request.IsCancellationRequested) return;
        int? done = null;
        if (result == UninstallResult.Removed && paths.Length > 0)
        {
            ShowPage(Page.Busy, Title, app.Name, L("已卸载，正在清理残留…", "Uninstalled. Cleaning up…"));
            try { done = await Task.Run(() => clean(app, paths)); }
            catch (Exception) { done = null; }
        }
        if (!closed) ShowOutcome(app, result, paths, skipped, done);
    }

    private void ShowOutcome(InstalledProgram app, UninstallResult result, string[] paths, int skipped, int? done)
    {
        var (heading, detail, glyph) = result switch
        {
            UninstallResult.Removed => (L("卸载成功", "Uninstalled"),
                L("已确认安装记录消失。", "The installation entry is gone."), "M4 12 L10 18 L20 6"),
            UninstallResult.Cancelled => (L("已取消卸载", "Uninstall cancelled"),
                L("可刷新列表核对当前安装状态。", "Refresh the list to check the current installation status."), "M5 12 H19"),
            UninstallResult.Blocked => (L("未启动卸载", "Uninstall not started"), plan.Route switch
            {
                UninstallRoute.Installer => L("登记的命令指向安装或修复，无法确认是卸载操作。请在 Windows 设置中核对该应用。",
                    "The registered command appears to install or repair the app. Check the app in Windows Settings."),
                UninstallRoute.Silent => L("登记的程序可能跳过确认直接运行。请在 Windows 设置中核对可用的卸载方式。",
                    "The registered command may run without confirmation. Check removal options in Windows Settings."),
                _ => L("无法核实已登记的卸载程序。请刷新列表，或在 Windows 设置中核对该应用。",
                    "Lefty could not verify the registered uninstaller. Refresh the list or check Windows Settings.")
            }, "M5 12 H19"),
            UninstallResult.RestartRequired => (L("需要重启", "Restart required"),
                L("请重启 Windows 后刷新软件列表，核对卸载结果。", "Restart Windows, then refresh the app list to verify removal."), "M5 10 A8 8 0 1 1 6 17 M5 4 V10 H11"),
            UninstallResult.Changed => (L("安装信息已更改", "Installation changed"),
                L("安装信息与确认时不一致。请刷新列表，重新核对软件和路径。", "The installation details changed. Refresh the list and review the app and paths again."), "M12 5 V13 M12 18 V19"),
            UninstallResult.StillInstalled => (L("未能验证卸载结果", "Removal not verified"),
                L("仍能找到安装记录。请等卸载程序结束，再刷新列表核对。", "The app is still listed. Wait for the uninstaller to finish, then refresh the list."), "M7 8 C7 2 18 2 17 9 Q17 11 12 14 M12 18 V19"),
            UninstallResult.Unverified => (L("未能验证卸载结果", "Removal not verified"),
                L("无法确认卸载进程或安装记录的最终状态。请刷新列表核对。", "The final installer or registration status is unknown. Refresh the list to verify."), "M7 8 C7 2 18 2 17 9 Q17 11 12 14 M12 18 V19"),
            UninstallResult.MissingAfterError => (L("请核对卸载结果", "Check removal status"),
                L("安装记录已消失，但有进程异常退出。请先刷新列表核对，避免重复卸载。",
                    "The app is no longer listed, but a process reported an error. Refresh the list before trying again."), "M12 5 V13 M12 18 V19"),
            _ => (L("卸载失败", "Uninstall failed"),
                L("请检查卸载程序的提示和访问权限，也可在 Windows 设置中重试。", "Check the uninstaller messages and permissions, or retry in Windows Settings."), "M6 6 L18 18 M6 18 L18 6")
        };
        UninstallCode? code = null;
        string[]? pending = [];
        // Failure to read the report must never retry an uninstall or a deletion.
        try
        {
            if (ReadOutcome != null)
            {
                var report = ReadOutcome();
                code = report.Code;
                pending = paths.Intersect(report.Pending, StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }
        catch (Exception) { pending = null; }
        BadgeFill.Fill = new SolidColorBrush(result switch
        {
            UninstallResult.Removed => Color.FromRgb(20, 116, 84),
            UninstallResult.Failed => Color.FromRgb(177, 54, 53),
            UninstallResult.Cancelled => Color.FromRgb(86, 97, 116),
            _ => Color.FromRgb(150, 89, 13)
        });
        ResultGlyph.Data = Geometry.Parse(glyph);
        ResultApp.Text = app.Name;
        ResultDetail.Text = result == UninstallResult.Failed && code?.Source == UninstallCodeSource.Windows
            ? L("Windows 未能启动卸载程序。请在系统设置中核对应用，或刷新列表后重试。",
                "Windows could not start the uninstaller. Check installed apps in Settings or refresh the list and retry.")
            : detail;
        ExitCode.Visibility = code.HasValue ? Visibility.Visible : Visibility.Collapsed;
        ExitCode.Text = code is not { } value ? "" : value.Source switch
        {
            UninstallCodeSource.Worker => L($"辅助进程退出码 {value.Value}", $"Worker exit code {value.Value}"),
            UninstallCodeSource.Windows => L($"Windows 错误码 {value.Value}", $"Windows error {value.Value}"),
            _ => L($"卸载程序退出码 {value.Value}", $"Uninstaller exit code {value.Value}")
        };
        Settings.Visibility = result is UninstallResult.Blocked or UninstallResult.Failed or UninstallResult.Unverified or
            UninstallResult.StillInstalled or UninstallResult.MissingAfterError ? Visibility.Visible : Visibility.Collapsed;
        ShowCleanup(result, paths, skipped, done, pending);
        ShowPage(Page.Result, heading, "", "");
    }

    private void SettingsClick(object sender, RoutedEventArgs e)
    {
        if (closed || page != Page.Result || Settings.Visibility != Visibility.Visible) return;
        // Only navigate to the system app list. Never retry or launch the vendor again.
        try { Process.Start(new ProcessStartInfo("ms-settings:appsfeatures") { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or System.IO.IOException)
        {
            Settings.Visibility = Visibility.Collapsed;
            ResultDetail.Text += "\n" + L("请按 Win + I，打开「应用」中的「已安装的应用」核对。",
                "Press Win + I, then check Apps → Installed apps.");
        }
    }

    private void ShowCleanup(UninstallResult result, string[] paths, int skipped, int? done, string[]? pending)
    {
        PendingRows.Children.Clear();
        PendingHeading.Visibility = Visibility.Collapsed;
        CleanupTitle.Text = L("未执行清理", "Cleanup skipped");
        CleanupDetail.Visibility = result == UninstallResult.Removed ? Visibility.Visible : Visibility.Collapsed;
        if (result != UninstallResult.Removed)
        {
            AutomationProperties.SetHelpText(CleanupTitle, L("仅在确认卸载成功后，左助才会清理勾选的项目。",
                "Lefty cleans the selected items only after verifying removal."));
            return;
        }
        AutomationProperties.SetHelpText(CleanupTitle, "");
        if (paths.Length == 0)
        {
            CleanupDetail.Text = scanFailed ? L("卸载前无法检查残留。", "The scan for leftovers failed before removal.") :
                skipped > 0 ? L("未勾选任何清理项目。", "No items were selected for cleanup.") :
                L("卸载前未发现符合清理条件的项目。", "The scan found no eligible items before removal.");
            return;
        }
        bool exact = done.HasValue && done >= 0 && done <= paths.Length && pending?.Length == paths.Length - done;
        bool complete = exact && done == paths.Length;
        CleanupTitle.Text = complete ? L("清理完成", "Cleanup complete") :
            done == null ? L("清理中断", "Cleanup interrupted") :
            !exact ? L("清理结果待核对", "Cleanup needs verification") :
            done == 0 ? L("清理未完成", "Cleanup incomplete") : L("部分项目未清理", "Partial cleanup");
        CleanupDetail.Text = exact
            ? L($"勾选 {paths.Length} 项，已清理或确认不存在 {done} 项。", $"{done} of {paths.Length} selected items were removed or already gone.")
            : L("无法确认全部清理结果。", "Some cleanup results could not be verified.");
        if (skipped > 0)
            CleanupDetail.Text += L($" 另有 {skipped} 项未勾选。", $" {skipped} unchecked.");
        if (complete) return;
        PendingHeading.Visibility = Visibility.Visible;
        PendingHeading.Text = exact ? L("未清理的路径", "Unresolved paths") : L("请核对以下已选路径", "Check these selected paths");
        foreach (string path in exact ? pending! : paths)
            PendingRows.Children.Add(new TextBlock { Text = path, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 2) });
    }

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
