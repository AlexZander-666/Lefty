using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task SizingChecks(Desk desk)
    {
        var map = desk.Shortcuts;
        async Task Settle()
        {
            await desk.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            desk.UpdateLayout();
        }
        void More() => desk.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Rect Bounds() => new(desk.Left, desk.Top, desk.ActualWidth, desk.ActualHeight);
        void Snapshot(FrameworkElement view, string name)
        {
            if (snapshots == null) return;
            var bitmap = new RenderTargetBitmap((int)view.ActualWidth, (int)view.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(snapshots, name + ".png"));
            encoder.Save(stream);
        }
        bool CanDrag()
        {
            var at = desk.Grip.TranslatePoint(new Point(8,8), desk.Shell);
            var hit = desk.Shell.InputHitTest(at) as DependencyObject;
            return hit != null && (hit == desk.Grip || desk.Grip.IsAncestorOf(hit));
        }
        await Settle();
        double width = desk.ActualWidth, height = desk.ActualHeight;
        var area = ShapeLayout.WorkArea(desk);
        async Task CheckHome(bool escape = false, string? snapshot = null)
        {
            var home = Bounds();
            double draftHeight = desk.DraftBox.ActualHeight;
            More();
            await Settle();
            var popup = desk.More.ContextMenu ?? throw new InvalidOperationException(
                $"More closed before layout verification (workspace active: {desk.IsActive}).");
            var rows = popup.Items.OfType<MenuItem>().ToArray();
            Expect(popup.IsOpen && !desk.Drawer.IsVisible && Bounds().Size == home.Size &&
                rows.Select(item => (Feature)item.Tag).SequenceEqual(MoreCommands) &&
                rows.All(item => item.ActualHeight > 0) && rows.Zip(rows.Skip(1)).All(pair =>
                {
                    var offset = pair.Second.TranslatePoint(new Point(), pair.First);
                    return Math.Abs(offset.X) < 1 && offset.Y >= pair.First.ActualHeight - 1;
                }), "More lays out a single column without resizing the workspace");
            if (snapshot != null) Snapshot(popup, snapshot);
            if (escape) desk.HandleKey(Key.Escape, ModifierKeys.None);
            else More();
            desk.UpdateLayout();
            Expect(!popup.IsOpen && Math.Abs(desk.ActualHeight - home.Height) < 1 && Math.Abs(desk.DraftBox.ActualHeight -
                draftHeight) < 1, $"first home layout fits after More ({desk.ActualHeight} vs {home.Height})");
            await Settle();
            double gap = desk.Shell.ActualHeight - desk.DefaultBar.TranslatePoint(
                new Point(0, desk.DefaultBar.ActualHeight), desk.Shell).Y;
            Expect(!desk.Drawer.IsVisible && Bounds().Size == home.Size &&
                Math.Abs(gap - desk.Body.Margin.Bottom) < 5,
                $"More returns to the fitted home layout (gap {gap}, height {home.Height} -> {desk.ActualHeight})");
        }
        // 546 x 264 visible workspace plus the shadow on each side.
        desk.Shortcuts = map.WithPins(new[] { Feature.Voice, Feature.Scan, Feature.Entry,
            Feature.Recent, Feature.Desk, Feature.Save, Feature.Appearance });
        desk.UpdateShortcutHints();
        desk.ResizeFrom(Bounds(), "RB", new Vector(574 - width, 292 - height));
        await Settle();
        await CheckHome();
        var normal = desk.Shortcuts;
        desk.Shortcuts = normal.WithKeys(Feature.FileSearch, [new(Key.F9, ModifierKeys.Control | ModifierKeys.Shift)])
            .WithKeys(Feature.Pin, [new(Key.P, ModifierKeys.Alt)])
            .WithKeys(Feature.Translate, [new(Key.T, ModifierKeys.Alt)])
            .WithKeys(Feature.More, [new(Key.F6, ModifierKeys.Control)])
            .WithKeys(Feature.StartTyping, [new(Key.F8, ModifierKeys.Control | ModifierKeys.Shift)]);
        desk.UpdateShortcutHints();
        desk.ResizeFrom(Bounds(), "RB", new Vector(-500, 0));
        await Settle();
        Expect(!ShowsKey(desk.Customize, "Ctrl+R") && desk.Customize.ToolTip is string hint && hint.Contains("Ctrl+R") &&
            desk.Header.Children.OfType<Button>().Where(button => button.IsVisible)
                .All(button => button.ActualWidth >= 26) &&
            desk.TranslateButton.TranslatePoint(new Point(desk.TranslateButton.ActualWidth, 0), desk.Header).X <=
                desk.Simulate.TranslatePoint(new Point(), desk.Header).X,
            "narrow header keeps every icon and falls back to shortcut tooltips");
        desk.ResizeFrom(Bounds(), "RB", new Vector(450, 0));
        await Settle();
        Expect(ShowsKey(desk.Customize, "Ctrl+R") && ShowsKey(desk.FindFilesButton, "Ctrl+Shift+F9") &&
            ShowsKey(desk.Simulate, "Ctrl+Shift+F8"), "wider header restores the remapped shortcuts");
        await CheckHome(snapshot: "file-search-shortcut");
        desk.Shortcuts = normal;
        desk.UpdateShortcutHints();
        desk.AutoSize();
        foreach (bool english in new[] { false, true })
        foreach (string theme in new[] { "light", "dark", "ivory" })
        {
            desk.ApplyAppearance(Appearance.Default with { English = english, Dark = theme == "dark", Ivory = theme == "ivory" });
            await Settle();
            if (area.Width >= 610)
                Expect(desk.Favorites.ActualHeight < 50, "standard shortcut labels fit on one row");
            await CheckHome(escape: theme == "dark", snapshot: $"more-menu-{(english ? "en" : "zh")}-{theme}");
            Snapshot(desk, $"home-after-more-{(english ? "en" : "zh")}-{theme}");
        }
        desk.ApplyAppearance(Appearance.Default);
        Expect(desk.DraftBox.ActualHeight <= 52, "empty home fits a short draft");
        desk.Shortcuts = map.WithPins(Features.All.Take(14).ToArray());
        desk.UpdateShortcutHints();
        desk.Editor.Text = string.Join("\r\n", Enumerable.Repeat("左助 Light · long draft", 12));
        await Settle();
        Expect(desk.ActualHeight > height + 90 && desk.Editor.ActualHeight > 190 &&
            desk.ActualWidth <= area.Width + 1 && desk.Viewport.ScrollableHeight < 1,
            "workspace grows for multiple rows of tools and wrapped text");
        Save(desk, "auto-tall");
        desk.Editor.Text = new string('文', 2400);
        await Settle();
        double expanded = desk.ActualWidth;
        desk.Editor.AppendText(" more text");
        await Settle();
        Expect(Math.Abs(desk.ActualWidth - expanded) < 1 && desk.Editor.ActualHeight > 190,
            "editing a long draft keeps the expanded wrapping width");
        desk.Editor.Text = "short";
        await Settle();
        Expect(desk.ActualWidth <= expanded && desk.DraftBox.ActualHeight <= 52,
            "shortening a long draft rechecks the natural size before returning to compact mode");
        More();
        await Settle();
        Expect(desk.More.ContextMenu is { IsOpen: true } activeMenu && activeMenu.Items.OfType<MenuItem>().All(item => !item.IsChecked),
            "More opens without a false selected tool");
        More();
        desk.Shortcuts = map;
        desk.UpdateShortcutHints();
        desk.Editor.Clear();
        await Settle();
        Expect(Math.Abs(desk.ActualHeight - height) < 2 && Math.Abs(desk.ActualWidth - width) < 2,
            "automatic size returns after clearing the draft");
        Expect(CanDrag(), "rectangular resize grip receives pointer hits");
        var start = Bounds();
        desk.Editor.Text = "sample text";
        desk.Editor.Focus();
        desk.Editor.Select(1, 5);
        desk.ResizeFrom(start, "RB", new Vector(90, 140));
        await Settle();
        var manual = Bounds();
        await CheckHome();
        Expect(manual.Width > width + 40 && manual.Height > height + 80 && desk.Editor.SelectedText == "ample" &&
            desk.Editor.IsKeyboardFocused, "manual resize retains selection and keyboard focus");
        desk.Editor.Text = new string('文', 2400);
        await Settle();
        Expect(Bounds().Size == manual.Size && desk.Editor.ExtentHeight > desk.Editor.ViewportHeight &&
            desk.Viewport.ScrollableHeight < 1 && desk.DefaultBar.IsVisible, "manual size scrolls only the long draft");
        Snapshot(desk, "manual-long");
        desk.Grip.RaiseEvent(new DragStartedEventArgs(0,0) { RoutedEvent = Thumb.DragStartedEvent });
        desk.ResizeFrom(manual, "LT", new Vector(45, 38));
        desk.Grip.RaiseEvent(new DragCompletedEventArgs(0,0,true) { RoutedEvent = Thumb.DragCompletedEvent });
        await Settle();
        Expect(Bounds().Size == manual.Size, "cancelled resize restores the previous dimensions");
        desk.Editor.Clear();
        desk.Grip.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
            { RoutedEvent = Control.PreviewMouseDoubleClickEvent });
        await Settle();
        Expect(Math.Abs(desk.ActualHeight - height) < 2, "double-click restores automatic sizing");

        // Old outlines and placements must not constrain the rectangular shell.
        var outline = Enumerable.Range(0, 1024).Select(i =>
        {
            double t = Math.Tau * i / 1024;
            double r = .4 + .086 * Math.Cos(32 * t) + .014 * Math.Cos(224 * t);
            return new Point(.5 + r * Math.Cos(t), .5 + r * Math.Sin(t));
        }).ToArray();
        var custom = Appearance.Default with { Clay = true, Outline = outline, Aspect = 1.488 };
        var pins = map.WithPins([.. Features.All.Take(13), Feature.FileSearch]).WithRemoval(true);
        desk.Shortcuts = pins;
        desk.ApplyAppearance(custom);
        await Settle();
        var small = Bounds();
        Expect(CanDrag() && desk.Edges.IsVisible && desk.Shell.Clip == null,
            "legacy layout keeps the ordinary resize handles");
        desk.Editor.Text = string.Join("\n", Enumerable.Repeat("中文 Draft words", 40));
        await Settle();
        var large = Bounds();
        Expect(large.Width <= area.Width + 1 && large.Height <= area.Height + 1 && desk.Viewport.ScrollableHeight < 1 &&
            large.Height > small.Height, "rectangular editor grows up to the work area");
        More();
        await Settle();
        var menu = desk.More.ContextMenu;
        Expect(menu is { IsOpen: true } && menu.Items.OfType<MenuItem>().Select(item => (Feature)item.Tag)
            .SequenceEqual(MoreCommands.Where(pins.Enabled)) &&
            !desk.Drawer.IsVisible && desk.DefaultBar.IsVisible &&
            desk.ClaySurface.Children.Count == 0 && Bounds().Size == large.Size && desk.Viewport.VerticalOffset == 0,
            "favorites-only More keeps the rectangular draft and standard toolbar in place");
        Snapshot(menu!, "favorites-only-menu");
        Snapshot(desk, "favorites-only-rectangle");
        menu!.IsOpen = false;
        desk.ResizeFrom(large, "RB", new Vector(-120, 0));
        await Settle();
        Expect(desk.ActualWidth < large.Width && Math.Abs(desk.ActualHeight - large.Height) < 2 &&
            CanDrag() && desk.Viewport.ScrollableHeight < 1, "width changes independently of the old aspect ratio");
        desk.Editor.Clear();
        desk.Shortcuts = map;
        desk.ApplyAppearance(Appearance.Default);
        desk.AutoSize();
        desk.Editor.Focus();
        await Settle();
    }
}
