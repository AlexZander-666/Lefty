using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace Luobi;

internal partial class LinkDownloadWindow : Window
{
    private readonly bool english;
    private CancellationTokenSource? operation;
    private bool closing, compact, switching, backgrounded;
    private LinkDownloadSettings settings = LinkDownloadSettings.Load();
    private string? pendingFolder;
    private string? pendingResult;
    internal event Action<string>? BackgroundFinished;
    private string L(string zh, string en) => english ? en : zh;
    private string DefaultFolder => L("下载", "Downloads");
    private string QualityName(int height) => height == 0 ? L("最高", "Best") : $"{height}p";
    private bool Editing => SettingsPane.Visibility == Visibility.Visible;

    private static void Label(FrameworkElement element, string label)
    {
        AutomationProperties.SetName(element, label);
        element.ToolTip = label;
        ToolTipService.SetInitialShowDelay(element, 250);
        ToolTipService.SetShowOnDisabled(element, true);
    }

    private static void SetIcon(ContentControl control, string label, string data)
    {
        Label(control, label);
        var path = new System.Windows.Shapes.Path
        {
            Width = 24, Height = 24, Data = Geometry.Parse(data), StrokeThickness = 1.85,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false
        };
        path.SetBinding(Shape.StrokeProperty, new Binding(nameof(Foreground)) { Source = control });
        control.Content = path;
    }

    internal LinkDownloadWindow(Appearance style, bool quick = false)
    {
        english = style.English;
        InitializeComponent();
        Palette.Apply(this, style);
        Title = Features.Name(Feature.LinkDownload, english);
        Label(Heading, Title);
        Label(More, L("下载设置", "Download settings"));
        Label(QuickMore, (string)More.ToolTip);
        SetIcon(FolderButton, L("选择文件夹", "Choose folder"), "M2 20V4H9L12 7H21V11M2 20L5 11H22L19 20Z");
        AutomationProperties.SetName(Link, L("下载链接", "Media link"));
        InputMethod.SetPreferredImeState(Link, InputMethodState.Off);
        void Pair(RadioButton option, Button pick, string label, string data)
        {
            SetIcon(option, label, data);
            SetIcon(pick, label, data);
        }
        Pair(Video, PickVideo, L("视频", "Video"), "M4 5H13Q15 5 15 7V17Q15 19 13 19H4Q2 19 2 17V7Q2 5 4 5Z M15 10L22 6V18L15 14");
        Pair(Audio, PickAudio, L("音频 · MP3", "Audio · MP3"), "M9 17V5L20 3V15M9 9L20 7M9 17A3.5 3 0 1 1 2 17A3.5 3 0 1 1 9 17M20 15A3.5 3 0 1 1 13 15A3.5 3 0 1 1 20 15");
        Pair(Subtitles, PickSubtitles, L("字幕", "Subtitles"), "M5 4H19Q22 4 22 7V17Q22 20 19 20H5Q2 20 2 17V7Q2 4 5 4Z M6 12H8M12 12H18M6 16H12M16 16H18");
        Pair(Together, PickAll, L("全部 · 视频、MP3 和人工字幕", "All · Video, MP3 and manual captions"), "M2 7L12 2L22 7L12 12Z M2 12L12 17L22 12M2 17L12 22L22 17");
        SetIcon(Exit, L("关闭", "Close"), "M6 6L18 18M6 18L18 6");
        SetIcon(Discard, L("取消", "Cancel"), "M6 6L18 18M6 18L18 6");
        SetIcon(Start, L("下载", "Download"), "M12 2V15M7 10L12 15L17 10M3 15V20H21V15");
        SetIcon(Browse, L("选择文件夹", "Choose folder"), "M2 20V4H9L12 7H21V11M2 20L5 11H22L19 20Z");
        SetIcon(Reset, L("恢复默认设置", "Restore defaults"), "M3 3V9H9M3 9A9 9 0 1 1 4 16");
        SetIcon(Done, L("保存设置", "Save settings"), "M3 12L9 18L21 5");
        QualityLabel.Text = L("最高画质", "Maximum video quality");
        LocationLabel.Text = L("保存位置", "Save to");
        foreach (int height in new[] { 0, 2160, 1440, 1080, 720, 480 })
            Quality.Children.Add(new RadioButton { Content = QualityName(height), Tag = height });
        Dismiss.Content = L("取消", "Cancel");
        SendBack.Content = L("后台下载", "Download in background");
        for (int i = 0; i < 6; i++)
        {
            var dot = new Ellipse
            {
                Width = 13, Height = 13, Margin = new Thickness(6, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center, RenderTransform = new TranslateTransform()
            };
            dot.SetResourceReference(Shape.FillProperty, "Ink");
            Dots.Children.Add(dot);
        }
        Dots.IsVisibleChanged += (_, _) => AnimateDots();
        Link.TextChanged += (_, _) => Refresh();
        Video.Checked += (_, _) => Refresh();
        Audio.Checked += (_, _) => Refresh();
        Subtitles.Checked += (_, _) => Refresh();
        Together.Checked += (_, _) => Refresh();
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(this);
            MaxWidth = area.Width;
            MaxHeight = area.Height;
        };
        Loaded += (_, _) => Link.Focus();
        Deactivated += (_, _) =>
        {
            if (compact && operation == null && !closing && !switching && !Editing && IsVisible) Close();
        };
        Configure(quick);
    }

    private void AnimateDots()
    {
        for (int i = 0; i < Dots.Children.Count; i++)
        {
            var transform = (TranslateTransform)Dots.Children[i].RenderTransform;
            if (!Dots.IsVisible || !SystemParameters.ClientAreaAnimation)
            {
                transform.BeginAnimation(TranslateTransform.YProperty, null);
                continue;
            }
            var wave = new DoubleAnimationUsingKeyFrames
            {
                BeginTime = TimeSpan.FromMilliseconds(i * 95),
                Duration = TimeSpan.FromMilliseconds(1120), RepeatBehavior = RepeatBehavior.Forever
            };
            wave.KeyFrames.Add(new SplineDoubleKeyFrame(-13, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(185)), new KeySpline(.22, .7, .4, 1)));
            wave.KeyFrames.Add(new SplineDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(390)), new KeySpline(.55, 0, .8, .4)));
            transform.BeginAnimation(TranslateTransform.YProperty, wave);
        }
    }

    private void Configure(bool quick)
    {
        compact = quick;
        Topmost = quick;
        ShowInTaskbar = !quick;
        ResizePanel(quick ? 590 : 556);
        Frame.Padding = quick ? new Thickness(20, 14, 20, 14) : new Thickness(20, 12, 20, 18);
        Frame.Margin = quick ? new Thickness(0) : new Thickness(12);
        LinkBox.BorderThickness = new Thickness(0);
        LinkBox.SetResourceReference(Border.BackgroundProperty, quick ? "Paper" : "Layer");
        Link.Padding = quick ? new Thickness(2, 0, 2, 0) : new Thickness(14, 18, 14, 18);
        Link.MinHeight = quick ? 30 : 0;
        Hint.Margin = new Thickness(quick ? 5 : 16, 0, 0, 0);
        Hint.Text = quick ? L("粘贴链接，按回车选择下载内容", "Paste a link and press Enter") : L("粘贴链接", "Paste a link");
        SettingsPane.Visibility = Visibility.Collapsed;
        Inputs.Visibility = More.Visibility = Visibility.Visible;
        Header.Visibility = Heading.Visibility = Options.Visibility = Actions.Visibility = quick ? Visibility.Collapsed : Visibility.Visible;
        Start.IsDefault = !quick;
        BackToLink();
    }

    private void ResizePanel(double width)
    {
        if (IsVisible && double.IsFinite(Left)) Left += (ActualWidth - Math.Min(width, MaxWidth)) / 2;
        Width = width;
    }

    internal void Reveal(bool quick)
    {
        if (closing) return;
        switching = true;
        try { if (operation == null && !Editing) Configure(quick); }
        finally { switching = false; }
        backgrounded = false;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (!IsVisible) Show();
        Activate();
        if (operation == null && !Editing) Link.Focus();
        if (pendingResult != null) { Message(pendingResult); pendingResult = null; }
        if (compact) Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!closing && IsVisible && compact) Quick.PositionAtPointer(this);
        }));
    }

    internal void BackToLink()
    {
        if (compact && Width != 590) ResizePanel(590);
        Choices.Visibility = Visibility.Collapsed;
        LinkBox.Visibility = Visibility.Visible;
        Refresh();
        if (IsVisible) { Link.Focus(); Link.SelectAll(); }
    }

    internal void ChooseType()
    {
        if (!LinkDownload.Valid(Link.Text.Trim()))
        {
            Status.Text = L("请输入有效的公开链接。", "Enter a public link.");
            Status.Visibility = Visibility.Visible;
            return;
        }
        LinkBox.Visibility = Status.Visibility = Visibility.Collapsed;
        ResizePanel(426);
        Choices.Visibility = Visibility.Visible;
        if (IsVisible) PickVideo.Focus();
    }


    private void Message(string text)
    {
        Status.Text = text;
        Status.Visibility = Visibility.Visible;
    }

    private void Refresh()
    {
        Hint.Visibility = Link.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Status.Visibility = Visibility.Collapsed;
        Start.IsEnabled = operation == null && !string.IsNullOrWhiteSpace(Link.Text);
        FolderButton.ToolTip = L("保存到 ", "Save to ") + (settings.Folder ?? DefaultFolder);
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        if (operation != null) return;
        Inputs.Visibility = Actions.Visibility = Status.Visibility = More.Visibility = Visibility.Collapsed;
        Header.Visibility = Heading.Visibility = SettingsPane.Visibility = Visibility.Visible;
        Start.IsDefault = false;
        Done.IsDefault = true;
        ResizePanel(556);
        SetDraft(settings);
        Done.Focus();
    }

    private void SetDraft(LinkDownloadSettings value)
    {
        pendingFolder = value.Folder;
        Folder.Text = pendingFolder ?? DefaultFolder;
        Folder.ToolTip = Folder.Text;
        foreach (RadioButton button in Quality.Children)
            button.IsChecked = (int)button.Tag == value.MaxHeight;
    }

    private void ChooseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = L("选择保存文件夹", "Choose a download folder"), AddToRecent = false };
        if (dialog.ShowDialog(this) != true) return;
        if (!Editing)
        {
            var next = settings with { Folder = dialog.FolderName };
            if (!next.Save()) { Message(L("无法保存设置。", "Could not save settings.")); return; }
            settings = next;
            Refresh();
            return;
        }
        pendingFolder = Folder.Text = dialog.FolderName;
        Folder.ToolTip = Folder.Text;
    }

    private void ResetSettings(object sender, RoutedEventArgs e) => SetDraft(new());

    private void FinishSettings(object sender, RoutedEventArgs e)
    {
        int height = 0;
        foreach (RadioButton button in Quality.Children)
            if (button.IsChecked == true) height = (int)button.Tag;
        var next = new LinkDownloadSettings(height, pendingFolder);
        if (next != settings && !next.Save())
        {
            Message(L("无法保存设置。", "Could not save settings."));
            return;
        }
        settings = next;
        LeaveSettings();
    }

    private void LeaveSettings()
    {
        Done.IsDefault = false;
        Configure(compact);
        if (compact) ChooseType();
    }
    private async void PickClick(object sender, RoutedEventArgs e)
    {
        if (!compact || closing || operation != null) return;
        await Download(sender == PickVideo ? LinkKind.Video : sender == PickAudio ? LinkKind.Audio :
            sender == PickSubtitles ? LinkKind.Subtitles : LinkKind.All);
    }

    private async void StartClick(object sender, RoutedEventArgs e)
    {
        if (compact || operation != null || !Start.IsEnabled || closing) return;
        await Download(Together.IsChecked == true ? LinkKind.All : Audio.IsChecked == true ? LinkKind.Audio :
            Subtitles.IsChecked == true ? LinkKind.Subtitles : LinkKind.Video);
    }


    internal void ShowTransfer(LinkKind kind)
    {
        ResizePanel(442);
        Frame.Padding = new Thickness(22, 16, 22, 22);
        Options.Visibility = Exit.Visibility = Header.Visibility = Inputs.Visibility = FolderButton.Visibility = Start.Visibility = Status.Visibility = Visibility.Collapsed;
        Transfer.Visibility = Dismiss.Visibility = SendBack.Visibility = Actions.Visibility = Visibility.Visible;
        Actions.HorizontalAlignment = HorizontalAlignment.Center;
        Actions.Margin = new Thickness(0, 10, 0, 0);
        AutomationProperties.SetName(Dots, L("正在下载", "Downloading") + " " +
            AutomationProperties.GetName(kind switch
            {
                LinkKind.Video => Video, LinkKind.Audio => Audio, LinkKind.Subtitles => Subtitles, _ => Together
            }));
        Start.IsDefault = false;
        SendBack.Focus();
    }

    internal void EndTransfer()
    {
        Transfer.Visibility = Dismiss.Visibility = SendBack.Visibility = Visibility.Collapsed;
        Exit.Visibility = FolderButton.Visibility = Start.Visibility = Visibility.Visible;
        Dismiss.IsEnabled = SendBack.IsEnabled = true;
        Actions.HorizontalAlignment = HorizontalAlignment.Stretch;
        Actions.Margin = new Thickness(0, 14, 0, 0);
        Configure(compact);
        if (compact && !backgrounded && LinkDownload.Valid(Link.Text.Trim())) ChooseType();
    }

    private void BackgroundClick(object sender, RoutedEventArgs e)
    {
        if (operation == null || closing) return;
        backgrounded = true;
        Hide();
    }

    private Task Download(LinkKind kind) => RunTransferAsync(kind, async token =>
    {
        string folder = settings.Folder ?? ReleaseClient.DownloadsFolder();
        if (!await Task.Run(() => Directory.Exists(folder), token))
            throw new InvalidOperationException(L("保存位置不可用，请重新选择。", "Choose an available folder."));
        return await LinkDownload.RunAsync(Link.Text.Trim(), kind, folder, token, english, settings.MaxHeight);
    });

    internal async Task RunTransferAsync(LinkKind kind, Func<CancellationToken, Task<int>> run)
    {
        if (operation != null || closing) return;
        if (!LinkDownload.Valid(Link.Text.Trim()))
        {
            Message(L("请输入有效的公开链接。", "Enter a public link."));
            return;
        }
        using var cancel = new CancellationTokenSource();
        operation = cancel;
        ShowTransfer(kind);
        string result;
        try
        {
            int count = await run(cancel.Token);
            result = kind == LinkKind.All && count == 2
                ? L("已保存视频和 MP3，无可用字幕。", "Saved video and MP3. No captions.")
                : L($"已保存 {count} 个文件。", count == 1 ? "Saved one file." : $"Saved {count} files.");
        }
        catch (OperationCanceledException) { result = L("已取消。", "Cancelled."); }
        catch (InvalidOperationException ex) { result = ex.Message; }
        catch (Exception) { result = L("下载失败，请检查链接和保存位置。", "Download failed. Check the link and folder."); }
        operation = null;
        if (closing)
        {
            _ = Dispatcher.BeginInvoke(new Action(Close));
            return;
        }
        EndTransfer();
        if (backgrounded)
        {
            Link.Clear();
            pendingResult = result;
            BackgroundFinished?.Invoke(result);
        }
        else Message(result);
    }

    private void DismissClick(object sender, RoutedEventArgs e)
    {
        if (Editing) LeaveSettings();
        else if (operation == null) Close();
        else CancelDownload();
    }

    private void CancelDownload()
    {
        if (operation is not { IsCancellationRequested: false }) return;
        SendBack.IsEnabled = Dismiss.IsEnabled = false;
        operation.Cancel();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        closing = true;
        if (operation != null)
        {
            e.Cancel = true;
            CancelDownload();
        }
        base.OnClosing(e);
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    internal bool HandleCompactKey(Key key, bool repeat)
    {
        if (!compact || operation != null || closing || Editing) return false;
        if (key == Key.Enter)
        {
            if (repeat) return true;
            if (LinkBox.Visibility == Visibility.Visible) ChooseType();
            else if (QuickMore.IsKeyboardFocused) OpenSettings(QuickMore, new RoutedEventArgs());
            else if (Keyboard.FocusedElement is System.Windows.Controls.Button button &&
                (button == PickVideo || button == PickAudio || button == PickSubtitles || button == PickAll))
                PickClick(button, new RoutedEventArgs());
            return true;
        }
        if (key != Key.Escape || Choices.Visibility != Visibility.Visible) return false;
        if (!repeat) BackToLink();
        return true;
    }

    private void WindowKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.IsRepeat) { e.Handled = true; return; }
        if (HandleCompactKey(e.Key, e.IsRepeat)) { e.Handled = true; return; }
        if (e.Key != Key.Escape || e.IsRepeat) return;
        e.Handled = true;
        DismissClick(sender, e);
    }
}
