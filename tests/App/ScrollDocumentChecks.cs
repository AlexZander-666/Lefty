using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using D = System.Drawing;
using Forms = System.Windows.Forms;

namespace Luobi;

internal static partial class Checks
{
    // A fixed navigation column, a moving rounded thumb and a changing
    // clock defeat whole-row equality even when all text is unchanged.
    private static async Task ScrollDocumentFixture()
    {
        const int width = 584, height = 392, header = 38, footer = 26, left = 98;
        const int body = height - header - footer, textWidth = width - left - 20;
        int[] steps = [37, 88, 102, 57, 149, 71, 121, 19];
        using var paper = new D.Bitmap(textWidth,body + steps.Sum());
        using var font = new D.Font("Microsoft YaHei UI",15,D.FontStyle.Regular,D.GraphicsUnit.Pixel);
        using (var g = D.Graphics.FromImage(paper))
        {
            g.Clear(D.Color.White);
            var random = new Random(1171);
            for (int y = 0; y < paper.Height; y += 27)
                g.DrawString($"实际排版 {y:0000}    {random.Next():x8}   Scroll {random.Next():x8}",font,
                    D.Brushes.Black,8,y);
        }
        using var frame = new D.Bitmap(width,height);
        using var document = new Forms.Form
        {
            StartPosition = Forms.FormStartPosition.CenterScreen, FormBorderStyle = Forms.FormBorderStyle.None,
            ShowInTaskbar = false, TopMost = true, ClientSize = frame.Size, BackgroundImage = frame,
            BackgroundImageLayout = Forms.ImageLayout.None
        };
        int offset = 0, index = 0;
        void Paint()
        {
            using (var g = D.Graphics.FromImage(frame))
            {
                g.Clear(D.Color.WhiteSmoke);
                g.DrawString($"Notes     09:{index:00}",font,D.Brushes.Black,12,8);
                for (int y = header; y < height-footer; y += 34)
                    g.DrawString($"目录 {y}",font,D.Brushes.Gray,8,y);
                g.DrawImageUnscaledAndClipped(paper,new D.Rectangle(left,header-offset,textWidth,body+offset));
                g.FillRectangle(D.Brushes.WhiteSmoke,left,0,textWidth,header);
                g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
                using var pen = new D.Pen(D.Color.Gray,8) { StartCap = D.Drawing2D.LineCap.Round, EndCap = D.Drawing2D.LineCap.Round };
                int top = header + 8 + offset / 3;
                g.DrawLine(pen,width-10,top,width-10,top+65);
            }
            document.Refresh();
        }
        document.MouseWheel += (_,e) =>
        {
            if (e.Delta >= 0 || index == steps.Length || Native.GetForegroundWindow() != document.Handle) return;
            offset += steps[index++];
            Paint();
        };
        document.Show();
        Paint();
        await Task.Delay(140);
        var region = document.RectangleToScreen(new D.Rectangle(D.Point.Empty,frame.Size));
        nint handle = document.Handle;
        void CheckArea(D.Rectangle area)
        {
            if (area != region || !Native.GetWindowRect(handle,out var bounds) ||
                !D.Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom).Contains(area))
                throw new InvalidOperationException();
            for (int y = area.Top; y < area.Bottom; y += 4)
                for (int x = area.Left; x < area.Right; x += 4)
                    if (WindowFromPoint(new D.Point(x,y)) != handle)
                        throw new InvalidOperationException("Document fixture obscured.");
        }
        BitmapSource Read(D.Rectangle area)
        {
            CheckArea(area);
            return Snip.Read(area);
        }
        byte[] Probe(D.Rectangle area, D.Rectangle bar)
        {
            CheckArea(area);
            return ScrollCapture.ProbeScreen(area,bar);
        }
        var result = ScrollCapture.RunAsync(region,Appearance.Default,Read,Probe,backgroundReader:true);
        try
        {
            var bar = Application.Current.Windows.OfType<ScrollCapture.Session>().Single();
            for (int step = 0; step <= steps.Length; step++)
            {
                if (step != 0)
                {
                    Expect(Native.GetForegroundWindow() == handle, "only the synthetic document receives the wheel");
                    SendControllerMessage(handle,0x020a,-120 << 16,((region.Top + 160) << 16) | ((region.Left + 210) & 0xffff));
                }
                for (int n = 0; n < 100 && bar.Views < step+1; n++) await Task.Delay(20);
                Expect(index == step && bar.Views == step+1 && bar.Notice.Length == 0,
                    $"document with sidebar and rounded thumb advances at step {step} ({bar.Notice})");
            }
            bar.Finish();
            var final = await result.WaitAsync(TimeSpan.FromSeconds(4));
            Expect(final?.PixelHeight == height + offset && final.PixelWidth == width,
                $"physical document height matches the sum of all {steps.Length} advances");
            var expected = new byte[3 * textWidth * paper.Height];
            var actual = new byte[expected.Length];
            Snip.FreezePixels(paper).CopyPixels(expected,3 * textWidth,0);
            final!.CopyPixels(new Int32Rect(left,header,textWidth,paper.Height),actual,3 * textWidth,0);
            Expect(actual.AsSpan().SequenceEqual(expected),
                $"all {textWidth} x {paper.Height} document pixels match across real captured seams");
        }
        finally { ScrollCapture.StopAll(); }

        // Replay in real time without waiting for a preview after each wheel
        // message. Finish immediately after the last step, as a user would.
        index = offset = 0;
        Paint();
        await Task.Delay(100);
        var continuous = ScrollCapture.RunAsync(region,Appearance.Default,Read,Probe,backgroundReader:true);
        try
        {
            var bar = Application.Current.Windows.OfType<ScrollCapture.Session>().Single();
            for (int n = 0; n < 100 && bar.Views == 0; n++) await Task.Delay(20);
            Expect(bar.Views == 1, "rapid scroll starts from the first visible screen");
            await Task.Delay(360); // start from the idle probe
            if (snapshots != null)
            {
                var view = (FrameworkElement)bar.Content;
                view.UpdateLayout();
                var image = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth),(int)Math.Ceiling(view.ActualHeight),
                    96,96,System.Windows.Media.PixelFormats.Pbgra32);
                image.Render(view);
                CaptureFiles.SaveTo(System.IO.Path.Combine(snapshots,"scroll-preview.png"),image);
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int step = 0; step < steps.Length; step++)
            {
                if (Native.GetForegroundWindow() != handle || !document.Visible)
                    throw new InvalidOperationException("Synthetic scroll target lost focus.");
                SendControllerMessage(handle,0x020a,-120 << 16,((region.Top + 160) << 16) | ((region.Left + 210) & 0xffff));
                if (step + 1 != steps.Length) await Task.Delay(70);
                Expect(index == step + 1 && bar.Notice.Length == 0, $"continuous wheel step {index} without false alarm");
            }
            long elapsed = watch.ElapsedMilliseconds;
            bar.Finish();
            for (int n = 0; n < 200 && !continuous.IsCompleted; n++) await Task.Delay(20);
            Expect(continuous.IsCompletedSuccessfully && (await continuous)?.PixelHeight == height + steps.Sum(),
                $"continuous scroll recovers the final screen without a confirmation ({elapsed} ms, {bar.Views} views)");
            var expected = new byte[3 * textWidth * paper.Height];
            var actual = new byte[expected.Length];
            Snip.FreezePixels(paper).CopyPixels(expected,3 * textWidth,0);
            (await continuous)!.CopyPixels(new Int32Rect(left,header,textWidth,paper.Height),actual,3 * textWidth,0);
            Expect(actual.AsSpan().SequenceEqual(expected),
                $"every pixel of the {textWidth} x {paper.Height} fast scroll matches the original document");
            if (snapshots != null)
                CaptureFiles.SaveTo(System.IO.Path.Combine(snapshots,"scroll-stitched.png"), (await continuous)!);
        }
        finally { ScrollCapture.StopAll(); }
    }
}
