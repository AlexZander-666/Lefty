using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task CheckOcrSizing(Desk panel)
    {
        string original = panel.Editor.Text;
        Rect Bounds() => new(panel.Left, panel.Top, panel.ActualWidth, panel.ActualHeight);
        async Task Settle()
        {
            await panel.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            panel.UpdateLayout();
        }
        try
        {
            panel.Show();
            panel.Editor.Text = "Draft";
            panel.AutoSize();
            string longResult = string.Concat(Enumerable.Repeat("文字测试 1234\r\n", 400));
            panel.ShowWords(longResult);
            await Settle();
            var natural = Bounds();
            double before = panel.ResultScroll.ActualHeight;
            double extra = Math.Min(150, Math.Floor(ShapeLayout.WorkArea(panel).Height - natural.Height) - 2);
            Expect(before > 0 && panel.ResultScroll.ScrollableHeight > 0 && panel.SelectionActions.IsVisible,
                "a long OCR result starts with a bounded scrolling viewport");
            if (extra < 20) return;

            var tiles = panel.Results.Children.OfType<OcrTiles>().Single();
            tiles.BeginAt(tiles.Cell(1).Location + new Vector(5,5));
            tiles.EndGesture();
            panel.ResizeFrom(natural, "B", new Vector(0, extra));
            await Settle();
            Expect(panel.ResultScroll.ActualHeight >= before + extra - 4 &&
                panel.DraftBox.ActualHeight >= 47 && panel.Viewport.ScrollableHeight < 1 &&
                panel.Editor.Text == "Draft" && tiles.Selection.SelectedText == "字",
                $"adding window height shows more OCR rows without hiding the draft or losing selection: " +
                $"natural={natural}, expected +{extra}, bounds={Bounds()}, before={before}, result={panel.ResultScroll.ActualHeight}, " +
                $"limit={panel.ResultScroll.MaxHeight}, draft={panel.DraftBox.ActualHeight}, scroll={panel.Viewport.ScrollableHeight}, selected={tiles.Selection.SelectedCount}");
            panel.ResizeFrom(Bounds(), "B", new Vector(0, -extra));
            await Settle();
            Expect(Math.Abs(panel.ResultScroll.ActualHeight - before) < 3 && panel.DraftBox.ActualHeight >= 47,
                "shrinking the workspace restores the original OCR viewport");

            panel.ResizeFrom(natural, "B", new Vector(0, extra));
            panel.ShowWords("短句");
            await Settle();
            Expect(panel.ResultScroll.ActualHeight < 50 && panel.DraftBox.ActualHeight >= 47 + extra,
                "short OCR results leave the remaining height to the draft");
            panel.AutoSize();
            await Settle();
            Expect(panel.DraftBox.ActualHeight <= 52 && panel.ResultScroll.ActualHeight < 50,
                "automatic sizing returns to the compact short-result layout");

            panel.Editor.Text = "one\r\ntwo\r\nthree\r\nfour";
            panel.ShowWords(longResult);
            await Settle();
            double draftHeight = panel.DraftBox.ActualHeight;
            double resultHeight = panel.ResultScroll.ActualHeight;
            double room = Math.Min(48, Math.Floor(ShapeLayout.WorkArea(panel).Height - panel.ActualHeight) - 2);
            if (room >= 16)
            {
                panel.ResizeFrom(Bounds(), "B", new Vector(0, room));
                await Settle();
                Expect(panel.DraftBox.ActualHeight >= draftHeight - 2 &&
                    panel.ResultScroll.ActualHeight >= resultHeight + room - 4,
                    "enlarging OCR preserves the visible lines of a multiline draft");
            }
        }
        finally
        {
            if (panel.Drawer.IsVisible) panel.HandleKey(Key.Escape, ModifierKeys.None);
            panel.Editor.Text = original;
            panel.AutoSize();
            panel.Hide();
        }
    }
}
