using System;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Luobi;

internal static partial class Checks
{
    private static void CheckHomeCorner(Desk panel, string state)
    {
        var more = panel.More;
        var fold = panel.FoldButton;
        var left = more.TranslatePoint(new Point(), panel.Shell);
        var right = fold.TranslatePoint(new Point(), panel.Shell);
        var handle = panel.HomeLogo;
        var tip = panel.Tip;
        var tipPos = tip.TranslatePoint(new Point(), panel.Shell);
        var tipHit = panel.Shell.InputHitTest(tip.TranslatePoint(new Point(tip.ActualWidth / 2, tip.ActualHeight / 2), panel.Shell)) as DependencyObject;
        Expect(tip.IsVisible && tip.Parent == panel.CornerButtons && tip.ActualWidth >= 40 &&
            tipPos.X >= handle.TranslatePoint(new Point(handle.ActualWidth, 0), panel.Shell).X - 1 &&
            tipPos.X + tip.ActualWidth <= left.X + 1 && Math.Abs(tipPos.Y - left.Y) <= 4 &&
            tipHit != null && (tipHit == tip || tip.IsAncestorOf(tipHit)),
            $"fixed Tip stays reachable before More ({state})");
        var grip = handle.TranslatePoint(new Point(handle.ActualWidth / 2, handle.ActualHeight / 2), panel.Shell);
        var hit = panel.Shell.InputHitTest(grip) as DependencyObject;
        Expect(handle.IsVisible && panel.BrandName.IsVisible && handle.ActualWidth >= 80 && handle.ActualHeight >= 28 &&
            Math.Abs(grip.X - handle.ActualWidth / 2 - 18) <= 1 &&
            grip.X + handle.ActualWidth / 2 <= left.X + 1 && Math.Abs(grip.Y - left.Y - more.ActualHeight / 2) <= 4 &&
            hit != null && (hit == handle || handle.IsAncestorOf(hit)),
            $"fixed wordmark remains a reachable drag handle at top left ({state})");
        double gap = panel.Shell.ActualWidth - right.X - fold.ActualWidth;
        Expect(more.IsVisible && fold.IsVisible && more.ActualWidth >= 26 && fold.ActualWidth >= 26 &&
            more.Parent != panel.HomeCanvas && fold.Parent != panel.HomeCanvas &&
            left.Y >= 0 && left.Y <= 28 && Math.Abs(left.Y - right.Y) <= 4 &&
            left.X + more.ActualWidth <= right.X + 1 && gap is >= -1 and <= 38,
            $"More and Fold stay at the top right ({state}, More {left}, Fold {right}, gap {gap})");
    }

    private static void CheckFreeIcons(Desk panel)
    {
        var sample = new Button();
        FeatureIcons.Apply(sample, Feature.Search, "Search", "", "");
        sample.ContentTemplate.Seal();
        Expect(sample.ContentTemplate?.LoadContent() is System.Windows.Shapes.Path
            { StrokeStartLineCap: PenLineCap.Round, StrokeEndLineCap: PenLineCap.Round,
              StrokeLineJoin: PenLineJoin.Round } icon && RenderOptions.GetEdgeMode(icon) != EdgeMode.Aliased &&
            icon.Data.MayHaveCurves(),
            "search uses smooth curves and rounded strokes");
        var map = panel.Shortcuts;
        var text = panel.Editor.Text;
        Point Center(FrameworkElement item) => item.TranslatePoint(new(item.ActualWidth / 2, item.ActualHeight / 2), panel);
        void Drag(FrameworkElement item, Point end)
        {
            panel.PressHomeIcon((Panel)item.Parent, Center(item));
            Expect(panel.MoveHomeIcon(end) && panel.ReleaseHomeIcon(end), "drag without holding or activating");
            panel.UpdateLayout();
        }
        try
        {
            panel.UpdateLayout();
            var destination = Center(panel.DraftBox);
            foreach (var fixedButton in new[] { panel.More, panel.FoldButton })
            {
                panel.PressHomeIcon((Panel)fixedButton.Parent, Center(fixedButton));
                panel.BeginHomeReorder();
                Expect(!panel.MoveHomeIcon(destination) && !panel.ReleaseHomeIcon(destination) &&
                    panel.IsVisible && panel.HomeCanvas.Children.Count == 0, "fixed controls cannot start a drag");
            }
            CheckHomeCorner(panel, "drag rejected");

            Point DraftAt(double fraction) => panel.DraftBox.TranslatePoint(
                new Point(panel.DraftBox.ActualWidth / 2, panel.DraftBox.ActualHeight * fraction), panel);
            Expect(panel.Scan.Parent == panel.Favorites && panel.Mic.Parent == panel.Header,
                "capture and voice begin on opposite toolbars");
            Drag(panel.Scan, DraftAt(.1));
            Drag(panel.Mic, DraftAt(.9));
            Expect(panel.Scan.Parent == panel.Header && panel.Mic.Parent == panel.Favorites &&
                panel.HomeCanvas.Children.Count == 0, "dropping inside the draft snaps to the nearer toolbar");
            CheckHomeCorner(panel, "draft drops");
            Save(panel, "free-icons");
            var draft = panel.DraftBox.TranslatePoint(new Point(), panel.HomeCanvas);
            double Row(double fraction) => (draft.Y + panel.DraftBox.ActualHeight * fraction) / panel.HomeCanvas.ActualHeight;
            var saved = panel.Shortcuts with
            {
                IconPositions = new()
                {
                    ["More"] = new(.25, .5), ["Hide"] = new(.75, .5),
                    ["Logo"] = new(.5, Row(.9)), ["StartTyping"] = new(.25, Row(.1))
                }
            };
            panel.Shortcuts = JsonSerializer.Deserialize<KeyMap>(JsonSerializer.Serialize(saved))!;
            panel.UpdateShortcutHints();
            panel.UpdateLayout();
            Expect(panel.HomeCanvas.Children.Count == 0 && panel.HomeLogo.Parent == panel.Shell &&
                panel.Scan.Parent == panel.Header && panel.Mic.Parent == panel.Favorites && panel.Simulate.Parent == panel.Header &&
                !panel.HomeCanvas.Children.Contains(panel.HomeLogo) &&
                panel.Shortcuts.IconPositions?.ContainsKey("StartTyping") != true &&
                panel.Editor.Text == text && panel.Shortcuts.Pins.SequenceEqual(map.Pins),
                "old placements over the draft are repaired without altering the text or favorites");
            CheckHomeCorner(panel, "legacy positions");
            panel.ResetHomeIcons();
            panel.UpdateLayout();
            Expect(panel.HomeCanvas.Children.Count == 0 && panel.HomeLogo.Parent == panel.Shell &&
                panel.Scan.Parent == panel.Favorites && panel.Mic.Parent == panel.Header &&
                panel.Simulate.Parent == panel.Favorites && panel.Shortcuts.IconPositions == null, "restore icon layout");
            int count = panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible);
            for (int i = 0; i < count; i++)
            {
                var source = panel.Favorites.Children.OfType<Button>().First(b => b.IsVisible);
                Drag(source, Center(panel.FindFilesButton));
                panel.ConstrainLayout(780);
                panel.UpdateLayout();
                Expect(panel.Header.IsAncestorOf(source) && panel.Header.IsAncestorOf(panel.FindFilesButton) &&
                    panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible) == count - i - 1,
                    "cross-toolbar insertion keeps the target in the header");
                CheckHomeCorner(panel, $"header insertion {i + 1}");
            }
            Save(panel, "full-header");
            panel.ResetHomeIcons();
            panel.UpdateLayout();
            Expect(panel.Favorites.Children.OfType<Button>().Count(b => b.IsVisible) == count,
                "reset brings all bottom tools back from the header");
        }
        finally
        {
            panel.Shortcuts = map;
            panel.UpdateShortcutHints();
            panel.UpdateLayout();
        }
    }
}
