using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static void SnipMarkupChecks()
    {
        var source = PictureTools.Blank(320,180);
        CheckPatchPixels();
        int updates = 0;
        var markup = new SnipMarkup(source,false,() => updates++) { Width = 160, Height = 90 };
        static bool Gray(Color c) => c.R == c.G && c.G == c.B;
        Expect(markup.Ink == Color.FromRgb(238,66,64) && SnipMarkup.InkPalette.Contains(Colors.Gold) &&
            SnipMarkup.InkPalette.Contains(Colors.SpringGreen) && SnipMarkup.InkPalette.Contains(Colors.DeepSkyBlue) &&
            SnipMarkup.InkPalette.Count(Gray) >= 7, "annotations start in red and offer color and grayscale inks");
        Expect(!markup.IsHitTestVisible && !markup.HasEdits && markup.Render() == source,
            "an idle inline editor leaves selection gestures and original pixels intact");

        var stripes = PictureTools.Paint(15,15,dc =>
        {
            dc.DrawRectangle(Brushes.Black,null,new Rect(0,0,15,15));
            dc.DrawRectangle(Brushes.White,null,new Rect(0,0,14,14));
        });
        var tiled = PictureTools.Obscure(stripes,new Rect(0,0,15,15),14,false);
        Expect(PictureTools.ColorAt(tiled,13,13) == Colors.White && PictureTools.ColorAt(tiled,14,13) == Colors.Black,
            "a partial mosaic tile at the edge does not stretch over the preceding tile");

        var steps = new CaptureHistory(source);
        var step = new CaptureMark(MarkKind.Number,Colors.Red,4,new[] { new Point(319,179) },"1");
        steps.Mark(step);
        Expect(steps.NextNumber == 2 && PictureTools.ColorAt(steps.Render(),150,80) == Colors.White &&
            PictureTools.ColorAt(steps.Render(),296,162) == Colors.Red,
            "step numbers retain the chosen ink and stay inside the selected image at its edges");
        steps.Undo();
        steps.Mark(step with { Kind = MarkKind.Arrow, Points = new[] { new Point(8,8), new Point(8,8) } });
        Expect(steps.CanRedo && steps.NextNumber == 1 && steps.Render() == source,
            "an empty arrow gesture preserves redo and does not consume a step number");
        steps.Redo();
        Expect(steps.NextNumber == 2, "redo restores the next step number");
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
        var frame = (Canvas)markup.Label.Parent;
        Expect(markup.Ink == Colors.Red && markup.Label.Foreground is SolidColorBrush text && text.Color == Colors.Red &&
            markup.Label.CaretBrush is SolidColorBrush caret && Gray(caret.Color) &&
            markup.Label.SelectionBrush is SolidColorBrush selection && Gray(selection.Color) &&
            frame.Children.OfType<Border>().Count(b => b.Visibility == Visibility.Visible) == 2 &&
            frame.Children.OfType<Border>().All(b => b.Background is SolidColorBrush { Opacity: 1 } bg && Gray(bg.Color) &&
                (b.BorderBrush == null || b.BorderBrush is SolidColorBrush border && Gray(border.Color))),
            "colored text keeps its monochrome selection, caret, drag handle and outline");
        Expect(InputMethod.GetIsInputMethodEnabled(markup.Label) && markup.HasEdits &&
            markup.HandleKey(Key.ImeProcessed,ModifierKeys.None) && markup.HandleKey(Key.S,ModifierKeys.None) &&
            markup.HandleKey(Key.C,ModifierKeys.Control) && !markup.HandleKey(Key.S,ModifierKeys.Control),
            "inline bilingual text owns typing and clipboard shortcuts but permits saving");
        var output = markup.Render();
        var pixels = new byte[output.PixelWidth * output.PixelHeight * 4];
        output.CopyPixels(pixels,output.PixelWidth * 4,0);
        int inkPixels = 0;
        for (int i = 0; i < pixels.Length; i += 4)
            if (pixels[i] < 100 && pixels[i+1] < 100 && pixels[i+2] == 255) inkPixels++;
        Expect(inkPixels > 20 && !markup.CanRedo && markup.Label.Visibility == Visibility.Collapsed &&
            !markup.HandleKey(Key.S,ModifierKeys.None), "export commits a pending inline label and restores shortcuts");
        markup.Undo();
        Expect(markup.Render() == source, "exporting text creates a single undo step");
        markup.Ink = Colors.Black;
        markup.Begin(new Point(318,178));
        double rightStart = System.Windows.Controls.Canvas.GetLeft(markup.Label);
        Expect(!markup.Label.CanUndo, "a new label cannot undo into the previous annotation");
        markup.Label.Text = "在选区边缘标注长文本 Lefty notes near the edge";
        Expect(System.Windows.Controls.Canvas.GetLeft(markup.Label) == rightStart,
            "typing near the right edge keeps the first character at a stable x coordinate");
        Expect(System.Windows.Controls.Canvas.GetTop(markup.Label) < 136 &&
            markup.Label.TextWrapping == TextWrapping.Wrap, "long inline text wraps upward at the bottom edge");
        var wrapped = markup.Render();
        wrapped.CopyPixels(pixels,wrapped.PixelWidth * 4,0);
        int first = int.MaxValue, last = -1;
        for (int i = 0; i < pixels.Length; i += 4)
            if (pixels[i] == pixels[i+1] && pixels[i+1] == pixels[i+2] && pixels[i] < 100)
            {
                first = Math.Min(first,i / 4 / wrapped.PixelWidth);
                last = i / 4 / wrapped.PixelWidth;
            }
        Expect(last - first > 30 && last < wrapped.PixelHeight - 1, "both lines of the label survive export");
        markup.Undo();
        markup.Begin(new Point(318,178));
        markup.Label.Text = "This_is_a_long_name_without_any_spaces_for_wrapping";
        Expect(System.Windows.Controls.Canvas.GetTop(markup.Label) < 136, "a long identifier wraps without ellipsis");
        markup.Undo();
        markup.Begin(new Point(18,15));
        markup.Label.Text = "First line";
        markup.Label.CaretIndex = markup.Label.Text.Length;
        Expect(markup.TextCommand(Key.Enter,ModifierKeys.Shift) && markup.Label.Text.EndsWith("\r\n") &&
            markup.Label.Visibility == Visibility.Visible, "Shift+Enter adds a line without committing");
        markup.Label.SelectedText = "第二行";
        markup.Label.Select(0,5);
        markup.MoveLabel(new Point(70,30));
        Expect(markup.Label.SelectedText == "First" && markup.TextCommand(Key.Enter,ModifierKeys.None) &&
            markup.Label.Visibility == Visibility.Collapsed, "dragging preserves text selection and Enter places the label");
        var multiline = markup.Render();
        multiline.CopyPixels(pixels,multiline.PixelWidth * 4,0);
        bool HasInk(int low, int high)
        {
            for (int y = low; y < high; y++)
            for (int x = 70; x < 180; x++)
            {
                int i = (y*320 + x)*4;
                if (pixels[i] == pixels[i+1] && pixels[i+1] == pixels[i+2] && pixels[i] < 100) return true;
            }
            return false;
        }
        Expect(HasInk(30,53) && HasInk(58,90), "both lines render at the moved image coordinates");
        markup.Undo();
        markup.Begin(new Point(12,12));
        markup.Label.Text = "cancel";
        Expect(markup.TextCommand(Key.Escape,ModifierKeys.None) && !markup.HasEdits && markup.CanRedo &&
            markup.Render() == source, "Esc discards only the new label and preserves the redo branch");
        markup.Select(MarkKind.Pen);
        markup.Ink = Colors.Blue;
        var previousInk = markup.Ink;
        markup.Begin(new Point(12,12));
        markup.MoveTo(new Point(45,45));
        markup.Ink = Colors.Red;
        markup.End(new Point(65,65));
        markup.Select(null);
        Expect(!markup.IsHitTestVisible && markup.HasEdits && updates > 0 &&
            markup.Ink != previousInk && markup.Ink == Colors.Red && PictureTools.ColorAt(markup.Render(),35,35) == markup.Ink,
            "deselecting a tool keeps the completed stroke and refreshes the toolbar");
    }

    private static void CheckPatchPixels()
    {
        const int width = 289, height = 131;
        var bytes = new byte[width*height*4];
        new Random(317).NextBytes(bytes);
        var source = BitmapSource.Create(width,height,144,144,PixelFormats.Bgra32,null,bytes,width*4);
        source.Freeze();
        var history = new CaptureHistory(source);
        var mask = new CaptureMark(MarkKind.Mask, Colors.Black, 4, [new Point(13,9),new Point(77,75)], "");
        var number = new CaptureMark(MarkKind.Number, Colors.Red, 4, [new Point(92,54)], "1");
        history.Mark(mask);
        history.Mark(number);
        var expected = PictureTools.Paint(width,height,dc =>
        {
            dc.DrawImage(source,new Rect(0,0,width,height));
            mask.Draw(dc,canvas:new Size(width,height));
            number.Draw(dc,canvas:new Size(width,height));
        });
        foreach (var kind in new[] { MarkKind.Mosaic, MarkKind.Blur })
        {
            var a = new Point(20.5,16.25);
            var b = new Point(163.75,109.5);
            var patch = PictureTools.Obscure(expected,new Rect(a,b),14,kind == MarkKind.Blur);
            expected = PictureTools.Paint(width,height,dc =>
            {
                dc.DrawImage(expected,new Rect(0,0,width,height));
                dc.DrawImage(patch,new Rect(20,16,patch.PixelWidth,patch.PixelHeight));
            });
            history.Mark(new CaptureMark(kind,Colors.Red,4,[b,a],""),keepPatch:true);
            var actual = new byte[bytes.Length];
            history.Render().CopyPixels(actual,width*4,0);
            expected.CopyPixels(bytes,width*4,0);
            Expect(actual.AsSpan().SequenceEqual(bytes), $"local {kind} matches full composite, including alpha and odd edges");
        }
    }
}
