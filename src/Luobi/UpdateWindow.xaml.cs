using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;

namespace Luobi;

internal partial class UpdateWindow : Window
{
    private readonly bool english;
    private readonly bool lite = !Features.TranslationAvailable;
    private CancellationTokenSource? operation;
    private ReleaseAsset? asset;
    private string? savedFolder;
    private bool closing;

    internal UpdateWindow(Appearance style)
    {
        english = style.English;
        InitializeComponent();
        Palette.Apply(this, style);
        Title = Features.Name(Feature.Updates, style.English);
        FeatureIcons.SetHeading(Heading, Feature.Updates, Title);
        Installed.Text = L("左助", "Lefty") + " " + ReleaseClient.CurrentVersion +
            (lite ? " Lite" : "") + "  ·  Windows x64";
        AppFolder.Content = L("程序目录", "App folder");
        SymbolButtons.Show(AppFolder, "⌂", L("打开当前 Lefty.exe 所在目录", "Open the folder containing the current Lefty.exe"));
        Domestic.Content = L("国内链接", "CN mirror");
        International.Content = L("国外链接", "GitHub");
        Domestic.ToolTip = L("从 GH-Proxy 镜像下载 ZIP", "Download ZIP via GH-Proxy");
        International.ToolTip = L("从 GitHub 官方发布页下载 ZIP", "Download ZIP from GitHub Releases");
        AutomationProperties.SetHelpText(Domestic, (string)Domestic.ToolTip);
        AutomationProperties.SetHelpText(International, (string)International.ToolTip);
        AutomationProperties.SetAcceleratorKey(Dismiss, "Esc");
        AutomationProperties.SetName(Meter, L("更新进度", "Update progress"));
        Guide.Text = L("安装前先保存草稿、退出左助并备份旧目录。\n将新版解压到原路径，有助于保留托盘设置。",
            "Save drafts, quit Lefty and make a backup.\nExtract to the original path to keep tray settings.");
        Loaded += async (_, _) =>
        {
            Dismiss.Focus();
            await CheckAsync(ReleaseClient.CheckAsync);
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; if (!closing) Close(); } };
        SourceInitialized += (_, _) => MaxWidth = ShapeLayout.WorkArea(this).Width;
    }

    private string L(string zh, string en) => english ? en : zh;

    internal Task CheckAsync(Func<bool, CancellationToken, Task<ReleaseAsset?>> check) =>
        RunAsync(false, async token =>
        {
            asset = null;
            savedFolder = null;
            Message.Text = L("正在检查可用版本…", "Checking available releases…");
            var result = await check(lite, token);
            token.ThrowIfCancellationRequested();
            asset = result;
            if (asset == null)
            {
                Message.Text = L("暂无同版或更高版本的安装包。", "No matching package at this version or later.");
                return;
            }
            string version = asset.FromCatalog
                ? L($"官网目录版本 {asset.Version}", $"Website catalog version {asset.Version}")
                : ReleaseClient.IsCurrent(asset)
                    ? L("已是最新版，可重新下载。", "Up to date. Download again below.")
                    : L($"发现新版 {asset.Version}。", $"Version {asset.Version} is available.");
            Message.Text = version + "\n" + L("校验 SHA-256 后保存到「下载」。", "Verified ZIPs are saved to Downloads.") +
                $"\n{asset.Name}  ·  {asset.Size / 1048576.0:0.##} MiB";
        });

    private async void PrimaryClick(object sender, RoutedEventArgs e)
    {
        if (operation != null || closing) return;
        if (savedFolder != null) { Open(savedFolder); return; }
        if (asset == null) await CheckAsync(ReleaseClient.CheckAsync);
    }

    private async void SourceClick(object sender, RoutedEventArgs e)
    {
        if (operation != null || closing || savedFolder != null || asset == null) return;
        if (sender == Domestic && asset.PublicTag != null)
            await DownloadAsync(null, ReleaseClient.DownloadMirrorAsync);
        else if (sender == International)
            await DownloadAsync(null, ReleaseClient.DownloadAsync);
    }

    internal Task DownloadAsync(string? folder, Func<ReleaseAsset, string, IProgress<double>, CancellationToken, Task> download) =>
        RunAsync(true, async token =>
        {
            if (asset is not { } release) return;
            // Resolving the directory and probing sibling names can both block on disk.
            string path = await Task.Run(() =>
            {
                folder ??= ReleaseClient.DownloadsFolder();
                return ReleaseClient.AvailablePath(folder, release.Name);
            }, token);
            token.ThrowIfCancellationRequested();
            string file = Path.GetFileName(path);
            Message.Text = file;
            var progress = new Progress<double>(value =>
            {
                if (operation?.Token != token || token.IsCancellationRequested) return;
                Meter.Value = value;
                Primary.Content = value.ToString("P0");
                Message.Text = file + "  ·  " + Primary.Content;
            });
            await download(release, path, progress, token);
            token.ThrowIfCancellationRequested();
            savedFolder = folder;
            Message.Text = L("SHA-256 校验通过，已保存到「下载」。", "SHA-256 verified.\nSaved to Downloads.") +
                "\n" + Path.GetFileName(path);
        });

    private async Task RunAsync(bool downloading, Func<CancellationToken, Task> perform)
    {
        if (operation != null || closing) return;
        using var active = new CancellationTokenSource();
        operation = active;
        Guide.Visibility = AppFolder.Visibility = Visibility.Collapsed;
        Domestic.Visibility = International.Visibility = Visibility.Collapsed;
        Primary.Visibility = Visibility.Visible;
        Primary.IsEnabled = Domestic.IsEnabled = International.IsEnabled = false;
        Primary.Content = downloading ? L("下载中…", "Downloading…") : L("检查中…", "Checking…");
        Dismiss.Content = L("取消", "Cancel");
        SymbolButtons.Show(Primary, downloading ? "↓" : "↻");
        SymbolButtons.Show(Dismiss, "×");
        Meter.Value = 0;
        Meter.IsIndeterminate = !downloading;
        Meter.Visibility = Visibility.Visible;
        try { await perform(active.Token); }
        catch (OperationCanceledException) when (active.IsCancellationRequested)
        {
            Message.Text = L("已取消。", "Cancelled.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or
                                   TimeoutException or InvalidDataException)
        {
            Message.Text = ex switch
            {
                FileNotFoundException => L("无法匿名访问更新，且未找到 GitHub CLI。\n请重试或核对仓库权限。",
                    "Anonymous access failed and GitHub CLI is unavailable.\nRetry or check repository access."),
                InvalidDataException => L("无法验证更新包来源、版本或 SHA-256。\n已停止下载。",
                    "Could not verify the source, version or SHA-256.\nDownload stopped."),
                HttpRequestException or TimeoutException when downloading && asset?.PublicTag != null =>
                    L("下载失败。\n请重试或选择另一条链接。", "Download failed.\nRetry or select the other source."),
                HttpRequestException or TimeoutException => L("无法获取更新。\n请检查网络和 GitHub 访问权限。",
                    "Cannot fetch the update.\nCheck your network and GitHub access."),
                _ => L("无法保存更新。\n请检查「下载」文件夹的空间和权限。",
                    "Cannot save the update.\nCheck space and permissions in Downloads.")
            };
        }
        finally
        {
            operation = null;
            Meter.Visibility = Visibility.Collapsed;
            Meter.IsIndeterminate = false;
            if (closing) _ = Dispatcher.BeginInvoke(new Action(Close));
            else
            {
                bool chooseSource = asset != null && savedFolder == null;
                Domestic.IsEnabled = chooseSource && asset?.PublicTag != null;
                International.IsEnabled = chooseSource;
                Domestic.Visibility = Domestic.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
                International.Visibility = chooseSource ? Visibility.Visible : Visibility.Collapsed;
                Primary.Visibility = chooseSource ? Visibility.Collapsed : Visibility.Visible;
                Primary.IsEnabled = !chooseSource;
                Guide.Visibility = AppFolder.Visibility = asset == null ? Visibility.Collapsed : Visibility.Visible;
                Dismiss.Content = L("关闭", "Close");
                Primary.Content = savedFolder != null ? L("打开文件夹", "Open folder") : L("重新检查", "Check again");
                SymbolButtons.Show(Dismiss, "×");
                SymbolButtons.Show(Primary, savedFolder != null ? "▱" : "↻");
            }
        }
    }

    private void AppFolderClick(object sender, RoutedEventArgs e) => Open(AppContext.BaseDirectory);

    private void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            Message.Text = L("无法打开，请手动访问 ", "Could not open ") + target;
        }
    }

    private void CloseClick(object sender, RoutedEventArgs e) => Close();
    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        closing = true;
        if (operation != null)
        {
            e.Cancel = true;
            if (!operation.IsCancellationRequested)
            {
                Dismiss.IsEnabled = false;
                Message.Text = L("正在取消…", "Cancelling…");
                operation.Cancel();
            }
        }
        base.OnClosing(e);
    }
}
