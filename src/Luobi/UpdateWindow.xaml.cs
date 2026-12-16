using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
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
        Title = Heading.Text = Features.Name(Feature.Updates, style.English);
        Installed.Text = L("左助", "Lefty") + " " + ReleaseClient.CurrentVersion +
            (lite ? " Lite" : "") + "  ·  Windows x64";
        AppFolder.Content = L("程序目录", "App folder");
        AppFolder.ToolTip = L("打开当前 Lefty.exe 所在目录", "Open the folder containing the current Lefty.exe");
        Guide.Text = L("先保存草稿并退出左助。将旧目录改名备份，再把解压后的新版放回原路径，有助于保留托盘图标设置。",
            "Save drafts and quit Lefty. Rename the old folder as a backup. Extract the new app to the original path to help keep tray settings.");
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
            Message.Text = L("正在 GitHub 上检查 Windows 更新包…", "Checking GitHub for updates to this edition…");
            var result = await check(lite, token);
            token.ThrowIfCancellationRequested();
            asset = result;
            Message.Text = asset == null
                ? L(lite ? "Windows 精简版暂无新版。" : "Windows 完整版暂无新版。", "No newer release is available for this Windows edition.")
                : L($"发现新版 {asset.Version}。校验 SHA-256 后保存到「下载」，需手动安装。",
                    $"Lefty will verify the {asset.Version} ZIP and save it to Downloads for manual installation.") +
                  $"\n{asset.Name}  ·  {asset.Size / 1048576.0:0.##} MiB";
        });

    private async void PrimaryClick(object sender, RoutedEventArgs e)
    {
        if (operation != null || closing) return;
        if (savedFolder != null) { Open(savedFolder); return; }
        if (asset == null) { await CheckAsync(ReleaseClient.CheckAsync); return; }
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
            Message.Text = Path.GetFileName(path);
            var progress = new Progress<double>(value =>
            {
                if (operation?.Token != token || token.IsCancellationRequested) return;
                Meter.Value = value;
                Primary.Content = value.ToString("P0");
            });
            await download(release, path, progress, token);
            token.ThrowIfCancellationRequested();
            savedFolder = folder;
            Message.Text = L("SHA-256 校验通过，已保存到「下载」。", "SHA-256 verified. Saved to Downloads.") +
                "\n" + Path.GetFileName(path);
        });

    private async Task RunAsync(bool downloading, Func<CancellationToken, Task> perform)
    {
        if (operation != null || closing) return;
        using var active = new CancellationTokenSource();
        operation = active;
        Guide.Visibility = AppFolder.Visibility = Visibility.Collapsed;
        Primary.IsEnabled = false;
        Primary.Content = downloading ? L("下载中…", "Downloading…") : L("检查中…", "Checking…");
        Dismiss.Content = L("取消", "Cancel");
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
                FileNotFoundException => L("无法匿名访问更新，且未找到 GitHub CLI。请稍后重试，或核对私有仓库访问权限。",
                    "Anonymous access failed and GitHub CLI is unavailable. Retry later or check private repository access."),
                InvalidDataException => L("无法验证更新包来源、版本或 SHA-256，已停止下载。",
                    "Could not verify the package source, version or SHA-256. Download stopped."),
                HttpRequestException or TimeoutException => L("无法获取更新。请检查网络后重试。私有仓库需要已登录且有权限的 GitHub CLI。",
                    "Cannot fetch the update. Check your network. Private releases require a signed-in GitHub CLI with access."),
                _ => L("无法保存更新。请检查本机「下载」文件夹的可用空间、写入权限和同名文件。",
                    "Cannot save the update. Check space, permissions and existing files in your local Downloads folder.")
            };
            if (ex is FileNotFoundException or InvalidDataException or HttpRequestException or TimeoutException) asset = null;
        }
        finally
        {
            operation = null;
            Meter.Visibility = Visibility.Collapsed;
            Meter.IsIndeterminate = false;
            if (closing) _ = Dispatcher.BeginInvoke(new Action(Close));
            else
            {
                Primary.IsEnabled = true;
                Guide.Visibility = AppFolder.Visibility = asset == null ? Visibility.Collapsed : Visibility.Visible;
                Dismiss.Content = L("关闭", "Close");
                Primary.Content = savedFolder != null ? L("打开文件夹", "Open folder")
                    : asset != null ? L("下载 ZIP", "Download ZIP") : L("重新检查", "Check again");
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
