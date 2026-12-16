using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace Luobi;

public partial class Desk
{
    private CancellationTokenSource? recognitionJob;

    private void CancelImageJob()
    {
        recognitionJob?.Cancel();
        recognitionJob = null;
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
            if (reader == ReaderKind.Qr && !await FeaturePackages.EnsureAsync(this, appearance, Feature.Qr, job.Token))
            {
                if (Current()) ClearStatus();
                return;
            }
            if (!Current()) return;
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
            ClearStatus();
        }
        catch (Exception) { if (Current()) Inform("未能处理图片，请检查尺寸、文件或剪贴板。",true); }
        finally { if (recognitionJob == job) recognitionJob = null; }
    }
}
