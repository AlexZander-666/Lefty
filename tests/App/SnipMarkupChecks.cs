using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static void SnipMarkupChecks()
    {
        var source = PictureTools.Blank(320,180);
        int updates = 0;
        var markup = new SnipMarkup(source,false,() => updates++) { Width = 160, Height = 90 };
        Expect(!markup.IsHitTestVisible && !markup.HasEdits && markup.Render() == source,
            "an idle inline editor leaves selection gestures and original pixels intact");
        markup.Select(MarkKind.Mask);
        markup.Begin(new Point(60,60));
        markup.End(new Point(16,16));
        markup.Measure(new Size(160,90));
        markup.Arrange(new Rect(0,0,160,90));
        markup.UpdateLayout();
        var scaled = new RenderTargetBitmap(160,90,96,96,PixelFormats.Pbgra32);
        scaled.Render(markup);
        Expect(markup.IsHitTestVisible && markup.CanUndo && markup.HasEdits &&
            PictureTools.ColorAt(scaled,20,20) == Colors.Black && PictureTools.ColorAt(scaled,40,40) == Colors.White &&
            PictureTools.ColorAt(markup.Render(),40,40) == Colors.Black && PictureTools.ColorAt(source,40,40) == Colors.White,
            "scaled inline preview and full-resolution export agree on the bounds of a reverse drag");

        markup.Select(MarkKind.Mosaic);
        markup.Begin(new Point(10,10));
        markup.End(new Point(38,38));
        var mosaic = markup.Render();
        Expect(mosaic.IsFrozen && PictureTools.ColorAt(mosaic,18,18).R is > 0 and < 255 &&
            PictureTools.ColorAt(mosaic,45,45) == Colors.Black && PictureTools.ColorAt(mosaic,5,5) == Colors.White,
            "inline mosaic samples the composite and changes only its selected region");
        markup.Undo();
        Expect(markup.CanRedo && PictureTools.ColorAt(markup.Render(),18,18) == Colors.Black,
            "undo inline mosaic preserves earlier marks");
        markup.Redo();
        Expect(markup.Render() == mosaic, "redo restores the inline mosaic");
        markup.Undo();
        markup.Undo();
        Expect(!markup.HasEdits && markup.Render() == source, "inline undo restores the frozen crop");
        markup.Select(MarkKind.Mask);
        markup.Begin(new Point(20,20));
        markup.MoveTo(new Point(52,80));
        markup.End(new Point(42,42));
        markup.Begin(new Point(100,100));
        markup.MoveTo(new Point(150,150));
        markup.End(new Point(125,125));
        var masks = markup.Render();
        markup.Undo();
        var firstMask = markup.Render();
        Expect(PictureTools.ColorAt(masks,110,110) == Colors.Black &&
            PictureTools.ColorAt(masks,70,70) == Colors.White &&
            PictureTools.ColorAt(firstMask,30,30) == Colors.Black &&
            PictureTools.ColorAt(firstMask,110,110) == Colors.White,
            "a new drag cannot change committed points or undo history");
        markup.Undo();

        markup.Select(MarkKind.Text);
        markup.Ink = Colors.Red;
        markup.Begin(new Point(12,12));
        markup.Label.Text = "左助 Lefty";
        Expect(InputMethod.GetIsInputMethodEnabled(markup.Label) && markup.HasEdits &&
            markup.HandleKey(Key.ImeProcessed,ModifierKeys.None) && markup.HandleKey(Key.S,ModifierKeys.None) &&
            markup.HandleKey(Key.C,ModifierKeys.Control) && !markup.HandleKey(Key.S,ModifierKeys.Control),
            "inline bilingual text owns typing and clipboard shortcuts but permits saving");
        var output = markup.Render();
        var pixels = new byte[output.PixelWidth * output.PixelHeight * 4];
        output.CopyPixels(pixels,output.PixelWidth * 4,0);
        int red = 0;
        for (int i = 0; i < pixels.Length; i += 4)
            if (pixels[i+2] > 220 && pixels[i+1] < 80) red++;
        Expect(red > 20 && !markup.CanRedo && markup.Label.Visibility == Visibility.Collapsed &&
            !markup.HandleKey(Key.S,ModifierKeys.None), "export commits a pending inline label and restores shortcuts");
        markup.Undo();
        Expect(markup.Render() == source, "exporting text creates a single undo step");
        markup.Select(MarkKind.Pen);
        markup.Ink = Colors.Blue;
        markup.Begin(new Point(12,12));
        markup.MoveTo(new Point(45,45));
        markup.Ink = Colors.Red;
        markup.End(new Point(65,65));
        markup.Select(null);
        Expect(!markup.IsHitTestVisible && markup.HasEdits && updates > 0 &&
            PictureTools.ColorAt(markup.Render(),35,35) == Colors.Red,
            "deselecting a tool keeps the completed stroke and refreshes the toolbar");
    }
}
