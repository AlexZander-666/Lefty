using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Microsoft.Win32;

namespace Luobi;

internal partial class VoiceSettings : Window
{
    private sealed record Row(VoiceFile File, RadioButton? Choice, TextBlock Status, Button Import, Button Remove);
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
        Heading.Text = Title = L("离线语音输入", "Offline dictation");
        Heading.ToolTip = L("录音只在本机内存中处理。", "Audio stays in memory on this device.");
        AutomationProperties.SetHelpText(this, (string)Heading.ToolTip);
        Download.ToolTip = L("从 GitHub 和 Hugging Face 下载。", "Download from GitHub and Hugging Face.");
        InputLabel.Text = L("麦克风", "Microphone");
        AutomationProperties.SetName(InputDevice, InputLabel.Text);
        if (inputs != null || Program.Testing)
            SetInputs(initial.InputId, inputs ?? [], defaultName);
        else
        {
            RefreshInputs(initial.InputId);
            InputDevice.DropDownOpened += (_, _) => RefreshInputs(SelectedInput);
        }
        LanguageLabel.Text = L("听写语言", "Language");
        Auto.Content = L("自动", "Auto");
        Chinese.Content = L("中文", "Chinese");
        English.Content = L("英文", "English");
        (initial.Language switch { "zh" => Chinese, "en" => English, _ => Auto }).IsChecked = true;
        DualLabel.Text = L("双模型 · 自动和中文用 Qwen，英文用 Nano Q8",
            "Dual · Qwen for Auto and Chinese, Nano Q8 for English");
        Browse.Content = L("更换目录", "Change folder");
        Browse.ToolTip = L("切换目录不会移动文件。", "Changing folders leaves files in place.");
        AutomationProperties.SetHelpText(Browse, (string)Browse.ToolTip);
        FolderHint.Text = L("下载、导入和删除立即生效。", "Downloads, imports and removals take effect immediately.");
        Pause.Content = L("暂停", "Pause");
        Discard.Content = L("取消下载", "Cancel download");
        AddRow(VoiceStore.Engine, true);
        foreach (var model in VoiceStore.Models) AddRow(model, false);
        if (initial.Dual) Dual.IsChecked = true;
        else (rows.FirstOrDefault(r => r.File.Id == initial.Model)?.Choice ?? rows[1].Choice!).IsChecked = true;
        foreach (var row in rows)
            if (row.Choice != null) row.Choice.Checked += (_, _) => Refresh();
        Dual.Checked += (_, _) => Refresh();
        SetFolder(initial.Directory);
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
        "qwen" => L("Qwen3-ASR 0.6B Q4 · 中文推荐", "Qwen3-ASR 0.6B Q4 · Recommended for Chinese"),
        "nano8" => L("Transcribe 2 Nano Q8 · 英文推荐", "Transcribe 2 Nano Q8 · Recommended for English"),
        _ => L("CrispASR · 共享引擎", "CrispASR · Shared engine")
    };

    private void AddRow(VoiceFile file, bool engine)
    {
        var panel = new DockPanel { Margin = new Thickness(0, 4, 0, 4), ToolTip = file.Name };
        Button Action(string name)
        {
            var button = new Button
            {
                Content = name, Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(6, 5, 6, 5)
            };
            AutomationProperties.SetName(button, name + " " + Label(file));
            DockPanel.SetDock(button, Dock.Right);
            panel.Children.Add(button);
            return button;
        }
        var remove = Action(L("删除", "Remove"));
        var import = Action(L("导入", "Import"));
        remove.Click += (_, _) => RemoveFile(file);
        import.Click += (_, _) => ImportFile(file, engine);
        var status = new TextBlock { Style = (Style)Resources["Caption"] };
        var info = new StackPanel();
        info.Children.Add(new TextBlock { Text = Label(file), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.Medium });
        info.Children.Add(status);
        RadioButton? choice = null;
        if (engine) panel.Children.Add(info);
        else
        {
            var url = new Uri(file.Url + "?download=true");
            var link = new Hyperlink(new Run(L("浏览器下载", "Download in browser")))
            {
                NavigateUri = url, ToolTip = L("下载后点「导入」校验文件。", "After downloading, use Import to verify the file.")
            };
            link.SetResourceReference(Hyperlink.ForegroundProperty, "Accent");
            AutomationProperties.SetName(link, L("浏览器下载 ", "Download in browser ") + Label(file));
            link.Click += (_, e) =>
            {
                e.Handled = true;
                try { Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    Message.Text = L("无法打开浏览器，请使用「下载所选」。", "Could not open browser. Use Download instead.");
                }
            };
            info.Children.Add(new TextBlock(link) { Style = (Style)Resources["Caption"] });
            choice = new RadioButton { Content = info, GroupName = "Model", Margin = new Thickness(0, 0, 2, 0) };
            AutomationProperties.SetName(choice, Label(file));
            panel.Children.Add(choice);
        }
        Rows.Children.Add(panel);
        rows.Add(new Row(file, choice, status, import, remove));
    }

    internal VoiceOptions Value => new(Folder.Text,
        rows.FirstOrDefault(r => r.Choice?.IsChecked == true)?.File.Id ?? initial.Model,
        Chinese.IsChecked == true ? "zh" : English.IsChecked == true ? "en" : "auto", Dual.IsChecked == true,
        SelectedInput);

    internal VoiceFile[] Missing()
    {
        var selected = Value;
        return rows.Where(r => r.Choice == null || (selected.Dual
                ? r.File.Id is "qwen" or "nano8" : r.File.Id == selected.Model))
            .Select(r => r.File).Where(f => !VoiceStore.Installed(selected.Directory, f)).ToArray();
    }

    private static string SizeLabel(long bytes) => $"{bytes / 1_000_000d:0.#} MB";

    private void Refresh(string? message = null)
    {
        bool idle = transfer == null;
        Options.IsEnabled = Apply.IsEnabled = idle;
        Cancel.Content = idle ? Resources["Text.Cancel"] : L("关闭", "Close");
        Pause.Visibility = Discard.Visibility = Meter.Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
        Download.Visibility = idle ? Visibility.Visible : Visibility.Collapsed;
        if (!idle) return;
        long total = 0;
        foreach (var r in rows)
        {
            bool installed = VoiceStore.Installed(Folder.Text, r.File);
            long partial = VoiceStore.Partial(Folder.Text, r.File);
            total += partial + (installed ? r.File.Size : 0);
            r.Status.Text = SizeLabel(r.File.Size) + "  ·  " + (installed ? L("已安装", "Installed") :
                partial > 0 ? L($"已下载 {SizeLabel(partial)}", $"{SizeLabel(partial)} downloaded") :
                L("未安装", "Not installed"));
            r.Remove.IsEnabled = installed || partial > 0;
            r.Import.IsEnabled = !installed;
        }
        FolderLabel.Text = L("语音包", "Voice packs") + "  ·  " + SizeLabel(total);
        var missing = Missing();
        long partialBytes = missing.Sum(f => VoiceStore.Partial(Folder.Text, f));
        string remaining = SizeLabel(Math.Max(0, missing.Sum(f => f.Size) - partialBytes));
        Download.IsEnabled = missing.Length > 0;
        Download.Content = partialBytes > 0 ? L("继续下载", "Resume") : L("下载所选", "Download");
        Message.Text = message ?? (missing.Length == 0 ? L("已就绪", "Ready") :
            L($"待下载 {remaining}", $"{remaining} to download"));
    }

    private void SetFolder(string path)
    {
        Folder.Text = path;
        Folder.ToolTip = path;
        Refresh();
    }

    private void BrowseClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L("选择 Lefty Voice 的存放位置", "Choose where to store Lefty Voice") };
        if (dialog.ShowDialog(this) != true) return;
        SetFolder(VoiceStore.ResolveDirectory(dialog.FolderName));
    }

    private void ResetClick(object sender, RoutedEventArgs e) => SetFolder(VoiceStore.DefaultDirectory);

    private void RemoveFile(VoiceFile file)
    {
        string name = Label(file);
        if (!Confirmation.Ask(this, style, L($"删除「{name}」及其未完成的下载？", $"Remove {name} and its partial download?"),
            L("删除", "Remove"))) return;
        try { VoiceStore.Delete(Folder.Text, file); Refresh(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Refresh(L("删除失败，请检查权限或文件占用。", "Cannot remove. Check permissions or files in use."));
        }
    }

    private async void ImportFile(VoiceFile file, bool engine)
    {
        var dialog = new OpenFileDialog
        {
            Title = L("导入 ", "Import ") + file.Name, FileName = file.Name,
            Filter = engine ? "CrispASR|*.zip" : "GGUF|*.gguf"
        };
        if (dialog.ShowDialog(this) == true) await Install(new[] { file }, dialog.FileName);
    }

    private async void DownloadClick(object sender, RoutedEventArgs e) => await Install(Missing(), null);

    private async Task Install(VoiceFile[] files, string? import)
    {
        if (transfer != null) return;
        using var cancel = new CancellationTokenSource();
        transfer = cancel;
        discardPartial = false;
        Refresh();
        if (import != null) Pause.Visibility = Visibility.Collapsed;
        Discard.Content = import == null ? L("取消下载", "Cancel download") : L("取消导入", "Cancel import");
        Pause.IsEnabled = Discard.IsEnabled = true;
        string? result = null;
        VoiceFile? active = null;
        try
        {
            foreach (var file in files)
            {
                cancel.Token.ThrowIfCancellationRequested();
                active = file;
                Meter.Value = 0;
                Message.Text = Label(file) + "…";
                var progress = new Progress<double>(value =>
                {
                    if (transfer != cancel || active != file || cancel.IsCancellationRequested) return;
                    Meter.Value = value;
                    Message.Text = Label(file) + $"  ·  {value:P0}";
                });
                await VoiceStore.InstallAsync(Folder.Text, file, import, progress, cancel.Token);
                active = null;
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            if (discardPartial && active != null && import == null)
            {
                try { VoiceStore.DiscardPartial(Folder.Text, active); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    result = L("无法清除未完成的下载。", "Could not remove the partial download.");
                }
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or
                                  InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
        {
            result = import != null ? L("导入失败，请核对文件版本和目录权限。", "Import failed. Check file version and folder permissions.") :
                L("下载或校验失败，请检查网络和磁盘空间，或导入本地文件。",
                  "Download or verification failed. Check connection and disk space, or import offline.");
        }
        finally
        {
            transfer = null;
            Refresh(result);
            if (closeAfterTransfer) Close();
        }
    }

    private void PauseClick(object sender, RoutedEventArgs e)
    {
        Pause.IsEnabled = Discard.IsEnabled = false;
        transfer?.Cancel();
    }

    private void DiscardClick(object sender, RoutedEventArgs e)
    {
        discardPartial = true;
        PauseClick(sender, e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (transfer != null)
        {
            closeAfterTransfer = true;
            e.Cancel = true;
            transfer.Cancel();
        }
        base.OnClosing(e);
    }

    private void ApplyClick(object sender, RoutedEventArgs e)
    {
        try { VoiceStore.Save(Value); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Message.Text = L("无法保存语音设置，请检查目录权限。", "Cannot save settings. Check folder permissions.");
            return;
        }
        DialogResult = true;
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void CloseClick(object sender, RoutedEventArgs e) => Close();
}
