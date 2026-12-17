using System;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Luobi;

internal static class CaptureFiles
{
    // Keep the conventional bitmap for Win32 paste targets. Also supply the
    // original alpha in PNG form for editors that otherwise flatten it to black.
    private static MemoryStream? EncodeAlpha(BitmapSource image)
    {
        PictureTools.CheckSize(image.PixelWidth, image.PixelHeight);
        if (image.Format == System.Windows.Media.PixelFormats.Pbgra32 ||
            image.Format == System.Windows.Media.PixelFormats.Bgra32)
        {
            var png = new MemoryStream();
            WritePng(png, image);
            png.Position = 0;
            return png;
        }
        return null;
    }

    private static DataObject Payload(BitmapSource image, MemoryStream? png)
    {
        var data = new DataObject();
        data.SetImage(image);
        if (png != null) data.SetData("PNG", png, false);
        return data;
    }

    internal static DataObject ImageData(BitmapSource image) => Payload(image, EncodeAlpha(image));

    // Only frozen pixels cross threads. OLE and the final publish stay on the
    // dispatcher. Plain BGR desktop captures require no extra conversion.
    internal static async Task<DataObject> PrepareImageAsync(BitmapSource image)
    {
        if (!image.IsFrozen || image.Format == System.Windows.Media.PixelFormats.Bgr24)
            return ImageData(image);
        return Payload(image, await Task.Run(() => EncodeAlpha(image)));
    }

    [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();

    internal static async Task<bool> CopyImageAsync(BitmapSource image, Func<uint>? readSequence = null,
        Action<DataObject>? publish = null)
    {
        readSequence ??= GetClipboardSequenceNumber;
        var before = readSequence();
        var data = await PrepareImageAsync(image);
        if (before != readSequence()) return false;
        if (publish == null) Clipboard.SetDataObject(data,true);
        else publish(data);
        return true;
    }

    internal static void CopyImage(BitmapSource image) => Clipboard.SetDataObject(ImageData(image), true);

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
            AddToRecent = false, AddExtension = true, OverwritePrompt = true, RestoreDirectory = true,
            FileName = "Lefty-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"),
            DefaultExt = zip ? ".zip" : ".png", Filter = zip ? "ZIP|*.zip" : "PNG|*.png"
        };
        if (dialog.ShowDialog(owner) != true) return false;
        SaveTo(dialog.FileName,source,second);
        return true;
    }

    internal static void SaveTo(string path, BitmapSource source, BitmapSource? second = null)
    {
        if (!Path.GetExtension(path).Equals(second == null ? ".png" : ".zip", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(path).Contains(':') || Directory.Exists(path))
            throw new InvalidDataException();
        // Only an explicit export reaches disk. Stage the finished pixels beside
        // the destination so a failed encode cannot truncate an existing PNG.
        bool replace = File.Exists(path);
        if (replace && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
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
