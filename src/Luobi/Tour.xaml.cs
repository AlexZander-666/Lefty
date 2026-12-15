using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

internal enum TourPage
{
    Workspace, QuickNote, Recent, VoiceModels, Dictation, Capture, Recording, Translation, Typing, Uninstall, Appearance
}

internal partial class Tour : Window
{
    internal static readonly int Count = Enum.GetValues<TourPage>().Length;
    internal int Step { get; private set; }
    internal TourPage Page => (TourPage)Step;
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

    private string Open(int id, Chord key, string zh, string en) => key.Valid && available(id)
        ? L($"按 {key} 打开{zh}", $"Press {key} to open {en}")
        : L($"右击托盘图标，选「{zh}」", $"Choose {en} in the tray menu");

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
            TourPage.Recording => [Feature.Record],
            TourPage.Translation => [Feature.Translate],
            TourPage.Typing => [Feature.StartTyping, Feature.Simulate],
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
        Title = Brand.Text = L("左助 · 新手教程", "Lefty · Getting Started");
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

        (Heading.Text, Description.Text) = Page switch
        {
            TourPage.Workspace => (L("认识工作台", "Explore the workspace"),
                (map.Enabled(Feature.Desk) ? Open('L', map.Desk, "工作台", "Workbench")
                    : L("左击托盘图标打开工作台", "Click the tray icon to open the workspace")) +
                (map.Enabled(Feature.Appearance) && map.Enabled(Feature.Pin) && map.Enabled(Feature.Translate)
                    ? L("。标志右侧依次是语言与主题、置顶和中英互译。", ". Beside the logo are Language and theme, Always on top and Translate. ")
                    : L("。在中间写草稿。", ". Write your draft in the middle. ")) +
                L("点右上角「更多」→「常用功能」调整底部工具顺序。", "Use More (…) → Favorites at the top right to reorder the bottom toolbar.")),
            TourPage.QuickNote => (L("随手记下一句话", "Jot down a thought"),
                Open(100, map.Entry, "快写", "Quick entry") +
                (map.Save.Valid ? L($"。输入后按 {map.Save} 保存并复制，Ctrl+V 粘贴。", $". Press {map.Save} to save and copy, then Ctrl+V to paste. ")
                    : L("。输入后点「保存」，Ctrl+V 粘贴。", ". Click Save, then press Ctrl+V to paste. ")) +
                L("还没写完？按 Esc 收起，下次打开可以接着写。", "Still working? Esc hides the draft so you can finish it later.")),
            TourPage.Recent => (L("从最近记录复制", "Copy a recent note"),
                Open(101, map.Recent, "最近记录", "Recent") +
                L($"。用 ↑ ↓ 选择，按回车复制，再到需要的地方粘贴。只保留最近 {Quick.HistoryLimit} 条，退出即清空。",
                  $". Select with ↑ or ↓ and press Enter to copy. Paste it where you need it. Only the latest {Quick.HistoryLimit} notes are kept. Quitting clears them all.")),
            TourPage.VoiceModels => (L("下载离线听写模型", "Download a voice model"),
                L("在「更多」→「语音输入设置」选听写语言和模型。中文推荐 Qwen3-ASR，英文推荐 Nano Q8。点「下载所选」安装引擎和模型，看到「已就绪」后点「应用」。也可用「浏览器下载」后导入模型。",
                  "In More → Voice settings, pick a language and model. Try Qwen3-ASR for Chinese or Nano Q8 for English. Click Download for the engine and model, then Apply when ready. For a browser download, use Import.")),
            TourPage.Dictation => (L("用麦克风听写", "Dictate a note"),
                (map.Voice is { } voice
                    ? L($"在快写或工作台点麦克风，或按 {voice} 开始录音。", $"In Quick entry or the workspace, click the mic or press {voice} to record. ")
                    : L("在快写或工作台点麦克风开始录音。", "In Quick entry or the workspace, click the mic to record. ")) +
                L("缺少语音包时会先打开设置。再点麦克风离线转写。按 Esc 取消录音，Ctrl+Z 撤销插入。",
                  "Missing a pack? Settings open first. Click the mic again to transcribe offline. Esc cancels recording. Ctrl+Z undoes insertion.")),
            TourPage.Capture => (L("截图工具栏与取词", "Capture images and text"), CaptureGuide()),
            TourPage.Recording => (L("录制屏幕区域", "Record part of your screen"),
                L("点工作台底部的截图图标，在右下角选「录屏 R」再框选区域。选择新文件，保存后倒计时 3 秒开始录制。结束时点「停止并保存」。需本机 FFmpeg，声音默认关闭。",
                  "Click the capture icon. Choose Record (R) at the bottom right before selecting an area. Save a new file to start a 3-second countdown. Click Stop and save to finish. Requires FFmpeg. Audio is off by default.")),
            TourPage.Translation => (L("中英互译", "Translate your draft"),
                (map.KeysFor(Feature.Translate) is [var translate, ..]
                    ? L($"若中英互译已关闭，在工作台按 {translate} 开启。", $"If Translate is off, press {translate} in the workspace to enable it. ")
                    : L("若中英互译已关闭，点工作台标志右侧的「中英互译」。", "If Translate is off, click Translate beside the workspace logo. ")) +
                L("停笔后可在草稿下方查看和复制译文。中英混合时，选择译为中文或英文。原文会保留。",
                  "Pause to preview and copy the translation below your draft. For mixed text, choose Chinese or English. Your draft stays intact.")),
            TourPage.Typing => (L("逐字输入一行文字", "Type one line into another app"),
                map.Simulate.Valid
                    ? L($"点工作台上方的「模拟手动输入」。30 秒内点选允许自动输入的普通文本框，按 {map.Simulate} 确认。切换焦点可停止，请核对结果。",
                        $"Click Simulate typing at the top of the workspace. Within 30 seconds, focus a field that allows automation. Press {map.Simulate} to confirm. Change focus to stop.")
                    : L("请先在「快捷键」中设置「确认模拟输入」。每次模拟输入都需要你在目标文本框确认。",
                        "Set a Confirm typing key in Shortcuts first. You must confirm each insertion in the target field.")),
            TourPage.Uninstall => (L("卸载软件与清理残留", "Review uninstall and cleanup"),
                L("点「更多」→「卸载软件」，选一项后点「卸载…」。残留默认勾选。核对卸载程序和路径，取消勾选要保留的项目，再点「确认卸载」。卸载成功后，勾选的文件夹和注册表项会永久删除，不留备份。",
                  "More → Uninstall software. Pick an app, then Uninstall. Review paths and uncheck items to keep. On success, checked folders and registry keys are permanently deleted without backup.")),
            TourPage.Appearance => (L("调成喜欢的样子", "Make it yours"),
                (map.KeysFor(Feature.Appearance) is [var appearance, ..]
                    ? L($"在工作台按 {appearance}。", $"Press {appearance} in the workspace. ")
                    : L("点工作台左上角的「语言与主题」。", "Click Language and theme at the top left of the workspace. ")) +
                L("选择语言和主题后点「应用」。在「常用功能」中排列工具，在「快捷键」中为同一操作添加多组按键。",
                  "Choose a language and theme, then click Apply. Arrange tools in Favorites and assign keys in Shortcuts.")),
            _ => throw new ArgumentOutOfRangeException(nameof(step))
        };
        var missing = MissingTool();
        Replay.IsEnabled = missing == null;
        if (missing != null)
            Description.Text = L($"「{missing}」已移除。打开「更多」→「常用功能」，勾选需要的功能并应用。已卸载的组件请先在「功能下载」中重新安装。",
                $"{missing} was removed. Open More → Favorites. Reinstall any missing components in Downloads, select the tools you need and click Apply.");
        AutomationProperties.SetName(Heading, $"{Position.Text}  {Heading.Text}");
        AutomationProperties.SetHelpText(Heading, Description.Text);
        Scene.ShowStep(Page, english, map, motion, missing != null);
    }

    private string CaptureGuide()
    {
        string actions = L("按 O 取词", "O for OCR");
        if (map.Enabled(Feature.CopyCapture)) actions += L("、C 复制", ", C to copy");
        if (map.Enabled(Feature.PinCapture)) actions += L("、P 贴图", ", P to pin");
        if (map.Enabled(Feature.CopyFull)) actions += L("、X 复制识别全文", ", X to copy all text");
        string modes = map.Enabled(Feature.Scroll) ? L("框选前按 S 可截长图。", "Press S first to scroll. ") : "";
        return Open('O', map.Scan, "截图与取词", "Screenshot and OCR") +
            L($"。单击窗口或拖动框选，{actions}。{modes}B 隐显原窗口，H 或 F1 隐显工具栏，Esc 取消。",
              $". Click a window or drag. {actions}. {modes}B hides Lefty. H or F1 hides the toolbar. Esc cancels.");
    }

    private void ChangeLanguage(object sender, RoutedEventArgs e)
    {
        english = !english;
        Ui.Apply(this, english);
        Present(Step);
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
