using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static class Wordmark
{
    // The desktop wordmark fits exactly in a 28 × 12 cell grid at 2×.
    // The acute accent and descenders are part of the lettering.
    public static ImageBrush Mask { get; } = Bitmap(
    [
        "         ##                 ",
        "        ##    ###           ",
        "##           ##   ##        ",
        "##     ###   ##   ##  ##  ##",
        "##    ## ## #### #### ##  ##",
        "##    #####  ##   ##  ##  ##",
        "##    ##     ##   ##  ##  ##",
        "##### ## ##  ##   ##  ##  ##",
        "#####  ###   ##   ###  #####",
        "                          ##",
        "                      ##  ##",
        "                       #### "
    ]);

    public static BitmapSource Bolt { get; } = LoadIcon();

    private static BitmapSource LoadIcon()
    {
        // The multi-resolution icon contains hand-tuned small frames.
        var decoder = new IconBitmapDecoder(new System.Uri("pack://application:,,,/Luobi.ico"),
            BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
        BitmapFrame selected = decoder.Frames[0];
        foreach (var frame in decoder.Frames)
            if (System.Math.Abs(frame.PixelWidth-24) < System.Math.Abs(selected.PixelWidth-24)) selected = frame;
        selected.Freeze();
        return selected;
    }

    private static ImageBrush Bitmap(string[] rows)
    {
        int width = rows[0].Length;
        var pixels = new byte[width*rows.Length*4];
        for (int y = 0; y < rows.Length; y++)
        for (int x = 0; x < rows[y].Length; x++)
            if (rows[y][x] == '#') pixels[(y*width+x)*4+3] = 255;
        var image = BitmapSource.Create(width, rows.Length, 96, 96, PixelFormats.Pbgra32, null, pixels, width*4);
        image.Freeze();
        var mask = new ImageBrush(image) { Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(mask,BitmapScalingMode.NearestNeighbor);
        mask.Freeze();
        return mask;
    }
}
