using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

internal enum TourPage
{
    Workspace, Arrange, QuickNote, Recent, VoiceModels, Dictation, Capture, Scroll, Recording,
    Translation, Typing, Uninstall, Appearance
}

internal partial class Tour : Window
{
    // An omitted edition feature has no lesson. User-removed tools still
    // have their recovery page, so navigation cannot use enum ordinals.
    private static readonly TourPage[] Pages = Array.FindAll(Enum.GetValues<TourPage>(),
        page => page != TourPage.Translation || Features.TranslationAvailable);
    internal static int Count => Pages.Length;
    internal int Step { get; private set; }
    internal TourPage Page => Pages[Step];
    private readonly KeyMap map;
    private readonly Func<int, bool> available;
    private readonly bool motion;
    private bool english;
    private string L(string zh, string en) => english ? en : zh;

    internal Tour(Appearance style, KeyMap map, Func<int, bool> available, bool? motion = null)
    {
        this.map = map;
        this.available = available;
        this.motion = motion ?? SystemParameters.ClientAreaAnimation;
        english = style.English;
        InitializeComponent();
        Palette.Apply(this, style);
        for (int i = 0; i < Count; ++i)
            Meter.Children.Add(new Border { CornerRadius = new CornerRadius(2), Margin = new Thickness(0,0,4,0) });
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(this);
            Width = Math.Min(Width, area.Width);
            Height = Math.Min(Height, area.Height);
        };
        Loaded += (_, _) => { Present(0); Next.Focus(); };
        Closed += (_, _) => Scene.Stop();
    }

    private string ToolName(Feature feature) => Features.Name(feature, english);
    private string Open(int id, Chord key, Feature feature) => key.Valid && available(id)
        ? L($"按 {key} 打开「{ToolName(feature)}」", $"Press {key} for {ToolName(feature)}")
        : L($"右击托盘图标，选「{ToolName(feature)}」", $"Choose {ToolName(feature)} in the tray menu");

    private string? MissingTool()
    {
        if (!map.Removed) return null;
        Feature[] tools = Page switch
        {
            TourPage.QuickNote => [Feature.Entry, Feature.Save],
            TourPage.Recent => [Feature.Recent, Feature.CopyNote],
            TourPage.VoiceModels => [Feature.VoiceSettings],
            TourPage.Dictation => [Feature.Voice],
            TourPage.Capture => [Feature.Scan],
            TourPage.Scroll => [Feature.Scroll],
            TourPage.Recording => [Feature.Record],
            TourPage.Translation => [Feature.Translate],
            TourPage.Arrange or TourPage.Typing => [Feature.StartTyping, Feature.Simulate],
            TourPage.Uninstall => [Feature.Uninstall],
            TourPage.Appearance => [Feature.Appearance],
            _ => []
        };
        foreach (var tool in tools)
            if (!map.Enabled(tool)) return Features.Name(tool, english);
        return null;
    }

    private void Present(int step)
    {
        if (step == Count) { Close(); return; }
        Step = step;
        Topics.Visibility = Visibility.Collapsed;
        Stage.Visibility = Lesson.Visibility = CopyArea.Visibility = Visibility.Visible;
        Replay.Visibility = Back.Visibility = Next.Visibility = Visibility.Visible;
        Contents.Content = L("目录", "Topics");
        Title = L("左助 · ", "Lefty · ") + ToolName(Feature.Tutorial);
        Brand.Text = english ? ToolName(Feature.Tutorial) : Title;
        Switch.Content = L("English", "Chinese");
        AutomationProperties.SetName(Switch, L("用英文查看教程", "View tour in Chinese"));
        Skip.Content = L("跳过", "Skip");
        Back.Content = L("上一步", "Back");
        Back.IsEnabled = step > 0;
        Next.Content = step == Count - 1 ? L("完成", "Finish") : L("下一步", "Next");
        Replay.Content = L("重播动画", "Replay");
        Position.Text = $"{step + 1} / {Count}";
        for (int i = 0; i < Count; i++)
            ((Border)Meter.Children[i]).Background = (Brush)Resources[i <= step ? "Ink" : "Edge"];

        (Heading.Text, Description.Text) = Guide(Page);
        var missing = MissingTool();
        Replay.IsEnabled = missing == null;
        if (missing != null)
            Description.Text = L($"「{missing}」已移除。打开托盘菜单的「{ToolName(Feature.Favorites)}」，为需要的功能标星并应用。使用时如缺组件会提示下载。",
                $"{missing} was removed. Star the tool in {ToolName(Feature.Favorites)} and click Apply. Lefty will offer any missing downloads when you use it.");
        AutomationProperties.SetName(Heading, $"{Position.Text}  {Heading.Text}");
        AutomationProperties.SetHelpText(Heading, Description.Text);
        Scene.ShowStep(Page, english, map, motion, missing != null);
    }

    private (string Title, string Description) Guide(TourPage page)
    {
        return page switch
        {
            TourPage.Workspace => (L("认识工作台", "Explore the workspace"),
                (map.Enabled(Feature.Desk) ? Open('L', map.Desk, Feature.Desk)
                    : L("左击托盘图标打开工作台", "Click the tray icon to open the workspace")) +
                (map.Enabled(Feature.FileSearch)
                    ? L($"。点「{ToolName(Feature.FileSearch)}」按文件名搜索。", $". Use “{ToolName(Feature.FileSearch)}” to search by name. ")
                    : L("。在中间写草稿。", ". Write your draft in the middle. ")) +
                L("按住左上角标志移动窗口，拖动上下栏的图标可以调整顺序。",
                  "Drag the logo to move the window, or drag icons to rearrange the toolbars.")),
            TourPage.Arrange => (L("把常用工具拖到首页", "Arrange your tools"),
                L($"打开右上角「{ToolName(Feature.More)}」，按住「{ToolName(Feature.Simulate)}」拖到首页顶栏或底栏。想收回时，把图标拖回「{ToolName(Feature.More)}」。移动图标不会启动输入。",
                  $"Open {ToolName(Feature.More)}. Drag {ToolName(Feature.Simulate)} to either toolbar. To put it away, drag it back to the three dots. Dragging never starts typing.")),
            TourPage.QuickNote => (L("随手记下一句话", "Jot down a thought"),
                Open(100, map.Entry, Feature.Entry) +
                (map.Save.Valid ? L($"。输入后按 {map.Save} 保存并复制。", $". Press {map.Save} to save and copy.")
                    : L($"。输入后点「{ToolName(Feature.Save)}」。", $". Click {ToolName(Feature.Save)}.")) +
                L("\n用 Ctrl+V 粘贴。还没写完？按 Esc 收起，下次可以接着写。", "\nUse Ctrl+V to paste. Esc hides the draft so you can finish it later.")),
            TourPage.Recent => (L($"从「{ToolName(Feature.Recent)}」复制笔记", "Copy a recent note"),
                Open(101, map.Recent, Feature.Recent) +
                L($"。用 ↑ ↓ 选择，按回车复制，再到需要的地方粘贴。只保留最近 {Quick.HistoryLimit} 条，退出即清空。",
                  $". Select with ↑ or ↓ and press Enter to copy. Paste it where you need it. Only the latest {Quick.HistoryLimit} notes are kept. Quitting clears them all.")),
            TourPage.VoiceModels => (L("下载离线听写模型", "Download a voice model"),
                L($"点麦克风，缺包时会打开「{ToolName(Feature.VoiceSettings)}」。选择 Qwen3-ASR、Nano Q8 或双模型。点「下载」安装引擎和模型，再点「应用」。",
                  $"Click the mic. {ToolName(Feature.VoiceSettings)} opens if a pack is missing.\nChoose Qwen3-ASR, Nano Q8 or both. Click Download, then Apply.")),
            TourPage.Dictation => (L("用麦克风听写", "Dictate a note"),
                (map.Voice is { } voice
                    ? L($"点麦克风「{ToolName(Feature.Voice)}」或按 {voice} 开始录音。", $"Click the {ToolName(Feature.Voice)} mic or press {voice} to record. ")
                    : L($"点麦克风「{ToolName(Feature.Voice)}」开始录音。", $"Click the {ToolName(Feature.Voice)} mic to record. ")) +
                L("缺少语音包时会先打开设置。再点麦克风离线转写。按 Esc 取消录音，Ctrl+Z 撤销插入。",
                  "Missing a pack? Settings open first. Click again to transcribe offline. Esc cancels recording. Ctrl+Z undoes insertion.")),
            TourPage.Capture => (L("截图、标注与保存", "Annotate and save"), CaptureGuide()),
            TourPage.Scroll => (L("向下滚动截长图", "Take a scrolling capture"), ScrollGuide()),
            TourPage.Recording => (L("录制屏幕区域", "Record your screen"),
                L($"截图时按 R「{ToolName(Feature.Record)}」框选，点「开始录制」，倒计时 3 秒。点「停止并保存」后在「视频」的 Lefty 文件夹找无声 MP4。录音或动图需 FFmpeg。",
                  $"Press R for {ToolName(Feature.Record)}. Select an area and click Start recording. Stop and save puts the silent MP4 in Videos/Lefty. Audio and animations need FFmpeg.")),
            TourPage.Translation => (L("中英互译", "Translate your draft"),
                (map.KeysFor(Feature.Translate) is [var translate, ..]
                    ? L($"若「{ToolName(Feature.Translate)}」已关闭，在工作台按 {translate} 开启。", $"If “{ToolName(Feature.Translate)}” is off, press {translate} in the workspace. ")
                    : L($"若翻译已关闭，点工作台的「{ToolName(Feature.Translate)}」。", $"If translation is off, click “{ToolName(Feature.Translate)}” in the workspace. ")) +
                L("停笔后可查看和复制译文。中英混排默认译为英文，也可切换为中文。原文会保留。",
                  "Pause to preview or copy. Mixed text defaults to English. Switch to Chinese anytime. Your draft stays intact.")),
            TourPage.Typing => (L("模拟输入与换行", "Type with line breaks"),
                map.Simulate.Valid
                    ? L($"点「{ToolName(Feature.StartTyping)}」或「{ToolName(Feature.Simulate)}」。30 秒内点选允许模拟输入的文本框，按 {map.Simulate} 确认。多行草稿请用 Windows 多行 Edit 或 RichEdit 框。左助不会代按回车。切换焦点可停止。",
                        $"Choose {ToolName(Feature.StartTyping)} or {ToolName(Feature.Simulate)}. Within 30 seconds, select a permitted field and press {map.Simulate} to confirm. For line breaks, use multiline Edit or RichEdit. Lefty never presses Enter. Change focus to stop.")
                    : L($"请先在「{ToolName(Feature.Shortcuts)}」设置「{ToolName(Feature.Simulate)}」的确认键。每次模拟输入都需要你在目标文本框确认。",
                        $"Set a key for {ToolName(Feature.Simulate)} in {ToolName(Feature.Shortcuts)} first. Confirm each insertion in the target field.")),
            TourPage.Uninstall => (L("卸载前核对清理范围", "Review an uninstall"),
                L($"点「{ToolName(Feature.Uninstall)}」选软件，点「卸载…」。核对路径，取消勾选要保留的项目。卸载成功后勾选的文件夹和注册表项会永久删除，不留备份。若安装向导只提供安装或修复，请取消并跳过清理。",
                  $"{ToolName(Feature.Uninstall)} → Uninstall. Review paths and uncheck items to keep. Removal permanently deletes checked folders and registry keys. If setup only offers install or repair, cancel and skip cleanup.")),
            TourPage.Appearance => (L("调成喜欢的样子", "Make it yours"),
                (map.KeysFor(Feature.Appearance) is [var appearance, ..]
                    ? L($"按 {appearance} 打开「{ToolName(Feature.Appearance)}」。", $"Press {appearance} for {ToolName(Feature.Appearance)}. ")
                    : L($"点工作台的「{ToolName(Feature.Appearance)}」。", $"Click {ToolName(Feature.Appearance)} in the workspace. ")) +
                L($"选择语言和主题后点「应用」。在「{ToolName(Feature.Favorites)}」中标星，在「{ToolName(Feature.Shortcuts)}」中为每个功能设置一个快捷键或清空。",
                  $"Choose a language and theme, then click Apply. Star tools in {ToolName(Feature.Favorites)}. Set or clear one shortcut per action in {ToolName(Feature.Shortcuts)}.")),
            _ => throw new ArgumentOutOfRangeException(nameof(page))
        };
    }

    private string CaptureGuide()
    {
        string actions = L("O 薅文字", "O Grab Text");
        if (map.Enabled(Feature.CopyCapture)) actions += L("、C ", ", C ") + ToolName(Feature.CopyCapture);
        if (map.Enabled(Feature.PinCapture)) actions += L("、P ", ", P ") + ToolName(Feature.PinCapture);
        if (map.Enabled(Feature.CopyFull)) actions += L("、X ", ", X ") + ToolName(Feature.CopyFull);
        return Open('O', map.Scan, Feature.Scan) +
            L($"。框选后画箭头，按 T 点选位置写字，回车放好。按 M 拖出马赛克。Ctrl+S 保存 PNG。{actions}。B 隐显左助，F1 隐显工具栏。",
              $". Drag to select. Use arrows, T for text (Enter to place), M for mosaic. Ctrl+S saves a PNG. {actions}. B hides Lefty. F1 toggles tools.");
    }

    private string ScrollGuide()
    {
        string start = L($"点「{ToolName(Feature.Scroll)}」", $"Choose {ToolName(Feature.Scroll)}");
        foreach (var (id, key, action) in map.Registrations())
            if (action == Feature.Scroll && available(id)) start = Open(id,key,action);
        if (map.Enabled(Feature.Scan)) start += L("，或在截图时按 S", ", or press S while capturing");
        return start + L("。在选区内向下滚，右侧预览会变长。按 Enter 直接在长图上标注，Ctrl+S 保存。按 Esc 取消。",
            ". Scroll down in the selection. Watch the preview on the right. Press Enter to edit the image, Ctrl+S to save or Esc to cancel.");
    }

    private void ToggleContents(object sender, RoutedEventArgs e)
    {
        if (Topics.Visibility == Visibility.Visible) { Resume(); return; }
        Scene.Stop();
        Stage.Visibility = Lesson.Visibility = CopyArea.Visibility = Visibility.Hidden;
        Replay.Visibility = Back.Visibility = Next.Visibility = Visibility.Collapsed;
        Contents.Content = L("返回教程", "Back to lesson");
        Topics.Children.Clear();
        foreach (var page in Pages)
        {
            int index = Topics.Children.Count;
            var button = new Button
            {
                Content = new TextBlock { Width = 208, Text = $"{index + 1:00}    {Guide(page).Title}" },
                Padding = new Thickness(6,7,6,7),
                FontSize = 13, FontWeight = index == Step ? FontWeights.SemiBold : FontWeights.Normal
            };
            if (index == Step) button.Background = (Brush)Resources["Layer"];
            button.Click += (_,_) => { Present(index); Next.Focus(); };
            Topics.Children.Add(button);
        }
        Topics.Visibility = Visibility.Visible;
        Topics.Children[Step].Focus();
    }

    private void Resume()
    {
        Present(Step);
        Contents.Focus();
    }

    private void ChangeLanguage(object sender, RoutedEventArgs e)
    {
        bool inContents = Topics.Visibility == Visibility.Visible;
        english = !english;
        Ui.Apply(this, english);
        Present(Step);
        if (inContents) ToggleContents(sender,e);
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
    private void Dismiss(object sender, RoutedEventArgs e) => Close();
    private void Previous(object sender, RoutedEventArgs e) => Present(Math.Max(0, Step - 1));
    private void NextClick(object sender, RoutedEventArgs e) => Present(Step + 1);
    private void ReplayClick(object sender, RoutedEventArgs e) => Scene.Play();
    private void WindowKey(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers == ModifierKeys.None) e.Handled = HandleKey(e.Key);
    }

    internal bool HandleKey(Key key)
    {
        if (Topics.Visibility == Visibility.Visible)
        {
            if (key == Key.Escape) { Resume(); return true; }
            return false;
        }
        switch (key)
        {
            case Key.Escape: Close(); break;
            case Key.Left: Present(Math.Max(0, Step - 1)); break;
            case Key.Right: Present(Step + 1); break;
            default: return false;
        }
        return true;
    }
}
