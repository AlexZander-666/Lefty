using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

public partial class Desk
{
    private int independentDepth;
    internal bool IndependentScanActive => independentDepth != 0;
    private CancellationTokenSource? independentOcr;
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(nint hwnd);

    private async Task<CaptureArea?> IndependentRegion(Window? parent, bool recording, bool english)
    {
        var focus = parent == null ? null : FocusManager.GetFocusedElement(parent);
        if (parent != null) Snip.Cloak(parent.Handle(), true);
        try
        {
            // Hide() would end ShowDialog. Keep this exact editor and its undo
            // chain alive but prevent keys reaching it while the next frame loads.
            if (parent != null) parent.IsEnabled = false;
            return await Snip.ChooseAsync(english, CaptureMode.Region, Shortcuts, null,
                independent: true, excludeFromRecording: recording, editorHidden: parent != null);
        }
        finally
        {
            if (parent?.IsVisible == true)
            {
                parent.IsEnabled = true;
                Snip.Cloak(parent.Handle(), false);
                if (!quitting && parent.Activate() && focus is UIElement { IsVisible: true } field)
                    field.Focus();
            }
        }
    }

    // This path owns neither editor, the current image drawer nor the parent task.
    // In particular, exiting a secondary snip must never cancel recording or dictation.
    internal Task BeginIndependentScan(Quick? quick = null)
    {
        var active = TypingActive ? typing : quick?.ActiveTyping;
        return active == null ? IndependentScan() : active.DuringCapture(IndependentScan);
    }

    private async Task IndependentScan()
    {
        if (quitting || !Shortcuts.Enabled(Feature.Scan)) return;
        var parent = Application.Current.Windows.Cast<Window>().FirstOrDefault(w =>
            w is Snip or CaptureEditor && w.IsVisible && w.IsEnabled);
        bool recording = Application.Current.Windows.OfType<RegionRecorder>().Any(w => w.IsVisible);
        if (parent == null && (IndependentScanActive || (selectingScreen && !recording))) return;
        if (parent is Snip { CanSuspend: false } || parent != null &&
            (parent.IsMouseCaptureWithin || !IsWindowEnabled(parent.Handle()))) return;
        var style = appearance;
        string L(string zh, string en) => style.English ? en : zh;
        // Each suspended editor retains a full frozen desktop. Bound the stack.
        if (independentDepth >= 5)
        {
            ShowIndependentText(L("请先完成或取消当前截图，再继续。", "Finish or cancel the current snip first."));
            return;
        }
        independentOcr?.Cancel();
        try
        {
            CaptureArea? result;
            independentDepth++;
            var buddy = Application.Current.Windows.OfType<AvatarWindow>().FirstOrDefault();
            try
            {
                buddy?.ProtectCapture();
                result = await IndependentRegion(parent, recording, style.English);
            }
            finally
            {
                independentDepth--;
                buddy?.RestoreAfterCapture();
            }
            if (quitting || result is not { Mode: CaptureMode.Region, Frozen: { } image } selected) return;
            switch (selected.Action)
            {
                case Feature.CopyCapture:
                    if (!await CaptureFiles.CopyImageAsync(image) && !quitting)
                        ShowIndependentText(L("剪贴板已更新，本次未覆盖。", "Clipboard changed. Image not copied."));
                    break;
                case Feature.PinCapture:
                    if (PinImage(image) == null)
                        ShowIndependentText(L("最多保留 5 张贴图。", "Up to five pins can be open."));
                    break;
                case Feature.Scan:
                case Feature.CopyFull:
                    var sequence = selected.Action == Feature.CopyFull ? CaptureFiles.GetClipboardSequenceNumber() : 0;
                    void Copy(string text)
                    {
                        if (sequence == CaptureFiles.GetClipboardSequenceNumber()) Clipboard.SetText(text);
                        else ShowIndependentWords(image,text);
                    }
                    await RecognizeIndependent(image, style.English, selected.Action == Feature.CopyFull ? Copy : null);
                    break;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception)
        {
            if (!quitting) ShowIndependentText(L("截图操作未完成，请重试。", "Capture did not complete. Try again."));
        }
    }

    internal async Task RecognizeIndependent(BitmapSource image, bool english, Action<string>? copy,
        Func<BitmapSource, bool, CancellationToken, Task<string>>? recognize = null)
    {
        independentOcr?.Cancel();
        using var job = independentOcr = new CancellationTokenSource();
        try
        {
            string text = await (recognize ?? Snip.RecognizeAsync)(image, english, job.Token);
            if (quitting || job.IsCancellationRequested) return;
            if (string.IsNullOrWhiteSpace(text))
                ShowIndependentText(english ? "No text recognized." : "没有识别到文字。");
            else if (copy != null) copy(text);
            else ShowIndependentWords(image, text);
        }
        catch (Exception) when (job.IsCancellationRequested) { }
        finally { if (independentOcr == job) independentOcr = null; }
    }

    private void ShowIndependentText(string message)
    {
        var view = new Window
        {
            Title = Features.Name(Feature.Scan, appearance.English), Width = 440,
            Height = 155, MinWidth = 235, MinHeight = 135,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
            ShowInTaskbar = false, Topmost = true, FontSize = 14
        };
        CaptureEditor.SetSymbolTitle(view, Feature.Scan, view.Title);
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
        body.Children.Add(text);
        view.Content = body;
        view.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) view.Close(); };
        view.SourceInitialized += (_, _) => CaptureFrame.Exclude(view.Handle());
        view.Show();
    }
}
