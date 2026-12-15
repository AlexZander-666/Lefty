using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal static partial class ScrollCapture
{
    private static Session? current;

    internal static Task<BitmapSource?> RunAsync(Rectangle area, Appearance style, Style? buttons = null,
        Func<Rectangle, BitmapSource>? read = null)
    {
        StopAll();
        var session = new Session(area, style, buttons, read ?? Snip.Read);
        current = session;
        try { session.Show(); }
        catch
        {
            current = null;
            throw;
        }
        return session.Completion.Task;
    }

    internal static void StopAll() => current?.Close();

    // All three rectangles use physical pixels, including on monitors left of the primary.
    internal static Rectangle PlaceControls(Rectangle area, Rectangle screen, Rectangle frame, bool moved)
    {
        int width = frame.Width, height = frame.Height;
        int x = frame.Left, y = frame.Top;
        if (!moved)
        {
            // The gap is optional. Don't cover the selection if a bar fits flush.
            y = area.Top;
            if (screen.Right - area.Right >= width) x = area.Right + 10;
            else if (area.Left - screen.Left >= width) x = area.Left - width - 10;
            else
            {
                x = area.Right - width;
                y = screen.Bottom - area.Bottom >= height ? area.Bottom + 10 : area.Top - height - 10;
            }
        }
        x = Math.Clamp(x, screen.Left, Math.Max(screen.Left, screen.Right - width));
        y = Math.Clamp(y, screen.Top, Math.Max(screen.Top, screen.Bottom - height));
        return new Rectangle(x, y, width, height);
    }

    private sealed class Session : Window
    {
        internal readonly TaskCompletionSource<BitmapSource?> Completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Rectangle area;
        private readonly Func<Rectangle, BitmapSource> read;
        private readonly bool english;
        private bool moved, dragging;
        private readonly TextBlock note = new()
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10), MinHeight = 58
        };
        private readonly TextBlock heading = new()
        {
            FontSize = 15, FontWeight = FontWeights.SemiBold, Cursor = Cursors.SizeAll, Background = Brushes.Transparent
        };
        private readonly Button capture;
        private readonly Button finish;
        private Sequence? sequence;
        private BitmapSource? accepted;

        private string L(string zh, string en) => english ? en : zh;

        internal Session(Rectangle area, Appearance style, Style? buttons, Func<Rectangle, BitmapSource> read)
        {
            this.area = area;
            this.read = read;
            english = style.English;
            Title = L("滚动截图", "Scrolling capture");
            Width = 338;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            FontSize = 13;
            UseLayoutRounding = true;
            Palette.Apply(this, style);
            Foreground = (Brush)Resources["Ink"];
            heading.Text = $"{Title}   ·   {area.Width} × {area.Height}";
            note.Text = L("点「开始」拍下首屏，再到正文手动滚动。请避开固定栏和滚动条。点击标题可用键盘操作。",
                "Start captures the first view. Scroll manually over the document. Click the title for keyboard controls.");
            var row = new UniformGrid { Rows = 1, Columns = 3 };
            Button Add(string text)
            {
                var button = new Button
                {
                    Content = text, Margin = new Thickness(2, 0, 2, 0), MinHeight = 34
                };
                if (buttons != null)
                {
                    button.Style = buttons;
                    button.Background = (Brush)Resources["Layer"];
                }
                row.Children.Add(button);
                return button;
            }
            capture = Add(L("开始", "Start"));
            if (buttons != null)
            {
                capture.Background = (Brush)Resources["Accent"];
                capture.Foreground = (Brush)Resources["OnAccent"];
            }
            capture.Click += Capture;
            finish = Add(L("完成", "Finish"));
            finish.IsEnabled = false;
            finish.Click += Finish;
            var cancel = Add(L("取消", "Cancel"));
            cancel.Click += (_, _) => Close();
            // WM_MOUSEACTIVATE alone is insufficient. ButtonBase independently
            // calls Focus() on mouse down. Clicking the title explicitly opts
            // into keyboard navigation, without a global hook or forwarded input.
            SourceInitialized += (_, _) => HwndSource.FromHwnd(this.Handle())!.AddHook(MouseActivate);
            void KeyboardControls(bool enabled) => capture.Focusable = finish.Focusable = cancel.Focusable = enabled;
            KeyboardControls(false);
            Activated += (_, _) => KeyboardControls(true);
            Deactivated += (_, _) => KeyboardControls(false);
            heading.MouseLeftButtonDown += (_, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed) return;
                if (Activate()) (capture.IsEnabled ? capture : finish.IsEnabled ? finish : cancel).Focus();
                moved = dragging = true;
                try { DragMove(); }
                finally { dragging = false; Place(); }
            };
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            };
            Content = new Border
            {
                Background = (Brush)Resources["Paper"], BorderBrush = (Brush)Resources["Edge"],
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14),
                Child = new StackPanel { Children = { heading, note, row } }
            };
            if (area.Height < 24 || area.Width < 6 || area.Width > 5000 || area.Height > 5000 ||
                (long)area.Width * area.Height > 24_000_000)
            {
                capture.IsEnabled = false;
                note.Text = L("请取消并重新框选。高度至少 24 像素，单边最多 5000 像素，最多 2400 万像素。",
                    "Cancel and reselect. Min height 24 px, max side 5000 px, max 24 MP.");
            }
            Opacity = 0;
            Loaded += (_, _) =>
            {
                Place();
                Opacity = 1;
                if (IsActive) capture.Focus();
            };
            SizeChanged += (_, _) => Place();
            DpiChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Place));
        }

        private static nint MouseActivate(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
        {
            const int wmMouseActivate = 0x0021, maNoActivate = 3;
            if (message != wmMouseActivate) return 0;
            handled = true;
            return maNoActivate; // Deliver the click without activating this HWND.
        }

        private void Place()
        {
            if (dragging || !IsLoaded || current != this) return;
            var hwnd = this.Handle();
            if (!Native.GetWindowRect(hwnd, out var r)) return;
            var frame = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            var screen = moved ? Forms.Screen.FromHandle(hwnd) : Forms.Screen.FromRectangle(area);
            var placed = PlaceControls(area, screen.WorkingArea, frame, moved);
            if (placed.Location != frame.Location)
                Native.SetWindowPos(hwnd, 0, placed.X, placed.Y, 0, 0, 0x15);
        }

        private async void Capture(object sender, RoutedEventArgs e)
        {
            if (!capture.IsEnabled || current != this) return;
            capture.IsEnabled = finish.IsEnabled = false;
            bool limit = false;
            try
            {
                await Dispatcher.Yield(DispatcherPriority.Background);
                if (current != this) return;
                // Check the live pixel bounds after layout. Only fade controls
                // that cover the view; Hide/Show would reactivate this window.
                if (!Native.GetWindowRect(this.Handle(), out var r) ||
                    area.IntersectsWith(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)))
                {
                    Opacity = 0;
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    await Task.Delay(140);
                    if (current != this) return;
                }
                var frame = read(area);
                var previous = sequence;
                Opacity = 1;
                note.Text = L("正在拼接…", "Joining…");
                bool added = previous == null || await Task.Run(() => previous.Append(frame));
                if (current != this) return;
                sequence ??= new Sequence(frame);
                capture.Content = L("接图", "Add view");
                heading.Text = $"{Title}   ·   {frame.PixelWidth} × {sequence.Height}";
                note.Text = !added
                    ? L("画面未变化，已跳过。请先点击正文空白处，向下滚动后接图，或点「完成」。",
                        "No change. Click a blank spot in the document, scroll down and add another view, or finish.")
                    : L("将鼠标移到正文手动下滚，保留约三分之一旧画面。每屏停稳后点「接图」。滚不动时先点正文空白处。",
                        "Scroll manually over the document. Keep a third in view, then select Add view. If stuck, click a blank spot in the document.");
            }
            catch (System.IO.InvalidDataException)
            {
                limit = true;
                note.Text = L("已达 2400 万像素或单边 32767 像素上限。点「完成」保留之前的图像。",
                    "Limit reached (24 MP or 32,767 px per side). Finish to keep the previous image.");
            }
            catch (OverlapException)
            {
                note.Text = L("没有找到唯一重叠区。请向上回滚一点再接图，或完成已有截图。",
                    "No clear overlap. Scroll back up a little and retry, or finish with the previous image.");
            }
            catch (Exception)
            {
                note.Text = L("无法读取或拼接选区。请检查画面再重试，或取消。",
                    "Could not capture or join the view. Check the area and retry, or cancel.");
            }
            finally
            {
                if (current == this)
                {
                    capture.IsEnabled = !limit;
                    finish.IsEnabled = sequence != null;
                    Opacity = 1;
                    if (IsActive) (limit ? finish : capture).Focus();
                }
            }
        }

        private async void Finish(object sender, RoutedEventArgs e)
        {
            if (!finish.IsEnabled || current != this || sequence == null) return;
            bool canCapture = capture.IsEnabled;
            capture.IsEnabled = finish.IsEnabled = false;
            note.Text = L("正在拼接…", "Joining…");
            BitmapSource result;
            try { result = await Task.Run(sequence.Build); }
            catch (Exception)
            {
                if (current != this) return;
                note.Text = L("无法生成长图，请释放内存后重试或取消。",
                    "Could not assemble the image. Free memory and retry or cancel.");
                capture.IsEnabled = canCapture;
                finish.IsEnabled = true;
                if (IsActive) finish.Focus();
                return;
            }
            if (current != this) return;
            accepted = result;
            Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            if (current == this) current = null;
            Completion.TrySetResult(accepted);
            accepted = null;
            sequence = null;
            base.OnClosed(e);
        }
    }
}
