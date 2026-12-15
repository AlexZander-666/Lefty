using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace Luobi;

internal partial class UpdateWindow : Window
{
    private readonly bool english;
    private readonly bool lite = File.Exists(Path.Combine(AppContext.BaseDirectory, "Start-ZBW.cmd"));
    private CancellationTokenSource? operation;
    private ReleaseAsset? asset;
    private string? savedFolder;
    private bool closing;

    internal UpdateWindow(Appearance style)
    {
        english = style.English;
        InitializeComponent();
        Palette.Apply(this, style);
        Title = Heading.Text = L("软件更新", "Software update");
        Installed.Text = L("纸波纹", "Zephyr") + " " + ReleaseClient.CurrentVersion +
            (lite ? " Lite" : "") + "  ·  Windows x64";
        Browser.Content = L("GitHub 发布页", "GitHub Releases");
        Loaded += async (_, _) =>
        {
            Dismiss.Focus();
            await CheckAsync(ReleaseClient.CheckAsync);
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        SourceInitialized += (_, _) => MaxWidth = ShapeLayout.WorkArea(this).Width;
    }

    private string L(string zh, string en) => english ? en : zh;

    internal Task CheckAsync(Func<bool, CancellationToken, Task<ReleaseAsset?>> check) =>
        RunAsync(false, async token =>
        {
            asset = null;
            Message.Text = L("正在检查 GitHub 上的最新正式版…", "Checking GitHub for the latest stable release…");
            asset = await check(lite, token);
            Message.Text = asset == null
                ? L("暂无新版。", "No newer release is available.")
                : L($"发现新版本 {asset.Version}。下载后将校验 SHA-256。", $"Version {asset.Version} is available. SHA-256 will be verified.") +
                  $"\n{asset.Name}  ·  {asset.Size / 1048576.0:0.##} MiB";
        });

    private async void PrimaryClick(object sender, RoutedEventArgs e)
    {
        if (operation != null) return;
        if (savedFolder != null) { Open(savedFolder); return; }
        if (asset == null) { await CheckAsync(ReleaseClient.CheckAsync); return; }
        var picker = new OpenFolderDialog { Title = L("选择更新包保存目录", "Choose where to save the update") };
        if (picker.ShowDialog(this) == true) await DownloadAsync(picker.FolderName, ReleaseClient.DownloadAsync);
    }

    internal Task DownloadAsync(string folder, Func<ReleaseAsset, string, IProgress<double>, CancellationToken, Task> download) =>
        RunAsync(true, async token =>
        {
            if (asset == null) return;
            string path = Path.Combine(folder, asset.Name);
            Message.Text = asset.Name;
            var progress = new Progress<double>(value =>
            {
                if (operation?.Token != token) return;
                Meter.Value = value;
                Primary.Content = value.ToString("P0");
            });
            await download(asset, path, progress, token);
            savedFolder = folder;
            Message.Text = L("校验通过。请先保存草稿，再退出并解压新版。", "Verified. Save your drafts before quitting and extracting the update.") +
                "\n" + asset.Name;
        });

    private async Task RunAsync(bool downloading, Func<CancellationToken, Task> perform)
    {
        if (operation != null || closing) return;
        using var active = new CancellationTokenSource();
        operation = active;
        Primary.IsEnabled = false;
        Browser.IsEnabled = false;
        Primary.Content = downloading ? L("下载中…", "Downloading…") : L("检查中…", "Checking…");
        Dismiss.Content = L("取消", "Cancel");
        Meter.Value = 0;
        Meter.IsIndeterminate = !downloading;
        Meter.Visibility = Visibility.Visible;
        try { await perform(active.Token); }
        catch (OperationCanceledException) when (active.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpRequestException or
                                   TimeoutException or InvalidDataException)
        {
            Message.Text = ex switch
            {
                FileNotFoundException => L("未找到 GitHub CLI。请在浏览器中登录有仓库权限的账号，打开发布页下载。",
                    "GitHub CLI was not found. Open GitHub Releases in a browser signed in with repository access."),
                InvalidDataException => L("找不到匹配的更新包或校验失败。请核对发布页。", "No matching package or verification failed. Check GitHub Releases."),
                HttpRequestException or TimeoutException => L("访问 GitHub 失败。请检查网络、GitHub CLI 登录及仓库权限，或打开发布页。",
                    "Could not reach the release. Check your network, GitHub CLI login and repository access, or open GitHub Releases."),
                _ => L("无法保存。请检查同名文件、可用空间和目录权限。", "Cannot save. Check for an existing ZIP, available space and folder permissions.")
            };
            if (ex is InvalidDataException or HttpRequestException or TimeoutException) asset = null;
        }
        finally
        {
            operation = null;
            Meter.Visibility = Visibility.Collapsed;
            Meter.IsIndeterminate = false;
            Browser.IsEnabled = Primary.IsEnabled = true;
            Dismiss.Content = L("关闭", "Close");
            Primary.Content = savedFolder != null ? L("打开文件夹", "Open folder")
                : asset != null ? L("下载 ZIP", "Download ZIP") : L("重新检查", "Check again");
            if (closing) _ = Dispatcher.BeginInvoke(new Action(Close));
        }
    }

    private void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            Message.Text = L("无法打开，请手动访问 ", "Could not open ") + target;
        }
    }

    private void BrowserClick(object sender, RoutedEventArgs e) => Open(ReleaseClient.Page);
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
            operation.Cancel();
        }
        base.OnClosing(e);
    }
}
