using System;
using System.Runtime.InteropServices;
using System.Threading;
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

    [DllImport("user32.dll")] private static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd, uint flags);

    // When Windows routes the wheel to the active window, returning from
    // the modal selector to a different app would scroll the wrong document.
    // Only activate a single, unambiguous root under the selected body, once.
    internal static nint DocumentAt(Rectangle area)
    {
        nint Root(int y) => GetAncestor(WindowFromPoint(new System.Drawing.Point(area.Left + area.Width / 2, y)), 2);
        nint target = Root(area.Top + area.Height / 2);
        return target != 0 && target == Root(area.Top + area.Height / 4) &&
            target == Root(area.Bottom - 1 - area.Height / 4) ? target : 0;
    }

    internal static Task<BitmapSource?> RunAsync(Rectangle area, Appearance style,
        Func<Rectangle, BitmapSource>? read = null,
        Func<Rectangle, Rectangle, byte[]>? probe = null, bool backgroundReader = false)
    {
        StopAll();
        read ??= Snip.Read;
        if (read == Snip.Read && probe == null)
        {
            var buffers = new ProbeBuffers();
            probe = (view, bar) => ProbeScreen(view, bar, buffers);
        }
        // Custom readers may depend on the dispatcher. Only opt into the
        // continuous path if they can also produce frozen frames on a worker.
        var session = new Session(area, style, read, probe, backgroundReader || read == Snip.Read);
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
        int maxX = Math.Max(screen.Left, screen.Right - width), maxY = Math.Max(screen.Top, screen.Bottom - height);
        Rectangle Clamp(int left, int top) =>
            new(Math.Clamp(left, screen.Left, maxX), Math.Clamp(top, screen.Top, maxY), width, height);
        var dragged = Clamp(x, y);
        if (moved && !area.IntersectsWith(dragged)) return dragged;
        if (!moved || area.IntersectsWith(dragged))
        {
            // The gap is optional. Don't cover the selection if a bar fits flush.
            y = area.Top;
            if (screen.Right - area.Right >= width) x = area.Right + 10;
            else if (area.Left - screen.Left >= width) x = area.Left - width - 10;
            else
            {
                x = area.Right - width;
                if (screen.Bottom - area.Bottom >= height) y = area.Bottom + 10;
                else if (area.Top - screen.Top >= height) y = area.Top - height - 10;
                else if (moved) return dragged;
                else
                {
                    // No clear side. Minimize obstruction and keep the controller reachable.
                    var best = Clamp(maxX, screen.Top);
                    long Covered(Rectangle box)
                    {
                        var hit = Rectangle.Intersect(box, area);
                        return (long)hit.Width * hit.Height;
                    }
                    foreach (var box in new[] { Clamp(screen.Left, screen.Top), Clamp(maxX, maxY), Clamp(screen.Left, maxY) })
                        if (Covered(box) < Covered(best)) best = box;
                    return best;
                }
            }
        }
        return Clamp(x, y);
    }

    internal static Rectangle PlaceOnDesktop(Rectangle area, Forms.Screen screen, Rectangle frame, bool moved)
    {
        var placed = PlaceControls(area, screen.WorkingArea, frame, moved);
        if (!placed.IntersectsWith(area)) return placed;
        foreach (var other in Forms.Screen.AllScreens)
        {
            if (other.DeviceName == screen.DeviceName || other.WorkingArea.IntersectsWith(area)) continue;
            var alternative = PlaceControls(area, other.WorkingArea, frame, false);
            if (other.WorkingArea.Contains(alternative)) return alternative;
        }
        return placed;
    }

    internal static double PreviewWidth(Rectangle area, Rectangle work, double dpi)
    {
        double right = Math.Floor((work.Right - area.Right) / dpi);
        double left = Math.Floor((area.Left - work.Left) / dpi);
        double ideal = Math.Clamp(area.Width / dpi * .68, 196, 300);
        double room = right >= 150 ? right : left >= 150 ? left : ideal;
        return Math.Min(work.Width / dpi, Math.Min(ideal, room));
    }

    internal sealed partial class Session : Window
    {
        internal readonly TaskCompletionSource<BitmapSource?> Completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Rectangle area;
        private readonly Func<Rectangle, BitmapSource> read;
        private readonly bool backgroundReader;
        private Func<Rectangle, Rectangle, byte[]>? probe;
        private readonly CancellationTokenSource closed = new();
        private readonly bool english;
        private bool ready, finishing, limitReached, controlsExcluded, acceptPreview, retryNeeded;
        private CaptureFrame? outline;
        private bool IsCurrent => current == this;
        private bool CanSample => IsCurrent && activeCapture.IsCompleted && !limitReached && !finishing;
        private Task activeCapture = Task.CompletedTask;
        private readonly DrawingGroup pieces = new();
        private readonly Image preview = new() { Stretch = Stretch.Fill };
        private readonly Border latest = new() { BorderThickness = new Thickness(2), BorderBrush = Brushes.GreenYellow,
            VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false };
        private readonly Grid sheet = new() { HorizontalAlignment = HorizontalAlignment.Center };
        private readonly TextBlock status = new()
        {
            Foreground = Brushes.White, FontSize = 12, TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center, Margin = new Thickness(6,4,6,4)
        };
        private readonly TextBlock note = new()
        {
            Foreground = Brushes.Orange, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            Visibility = Visibility.Collapsed, Margin = new Thickness(6,1,6,5)
        };
        private Sequence? sequence;
        private BitmapSource? accepted;
        private bool enter, escape;
        private const int FinishId = 1, CancelId = 2;
        internal int Views { get; private set; }
        internal bool AwaitingAcceptance => acceptPreview && !finishing;
        internal DrawingImage Preview => (DrawingImage)preview.Source;
        internal double LatestHeight => latest.Height;
        internal string Notice => note.Text;
        private string L(string zh, string en) => english ? en : zh;

        private static readonly Brush Neutral = new SolidColorBrush(Color.FromRgb(65, 74, 89));
        private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(30, 107, 102));
        private readonly Button autoScroll = ActionButton(), finish = ActionButton(), cancel = ActionButton(),
            retake = ActionButton();

        private static Button ActionButton()
        {
            var face = new FrameworkElementFactory(typeof(Border));
            face.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            face.SetValue(Border.PaddingProperty, new Thickness(6, 5, 6, 5));
            face.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            face.AppendChild(content);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = face };
            void Fade(DependencyProperty property, bool value, double opacity)
            {
                var trigger = new Trigger { Property = property, Value = value };
                trigger.Setters.Add(new Setter(OpacityProperty, opacity));
                template.Triggers.Add(trigger);
            }
            Fade(IsMouseOverProperty, true, .85);
            Fade(Button.IsPressedProperty, true, .7);
            Fade(IsEnabledProperty, false, .55);
            return new Button
            {
                Focusable = false, Foreground = Brushes.White, Background = Neutral,
                Margin = new Thickness(3, 0, 3, 6), Template = template
            };
        }

        private void UpdateButtons()
        {
            finish.IsEnabled = sequence != null && !finishing;
            retake.IsEnabled = Views == 1 && retryNeeded && note.Text.Length != 0 && !limitReached && !finishing;
            retake.Visibility = retake.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
            autoScroll.Content = wheel.Active ? L("停止自动下滚", "Stop auto-scroll") : L("自动下滚", "Auto-scroll");
            autoScroll.Background = wheel.Active ? Accent : Neutral;
            autoScroll.IsEnabled = wheel.Active || (finish.IsEnabled && !retryNeeded && !limitReached &&
                !acceptPreview && originalTarget is { } target && WheelReceiver() == target);
        }

        internal Session(Rectangle area, Appearance style, Func<Rectangle, BitmapSource> read,
            Func<Rectangle, Rectangle, byte[]>? probe, bool backgroundReader)
        {
            this.area = area;
            wheel = new WheelDriver(area.Height);
            this.read = read;
            this.backgroundReader = backgroundReader;
            this.probe = probe;
            english = style.English;
            Title = Features.Name(Feature.Scroll, english);
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.Height;
            Width = 240;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            UseLayoutRounding = true;
            FontSize = 12;
            preview.Source = new DrawingImage(pieces);
            RenderOptions.SetBitmapScalingMode(preview, BitmapScalingMode.HighQuality);
            sheet.Children.Add(preview);
            sheet.Children.Add(new Border { BorderThickness = new Thickness(2), BorderBrush = Brushes.DeepSkyBlue });
            sheet.Children.Add(latest);
            sheet.Visibility = Visibility.Collapsed;
            status.Text = L("正在截取首屏…", "Capturing first view…");
            finish.Content = L("完成", "Finish");
            finish.Background = Accent;
            finish.Click += (_, _) => Finish();
            cancel.Content = L("取消", "Cancel");
            cancel.Click += (_, _) => Close();
            retake.Content = L("重取首屏", "Retake first view");
            retake.Click += (_, _) => RetakeFirst();
            var actions = new UniformGrid { Rows = 1, Columns = 2, Children = { cancel, finish } };
            UpdateButtons();
            autoScroll.Click += (_, _) => ToggleWheel();
            Content = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(242, 28, 31, 38)),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(5, 8, 5, 2),
                Child = new StackPanel { Children = { sheet, status, note, new Grid { Children = { retake } }, autoScroll, actions } }
            };
            SourceInitialized += (_, _) =>
            {
                var hwnd = this.Handle();
                HwndSource.FromHwnd(hwnd)!.AddHook(Messages);
                if (Program.Testing) return;
                // Hotkeys are scoped to this one capture HWND. No keyboard hook,
                // input log or simulated keystrokes in the document underneath.
                enter = Native.RegisterHotKey(hwnd, FinishId, 0x4000, 13);
                escape = Native.RegisterHotKey(hwnd, CancelId, 0x4000, 27);
            };
            MouseDoubleClick += (_, e) =>
            {
                if (e.ChangedButton == MouseButton.Left && !autoScroll.IsMouseOver && !actions.IsMouseOver) Finish();
            };
            MouseRightButtonUp += (_, _) => Close();
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; Close(); }
                else if (e.Key == Key.Enter) { e.Handled = true; Finish(); }
            };
            Opacity = 0;
            Loaded += (_, _) =>
            {
                if (!IsCurrent) return;
                ResizePreview();
                Place();
                controlsExcluded = CaptureFrame.Exclude(this.Handle());
                Opacity = 1;
                if (!CaptureArea.ValidScroll(area))
                {
                    status.Text = CancelHint;
                    Warn(L("请重新框选，至少 6 × 24 像素，单边最多 5000 像素，最多 2400 万像素。",
                        "Reselect at least 6 × 24 px, up to 5000 px per side and 24 MP."));
                    return;
                }
                try { outline = CaptureFrame.Show(area); }
                catch (Exception) { /* A failed outline must never disable an otherwise safe capture. */ }
                outline?.Update(Colors.DeepSkyBlue, "");
                ready = true;
                if (!Program.Testing && read == Snip.Read)
                {
                    // A cross-process activation is asynchronous. Pin the
                    // identity now, but enable the optional wheel only after
                    // that exact target is foreground and a view was accepted.
                    var target = DocumentAt(area);
                    originalTarget = WheelReceiver(requireForeground: false);
                    if (originalTarget?.Root != target) originalTarget = null;
                    if (target != 0 && !Native.IsOurWindow(target) && target != Native.GetForegroundWindow())
                        Native.SetForegroundWindow(target);
                }
                StartAuto();
                activeCapture = Prime();
            };
            SizeChanged += (_, _) => Place();
            DpiChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (IsCurrent) { ResizePreview(); Place(); }
            }));
        }

        private string FinishHint => enter ? L("Enter 完成", "Enter to finish") : L("双击预览完成", "Double-click to finish");
        private string CancelHint => escape ? L("Esc 取消", "Esc to cancel") : L("右击预览取消", "Right-click to cancel");

        private nint Messages(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
        {
            if (message == 0x0021) { handled = true; return 3; } // MA_NOACTIVATE
            if (message == 0x007E && IsCurrent) // WM_DISPLAYCHANGE invalidates physical capture coordinates.
            {
                handled = true;
                Close();
                return 0;
            }
            if (message == 0x0312 && IsCurrent)
            {
                if (wParam == FinishId && enter) { handled = true; Finish(); }
                if (wParam == CancelId && escape) { handled = true; Close(); }
            }
            return 0;
        }

        private void ResizePreview()
        {
            var work = Forms.Screen.FromRectangle(area).WorkingArea;
            var dpi = VisualTreeHelper.GetDpi(this);
            Width = PreviewWidth(area,work,dpi.DpiScaleX);
            if (sequence == null) return;
            // A wide selection may leave only a strip above or below it.
            // Fit the preview there before allowing it to cover the document.
            double available = work.Height / dpi.DpiScaleY;
            if (Math.Max(work.Right-area.Right,area.Left-work.Left) < Width*dpi.DpiScaleX)
            {
                double strip = Math.Max(area.Top-work.Top,work.Bottom-area.Bottom) / dpi.DpiScaleY;
                if (strip >= 272) available = strip;
            }
            double maxHeight = Math.Max(50, available - 222);
            double scale = Math.Min(Math.Max(1, Width - 10) / area.Width, maxHeight / sequence.Height);
            sheet.Width = area.Width * scale;
            sheet.Height = sequence.Height * scale;
            latest.Height = Math.Min(sheet.Height, Math.Max(3, area.Height * scale));
            latest.Visibility = Views > 1 ? Visibility.Visible : Visibility.Collapsed;
            sheet.Visibility = Visibility.Visible;
        }

        private void Place()
        {
            if (!IsLoaded || !IsCurrent) return;
            var hwnd = this.Handle();
            if (!Native.GetWindowRect(hwnd, out var r)) return;
            var frame = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            var screen = Forms.Screen.FromRectangle(area);
            var placed = PlaceOnDesktop(area, screen, frame, false);
            if (placed.Location != frame.Location)
                Native.SetWindowPos(hwnd, 0, placed.X, placed.Y, 0, 0, 0x15);
        }

        private void Warn(string text)
        {
            if (text.Length != 0) wheel.Stop();
            note.Text = text;
            note.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            outline?.Update(text.Length == 0 ? Colors.DeepSkyBlue : Colors.Orange, "");
        }

        private void ShowProgress(Sequence joined, BitmapSource frame)
        {
            // Reuse committed strips. The green viewport is an overlay, never
            // part of the drawing or the bitmap returned to the workspace.
            int rows = frame.PixelHeight - joined.LastStart;
            int y = joined.Height - rows;
            if (joined.LatestStrip is { } strip)
            {
                pieces.Children.RemoveAt(pieces.Children.Count - 1);
                pieces.Children.Add(new ImageDrawing(strip, new Rect(0, y - strip.PixelHeight, strip.PixelWidth, strip.PixelHeight)));
            }
            BitmapSource tail = joined.LastStart == 0 ? frame :
                new CroppedBitmap(frame, new Int32Rect(0, joined.LastStart, frame.PixelWidth, rows));
            pieces.Children.Add(new ImageDrawing(tail, new Rect(0, y, frame.PixelWidth, rows)));
            Views++;
            ResizePreview();
            status.Text = $"{frame.PixelWidth} × {joined.Height}    {L("向下滚动", "Scroll down")}\n{FinishHint}   ·   {CancelHint}";
        }

        private Task CaptureView()
        {
            if (!CanSample) return activeCapture;
            return activeCapture = CaptureBurst();
        }

        private async Task CaptureBurst()
        {
            await ReadAndJoin();
            if (nextView is { } pending)
            {
                nextView = null;
                // Always observe a pending read, even on cancellation. Only
                // append to a live session, in the original capture order.
                await ReadAndJoin(buffered: pending);
            }
        }

        private async Task Prime()
        {
            // SetForegroundWindow may return while the previous window is still
            // active. Give the original document a few frames to repaint.
            if (originalTarget is { } target)
                for (int i = 0; i < 6 && IsCurrent && Native.GetForegroundWindow() != target.Root; i++)
                    await Task.Delay(16);
            if (!IsCurrent) return;
            await ReadAndJoin();
            // Read the next composed desktop immediately, preserving any
            // verified movement since the first frame. Never reset on a miss.
            if (backgroundReader && IsCurrent && sequence != null && !finishing)
                await CaptureBurst();
        }

        private async void RetakeFirst()
        {
            if (!IsCurrent || !retake.IsEnabled || finishing) return;
            finishing = true;
            StopAuto();
            await activeCapture;
            // A pending frame could have added rows since the button was clicked.
            if (IsCurrent && Views == 1 && retryNeeded && !limitReached)
                await ReadAndJoin(replaceFirst: true);
            if (!IsCurrent) return;
            finishing = false;
            UpdateButtons();
            if (!limitReached) StartAuto();
        }

        private async Task ReadAndJoin(bool replaceFirst = false, Task<BitmapSource>? buffered = null)
        {
            bool appending = false;
            try
            {
                BitmapSource? frame = buffered == null ? null : await buffered;
                if (frame == null) await Dispatcher.Yield(DispatcherPriority.Background);
                if (!IsCurrent || limitReached) return;
                if (!controlsExcluded && (!Native.GetWindowRect(this.Handle(), out var r) ||
                    area.IntersectsWith(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom))))
                {
                    Opacity = 0;
                    await Dispatcher.Yield(DispatcherPriority.Background);
                    await Task.Delay(60);
                    if (!IsCurrent) return;
                }
                frame ??= backgroundReader ? await Task.Run(() => read(area), closed.Token) : read(area);
                if (!IsCurrent) return;
                Opacity = 1;
                var previous = replaceFirst ? null : sequence;
                if (frame.PixelWidth != area.Width || frame.PixelHeight != area.Height)
                    throw new InvalidOperationException();
                appending = previous != null;
                // Limit each burst to one extra frame. Slow comparisons of
                // stationary desktops must still return to the idle probe.
                aligning = appending && buffered == null;
                bool? added = await Task.Run<bool?>(() => EmptyFrame(frame) ? null : previous == null || previous.Append(frame));
                appending = aligning = false;
                if (!IsCurrent) return;
                if (!added.HasValue)
                {
                    retryNeeded = true;
                    lastProbe = null;
                    if (!acceptPreview)
                        Warn(sequence == null ? L("首屏空白，正在重试…", "First view is blank. Retrying…") :
                            L("当前画面空白，正在重试…", "Blank view. Retrying…"));
                    if (sampler != null) sampler.Interval = TimeSpan.FromMilliseconds(100);
                    return;
                }
                if (previous == null)
                {
                    var first = new Sequence(frame);
                    // Only a deliberate retake can replace a displayed first
                    // view. A failed read leaves its pixels and preview intact.
                    if (replaceFirst) { pieces.Children.Clear(); Views = 0; }
                    sequence = first;
                }
                if (retryNeeded || acceptPreview || note.Text.Length != 0) Warn("");
                retryNeeded = acceptPreview = false;
                if (!added.Value) return;
                ShowProgress(sequence!, frame);
                wheel.Progress(Environment.TickCount64);
                tracking = true;
            }
            catch (System.IO.InvalidDataException) when (appending)
            {
                if (!IsCurrent) return;
                limitReached = true;
                StopAuto();
                Warn(L("已达长图上限，完成时仅保留预览部分。","Size limit reached. Finish to keep the preview."));
            }
            catch (OverlapException)
            {
                if (!IsCurrent || acceptPreview) return;
                // A compositor transition can fail to align for a single
                // frame. Stop sending wheel input immediately and read the
                // next frame in full, even if the sparse probe is unchanged.
                wheel.Stop();
                if (!retryNeeded)
                {
                    retryNeeded = tracking = true;
                    lastProbe = null;
                    if (sampler != null) sampler.Interval = ActiveInterval;
                    return;
                }
                Warn(Views == 1 ? L("重叠不足，请滚回首屏或从当前画面重新开始。",
                    "Not enough overlap. Return to the first view or retake it here.") :
                    L("重叠不足，请滚回预览末尾，再缓慢下滚。",
                    "Scroll back to the last preview, then down slowly."));
            }
            catch (Exception)
            {
                if (!IsCurrent || limitReached) return;
                retryNeeded = true;
                lastProbe = null;
                if (sequence == null) status.Text = CancelHint;
                if (!acceptPreview) Warn(L("暂时无法取图，正在重试…", "Capture interrupted. Retrying…"));
                if (sampler != null) sampler.Interval = TimeSpan.FromMilliseconds(400);
            }
            finally
            {
                aligning = false;
                if (IsCurrent) { Opacity = 1; UpdateButtons(); }
            }
        }

        internal async void Finish()
        {
            if (!IsCurrent || !ready || finishing) return;
            finishing = true;
            StopAuto();
            await activeCapture;
            if (!IsCurrent) return;
            if (!limitReached && !acceptPreview)
            {
                // Smooth scrolling may still be in flight when Enter arrives.
                // Drain it for a bounded interval, validating each intermediate
                // frame against the last accepted one. A real gap still needs
                // the explicit partial-image confirmation below.
                long deadline = Environment.TickCount64 + 330;
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    int views = Views;
                    await ReadAndJoin();
                    if (!IsCurrent) return;
                    if (limitReached || sequence == null || attempt == 5 || Environment.TickCount64 >= deadline ||
                        !retryNeeded && views == Views && (attempt > 0 || !backgroundReader)) break;
                    await Task.Delay(55);
                    if (!IsCurrent) return;
                }
            }
            if (!IsCurrent) return;
            if (sequence == null)
            {
                finishing = false;
                StartAuto();
                return;
            }
            if (!acceptPreview && (retryNeeded || limitReached))
            {
                // Never silently drop the final screen. Keep sampling so the
                // user can return to the overlap, or accept the preview as-is.
                acceptPreview = true;
                finishing = false;
                Warn(L("末屏未接入。再次完成仅保留预览部分。", "Last view not added. Finish again to keep the preview."));
                UpdateButtons();
                if (!limitReached) StartAuto();
                return;
            }
            try { accepted = await Task.Run(sequence.Build); }
            catch (Exception)
            {
                if (!IsCurrent) return;
                Warn(L("无法生成长图，请释放内存后重试。", "Free memory and retry."));
                finishing = false;
                UpdateButtons();
                if (!limitReached) StartAuto();
                return;
            }
            if (IsCurrent) Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            StopAuto();
            closed.Cancel();
            closed.Dispose();
            outline?.Dispose();
            outline = null;
            if (current == this) current = null;
            Completion.TrySetResult(accepted);
            accepted = null;
            sequence = null;
            pieces.Children.Clear();
            base.OnClosed(e);
        }
    }
}
