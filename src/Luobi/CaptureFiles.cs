using System;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Luobi;

internal static class CaptureFiles
{
    internal static BitmapSource ClipboardImage()
    {
        var image = Clipboard.GetImage() ?? throw new InvalidDataException();
        PictureTools.CheckSize(image.PixelWidth,image.PixelHeight);
        var copy = new WriteableBitmap(image);
        copy.Freeze();
        return copy;
    }

    internal static BitmapSource? Open(Window owner)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "PNG, JPEG, BMP|*.png;*.jpg;*.jpeg;*.bmp",
            AddToRecent = false, CheckFileExists = true
        };
        if (dialog.ShowDialog(owner) != true) return null;
        using var stream = File.OpenRead(dialog.FileName);
        if (stream.Length > 100_000_000) throw new InvalidDataException();
        var decoder = BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
        if (decoder is not (PngBitmapDecoder or JpegBitmapDecoder or BmpBitmapDecoder)) throw new InvalidDataException();
        var first = decoder.Frames[0];
        PictureTools.CheckSize(first.PixelWidth,first.PixelHeight);
        var image = new WriteableBitmap(first);
        image.Freeze();
        return image;
    }

    internal static bool Save(Window owner, BitmapSource source, BitmapSource? second = null)
    {
        bool zip = second != null;
        var dialog = new SaveFileDialog
        {
            AddToRecent = false, AddExtension = true, OverwritePrompt = true,
            FileName = "Zephyr-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"),
            DefaultExt = zip ? ".zip" : ".png", Filter = zip ? "ZIP|*.zip" : "PNG|*.png"
        };
        if (dialog.ShowDialog(owner) != true) return false;
        SaveTo(dialog.FileName,source,second);
        return true;
    }

    internal static void SaveTo(string path, BitmapSource source, BitmapSource? second = null)
    {
        // Only an explicit export reaches disk. Stage the finished pixels beside
        // the destination so a failed encode cannot truncate an existing PNG.
        bool replace = File.Exists(path);
        var stage = Path.Combine(Path.GetDirectoryName(path)!,Path.GetRandomFileName());
        var output = new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        try
        {
            using (output)
            {
                if (second != null) WriteSplit(output,source,second);
                else WritePng(output,source);
            }
            if (replace) File.Replace(stage,path,null);
            else File.Move(stage,path);
        }
        catch
        {
            File.Delete(stage);
            throw;
        }
    }

    internal static void WriteSplit(Stream stream, BitmapSource first, BitmapSource second)
    {
        using var archive = new ZipArchive(stream,ZipArchiveMode.Create,true);
        // WPF's PNG encoder requires a seekable stream. Reuse one buffer
        // across both entries. The ZIP itself is streamed to the export.
        using var buffer = new MemoryStream();
        int i = 0;
        foreach (var part in new[] { first, second })
        {
            using var item = archive.CreateEntry($"{++i}.png",CompressionLevel.NoCompression).Open();
            buffer.SetLength(0);
            WritePng(buffer,part);
            buffer.WriteTo(item);
        }
    }

    internal static void WritePng(Stream stream, BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        encoder.Save(stream);
    }
}
