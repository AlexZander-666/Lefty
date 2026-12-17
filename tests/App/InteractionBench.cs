using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    // Only synthetic data. Time the UI thread, then check all exported pixels
    // outside the measured interval. One warm-up and one sample per process.
    private static void InteractionBench(Desk panel)
    {
        const int w = 3840, h = 2160;
        var bytes = new byte[w*h*3];
        new Random(53).NextBytes(bytes);
        var source = BitmapSource.Create(w,h,96,96,PixelFormats.Bgr24,null,bytes,w*3);
        source.Freeze();
        for (int run = 0; run < 2; run++)
        {
            long start = GC.GetAllocatedBytesForCurrentThread();
            var timer = Stopwatch.StartNew();
            for (int i = 0; i < 250; i++) panel.Fold();
            double fold = timer.Elapsed.TotalMilliseconds;
            var canvas = new SnipMarkup(source,false,() => {}) { Width = 960, Height = 540 };
            var picture = new RenderTargetBitmap(960,540,96,96,PixelFormats.Pbgra32);
            canvas.Select(MarkKind.Number);
            timer.Restart();
            for (int i = 0; i < 36; i++)
            {
                var p = new Point(80+600*(i%6),60+350*(i/6));
                canvas.Begin(p);
                canvas.End(p);
                canvas.Measure(new Size(960,540));
                canvas.Arrange(new Rect(0,0,960,540));
                canvas.UpdateLayout();
                picture.Render(canvas);
            }
            double preview = timer.Elapsed.TotalMilliseconds;
            canvas.Select(MarkKind.Mosaic);
            timer.Restart();
            canvas.Begin(new Point(25,30));
            canvas.End(new Point(940,540));
            double mosaic = timer.Elapsed.TotalMilliseconds;
            timer.Restart();
            var result = canvas.Render();
            double export = timer.Elapsed.TotalMilliseconds;
            long kb = (GC.GetAllocatedBytesForCurrentThread()-start)/1024;
            var pixels = new byte[w*h*4];
            result.CopyPixels(pixels,w*4,0);
            Console.WriteLine(FormattableString.Invariant($"bench,{run},{fold:F3},{preview:F3},{mosaic:F3},{export:F3},{kb},{Convert.ToHexString(SHA256.HashData(pixels))}"));
        }
    }
}
