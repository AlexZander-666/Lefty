using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static void CheckOcrRedraw()
    {
        static OcrTiles Create()
        {
            var tiles = new OcrTiles(new OcrSelection("汉字 12:34 English"), new System.Windows.Controls.ScrollViewer(), false);
            tiles.Resources["Layer"] = tiles.Resources["Accent"] = Brushes.White;
            tiles.Resources["Ink"] = Brushes.Black;
            tiles.Resources["OnAccent"] = Brushes.Blue;
            return tiles;
        }
        static byte[] Draw(OcrTiles tiles, int width)
        {
            tiles.Measure(new Size(width, 120));
            tiles.Arrange(new Rect(0, 0, width, 120));
            var image = new RenderTargetBitmap(width, 120, 96, 96, PixelFormats.Pbgra32);
            image.Render(tiles);
            byte[] pixels = new byte[width * 120 * 4];
            image.CopyPixels(pixels, width * 4, 0);
            return pixels;
        }
        var surface = Create();
        var initial = Draw(surface, 250);
        surface.ToggleAll();
        var selected = Draw(surface, 250);
        surface.ToggleAll();
        Expect(!initial.AsSpan().SequenceEqual(selected) && initial.AsSpan().SequenceEqual(Draw(surface, 250)),
            "painting and erasing refreshes the glyph brush even when the background is unchanged");
        Expect(Draw(surface, 122).AsSpan().SequenceEqual(Draw(Create(), 122)),
            "reflowed OCR glyphs match a fresh drawing after narrowing the result");
        var many = new OcrTiles(new OcrSelection(string.Join(" ", Enumerable.Range(0, 2000).Select(i => $"word{i}"))),
            new System.Windows.Controls.ScrollViewer(), true);
        many.Measure(new Size(400, 200));
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (int n = 0; n < 15; n++) many.Measure(new Size(401 + n, 200));
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Expect(allocated < 100_000, $"reflow of 2,000 OCR words reuses measurements across 15 widths ({allocated} bytes)");
    }

    private static async Task CheckOcrTiles(Desk panel)
    {
        CheckOcrSelection();
        CheckOcrRedraw();
        var original = panel.Editor.Text;
        const string sample = "10:47   5G   20\r\n38 文件传输助手\r\n日期 09-22 还有可能\r\n在他们用这种自然\r\n语言的 09-22\r\n过程中导致很多信\r\n息损失量。就是";
        try
        {
            panel.Show();
            foreach (bool en in new[] { false, true })
            foreach (string theme in new[] { "light", "dark", "ivory" })
            {
                panel.ApplyAppearance(Appearance.Default with { Dark = theme == "dark", Ivory = theme == "ivory", English = en });
                panel.Editor.Text = "abc";
                panel.Editor.Select(1, 1);
                await panel.ReadCapture(PictureTools.Blank(80, 50), (_,_,_) => Task.FromResult(sample));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                panel.UpdateLayout();
                var tiles = panel.Results.Children.OfType<OcrTiles>().Single();
                var rows = Enumerable.Range(0, tiles.Selection.Count).Select(tiles.Cell).GroupBy(c => c.Y).ToArray();
                Expect(rows.Length < 7 && rows.SkipLast(1).All(row => row.Last().Right >= tiles.ActualWidth - 2) &&
                    rows.All(row => row.Last().Right <= tiles.ActualWidth + 1),
                    "short source lines reflow to fill the OCR panel without clipping");
                Expect(tiles.IsVisible && panel.SelectionActions.IsVisible && !panel.CopySelection.IsEnabled &&
                    !panel.InsertSelection.IsEnabled && panel.DrawerTitle.Text == (en ? "Swipe to select text" : "涂抹选择文字"),
                    "OCR opens on selectable tiles before any copy or insertion");
                tiles.BeginAt(tiles.Cell(4).Location + new Vector(7,7));
                tiles.ExtendTo(tiles.Cell(9).Location + new Vector(7,7));
                tiles.EndGesture();
                string? copy = null;
                panel.CopySelected(value => copy = value);
                Expect(copy == "文件传输助手" && panel.Editor.Text == "abc", "painted text copies without changing the draft");
                Save(panel, $"ocr-tiles-{theme}-{(en ? "en" : "zh")}");
                panel.SelectOcrAll.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Expect(tiles.Selection.SelectedText == sample, "select-all preserves the original OCR stream");
                panel.SelectOcrAll.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Expect(tiles.Selection.SelectedCount == 0 && !panel.CopySelection.IsEnabled, "clear all resets the selection");
                tiles.BeginAt(tiles.Cell(1).Location + new Vector(5,5));
                tiles.EndGesture();
                panel.InsertSelection.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                Expect(panel.Editor.Text == "a5Gc" && !panel.Drawer.IsVisible, "insert only the chosen words at the saved selection");
                panel.Editor.Undo();
                Expect(panel.Editor.Text == "abc", "tile insertion is one undo");
            }
            panel.ShowWords(string.Concat(Enumerable.Repeat("文字测试 1234\r\n", 2000)));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var longText = panel.Results.Children.OfType<OcrTiles>().Single();
            Expect(longText.Selection.Count == 10000 && panel.ResultScroll.ScrollableHeight > 1,
                "a long OCR result uses a single scrollable tile surface");
            panel.HandleKey(Key.Escape, ModifierKeys.None);
            Expect(panel.Results.Children.Count == 0 && !panel.Drawer.IsVisible, "dismiss releases text tiles");
        }
        finally
        {
            panel.Editor.Text = original;
            panel.ApplyAppearance(Appearance.Default);
            panel.Hide();
        }
    }
}
