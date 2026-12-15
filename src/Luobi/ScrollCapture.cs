using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal static partial class ScrollCapture
{
    private static Session? current;

    internal static Task<BitmapSource?> RunAsync(Rectangle area, Appearance style, Style? buttons = null)
    {
        StopAll();
        var session = new Session(area, style, buttons);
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

    private sealed class Session : Window
    {
        internal readonly TaskCompletionSource<BitmapSource?> Completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Rectangle area;
        private readonly bool english;
        private readonly TextBlock note = new()
        {
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 10), MinHeight = 43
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

        internal Session(Rectangle area, Appearance style, Style? buttons)
        {
            this.area = area;
            english = style.English;
            Title = L("滚动截图", "Scrolling capture");
            Width = 338;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            FontSize = 13;
            UseLayoutRounding = true;
            Palette.Apply(this, style);
            Foreground = (Brush)Resources["Ink"];
            heading.Text = $"{Title}   ·   {area.Width} × {area.Height}";
            heading.MouseLeftButtonDown += (_, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed) DragMove();
            };
            note.Text = L("点「开始」拍下首屏。请保持选区不变，避开固定栏和滚动条。",
                "Start captures the first view. Keep the area in place and exclude fixed bars and scrollbars.");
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
            Add(L("取消", "Cancel")).Click += (_, _) => Close();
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
            Loaded += PlaceOnce;
        }

        private void PlaceOnce(object sender, RoutedEventArgs e)
        {
            Loaded -= PlaceOnce;
            capture.Focus();
            var hwnd = this.Handle();
            if (!Native.GetWindowRect(hwnd, out var frame)) return;
            var screen = Forms.Screen.FromRectangle(area).WorkingArea;
            int width = frame.Right - frame.Left, height = frame.Bottom - frame.Top;
            int x = area.Right + 10, y = area.Top;
            if (x + width > screen.Right) x = area.Left - width - 10;
            if (x < screen.Left)
            {
                x = area.Right - width;
                y = area.Bottom + height + 10 <= screen.Bottom ? area.Bottom + 10 : area.Top - height - 10;
            }
            x = Math.Max(screen.Left, Math.Min(x, screen.Right - width));
            y = Math.Max(screen.Top, Math.Min(y, screen.Bottom - height));
            Native.SetWindowPos(hwnd, 0, x, y, 0, 0, 0x15);
        }

        private async void Capture(object sender, RoutedEventArgs e)
        {
            if (!capture.IsEnabled || current != this) return;
            capture.IsEnabled = finish.IsEnabled = false;
            bool limit = false;
            try
            {
                // Hide even when placed beside the selection: mixed DPI and user
                // repositioning can put the controls inside the captured pixels.
                Hide();
                await Task.Delay(140);
                if (current != this) return;
                var frame = Snip.Read(area);
                var previous = sequence;
                Show();
                note.Text = L("正在拼接…", "Joining…");
                bool added = previous == null || await Task.Run(() => previous.Append(frame));
                if (current != this) return;
                sequence ??= new Sequence(frame);
                capture.Content = L("接图", "Add view");
                heading.Text = $"{Title}   ·   {frame.PixelWidth} × {sequence.Height}";
                note.Text = !added
                    ? L("画面未变化，已跳过。请向下滚动后再接图，或点「完成」。",
                        "No change. Scroll down and add another view, or finish.")
                    : L("向下滚动，保留约三分之一旧画面。停稳后点「接图」。",
                        "Scroll down, keeping a third of this view. Wait for it to settle, then select Add view.");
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
                    if (!IsVisible) Show();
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
