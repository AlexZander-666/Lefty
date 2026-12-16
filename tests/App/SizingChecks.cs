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
        var wheel = new ShortcutEditor(Appearance.Default, KeyMap.Default, _ => null, true)
            { ShowActivated = false, Opacity = 0, Width = 390, Height = 390 };
        try
        {
            wheel.Show();
            await Settle();
            var scroller = wheel.ListScroll;
            double startOffset = scroller.VerticalOffset;
            if (SystemParameters.WheelScrollLines != 0 && Keyboard.Modifiers == ModifierKeys.None &&
                Mouse.LeftButton == MouseButtonState.Released)
            {
                for (int n = 0; n < 8; n++)
                    scroller.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -15)
                        { RoutedEvent = Mouse.PreviewMouseWheelEvent });
                var expected = WheelScroll.Destination(startOffset, -120, SystemParameters.WheelScrollLines,
                    scroller.ViewportHeight, scroller.ScrollableHeight);
                for (int i = 0; i < 50 && Math.Abs(scroller.VerticalOffset - expected) > 1; i++) await Task.Delay(16);
                Expect(expected > 0 && Math.Abs(scroller.VerticalOffset - expected) <= 1,
                    $"wheel burst settles at one detent ({scroller.VerticalOffset} of {expected})");
            }
        }
        finally { wheel.Close(); }
        var quick = new Quick(_ => throw new InvalidOperationException("Blank draft reached clipboard"));
        try
        {
            desk.Editor.Text = "  ";
            desk.SaveDraft(quick);
            Expect(!desk.Status.IsVisible && quick.Count == 0 && desk.Editor.Text == "  ",
                "blank save preserves whitespace without footer, clipboard or history");
            desk.Editor.Clear();
        }
        finally { quick.Shutdown(); }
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
        // Exercise the same five-button layout in both builds without relying on a hidden control.
        var layout = Features.TranslationAvailable ? normal : normal with
        {
            InHeader = new() { [Feature.Search] = true },
            HeaderOrder = [Feature.FileSearch, Feature.Appearance, Feature.Pin, Feature.Search, Feature.StartTyping]
        };
        desk.Shortcuts = layout.WithKeys(Feature.FileSearch, [new(Key.F9, ModifierKeys.Control | ModifierKeys.Shift)])
            .WithKeys(Feature.Pin, [new(Key.P, ModifierKeys.Alt)])
            .WithKeys(Features.TranslationAvailable ? Feature.Translate : Feature.Search, [new(Key.T, ModifierKeys.Alt)])
            .WithKeys(Feature.More, [new(Key.F6, ModifierKeys.Control)])
            .WithKeys(Feature.StartTyping, [new(Key.F8, ModifierKeys.Control | ModifierKeys.Shift)]);
        desk.UpdateShortcutHints();
        desk.ResizeFrom(Bounds(), "RB", new Vector(-500, 0));
        await Settle();
        Save(desk, "narrow-buttons");
        var beforeTyping = Features.TranslationAvailable ? desk.TranslateButton : desk.WebSearch;
        var toolEnd = beforeTyping.TranslatePoint(new Point(beforeTyping.ActualWidth, 0), desk.Header);
        var simulateStart = desk.Simulate.TranslatePoint(new Point(), desk.Header);
        Expect(desk.BrandName.IsVisible && desk.HomeLogo.IsVisible &&
            !ShowsKey(desk.Customize, "Ctrl+R") && desk.Customize.ToolTip is string hint && hint.Contains("Ctrl+R") &&
            desk.Header.Children.OfType<Button>().Where(button => button.IsVisible)
                .All(button => button.ActualWidth >= 26) &&
            beforeTyping.IsVisible && (toolEnd.X <= simulateStart.X || toolEnd.Y + beforeTyping.ActualHeight <= simulateStart.Y + .5),
            $"narrow header keeps every icon and falls back to shortcut tooltips ({toolEnd} / {simulateStart})");
        CheckHomeCorner(desk, "narrow");
        desk.ResizeFrom(Bounds(), "RB", new Vector(116, 0));
        await Settle();
        Expect(desk.BrandName.IsVisible && desk.Header.Children.OfType<Button>().Where(b => b.IsVisible)
            .All(b => b.ActualWidth >= 26) && !ShowsKey(desk.Simulate, "Ctrl+Shift+F8"),
            "restoring the wordmark keeps long shortcut labels inside the available width");
        // Keep the same available width for shortcut labels alongside the new fixed button.
        desk.ResizeFrom(Bounds(), "RB", new Vector(334 + desk.Tip.DesiredSize.Width, 0));
        await Settle();
        Expect(desk.BrandName.IsVisible && desk.BrandName.OpacityMask == Wordmark.Mask &&
            ShowsKey(desk.Customize, "Ctrl+R") && ShowsKey(desk.FindFilesButton, "Ctrl+Shift+F9") &&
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
            CheckHomeCorner(desk, $"move handle, English={english}, theme={theme}");
            Expect(desk.TipLabel.Text == (english ? "Tip" : "赏你了"), "Tip follows the workspace language");
            Expect(desk.TipHeart.Fill is System.Windows.Media.SolidColorBrush { Color: { A: 255, R: > 220, G: < 90, B: < 100 } },
                "Tip uses a solid red heart in every theme");
            if (theme == "light")
            {
                desk.Editor.Text = "draft";
                desk.Editor.Select(1, 3);
                var verify = desk.Dispatcher.InvokeAsync(() =>
                {
                    var window = desk.OwnedWindows.OfType<TipWindow>().Single();
                    try
                    {
                        Expect(window.Thanks.IsVisible && window.Thanks.Text ==
                            (english ? "Thanks! Have a lovely day!" : "谢啦，祝你天天开心哦！"),
                            "opening Tip thanks the user immediately without payment");
                        foreach (var button in new[] { window.Alipay, window.WeChat })
                        {
                            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                            window.UpdateLayout();
                            var source = (BitmapSource)window.Code.Source;
                            bool alipay = button == window.Alipay;
                            Expect(source.IsFrozen && source.PixelWidth == (alipay ? 1080 : 1242) &&
                                source.PixelHeight == (alipay ? 1620 : 1692), "original local tip image and dimensions");
                            var render = new RenderTargetBitmap((int)Math.Ceiling(window.Code.ActualWidth),
                                (int)Math.Ceiling(window.Code.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                            render.Render(window.Code);
                            Expect(PictureTools.DecodeQr(source) is { Length: > 0 } data && PictureTools.DecodeQr(render) == data,
                                "displayed code matches the original without logging its contents");
                            if (!english) Snapshot(window, alipay ? "tip-alipay" : "tip-wechat");
                        }
                    }
                    finally { window.Close(); }
                }, DispatcherPriority.ApplicationIdle);
                desk.Tip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await verify;
                Expect(!desk.IsModal && desk.Editor.SelectedText == "raf" && desk.Editor.IsKeyboardFocused,
                    "closing Tip restores focus and preserves selection");
                desk.Editor.Clear();
                await Settle();
            }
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
        CheckHomeCorner(desk, "long draft");
        Snapshot(desk, "manual-long");
        desk.Grip.RaiseEvent(new DragStartedEventArgs(0,0) { RoutedEvent = Thumb.DragStartedEvent });
        for (int n = 1; n <= 80; ++n) desk.QueueResize(new Vector(n, n / 2));
        Expect(desk.Width == manual.Width && desk.Height == manual.Height, "resize burst waits for one display frame");
        desk.Grip.RaiseEvent(new DragCompletedEventArgs(0,0,false) { RoutedEvent = Thumb.DragCompletedEvent });
        await Settle();
        Expect(Math.Abs(desk.ActualWidth - manual.Width - 80) < 1 &&
            Math.Abs(desk.ActualHeight - manual.Height - 40) < 1, "releasing before the frame flushes the final resize");
        desk.ResizeFrom(Bounds(), "RB", new Vector(-80,-40));
        await Settle();
        desk.Grip.RaiseEvent(new DragStartedEventArgs(0,0) { RoutedEvent = Thumb.DragStartedEvent });
        desk.QueueResize(new Vector(320, 220));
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
