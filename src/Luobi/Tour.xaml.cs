using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

internal partial class Tour : Window
{
    internal const int Count = 7;
    internal int Step { get; private set; }
    internal bool DeferDemo { get; set; }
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

    internal static bool MarkSeen(string marker)
    {
        try
        {
            if (File.Exists(marker)) return true;
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            using var file = new FileStream(marker, FileMode.CreateNew, FileAccess.Write);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
    }

    private string Open(int id, Chord key, string zh, string en) => available(id)
        ? L($"按 {key} 打开{zh}", $"Press {key} to open {en}")
        : L($"右击托盘图标，选「{zh}」", $"Choose {en} in the tray menu");

    private void Present(int step)
    {
        if (step == Count) { Close(); return; }
        Step = step;
        Title = Brand.Text = L("纸波纹 · 新手教程", "Zephyr · Getting Started");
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

        (Heading.Text, Description.Text) = step switch
        {
            0 => (L("随手记下一句话", "Jot down a thought"),
                Open(100, map.Entry, "快写", "Quick entry") +
                L($"。输入后按 {map.Save} 暂存并收起。还没写完？按 Esc 收起，下次打开可以接着写。",
                  $". Type a note and press {map.Save} to save and hide it. Still working? Esc hides the draft so you can pick up where you left off.")),
            1 => (L("从最近记录复制", "Copy a recent note"),
                Open(101, map.Recent, "最近记录", "Recent") +
                L($"。用 ↑ ↓ 选择，按回车复制，再到需要的地方粘贴。只保留最近 {Quick.HistoryLimit} 条，退出即清空。",
                  $". Select with ↑ or ↓ and press Enter to copy. Paste it where you need it. Only the latest {Quick.HistoryLimit} notes are kept. Quitting clears them all.")),
            2 => (L("听写，再回改", "Dictate and revise"),
                Open('L', map.Desk, "工作台", "Workbench") +
                L("。点麦克风安装离线语音包。装好后点一次开始录音，再点转写。按 Ctrl+E 回改，点预览应用。Ctrl+Z 撤销。",
                  ". Click the mic to install a voice pack. Then click to record and again to transcribe offline. Press Ctrl+E to revise. Click a preview to apply. Ctrl+Z undoes.")),
            3 => (L("截图、贴图和取词", "Pin an image or capture text"),
                Open('O', map.Scan, "屏幕取词", "Capture text") +
                L("，框选后可直接置顶或复制截图。识别完成后可复制全文，或用原文和拼音首字母筛选，点选插入。",
                  ". Drag over an area to pin or copy it. When local recognition finishes, copy all text or filter and click a match to insert it.")),
            4 => (L("核对落点，再写入", "Check the target before inserting"),
                (available('V') ? L($"在目标输入框按 {map.Pick}。", $"Press {map.Pick} in the target field. ")
                    : L("点「选择落点」，再点目标输入框。", "Click Pick target, then click the destination field. ")) +
                L("回到工作台核对落点，点「写入」或在草稿框按 Ctrl+D。不会代按回车，每次写入都要重新选定落点。",
                  "Verify it in the workspace. Click Insert or press Ctrl+D in the draft. Zephyr never presses Enter. Pick again for each insertion.")),
            5 => (L("逐字输入一行文字", "Type one line into another app"),
                L($"在工作台点「更多」→「模拟键盘输入」。30 秒内点选允许自动输入的普通文本框，按 {map.Simulate} 确认。切换焦点可停止，请核对结果。",
                  $"Choose More → Simulate typing. Within 30 seconds, focus a plain field that allows automation. Press {map.Simulate} to confirm. Change focus to stop. Check the result.")),
            _ => (L("调成喜欢的样子", "Make it yours"),
                L("在工作台按 Ctrl+B。切换语言和主题、调色、手绘轮廓或导入素描后，点「应用」。右击托盘图标可改快捷键或重看教程。",
                  "Press Ctrl+B in the workspace. Set a language, theme or color, draw a shape or import a sketch, then click Apply. Right-click the tray icon for shortcuts or this tour."))
        };
        AutomationProperties.SetName(Heading, $"{Position.Text}  {Heading.Text}");
        AutomationProperties.SetHelpText(Heading, Description.Text);
        Scene.ShowStep(step, english, map, motion && !DeferDemo);
        if (DeferDemo) Scene.Progress = 0;
    }

    internal void ResumeDemo()
    {
        DeferDemo = false;
        if (IsVisible && motion) Scene.Play();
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
