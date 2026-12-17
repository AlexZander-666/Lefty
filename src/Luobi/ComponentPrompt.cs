using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

// A request is tied to the tool which needs the dependency. Rendering this
// prompt, cancelling it or opening the preference editor never starts a transfer.
internal sealed class ComponentPrompt : Window
{
    internal readonly Button Download = new() { Width = 52, Height = 34 };
    internal readonly Button Cancel = new() { Width = 42, Height = 34, Margin = new Thickness(0, 0, 8, 0) };
    internal readonly TextBlock Status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    private readonly ProgressBar progress = new() { Minimum = 0, Maximum = 1, Height = 5,
        Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Func<IProgress<double>, CancellationToken, Task<bool>> install;
    private readonly bool english;
    private CancellationTokenSource? active;
    private bool closed;

    internal ComponentPrompt(Window? owner, Appearance style, string description,
        Func<IProgress<double>, CancellationToken, Task<bool>> install)
    {
        this.install = install;
        english = style.English;
        Palette.Apply(this, style);
        if (owner?.IsVisible == true) Owner = owner;
        WindowStartupLocation = Owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
        Width = 408;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = (Brush)Resources["Paper"];
        Foreground = (Brush)Resources["Ink"];
        Title = english ? "Component required" : "缺少组件";
        CaptureEditor.SetSymbolTitle(this, Feature.SaveImage, Title);
        Status.Text = description;
        Status.FontSize = 14;
        AutomationProperties.SetLiveSetting(Status, AutomationLiveSetting.Polite);
        Cancel.Content = english ? "Cancel" : "取消";
        Download.Content = english ? "Download" : "下载";
        SymbolButtons.Show(Cancel, "×");
        SymbolButtons.Show(Download, "↓");
        if (!SystemParameters.HighContrast) Download.Template = Cancel.Template = Snip.CaptureButtonTemplate;
        AutomationProperties.SetAcceleratorKey(Cancel, "Esc");
        AutomationProperties.SetName(progress, english ? "Download progress" : "下载进度");
        Download.Background = progress.Foreground = (Brush)Resources["Accent"];
        Download.Foreground = (Brush)Resources["OnAccent"];
        Cancel.Background = (Brush)Resources["Layer"];
        Cancel.Foreground = Foreground;
        Cancel.Click += (_, _) => Close();
        Download.Click += async (_, _) => await Transfer();
        Content = new StackPanel
        {
            Margin = new Thickness(20, 8, 20, 18),
            Children = { Status, progress, new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 18, 0, 0), Children = { Cancel, Download }
            }}
        };
        Loaded += (_, _) => Cancel.Focus();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        Closing += (_, e) =>
        {
            if (active == null) return;
            active.Cancel();
            Cancel.IsEnabled = false;
            e.Cancel = true;
        };
        Closed += (_, _) => { closed = true; active?.Cancel(); };
    }

    internal bool Run(CancellationToken token)
    {
        if (token.IsCancellationRequested) return false;
        using var registration = token.Register(() => Dispatcher.BeginInvoke(new Action(() => { if (!closed) Close(); })));
        return ShowDialog() == true && !token.IsCancellationRequested;
    }

    private async Task Transfer()
    {
        if (active != null || closed) return;
        using var session = active = new CancellationTokenSource();
        Download.IsEnabled = false;
        progress.Visibility = Visibility.Visible;
        progress.IsIndeterminate = true;
        Status.Text = english ? "Downloading and verifying…" : "正在下载并校验…";
        bool ok = false;
        try
        {
            var report = new Progress<double>(value =>
            {
                if (closed || active != session || !double.IsFinite(value)) return;
                progress.IsIndeterminate = false;
                progress.Value = Math.Clamp(value, 0, 1);
                Status.Text = (english ? "Downloading and verifying  " : "正在下载并校验  ") + progress.Value.ToString("P0");
            });
            ok = await Task.Run(() => install(report, session.Token), session.Token);
        }
        catch (OperationCanceledException) { }
        catch (Exception) { ok = false; }
        finally { active = null; }
        if (closed) return;
        if (session.IsCancellationRequested) { Close(); return; }
        if (ok) { DialogResult = true; return; }
        progress.Visibility = Visibility.Collapsed;
        Status.Text = english ? "Couldn’t install the component. Check your connection, disk space and folder permissions."
            : "组件安装失败，请检查网络、磁盘空间和目录权限。";
        Download.Content = english ? "Retry" : "重试";
        SymbolButtons.Show(Download, "↻");
        Download.IsEnabled = true;
    }
}
