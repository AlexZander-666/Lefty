using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static class AvatarPortrait
{
    private const int Size = 256;

    internal static BitmapSource Decode(string path)
    {
        path = Path.GetFullPath(path);
        if (path.StartsWith(@"\\", StringComparison.Ordinal) ||
            new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
            throw new InvalidDataException();
        using var stream = File.OpenRead(path);
        if (stream.Length > 16 * 1024 * 1024) throw new InvalidDataException();
        int first = stream.ReadByte(), second = stream.ReadByte();
        stream.Position = 0;
        const BitmapCreateOptions options = BitmapCreateOptions.IgnoreColorProfile;
        BitmapDecoder decoder = (first, second) switch
        {
            (137, 80) => new PngBitmapDecoder(stream, options, BitmapCacheOption.None),
            (255, 216) => new JpegBitmapDecoder(stream, options, BitmapCacheOption.None),
            _ => throw new InvalidDataException()
        };
        return Normalize(decoder.Frames[0]);
    }

    private static BitmapSource Normalize(BitmapSource image)
    {
        int width = image.PixelWidth, height = image.PixelHeight;
        PictureTools.CheckSize(width, height);
        if (Math.Max(width, height) > 8192) throw new InvalidDataException();
        int side = Math.Min(width, height);
        if (width != height)
            image = new CroppedBitmap(image, new Int32Rect((width - side) / 2, (height - side) / 2, side, side));
        if (side != Size)
            image = new TransformedBitmap(image, new ScaleTransform((double)Size / side, (double)Size / side));

        // Keep only the avatar pixels. Drop the decoder, source metadata, thumbnail and original DPI.
        var pixels = new byte[Size * Size * 4];
        new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0).CopyPixels(pixels, Size * 4, 0);
        var portrait = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Pbgra32, null, pixels, Size * 4);
        portrait.Freeze();
        return portrait;
    }

    internal static void Save(BitmapSource image, string file)
    {
        var portrait = Normalize(image);
        file = Path.GetFullPath(file);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        CaptureFiles.SaveTo(file, portrait);
    }

    internal static BitmapSource? Load(string file)
    {
        try { return Decode(file); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or NotSupportedException or FormatException
            or OverflowException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
