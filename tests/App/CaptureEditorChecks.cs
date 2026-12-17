using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static async System.Threading.Tasks.Task CaptureEditorChecks(Desk panel)
    {
        var white = PictureTools.Blank(320,180);
        var noise = new byte[1024 * 768 * 3];
        new Random(42).NextBytes(noise);
        var photo = BitmapSource.Create(1024,768,96,96,PixelFormats.Bgr24,null,noise,3072);
        photo.Freeze();
        CaptureFiles.WriteSplit(System.IO.Stream.Null,white,white);
        long beforeSplit = GC.GetAllocatedBytesForCurrentThread();
        CaptureFiles.WriteSplit(System.IO.Stream.Null,photo,photo);
        long splitBytes = GC.GetAllocatedBytesForCurrentThread() - beforeSplit;
        Expect(splitBytes < 15 * 1024 * 1024, $"split reuses a seekable PNG buffer ({splitBytes} bytes)");
        var history = new CaptureHistory(white);
        var live = new System.Collections.Generic.List<Point> { new Point(15,15), new Point(75,75) };
        history.Mark(new CaptureMark(MarkKind.Pen,Colors.Black,6,live,""));
        live.Clear();
        Expect(PictureTools.ColorAt(history.Render(),45,45) == Colors.Black,"finished pen stroke survives release of live points");
        history.Undo();
        var mask = new CaptureMark(MarkKind.Mask, Colors.Red, 4, new[] { new Point(90,90), new Point(10,10) }, "");
        var previewEditor = new CaptureEditor(panel,white,Appearance.Default);
        previewEditor.Commit(mask);
        Expect(previewEditor.BaseImage == white, "a vector edit keeps its original preview bitmap");
        previewEditor.Commit(mask with { Kind = MarkKind.Mosaic, Points = new[] { new Point(150,30), new Point(240,70) } });
        Expect(previewEditor.BaseImage != white && PictureTools.ColorAt(previewEditor.BaseImage,45,45) == Colors.Black,
            "a raster edit includes all preceding vector redactions");
        previewEditor.Close();
        history.Mark(mask);
        var folder = System.IO.Directory.CreateTempSubdirectory("Lefty-export-");
        try
        {
            string path = System.IO.Path.Combine(folder.FullName,"合成.png");
            CaptureFiles.SaveTo(path,white);
            using (var locked = System.IO.File.OpenRead(path))
            {
                try { CaptureFiles.SaveTo(path,history.Render()); }
                catch (System.IO.IOException) { }
            }
            Expect(folder.GetFiles().Length == 1 &&
                PictureTools.ColorAt(CapturePin.Decode(System.IO.File.ReadAllBytes(path)),45,45) == Colors.White,
                "locked export retains the old file and removes incomplete output");
            CaptureFiles.SaveTo(path,history.Render());
            Expect(PictureTools.ColorAt(CapturePin.Decode(System.IO.File.ReadAllBytes(path)),45,45) == Colors.Black,
                "confirmed overwrite saves the flattened mask");
            string split = System.IO.Path.Combine(folder.FullName,"split.zip");
            var composite = history.Render();
            CaptureFiles.SaveTo(split,new CroppedBitmap(composite,new Int32Rect(0,0,100,180)),
                new CroppedBitmap(composite,new Int32Rect(100,0,220,180)));
            using var archive = System.IO.Compression.ZipFile.OpenRead(split);
            using var entry = archive.GetEntry("1.png")!.Open();
            using var first = new System.IO.MemoryStream();
            entry.CopyTo(first);
            var decoded = CapturePin.Decode(first.ToArray());
            Expect(decoded.PixelWidth == 100 && PictureTools.ColorAt(decoded,45,45) == Colors.Black &&
                archive.GetEntry("2.png")!.Length > 0, "split saves only its crop and preserves mask pixels");
        }
        finally { folder.Delete(true); }
        Expect(PictureTools.ColorAt(history.Render(), 45,45) == Colors.Black &&
            PictureTools.ColorAt(white,45,45) == Colors.White, "opaque mask flattens without changing source");
        using (var output = new System.IO.MemoryStream())
        {
            CaptureFiles.WritePng(output,history.Render());
            var exported = CapturePin.Decode(output.ToArray());
            Expect(PictureTools.ColorAt(exported,45,45) == Colors.Black && PictureTools.ColorAt(exported,110,110) == Colors.White,
                "PNG contains flattened redaction and unmodified outside pixels");
        }
        history.Undo();
        Expect(history.Render() == white && history.CanRedo, "undo restores original pixels");
        history.Redo();
        history.Replace(PictureTools.Crop(history.Render(), new Rect(9,9,20,30)));
        Expect(history.Render().PixelWidth == 20 && history.Render().PixelHeight == 30, "crop rendered image");
        history.Undo();
        history.Mark(mask with { Kind = MarkKind.Arrow });
        Expect(!history.CanRedo && history.Render().PixelWidth == 320, "new mark after undo discards redo");
        foreach (var kind in Enum.GetValues<MarkKind>())
        {
            var editor = new CaptureHistory(white);
            editor.Mark(mask with { Kind = kind, Text = "1" });
            Expect(editor.Render().IsFrozen, "immutable output for " + kind);
        }
        var stroke = SnowStroke.Filter(Enumerable.Range(0,121).Select(x => new Point(x,x % 2 == 0 ? 1 : -1)).ToArray());
        Expect(stroke[^1] == new Point(120,1) && stroke.Skip(14).SkipLast(1).Max(p => Math.Abs(p.Y)) < .35,
            "Snow stroke reduces pointer jitter and keeps the endpoint");
        var qr = new ZXing.BarcodeWriterPixelData { Format = ZXing.BarcodeFormat.QR_CODE,
            Options = new ZXing.Common.EncodingOptions { Width = 192, Height = 192 } }.Write("https://example.invalid/test");
        var code = BitmapSource.Create(192,192,96,96,PixelFormats.Bgra32,null,qr.Pixels,192*4);
        Expect(PictureTools.DecodeQr(code) == "https://example.invalid/test" && PictureTools.DecodeQr(white) == null,
            "decode QR as inert text and reject a blank image");
        using (var output = new System.IO.MemoryStream())
        {
            CaptureFiles.WriteSplit(output,white,history.Render());
            output.Position = 0;
            using var zip = new System.IO.Compression.ZipArchive(output);
            Expect(zip.Entries.Count == 2 && zip.Entries.All(e => e.Length > 0 && e.FullName.EndsWith(".png")),
                "split export contains two PNG images");
        }
        var sample = CapturePin.Decode(Sample());
        var longImage = ScrollCapture.Join(ScrollCapture.Join(sample,PictureTools.Blank(720,3895),true),sample,true);
        var pieces = await Snip.RecognizeAsync(longImage,true);
        int match = pieces.IndexOf("Resolve",StringComparison.OrdinalIgnoreCase);
        Expect(match >= 0 && pieces.LastIndexOf("Resolve",StringComparison.OrdinalIgnoreCase) > match,
            "system OCR covers two long image tiles");
        if (PaddleReader.Installed)
        {
            var words = await PaddleReader.ReadAsync(CapturePin.Decode(Sample()),default);
            Expect(words.Contains("Resolve", StringComparison.OrdinalIgnoreCase), "optional PaddleOCR reads synthetic RGB via stdin");
        }
        var draft = panel.Editor.Text;
        code.Freeze();
        panel.ShowWords("old",code);
        panel.DecodeImage(code,Desk.ReaderKind.Qr);
        panel.Fold();
        await System.Threading.Tasks.Task.Delay(100);
        Expect(panel.PicturePreview.Source == null && !panel.IsVisible && panel.Editor.Text == draft,
            "dismissed QR does not reopen the drawer, retain preview or change the draft");
        panel.Reveal();
        foreach (bool english in new[] { false, true })
        {
            var compact = new CaptureEditor(panel, longImage, Appearance.Default with { English = english });
            compact.Width = compact.MinWidth;
            compact.Height = compact.MinHeight;
            compact.Show();
            try
            {
                compact.UpdateLayout();
                double fit = compact.ImageBounds.Height;
                Expect(compact.Title.Length == 0 && compact.Icon is DrawingImage &&
                    AutomationProperties.GetName(compact) == (english ? "Lefty · Annotate" : "左助 · 图片标注"),
                    "the annotation window uses a monochrome vector caption with a localized accessible title");
                Expect(fit >= 90 && compact.Zoom.IsVisible && compact.Zoom.TranslatePoint(new Point(), compact).Y +
                    compact.Zoom.ActualHeight <= compact.ActualHeight, "compact editor reserves space for long captures and zoom");
                void Toggle()
                {
                    compact.Zoom.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    compact.UpdateLayout();
                }
                Toggle();
                Expect(Math.Abs(compact.ImageBounds.Height - longImage.PixelHeight) < 1, "view the entire long capture at original scale");
                Toggle();
                Expect(Math.Abs(compact.ImageBounds.Height - fit) < 1, "long capture returns to fit without resizing the editor");
                if (snapshots != null) SaveCaptureEditor(compact, english ? "en-long" : "zh-long");
            }
            finally { compact.Close(); }
        }
        var background = PictureTools.Blank(860,480);
        foreach (bool english in new[] { false,true })
        foreach (var theme in new[] { Appearance.Default, Appearance.Default with { Dark = true }, Appearance.Default with { Ivory = true } })
        {
            var style = theme with { English = english };
            var window = new CaptureEditor(panel, background, style);
            window.Commit(new CaptureMark(MarkKind.Text,Colors.Black,12,new[] { new Point(100,120) },"Lefty"));
            window.Commit(new CaptureMark(MarkKind.Highlight,Colors.Gold,4,new[] { new Point(90,127), new Point(240,169) },""));
            window.Commit(new CaptureMark(MarkKind.Arrow,Colors.IndianRed,5,new[] { new Point(435,226), new Point(260,160) },""));
            window.Commit(new CaptureMark(MarkKind.Number,Colors.IndianRed,7,new[] { new Point(465,238) },"1"));
            if (style.Ivory) { window.Width = 480; window.Height = 525; }
            window.Show();
            window.UpdateLayout();
            var view = (DockPanel)window.Content;
            var toolbar = (StackPanel)((ScrollViewer)view.Children[0]).Content;
            var commands = toolbar.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<Button>())
                .Concat(((Panel)view.Children[1]).Children.OfType<Button>()).Append(window.Zoom).ToArray();
            var inks = commands.Select(b => b.Content).OfType<Border>()
                .Select(b => b.Background).OfType<SolidColorBrush>().Select(b => b.Color).ToArray();
            Expect(commands.Length >= 31 && commands.All(b => b.ToolTip is string { Length: > 0 } &&
                AutomationProperties.GetName(b).Length > 0 &&
                (b.ContentTemplate != null || b.Content is not string caption || caption.Length <= 2)) &&
                inks.SequenceEqual(SnipMarkup.InkPalette) && inks.Distinct().Count() == 16,
                "the bilingual editor uses labeled symbols and the same 16 inks as inline capture");
            Expect(window.SampleAt(new Point(347,193)) == Colors.IndianRed,
                "sampling a finished arrow retains all three color channels");
            if (style.English) EnglishSurface(window, "capture editor");
            Expect(window.ImageBounds.Width > 0 && window.ImageBounds.Height > 0 && window.ImageBounds.Right <= window.ActualWidth &&
                window.ImageBounds.Bottom <= window.ActualHeight, "capture editor canvas fits each theme");
            if (snapshots != null) SaveCaptureEditor(window, (english ? "en-" : "zh-") + (style.Dark ? "dark" : style.Ivory ? "ivory" : "light"));
            window.Close();
            Expect(window.Output == null, "dismiss editor without mutating selection");
        }
    }

    private static void SaveCaptureEditor(Window window, string suffix)
    {
        var bitmap = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight,96,96,PixelFormats.Pbgra32);
        bitmap.Render(window);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = System.IO.File.Create(System.IO.Path.Combine(snapshots!, "editor-" + suffix + ".png"));
        encoder.Save(file);
    }
}
