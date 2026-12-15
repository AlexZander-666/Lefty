using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static class PaddleReader
{
    private static string ProgramPath => Path.Combine(AppContext.BaseDirectory,"ZephyrOCR","zephyr-ocr.exe");
    internal static bool Installed => File.Exists(ProgramPath);

    internal static Task<string> ReadAsync(BitmapSource image,CancellationToken cancel) => Task.Run(async () =>
    {
        PictureTools.CheckSize(image.PixelWidth,image.PixelHeight);
        if (image.PixelWidth > 8192 || image.PixelHeight > 8192) throw new InvalidDataException();
        var rgb = new FormatConvertedBitmap(image,PixelFormats.Rgb24,null,0);
        rgb.Freeze();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(TimeSpan.FromSeconds(45));
        using var worker = new Process
        {
            StartInfo = new ProcessStartInfo(ProgramPath)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                ArgumentList = { rgb.PixelWidth.ToString(),rgb.PixelHeight.ToString() }
            }
        };
        limit.Token.ThrowIfCancellationRequested();
        if (!worker.Start()) throw new InvalidOperationException();
        using var stop = limit.Token.Register(() =>
        {
            try { if (!worker.HasExited) worker.Kill(true); }
            catch (Exception) { }
        });
        var errors = worker.StandardError.BaseStream.CopyToAsync(Stream.Null);
        var output = worker.StandardOutput.ReadToEndAsync();
        int stride = rgb.PixelWidth*3;
        var row = new byte[stride*64];
        try
        {
            for (int y = 0; y < rgb.PixelHeight; y += 64)
            {
                int n = Math.Min(64,rgb.PixelHeight-y);
                rgb.CopyPixels(new System.Windows.Int32Rect(0,y,rgb.PixelWidth,n),row,stride,0);
                await worker.StandardInput.BaseStream.WriteAsync(row.AsMemory(0,n*stride),limit.Token);
            }
            worker.StandardInput.Close();
            await worker.WaitForExitAsync(limit.Token);
            await errors;
            var result = await output;
            if (worker.ExitCode != 0) throw new InvalidOperationException();
            return result.Trim();
        }
        finally
        {
            Array.Clear(row);
            if (!worker.HasExited) worker.Kill(true);
        }
    },cancel);
}
