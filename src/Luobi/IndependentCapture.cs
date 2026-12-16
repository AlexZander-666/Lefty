using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

public partial class Desk
{
    internal bool IndependentScanActive { get; private set; }
    private CancellationTokenSource? independentOcr;

    // This path owns neither editor, the current image drawer nor the parent task.
    // In particular, exiting a secondary snip must never cancel recording or dictation.
    internal async Task BeginIndependentScan()
    {
        if (quitting || IndependentScanActive || !Shortcuts.Enabled(Feature.Scan)) return;
        bool recording = Application.Current.Windows.OfType<RegionRecorder>().Any(w => w.IsVisible);
        if (selectingScreen && !recording) return;
        IndependentScanActive = true;
        var style = appearance;
        string L(string zh, string en) => style.English ? en : zh;
        try
        {
            var result = await Snip.ChooseAsync(style.English, CaptureMode.Region, Shortcuts, null,
                independent: true, excludeFromRecording: recording);
            if (quitting || result is not { Mode: CaptureMode.Region, Frozen: { } image } selected) return;
            switch (selected.Action)
            {
                case Feature.CopyCapture:
                    CaptureFiles.CopyImage(image);
                    break;
                case Feature.PinCapture:
                    if (PinImage(image) == null)
                        ShowIndependentText(L("最多保留 5 张贴图。", "Up to five pins can be open."), false);
                    break;
                case Feature.Scan:
                case Feature.CopyFull:
                    using (var job = independentOcr = new CancellationTokenSource())
                    {
                        string text = await Snip.RecognizeAsync(image, style.English, job.Token);
                        if (quitting || job.IsCancellationRequested) return;
                        if (string.IsNullOrWhiteSpace(text))
                            ShowIndependentText(L("没有识别到文字。", "No text recognized."), false);
                        else if (selected.Action == Feature.CopyFull) Clipboard.SetText(text);
                        else ShowIndependentText(text, true);
                    }
                    break;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (!quitting) ShowIndependentText(L("截图操作未完成，请重试。", "Capture did not complete. Try again."), false);
        }
        finally
        {
            IndependentScanActive = false;
            independentOcr = null;
        }
    }

    private void ShowIndependentText(string message, bool canCopy)
    {
        var view = new Window
        {
            Title = Features.Name(Feature.Scan, appearance.English), Width = 440,
            Height = canCopy ? 300 : 155, MinWidth = 235, MinHeight = 135,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ShowInTaskbar = false, Topmost = true, FontSize = 14
        };
        Palette.Apply(view, appearance);
        view.Background = (Brush)view.Resources["Paper"];
        view.Foreground = (Brush)view.Resources["Ink"];
        var body = new DockPanel { Margin = new Thickness(14) };
        var text = new TextBox
        {
            Text = message, IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.Transparent,
            Foreground = view.Foreground, BorderThickness = new Thickness(0)
        };
        if (canCopy)
        {
            string label = appearance.English ? "Copy all" : "复制全部";
            var button = new Button { Content = label, Style = (Style)Resources[typeof(Button)],
                Background = (Brush)view.Resources["Layer"], Margin = new Thickness(0,8,0,0) };
            button.Click += (_, _) =>
            {
                try { Clipboard.SetText(message); button.Content = appearance.English ? "Copied" : "已复制"; }
                catch (Exception) { button.Content = appearance.English ? "Clipboard busy. Retry" : "剪贴板正忙，点击重试"; }
            };
            DockPanel.SetDock(button, Dock.Bottom);
            body.Children.Add(button);
        }
        body.Children.Add(text);
        view.Content = body;
        view.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) view.Close(); };
        view.SourceInitialized += (_, _) => CaptureFrame.Exclude(view.Handle());
        view.Show();
    }
}
