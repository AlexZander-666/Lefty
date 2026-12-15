using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal sealed class FeatureDownloads : Window
{
    private readonly ShortcutEditor settings;
    private readonly Appearance style;
    private readonly StackPanel rows = new();
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 5, 4, 5) };
    private readonly Button done = new() { MinWidth = 96, HorizontalAlignment = HorizontalAlignment.Right };
    private CancellationTokenSource? transfer;
    private string L(string zh, string en) => style.English ? en : zh;

    internal FeatureDownloads(ShortcutEditor settings, Appearance style)
    {
        this.settings = settings;
        this.style = style;
        if (settings.IsVisible) Owner = settings;
        Palette.Apply(this, style);
        Resources[typeof(Button)] = settings.Resources[typeof(Button)];
        Title = L("功能下载", "Downloads");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Width = 490;
        SizeToContent = SizeToContent.Height;
        MaxHeight = 480;
        MinWidth = 340;
        MinHeight = 250;
        SetResourceReference(BackgroundProperty, "Paper");
        SetResourceReference(ForegroundProperty, "Ink");
        var panel = new DockPanel { Margin = new Thickness(20) };
        var guide = new TextBlock
        {
            Text = L("从 NuGet 下载并校验。文件操作立即生效。",
                "NuGet downloads are verified. File changes take effect immediately."),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 4, 7)
        };
        guide.SetResourceReference(ForegroundProperty, "Secondary");
        DockPanel.SetDock(guide, Dock.Top);
        panel.Children.Add(guide);
        done.SetResourceReference(BackgroundProperty, "Accent");
        done.SetResourceReference(ForegroundProperty, "OnAccent");
        done.Click += (_, _) => Close();
        DockPanel.SetDock(done, Dock.Bottom);
        panel.Children.Add(done);
        DockPanel.SetDock(status, Dock.Bottom);
        panel.Children.Add(status);
        panel.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = panel;
        Closing += (_, e) =>
        {
            if (transfer == null) return;
            e.Cancel = true;
            transfer.Cancel();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        Refresh();
    }

    private void Add(string name, string title, Action action)
    {
        var row = new DockPanel { Margin = new Thickness(3, 4, 3, 4) };
        var button = new Button { Content = title, MinWidth = 96, Margin = new Thickness(8, 0, 0, 0) };
        button.SetResourceReference(BackgroundProperty, "Layer");
        button.Click += (_, _) => action();
        DockPanel.SetDock(button, Dock.Right);
        row.Children.Add(button);
        row.Children.Add(new TextBlock { Text = name, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        rows.Children.Add(row);
    }

    private void Refresh()
    {
        done.Content = L("返回", "Back");
        rows.Children.Clear();
        var missing = new HashSet<Feature>();
        foreach (var feature in Features.All.Where(FeaturePackages.Supported))
        {
            bool installed = FeaturePackages.Installed(feature);
            if (!installed) missing.Add(feature);
            string name = feature == Feature.Qr ? L("二维码识别 · ZXing", "QR reader · ZXing")
                : L("录屏组件 · NAudio", "Recording component · NAudio");
            Add(name, installed ? L("卸载", "Uninstall") : L("下载", "Download"), () => Change(feature, installed, name));
        }
        Add(L("离线语音包", "Offline voice packs"), L("管理", "Manage"), () =>
            new VoiceSettings(style) { Owner = this }.ShowDialog());
        foreach (var feature in Features.All.Where(f => !settings.Value.Enabled(f)))
        {
            if (missing.Contains(feature)) continue;
            Add(Features.Name(feature, style.English), L("恢复", "Restore"), () =>
            {
                SelectFeature(feature);
                Refresh();
            });
        }
    }

    private void SelectFeature(Feature feature)
    {
        settings.RestoreFeature(feature);
        status.Text = L("已选中，请返回并点「应用」。", "Selected. Return to Favorites and click Apply.");
    }

    private async void Change(Feature feature, bool remove, string name)
    {
        if (transfer != null) return;
        if (remove && !Confirmation.Ask(this, style, L($"卸载「{name}」？可以随时重新下载。", $"Uninstall {name}? You can download it again."), L("卸载", "Uninstall"))) return;
        using var cancellation = new CancellationTokenSource();
        transfer = cancellation;
        rows.IsEnabled = false;
        done.Content = L("取消", "Cancel");
        status.Text = remove ? L("正在卸载…", "Uninstalling…") : L("正在下载并校验…", "Downloading and verifying…");
        try
        {
            if (remove)
                status.Text = FeaturePackages.Remove(feature) ? L("已卸载。", "Uninstalled.") :
                    L("文件正在使用或不可写，请重启后重试。", "File in use or read-only. Restart and retry.");
            else if (await FeaturePackages.InstallAsync(feature, cancellation.Token))
            {
                if (!settings.Value.Enabled(feature)) SelectFeature(feature);
                else status.Text = L("已安装。", "Installed.");
            }
            else status.Text = L("安装失败，请检查网络、目录权限和组件版本。", "Check the network, folder permissions and package version.");
        }
        catch (OperationCanceledException) { status.Text = L("已取消下载。", "Download cancelled."); }
        finally
        {
            transfer = null;
            rows.IsEnabled = true;
            Refresh();
        }
    }
}
