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
    Translation, Typing, Appearance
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
    private KeyMap map;
    private readonly Func<int, bool> available;
    private readonly bool motion;
    private bool english;
    internal TextBlock Description { get; } = new() { MaxWidth = 360, TextWrapping = TextWrapping.Wrap };
    private string L(string zh, string en) => english ? en : zh;

    internal Tour(Appearance style, KeyMap map, Func<int, bool> available, bool? motion = null)
    {
        this.map = map;
        this.available = available;
        this.motion = motion ?? SystemParameters.ClientAreaAnimation;
        english = style.English;
        InitializeComponent();
        Palette.Apply(this, style);
        Heading.ToolTip = Description;
        for (int i = 0; i < Count; ++i)
            Meter.Children.Add(new Border { CornerRadius = new CornerRadius(3.5), Margin = new Thickness(2,0,2,0) });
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
    internal static string TypingPrompt(string key, bool english) =>
        english ? $"Press {key} to type" : $"按 {key} 进行输入";

    internal void ConfigureKeys(KeyMap value)
    {
        map = value;
        RefreshLesson();
    }

    private string Shortcut(Feature feature)
    {
        // PNG export is a selector command, independent of draft saving.
        if (feature == Feature.SaveImage)
            return Snip.CanSaveByKey(map,available,Page == TourPage.Scroll) ? "Ctrl+S" : "";
        if (!map.Enabled(feature) || map.KeysFor(feature) is not [var chord] || !chord.Valid) return "";
        if (Features.Context(feature) != KeyScope.Global) return chord.ToString();
        foreach (var (id, key, action) in map.Registrations())
            if (action == feature && available(id)) return key.ToString();
        return "";
    }

    private string WorkspaceTool(Feature feature) => map.InMenu(feature)
        ? $"{ToolName(Feature.More)} → {ToolName(feature)}" : ToolName(feature);

    private string WithKey(Feature feature, bool tray = false)
    {
        var name = tray ? ToolName(feature) : WorkspaceTool(feature);
        return Shortcut(feature) is { Length: > 0 } key ? $"{name} ({key})" : name;
    }
    private string Open(Feature feature)
    {
        if (Shortcut(feature) is { Length: > 0 } key)
            return L($"按 {key} 打开「{ToolName(feature)}」", $"Press {key} for {ToolName(feature)}");
        if (feature is Feature.Record or Feature.Scroll)
            return L($"点工作台上的「{WorkspaceTool(feature)}」", $"Choose {WorkspaceTool(feature)} in the workspace");
        return L($"右击托盘图标，选「{ToolName(feature)}」", $"In the tray, choose {ToolName(feature)}");
    }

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
#if !LEFTY_LITE
            TourPage.Translation => [Feature.Translate],
#endif
            TourPage.Typing => [Feature.StartTyping, Feature.Simulate],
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
        Stage.Visibility = Lesson.Visibility = Visibility.Visible;
        Replay.Visibility = Back.Visibility = Next.Visibility = Visibility.Visible;
        SymbolButtons.Set(Contents, "☰", L("目录", "Topics"));
        Title = L("左助 · ", "Lefty · ") + ToolName(Feature.Tutorial);
        FeatureIcons.SetHeading(Brand,Feature.Tutorial,ToolName(Feature.Tutorial));
        SymbolButtons.Set(Switch, L("EN", "ZH"), L("用英文查看教程", "View tour in Chinese"));
        SymbolButtons.Set(Skip, "×", L("跳过教程", "Skip tour"));
        SymbolButtons.Set(Back, "←", L("上一步", "Back"));
        Back.IsEnabled = step > 0;
        if (step == Count - 1) SymbolButtons.Set(Next, "✓", L("完成", "Finish"));
        else SymbolButtons.Set(Next, "→", L("下一步", "Next"));
        SymbolButtons.Set(Replay, "↻", L("重播动画", "Replay animation"));
        Position.Text = $"{step + 1} / {Count}";
        for (int i = 0; i < Count; i++)
            ((Border)Meter.Children[i]).Background = (Brush)Resources[i <= step ? "Ink" : "Edge"];

        RefreshLesson();
    }

    private void RefreshLesson()
    {
        (Heading.Text, Description.Text) = Guide(Page);
        var missing = MissingTool();
        Replay.IsEnabled = missing == null;
        if (missing != null)
            Description.Text = L($"「{missing}」已移除。打开托盘菜单的「{ToolName(Feature.Favorites)}」，为需要的功能标星并应用。使用时如缺组件会提示下载。",
                $"{missing} was removed. Star the tool in {ToolName(Feature.Favorites)} and click Apply. Lefty will offer any missing downloads when you use it.");
        AutomationProperties.SetName(Heading, $"{Position.Text}  {Heading.Text}");
        AutomationProperties.SetHelpText(Heading, Description.Text);
        Scene.ShowStep(Page, english, map, motion && Topics.Visibility != Visibility.Visible, missing != null, Shortcut);
    }

    private (string Title, string Description) Guide(TourPage page)
    {
        return page switch
        {
            TourPage.Workspace => (L("认识工作台", "Explore the workspace"),
                (map.Enabled(Feature.Desk) ? Open(Feature.Desk)
                    : L("左击托盘图标打开工作台", "Click the tray icon to open the workspace")) +
                (map.Enabled(Feature.FileSearch)
                    ? L($"。用「{WithKey(Feature.FileSearch)}」按文件名搜索。", $". Use {WithKey(Feature.FileSearch)} to search by name. ")
                    : L("。在中间写草稿。", ". Write your draft in the middle. ")) +
                L("拖标志移动窗口，拖图标排序。长按图标滑选，或从空白处框选。Shift 连选，Ctrl 跳选，Ctrl+Shift 追加范围。松手再拖整组，单击退出多选。",
                  "Drag the logo to move, or drag icons to reorder. To select, hold and sweep or draw a box from empty space. Shift selects a range, Ctrl toggles items. Release, then drag the group. Click to clear.")),
            TourPage.Arrange => (L("常用工具放首页", "Favorites on the toolbar"),
                map.Removed
                    ? L($"在托盘菜单的「{WithKey(Feature.Favorites, tray:true)}」中标星并点 ✓ 恢复工具，或选「恢复全部功能」。在「{WithKey(Feature.More)}」按住名称划选，松手再拖动整组排序或移到首页。拖放会同步星标。",
                        $"In the tray, open {WithKey(Feature.Favorites, tray:true)}. Star tools and click ✓ or choose Restore all features. In {WithKey(Feature.More)}, drag across names, release, then drag the group to reorder or pin it. Stars update too.")
                    : L($"在「{WithKey(Feature.Favorites)}」标星后点 ✓ 放到首页，取消星标后点 ✓ 收回「{WithKey(Feature.More)}」。按住菜单名称划选，松手再拖动整组排序或移到首页。把图标拖回 … 也会同步星标。",
                        $"Star tools in {WithKey(Feature.Favorites)} and click ✓ to pin them. Unstar and click ✓ to return them to {WithKey(Feature.More)}. Drag across names, release, then drag the group to reorder or pin it. Drop on … to unstar.")),
            TourPage.QuickNote => (L("随手记下一句话", "Jot down a thought"),
                Open(Feature.Entry) +
                (Shortcut(Feature.Save) is { Length: > 0 } save ? L($"。输入后按 {save} 保存并复制。", $". Press {save} to save and copy.")
                    : L($"。输入后点「{ToolName(Feature.Save)}」。", $". Click {ToolName(Feature.Save)}.")) +
                L("\n用 Ctrl+V 粘贴。还没写完？按 Esc 收起，下次可以接着写。", "\nUse Ctrl+V to paste. Esc hides the draft so you can finish it later.")),
            TourPage.Recent => (L($"从「{ToolName(Feature.Recent)}」复制笔记", "Copy a recent note"),
                Open(Feature.Recent) +
                L($"。用 ↑ ↓ 选择，按{CopyKeys()}复制。只保留最近 {Quick.HistoryLimit} 条，退出即清空。",
                  $". Select with ↑ or ↓ and press {CopyKeys()} to copy. Only the latest {Quick.HistoryLimit} notes are kept. Quitting clears them all.")),
            TourPage.VoiceModels => (L("下载离线听写模型", "Download a voice model"),
                L($"在「{WithKey(Feature.VoiceSettings)}」选 Qwen3-ASR、Nano Q8 或双模型。点模型旁的 ↓ 下载，选「国内链接」或「国外链接」。缺少的共享引擎会一起下载。校验后自动导入，最后点 ✓ 应用。",
                  $"In {WithKey(Feature.VoiceSettings)}, pick Qwen3-ASR, Nano Q8 or both. Click ↓ (Download), then China mirror or Original source. Verified files import automatically, including the engine if needed. Click ✓ (Apply).")),
            TourPage.Dictation => (L("用麦克风听写", "Dictate a note"),
                (Shortcut(Feature.Voice) is { Length: > 0 } voice
                    ? L($"点「{WorkspaceTool(Feature.Voice)}」或按 {voice} 开始录音。", $"Click {WorkspaceTool(Feature.Voice)} or press {voice} to record. ")
                    : L($"点「{WorkspaceTool(Feature.Voice)}」开始录音。", $"Click {WorkspaceTool(Feature.Voice)} to record. ")) +
                L("自动识别语言。再点麦克风离线转写。按 Esc 取消录音，Ctrl+Z 撤销插入。",
                  "The language is detected automatically. Click again to transcribe offline. Esc cancels recording. Ctrl+Z undoes insertion.")),
            TourPage.Capture => (L("截图、标注与保存", "Annotate and save"), CaptureGuide()),
            TourPage.Scroll => (L("向下滚动截长图", "Take a scrolling capture"), ScrollGuide()),
            TourPage.Recording => (L("录制屏幕区域", "Record your screen"),
                Open(Feature.Record) + (map.Enabled(Feature.Scan) ? L("，或在截图时按 R", ", or press R while capturing") : "") +
                L("。框选后按一次 Enter 立即录制无声 MP4。要改格式或声音，先点 … 打开设置。点 ■ 停止并保存到「视频」的 Lefty 文件夹。录音或动图需 FFmpeg。",
                  ". Select an area. Press Enter once to record a silent MP4 immediately. For settings, click … first. Click ■ (Stop and save) to save in Videos/Lefty. Audio and animations need FFmpeg.")),
#if !LEFTY_LITE
            TourPage.Translation => (L("中英互译", "Translate your draft"),
                (Shortcut(Feature.Translate) is { Length: > 0 } translate
                    ? L($"若「{ToolName(Feature.Translate)}」已关闭，在工作台按 {translate} 开启。", $"If “{ToolName(Feature.Translate)}” is off, press {translate} in the workspace. ")
                    : L($"若翻译已关闭，点工作台的「{WorkspaceTool(Feature.Translate)}」。", $"If translation is off, click “{WorkspaceTool(Feature.Translate)}” in the workspace. ")) +
                L("停笔后可查看和复制译文。中英混排默认译为英文，也可切换为中文。原文会保留。",
                  "Pause to preview or copy. Mixed text defaults to English. Switch to Chinese anytime. Your draft stays intact.")),
#endif
            TourPage.Typing => (L("模拟输入与换行", "Type with line breaks"),
                Shortcut(Feature.Simulate) is { Length: > 0 } confirm
                    ? L($"点「{WithKey(Feature.StartTyping)}」，选中允许模拟输入的文本框。\n{TypingPrompt(confirm, english)}。换行请用 Edit 或 RichEdit 多行框。左助不会代按回车。切换焦点可停止。",
                        $"Click {WithKey(Feature.StartTyping)} and select a writable field. {TypingPrompt(confirm, english)}. Use multiline Edit or RichEdit for line breaks. No Enter key is sent. Switch focus to stop.")
                    : L($"请先在「{WorkspaceTool(Feature.Shortcuts)}」设置「{ToolName(Feature.Simulate)}」的确认键。每次模拟输入都需要你在目标文本框确认。",
                        $"Set a key for {ToolName(Feature.Simulate)} in {WorkspaceTool(Feature.Shortcuts)} first. Confirm each insertion in the target field.")),
            TourPage.Appearance => (L("调成喜欢的样子", "Make it yours"),
                (Shortcut(Feature.Appearance) is { Length: > 0 } appearance
                    ? L($"按 {appearance} 打开「{ToolName(Feature.Appearance)}」。", $"Press {appearance} for {ToolName(Feature.Appearance)}. ")
                    : L($"点工作台的「{WorkspaceTool(Feature.Appearance)}」。", $"Click {WorkspaceTool(Feature.Appearance)} in the workspace. ")) +
                L($"选择语言和主题（明亮、暗黑或米白）后点 ✓ 应用。在「{WithKey(Feature.Favorites)}」中标星，在「{WithKey(Feature.Shortcuts)}」中设置或清空快捷键。",
                  $"Choose a language and theme (Light, Dark or Ivory), then click ✓ to apply. Star tools in {WithKey(Feature.Favorites)}. Edit keys in {WithKey(Feature.Shortcuts)}.")),
            _ => throw new ArgumentOutOfRangeException(nameof(page))
        };
    }

    private string CopyKeys() => Shortcut(Feature.CopyNote) is { Length: > 0 } key
        ? L($"回车或 {key} ", $"Enter or {key}") : L("回车", "Enter");

    private string SavePng() => Shortcut(Feature.SaveImage) is { Length: > 0 } key
        ? L($"{key} 保存 PNG", $"{key} saves a PNG") : L("点保存图标存 PNG", "Click Save for PNG");

    private string CaptureGuide()
    {
        string actions = L("O 薅文字", "O Grab Text");
        if (map.Enabled(Feature.CopyCapture)) actions += L("、C ", ", C ") + WithKey(Feature.CopyCapture);
        if (map.Enabled(Feature.PinCapture)) actions += L("、P ", ", P ") + WithKey(Feature.PinCapture);
        if (map.Enabled(Feature.CopyFull)) actions += L("、X ", ", X ") + WithKey(Feature.CopyFull);
        return Open(Feature.Scan) +
            L($"。框选后点色块选颜色，按 T 写字，拖手柄移动。Shift+Enter 换行，Enter 放置，Esc 取消。M 马赛克。{SavePng()}。{actions}。B 隐显左助，F1 隐显工具栏。",
              $". Select an area and pick a color. T adds text. Drag the grip to move it. Shift+Enter adds a line, Enter places, Esc cancels. M mosaic. {SavePng()}. {actions}. B hides Lefty. F1 toggles tools.");
    }

    private string ScrollGuide()
    {
        string start = Open(Feature.Scroll);
        if (map.Enabled(Feature.Scan)) start += L("，或在截图时按 S", ", or press S while capturing");
        return start + L($"。在选区内向下滚，右侧预览会变长。按 Esc 取消，按 Enter 进入编辑。选颜色给长图加彩色箭头或方框，{SavePng()}。",
            $". Scroll down. Check the preview on the right. Esc cancels. Press Enter to edit, then pick a color for arrows or boxes. {SavePng()}.");
    }

    private void ToggleContents(object sender, RoutedEventArgs e)
    {
        if (Topics.Visibility == Visibility.Visible) { Resume(); return; }
        Scene.Stop();
        Stage.Visibility = Lesson.Visibility = Visibility.Hidden;
        Replay.Visibility = Back.Visibility = Next.Visibility = Visibility.Collapsed;
        SymbolButtons.Set(Contents, "←", L("返回教程", "Back to lesson"));
        Topics.Children.Clear();
        foreach (var page in Pages)
        {
            int index = Topics.Children.Count;
            var title = $"{index + 1:00}    {Guide(page).Title}";
            var button = new Button
            {
                Content = new TextBlock { Width = 208, Text = title }, ToolTip = title,
                Padding = new Thickness(6,7,6,7),
                FontSize = 13, FontWeight = index == Step ? FontWeights.SemiBold : FontWeights.Normal
            };
            AutomationProperties.SetName(button, title);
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
