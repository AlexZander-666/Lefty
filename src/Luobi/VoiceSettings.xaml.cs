using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Luobi;

internal partial class VoiceSettings : Window
{
    private sealed record Row(VoiceFile File, RadioButton? Choice, TextBlock Status, Button Download, Button Remove);
    private sealed record InputChoice(string? Id, string Name)
    {
        public override string ToString() => Name;
    }
    private readonly List<Row> rows = new();
    private readonly Appearance style;
    private readonly VoiceOptions initial;
    private CancellationTokenSource? transfer;
    private bool closeAfterTransfer, discardPartial;

    internal VoiceSettings(Appearance style) : this(style, VoiceStore.Load()) { }

    internal VoiceSettings(Appearance style, VoiceOptions initial, VoiceInput[]? inputs = null, string? defaultName = null)
    {
        this.style = style;
        this.initial = initial;
        InitializeComponent();
        Palette.Apply(this, style);
        Title = Features.Name(Feature.VoiceSettings, style.English) + L(" · 离线语音输入", " · Offline dictation");
        FeatureIcons.SetHeading(Heading, Feature.VoiceSettings, Title);
        var privacy = L("录音只在本机内存中处理。", "Audio stays in memory on this device.");
        Heading.ToolTip = Title + Environment.NewLine + privacy;
        AutomationProperties.SetHelpText(this, privacy);
        InputLabel.Text = L("麦克风", "Microphone");
        AutomationProperties.SetName(InputDevice, InputLabel.Text);
        if (inputs != null || Program.Testing)
            SetInputs(initial.InputId, inputs ?? [], defaultName);
        else
        {
            RefreshInputs(initial.InputId);
            InputDevice.DropDownOpened += (_, _) => RefreshInputs(SelectedInput);
        }
        DurationLabel.Text = L("最长录音", "Time limit");
        foreach (int seconds in VoiceOptions.Limits)
        {
            var button = new RadioButton
            {
                Content = L($"{seconds} 秒", $"{seconds} s"), Tag = seconds,
                GroupName = "TimeLimit", IsChecked = initial.Seconds == seconds
            };
            AutomationProperties.SetName(button, DurationLabel.Text + " " + button.Content);
            Limits.Children.Add(button);
        }
        DualLabel.Text = L("双模型", "Dual models");
        SymbolButtons.Show(Apply, "✓", L("应用", "Apply"));
        AutomationProperties.SetName(Meter, L("语音组件传输进度", "Voice component transfer progress"));
        Pause.Content = L("暂停", "Pause");
        SymbolButtons.Show(Pause, "Ⅱ");
        Pause.ToolTip = Pause.Content + " · " + L("保留进度，稍后继续。", "Keep the partial download to resume later.");
        Discard.Content = L("取消下载", "Cancel download");
        SymbolButtons.Show(Discard, "🗑");
        AddRow(VoiceStore.Engine, true);
        foreach (var model in VoiceStore.Models) AddRow(model, false);
        if (initial.Dual) Dual.IsChecked = true;
        else (rows.FirstOrDefault(r => r.File.Id == initial.Model)?.Choice ?? rows[1].Choice!).IsChecked = true;
        foreach (var row in rows)
            if (row.Choice != null) row.Choice.Checked += (_, _) => Refresh();
        Dual.Checked += (_, _) => Refresh();
        Refresh();
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(Owner ?? this);
            MaxWidth = area.Width;
            MaxHeight = area.Height;
        };
    }

    private string L(string zh, string en) => style.English ? en : zh;

    private string? SelectedInput => InputDevice.SelectedItem is InputChoice choice ? choice.Id : initial.InputId;

    private void RefreshInputs(string? selected)
    {
        // A disabled or unplugged microphone must not block pack management.
        VoiceInput[] inputs;
        string? name;
        try { inputs = VoiceInputs.List(); }
        catch (Exception) { inputs = []; }
        try { name = VoiceInputs.Resolve(null).Name; }
        catch (Exception) { name = null; }
        SetInputs(selected, inputs, name);
    }

    private void SetInputs(string? selected, VoiceInput[] inputs, string? defaultName)
    {
        string follow = L("跟随系统默认", "Follow system default");
        var choices = new List<InputChoice>
        {
            new(null, string.IsNullOrWhiteSpace(defaultName) ? follow : $"{follow} · {defaultName}")
        };
        foreach (var input in inputs)
        {
            // Ambiguous endpoint IDs cannot be safely opened by VoiceInputs.Select.
            if (string.IsNullOrEmpty(input.Id) || inputs.Count(item => item.Id == input.Id) != 1) continue;
            string name = string.IsNullOrWhiteSpace(input.Name) ? InputLabel.Text : input.Name;
            if (name == InputLabel.Text || inputs.Count(item => item.Name == input.Name) > 1)
                name += $" · {input.DeviceId + 1}";
            choices.Add(new InputChoice(input.Id, name));
        }
        int index = string.IsNullOrEmpty(selected) ? 0 : choices.FindIndex(item => item.Id == selected);
        if (index < 0)
        {
            index = choices.Count;
            choices.Add(new InputChoice(selected, L("已选麦克风未连接", "Selected microphone disconnected")));
        }
        InputDevice.ItemsSource = choices;
        InputDevice.SelectedIndex = index;
    }

    private string Label(VoiceFile file) => file.Id switch
    {
        "qwen" => "Qwen3-ASR 0.6B Q4",
        "nano8" => "Transcribe 2 Nano Q8",
        _ => L("CrispASR · 共享引擎", "CrispASR · Shared engine")
    };

    private void AddRow(VoiceFile file, bool engine)
    {
        var panel = new DockPanel { Margin = new Thickness(0, 4, 0, 4), ToolTip = file.Name };
        Button Action(string name, string glyph)
        {
            var button = new Button
            {
                Content = name, Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(6, 5, 6, 5)
            };
            SymbolButtons.Show(button, glyph, name + " " + Label(file));
            DockPanel.SetDock(button, Dock.Right);
            panel.Children.Add(button);
            return button;
        }
        var remove = Action(L("删除", "Remove"), "🗑");
        var download = Action(L("下载", "Download"), "↓");
        remove.Click += (_, _) => RemoveFile(file);
        download.Click += (_, _) =>
        {
            if (transfer != null || closeAfterTransfer) return;
            var dialog = SourceDialog(file);
            Options.IsEnabled = Apply.IsEnabled = false;
            dialog.Closed += async (_, _) =>
            {
                Options.IsEnabled = Apply.IsEnabled = true;
                if (!IsVisible || closeAfterTransfer) return;
                if (dialog.Tag is VoiceDownloadRoute route)
                    await Install(DownloadFiles(file), null, route:route);
                else if (dialog.Tag is VoiceFile) ImportFile(file,engine);
            };
            dialog.Show();
        };
        var status = new TextBlock { Style = (Style)Resources["Caption"], TextWrapping = TextWrapping.NoWrap };
        var info = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        info.Children.Add(new TextBlock
        {
            Text = Label(file), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Medium,
            VerticalAlignment = VerticalAlignment.Center
        });
        // Keep the installation state together on a narrow display.
        info.Children.Add(new Viewbox { Child = status, StretchDirection = StretchDirection.DownOnly,
            VerticalAlignment = VerticalAlignment.Center });
        RadioButton? choice = null;
        if (engine) panel.Children.Add(info);
        else
        {
            choice = new RadioButton { Content = info, GroupName = "Model", Margin = new Thickness(0, 0, 2, 0) };
            AutomationProperties.SetName(choice, Label(file));
            panel.Children.Add(choice);
        }
        Rows.Children.Add(panel);
        rows.Add(new Row(file, choice, status, download, remove));
    }

    internal VoiceOptions Value => new(initial.Directory,
        rows.FirstOrDefault(r => r.Choice?.IsChecked == true)?.File.Id ?? initial.Model,
        "auto", Dual.IsChecked == true,
        SelectedInput)
    {
        Seconds = (int?)Limits.Children.OfType<RadioButton>().FirstOrDefault(b => b.IsChecked == true)?.Tag ?? 60
    };

    internal VoiceFile[] Missing() => VoiceStore.Missing(Value);

    internal VoiceFile[] DownloadFiles(VoiceFile file) =>
        file != VoiceStore.Engine && !VoiceStore.Installed(initial.Directory,VoiceStore.Engine)
            ? [VoiceStore.Engine,file] : [file];

    internal Window SourceDialog(VoiceFile file)
    {
        var dialog = new Window
        {
            Width = 332, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize, AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent,
            ShowInTaskbar = false, Topmost = Topmost, FontFamily = FontFamily, FontSize = FontSize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Title = L("选择下载来源","Download source")
        };
        if (IsVisible) dialog.Owner = this;
        Palette.Apply(dialog,style);
        var body = new StackPanel();
        dialog.Content = new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new Thickness(16), Margin = new Thickness(5),
            BorderThickness = new Thickness(1), BorderBrush = (System.Windows.Media.Brush)Resources["Edge"],
            Background = (System.Windows.Media.Brush)Resources["Paper"], Child = body
        };
        var close = new Button { Content = "×", IsCancel = true, FontSize = 16,
            Style = (Style)Resources[typeof(Button)], Padding = new Thickness(8,1,8,2) };
        SymbolButtons.Show(close, "×", L("取消","Cancel"));
        close.Click += (_, _) => dialog.Close();
        DockPanel.SetDock(close,Dock.Right);
        body.Children.Add(new DockPanel { Children = { close, FeatureIcons.Heading(Feature.SaveImage, dialog.Title) } });
        var files = DownloadFiles(file);
        body.Children.Add(new TextBlock { Text = Label(file) +
            (files.Length > 1 ? L(" + 共享引擎"," + shared engine") : ""),
            TextWrapping = TextWrapping.Wrap, Style = (Style)Resources["Caption"], Margin = new Thickness(0,6,0,6) });
        void Add(string caption, object selection, string hint)
        {
            var button = new Button { Content = caption, Style = (Style)Resources[typeof(Button)],
                Margin = new Thickness(0,6,0,0), ToolTip = hint };
            if (selection is VoiceFile)
            {
                button.Background = System.Windows.Media.Brushes.Transparent;
                SymbolButtons.Show(button, "▱");
                button.ToolTip = caption + "  " + hint;
            }
            else AutomationProperties.SetName(button, caption);
            AutomationProperties.SetHelpText(button,hint);
            button.Click += (_,_) => { dialog.Tag = selection; dialog.Close(); };
            body.Children.Add(button);
        }
        Add(L("国内链接","China mirror"),VoiceDownloadRoute.Domestic,
            file == VoiceStore.Engine ? "GH-Proxy" : files.Length > 1 ? "HF Mirror + GH-Proxy" : "HF Mirror");
        Add(L("国外链接","Original source"),VoiceDownloadRoute.International,
            file == VoiceStore.Engine ? "GitHub" : files.Length > 1 ? "Hugging Face + GitHub" : "Hugging Face");
        Add(L("导入本地文件…","Import local file…"),file,file.Name);
        return dialog;
    }

    private void Refresh(string? message = null)
    {
        bool idle = transfer == null;
        Options.IsEnabled = Apply.IsEnabled = idle;
        Cancel.Content = idle ? Resources["Text.Cancel"] : L("关闭", "Close");
        SymbolButtons.Show(Cancel, "×");
        AutomationProperties.SetAcceleratorKey(Cancel, "Esc");
        Pause.Visibility = Discard.Visibility = Meter.Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
        Message.Visibility = idle && string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        if (!idle) return;
        RefreshRows();
        Apply.SetResourceReference(BackgroundProperty, "Accent");
        Apply.SetResourceReference(ForegroundProperty, "OnAccent");
        Message.Text = message ?? "";
    }

    private void RefreshRows()
    {
        foreach (var r in rows)
        {
            bool installed = VoiceStore.Installed(initial.Directory, r.File);
            bool damaged = VoiceStore.Damaged(initial.Directory, r.File);
            long partial = VoiceStore.Partial(initial.Directory, r.File);
            string progress = $"{(double)partial / r.File.Size:P0}";
            r.Status.Text = "  ·  " + (installed ? L("已安装", "Installed") :
                partial > 0 ? L($"已下载 {progress}", $"{progress} downloaded") :
                damaged ? L("校验失败", "Verification failed") :
                L("未安装", "Not installed"));
            r.Remove.IsEnabled = installed || damaged || partial > 0;
            r.Download.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;
            r.Download.IsEnabled = !installed;
            r.Download.Content = partial > 0 ? L("继续下载","Resume") :
                damaged ? L("重新下载","Redownload") : L("下载","Download");
            SymbolButtons.Show(r.Download, partial > 0 ? "▶" : damaged ? "↻" : "↓",
                r.Download.Content + " " + Label(r.File));
        }
    }

    private void RemoveFile(VoiceFile file)
    {
        string name = Label(file);
        if (!Confirmation.Ask(this, style, L($"删除「{name}」及其未完成的下载？", $"Remove {name} and its partial download?"),
            L("删除", "Remove"))) return;
        try { VoiceStore.Delete(initial.Directory, file); Refresh(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Refresh(L("删除失败，请检查权限或文件占用。", "Cannot remove. Check permissions or files in use."));
        }
    }

    private async void ImportFile(VoiceFile file, bool engine)
    {
        var dialog = new OpenFileDialog
        {
            AddToRecent = false,
            Title = L("导入 ", "Import ") + file.Name, FileName = file.Name,
            Filter = engine ? "CrispASR|*.zip" : "GGUF|*.gguf"
        };
        if (dialog.ShowDialog(this) == true) await Install(new[] { file }, dialog.FileName);
    }

    internal async Task Install(VoiceFile[] files, string? import,
        Func<VoiceFile, IProgress<double>, CancellationToken, Task>? install = null,
        VoiceDownloadRoute route = VoiceDownloadRoute.Automatic)
    {
        if (transfer != null || closeAfterTransfer) return;
        using var cancel = new CancellationTokenSource();
        transfer = cancel;
        discardPartial = false;
        Refresh();
        if (import != null) Pause.Visibility = Visibility.Collapsed;
        Discard.Content = import == null ? L("取消下载", "Cancel download") : L("取消导入", "Cancel import");
        SymbolButtons.Show(Discard, import == null ? "🗑" : "■");
        if (import == null)
            Discard.ToolTip = Discard.Content + " · " + L("删除当前文件的下载进度。", "Discard the current partial download.");
        Pause.IsEnabled = Discard.IsEnabled = true;
        string? result = null;
        VoiceFile? active = null;
        try
        {
            foreach (var file in files)
            {
                cancel.Token.ThrowIfCancellationRequested();
                active = file;
                string host = "";
                void Report(double value)
                {
                    if (transfer != cancel || active != file || cancel.IsCancellationRequested) return;
                    Meter.Value = value;
                    string state = value >= 1 ? L("校验中…", "Verifying…") :
                        value > 0 ? $"{Math.Floor(value * 100)}%" :
                        import == null ? L("正在连接…", "Connecting…") : L("正在导入…", "Importing…");
                    Message.Text = Label(file) + host + "  ·  " + state;
                }
                Report(0);
                var progress = new Progress<double>(Report);
                if (install != null) await install(file, progress, cancel.Token);
                else
                {
                    var source = new Progress<string>(name => { host = "  ·  " + name; Report(0); });
                    await VoiceStore.InstallAsync(initial.Directory, file, import, progress, cancel.Token, source: source, route:route);
                }
                active = null;
                // The shared engine may be ready long before the model finishes.
                if (file != files[^1]) RefreshRows();
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            result = import != null || discardPartial ? L("已取消。", "Cancelled.") : L("已暂停。", "Paused.");
            if (discardPartial && active != null && import == null)
            {
                try { VoiceStore.DiscardPartial(initial.Directory, active); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    result = L("无法清除未完成的下载。", "Could not remove the partial download.");
                }
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or
                                  InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            result = (active == null ? "" : Label(active) + "  ·  ") + (e switch
            {
                InvalidDataException => L("文件大小或 SHA-256 校验失败。请重试或导入对应版本。", "Size or SHA-256 check failed. Retry or import the matching version."),
                HttpRequestException or OperationCanceledException or HttpIOException =>
                    L("下载中断。请检查网络后重试，或导入本地文件。", "Download interrupted. Check your connection and retry, or import a local file."),
                _ => L("无法读写文件，请检查磁盘空间和目录权限。", "Cannot access the file. Check disk space and folder permissions.")
            });
        }
        finally
        {
            transfer = null;
            if (closeAfterTransfer) _ = Dispatcher.BeginInvoke(new Action(Close));
            else Refresh(result);
        }
    }

    private void StopTransfer(bool discard)
    {
        // Preserve the first decision, especially a pause that keeps partial files.
        if (transfer == null || transfer.IsCancellationRequested) return;
        discardPartial = discard;
        Pause.IsEnabled = Discard.IsEnabled = false;
        Message.Text = discard || Pause.Visibility != Visibility.Visible
            ? L("正在取消…", "Cancelling…") : L("正在暂停…", "Pausing…");
        transfer.Cancel();
    }

    private void PauseClick(object sender, RoutedEventArgs e) => StopTransfer(false);
    private void DiscardClick(object sender, RoutedEventArgs e) => StopTransfer(true);

    protected override void OnClosing(CancelEventArgs e)
    {
        if (transfer != null)
        {
            closeAfterTransfer = true;
            e.Cancel = true;
            Cancel.IsEnabled = false;
            StopTransfer(false);
        }
        base.OnClosing(e);
    }

    private void ApplyClick(object sender, RoutedEventArgs e)
    {
        try { VoiceStore.Save(Value); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Message.Visibility = Visibility.Visible;
            Message.Text = L("无法保存语音设置，请检查目录权限。", "Cannot save settings. Check folder permissions.");
            return;
        }
        Close();
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void CloseClick(object sender, RoutedEventArgs e) => Close();
}
