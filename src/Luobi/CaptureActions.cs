using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

public partial class Desk
{
    private CancellationTokenSource? recognitionJob;

    private void CancelImageJob()
    {
        recognitionJob?.Cancel();
        recognitionJob = null;
    }

    private void ImageToolsClick(object sender, RoutedEventArgs e) => ImageMenu((Button)sender,null);
    private void CaptureMoreClick(object sender, RoutedEventArgs e) => ImageMenu((Button)sender,capture);
    private void MarkupClick(object sender, RoutedEventArgs e)
    {
        if (capture != null) EditPicture(capture);
    }

    private void ImageMenu(Button anchor,BitmapSource? source)
    {
        string L(string zh,string en) => appearance.English ? en : zh;
        var popup = new ContextMenu { PlacementTarget = anchor, Placement = PlacementMode.Bottom };
        void Add(string zh,string en,Action action)
        {
            var item = new MenuItem { Header = L(zh,en) };
            item.Click += (_,_) =>
            {
                popup.IsOpen = false;
                if (quitting || busy || (source != null && source != capture)) return;
                try { action(); }
                catch (Exception) { Inform("未能处理图片，请检查尺寸、文件或剪贴板。",true); }
            };
            popup.Items.Add(item);
        }

        if (source != null)
        {
            Add("识别二维码","Read QR code",() => DecodeImage(source,ReaderKind.Qr));
            Add("识别表格 · Markdown","Table to Markdown",() => DecodeImage(source,ReaderKind.Table));
            Add("增强识别 · PaddleOCR","Enhanced text · PaddleOCR",() => DecodeImage(source,ReaderKind.Paddle));
            Add("系统文字识别","System OCR",() => Reread(source));
            Add("保存 PNG…","Save PNG…",() => { if (CaptureFiles.Save(this,source)) Inform("图片已保存。"); });
        }
        else
        {
            Add("区域截图","Capture region",() => BeginScan());
            Add("窗口截图","Capture window",() => BeginScan(CaptureMode.Window));
            Add("整屏截图","Capture monitor",() => BeginScan(CaptureMode.Monitor));
            Add("延时 3 秒","3-second delay",() => BeginScan(CaptureMode.Delay));
        }
        Add("滚动长截图","Scrolling capture",() => BeginScan(CaptureMode.Scroll));
        Add("区域录屏和动图","Record video or animation",() => BeginScan(CaptureMode.Record));
        popup.Items.Add(new Separator());
        Add("全屏画板","Full-screen board",() => EditPicture(PictureTools.Blank(1920,1080),true));
        Add("打开图片…","Open image…",() =>
        {
            if (CaptureFiles.Open(this) is { } image) EditPicture(image);
        });
        Add("编辑剪贴板图片","Edit clipboard image",() => EditPicture(CaptureFiles.ClipboardImage()));
        Add("置顶剪贴板图片","Pin clipboard image",() => PinImage(CaptureFiles.ClipboardImage()));
        Add("置顶剪贴板文字","Pin clipboard text",() => PinImage(PictureTools.TextCard(
            Clipboard.GetText(),(Brush)Resources["Paper"],(Brush)Resources["Ink"])));
        if (pins.Count > 0)
        {
            popup.Items.Add(new Separator());
            foreach (var pin in pins)
            {
                if (pin.Picture.Source is not BitmapSource picture) continue;
                string title = $"{pins.IndexOf(pin)+1}   ·   {picture.PixelWidth} × {picture.PixelHeight}";
                Add("查看贴图 " + title,"Show pin " + title,() =>
                {
                    if (!pins.Contains(pin)) return;
                    if (!pin.IsVisible) pin.Show();
                    pin.Activate();
                });
                Add("编辑贴图 " + title,"Edit pin " + title,() =>
                {
                    if (pins.Contains(pin)) EditPicture(picture);
                });
            }
            Add("全部隐藏","Hide pins",() => { foreach (var p in pins) p.Hide(); });
            Add("全部显示","Show pins",() => { foreach (var p in pins) p.Show(); });
            Add("全部关闭","Close all pins",() => { foreach (var p in pins.ToArray()) p.Close(); });
        }
        popup.IsOpen = true;
    }

    private async void Reread(BitmapSource source)
    {
        if (!busy && !quitting && source == capture) await ReadCapture(source);
    }

    private async void EditPicture(BitmapSource source,bool board = false)
    {
        if (busy || quitting || studio != null) return;
        CancelImageJob();
        Voice.Cancel();
        StopFollowing();
        CancelTyping();
        BitmapSource? result = null;
        busy = true;
        try
        {
            var editor = new CaptureEditor(this,source,appearance,board);
            editor.ShowDialog();
            if (editor.Output is not { } edited || quitting || !IsVisible) return;
            if (editor.PinOutput && PinImage(edited) != null) return;
            result = edited;
        }
        catch (Exception) { if (!quitting) Inform("未能处理图片，请检查尺寸、文件或剪贴板。",true); }
        finally { busy = false; }
        if (result != null && !quitting) await ReadCapture(result);
    }

    internal enum ReaderKind { Qr, Paddle, Table }

    internal async void DecodeImage(BitmapSource source,ReaderKind reader)
    {
        if (source != capture || quitting) return;
        if (reader == ReaderKind.Paddle && !PaddleReader.Installed)
        {
            Inform("未安装增强识别组件，仍可使用系统识别。",true);
            return;
        }
        CancelImageJob();
        using var job = recognitionJob = new CancellationTokenSource();
        // Let the first system OCR finish if requested recognition fails.
        // A new drawer, selection or query change cancels this request.
        var previousQuery = Query.Text;
        int initialRevision = revision, start = Editor.SelectionStart, length = Editor.SelectionLength;
        Inform("正在本机处理图片…");
        bool Current() => !quitting && !job.IsCancellationRequested && Query.Text == previousQuery &&
            capture == source && IsVisible && initialRevision == revision &&
            start == Editor.SelectionStart && length == Editor.SelectionLength;
        try
        {
            string? result = reader switch
            {
                ReaderKind.Qr => await Task.Run(() => PictureTools.DecodeQr(source),job.Token),
                ReaderKind.Table => await Snip.ReadTableAsync(source,appearance.English),
                _ => await PaddleReader.ReadAsync(source,job.Token)
            };
            if (!Current()) return;
            if (string.IsNullOrWhiteSpace(result))
            {
                Inform(reader switch
                {
                    ReaderKind.Qr => "未发现二维码，原识别结果已保留。",
                    ReaderKind.Table => "未找到对齐的表格，请只框选表格区域。",
                    _ => "增强识别未返回文字，原结果已保留。"
                },true);
                return;
            }
            ShowWords(result,source);
            if (reader == ReaderKind.Qr) Inform("二维码内容仅作文字显示。");
            if (reader == ReaderKind.Table) Inform("已按首行表头生成 Markdown，请核对后复制全文。");
        }
        catch (Exception) { if (Current()) Inform("未能处理图片，请检查尺寸、文件或剪贴板。",true); }
        finally { if (recognitionJob == job) recognitionJob = null; }
    }
}

internal static class CaptureDelay
{
    internal static bool Wait(Appearance style)
    {
        var button = new Button { Padding = new Thickness(18,10,18,10), IsCancel = true };
        var window = new Window
        {
            ShowInTaskbar = false, WindowStyle = WindowStyle.None, Topmost = true, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, SizeToContent = SizeToContent.WidthAndHeight,
            Content = button
        };
        Palette.Apply(window,style);
        int seconds = 3;
        void Refresh() => button.Content = style.English ? $"Capture in {seconds}s   ·   Cancel" : $"{seconds} 秒后截图   ·   取消";
        Refresh();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_,_) => { if (--seconds == 0) window.DialogResult = true; else Refresh(); };
        timer.Start();
        try { return window.ShowDialog() == true; }
        finally { timer.Stop(); }
    }
}
