using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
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
        Func<Rectangle, Rectangle, byte[]>? probe = null, bool backgroundReader = false, Action? reselect = null)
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
        var session = new Session(area, style, read, probe, backgroundReader || read == Snip.Read, reselect != null);
        current = session;
        try { session.Show(); }
        catch
        {
            current = null;
            throw;
        }
        return reselect == null ? session.Completion.Task : CompleteAsync(session, reselect);
    }

    private static async Task<BitmapSource?> CompleteAsync(Session session, Action reselect)
    {
        // The caller loops back to selection only after the old HWND, outline
        // and temporary hotkeys are gone. Never nest another modal selector.
        var image = await session.Completion.Task;
        if (session.ReselectRequested && current == null) reselect();
        return image;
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
        private bool ready, finishing, limitReached, controlsExcluded, retryNeeded, stalled;
        private int overlapMisses;
        private long firstMiss;
        internal bool ReselectRequested { get; private set; }
        private CaptureFrame? outline;
        private bool IsCurrent => current == this;
        private bool CanSample => IsCurrent && activeCapture.IsCompleted && !limitReached && !finishing;
        private Task activeCapture = Task.CompletedTask;
        private readonly DrawingGroup pieces = new();
        private readonly Image preview = new() { Stretch = Stretch.Fill };
        private readonly Border latest = new()
        {
            VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
            BorderThickness = new Thickness(1), BorderBrush = Brushes.Black,
            Child = new System.Windows.Shapes.Rectangle
            {
                Stroke = Brushes.White, StrokeThickness = 2, StrokeDashArray = new DoubleCollection { 3, 2 }
            }
        };
        private readonly Grid sheet = new() { HorizontalAlignment = HorizontalAlignment.Center };
        private readonly WrapPanel hints = new()
        {
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0,3,0,0)
        };
        private readonly TextBlock note = new()
        {
            Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            Visibility = Visibility.Collapsed, Margin = new Thickness(6,1,6,5)
        };
        private Sequence? sequence;
        private BitmapSource? accepted;
        private bool enter, escape;
        private const int FinishId = 1, CancelId = 2;
        internal int Views { get; private set; }
        internal bool WaitingForMatch => stalled;
        internal bool NeedsRetry => retryNeeded;
        internal DrawingImage Preview => (DrawingImage)preview.Source;
        internal double LatestHeight => latest.Height;
        internal string Notice => note.Text;
        private string L(string zh, string en) => english ? en : zh;

        private static readonly Brush Neutral = new SolidColorBrush(Color.FromRgb(72, 72, 72));
        private readonly Button autoScroll = ActionButton(), retake = ActionButton(), changeArea = ActionButton();
        private readonly StackPanel tools = new()
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0,5,0,0), Visibility = Visibility.Hidden
        };
        private readonly UniformGrid confirmation = new() { Rows = 1, Columns = 2, Visibility = Visibility.Collapsed };
        private readonly TextBlock question = new()
        {
            Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center, Margin = new Thickness(6, 6, 6, 8), Visibility = Visibility.Collapsed
        };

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

        private static void Tool(Button button, string title, string path)
        {
            if (Equals(button.ToolTip, title)) return;
            button.ToolTip = title;
            AutomationProperties.SetName(button,title);
            button.Cursor = Cursors.Hand;
            button.Content = new System.Windows.Shapes.Path
            {
                Width = 17, Height = 17, Stroke = button.Foreground, StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round, Data = Geometry.Parse(path)
            };
        }

        private void AddHint(string text, Action run)
        {
            var hint = new TextBlock
            {
                Text = text, Foreground = new SolidColorBrush(Color.FromRgb(205,205,205)),
                FontSize = 11.5, Padding = new Thickness(6,4,6,4), Cursor = Cursors.Hand,
                Background = Brushes.Transparent
            };
            hint.MouseLeftButtonUp += (_,e) => { e.Handled = true; run(); };
            hints.Children.Add(hint);
        }

        internal void SetHints(bool canCancel, bool canConfirm)
        {
            hints.Children.Clear();
            AddHint(canCancel ? L("ESC 取消","ESC Cancel") : L("右击取消","Right-click to cancel"), BackOrCancel);
            AddHint(canConfirm ? L("ENTER 确认","ENTER Confirm") : L("双击确认","Double-click to confirm"), Finish);
        }

        private void ShowTools() => tools.Visibility = !finishing && (IsMouseOver || wheel.Active)
            ? Visibility.Visible : Visibility.Hidden;

        private void UpdateButtons()
        {
            changeArea.IsEnabled = !finishing;
            retake.IsEnabled = Views == 1 && stalled && !limitReached && !finishing;
            retake.Visibility = retake.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
            autoScroll.Background = wheel.Active ? Brushes.White : Neutral;
            autoScroll.Foreground = wheel.Active ? Brushes.Black : Brushes.White;
            if (wheel.Active) Tool(autoScroll,L("停止自动下滚","Stop auto-scroll"),"M4 4H13V13H4Z");
            else Tool(autoScroll,L("自动下滚","Auto-scroll"),"M3 4L8.5 9L14 4 M3 9L8.5 14L14 9");
            autoScroll.IsEnabled = wheel.Active || (sequence != null && !finishing && !retryNeeded && !limitReached &&
                originalTarget is { } target && WheelReceiver() == target);
            ShowTools();
        }

        internal Session(Rectangle area, Appearance style, Func<Rectangle, BitmapSource> read,
            Func<Rectangle, Rectangle, byte[]>? probe, bool backgroundReader, bool canReselect = false)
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
            sheet.Children.Add(new Border
            {
                BorderThickness = new Thickness(1), BorderBrush = Brushes.White,
                Child = new Border { BorderThickness = new Thickness(1), BorderBrush = Brushes.Black }
            });
            sheet.Children.Add(latest);
            sheet.Visibility = Visibility.Collapsed;
            Tool(retake,L("重取首屏","Retake first view"),"M2 7A6.5 6.5 0 1 1 3 12 M2 2V7H7");
            retake.Click += (_, _) => RetakeFirst();
            changeArea.Visibility = canReselect ? Visibility.Visible : Visibility.Collapsed;
            Tool(changeArea,L("重选区域","Reselect area"),"M2 6V2H6 M11 2H15V6 M15 11V15H11 M6 15H2V11");
            changeArea.Click += (_, _) => AskReselect();
            tools.Children.Add(autoScroll);
            tools.Children.Add(changeArea);
            tools.Children.Add(retake);
            MouseEnter += (_,_) => ShowTools();
            MouseLeave += (_,_) => ShowTools();
            var back = ActionButton();
            Tool(back,L("返回", "Back"),"M7 3L2 8L7 13 M2 8H15");
            back.Click += (_, _) => BackOrCancel();
            var confirm = ActionButton();
            Tool(confirm,L("确认重选", "Reselect"),"M2 9L6 13L15 4");
            confirm.PreviewMouseLeftButtonDown += (_, e) => { if (e.ClickCount > 1) e.Handled = true; };
            confirm.Click += (_, _) =>
            {
                if (!IsCurrent || !confirmation.IsVisible) return;
                ReselectRequested = true;
                Close();
            };
            confirmation.Children.Add(back);
            confirmation.Children.Add(confirm);
            UpdateButtons();
            autoScroll.Click += (_, _) => ToggleWheel();
            Content = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(30, 30, 30)),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(5, 5, 5, 3),
                Child = new StackPanel { Children = { new Grid { Children = { sheet,tools } },
                    note, hints, question, confirmation } }
            };
            SourceInitialized += (_, _) =>
            {
                var hwnd = this.Handle();
                HwndSource.FromHwnd(hwnd)!.AddHook(Messages);
                // Hotkeys are scoped to this one capture HWND. No keyboard hook,
                // input log or simulated keystrokes in the document underneath.
                if (!Program.Testing)
                {
                    enter = Native.RegisterHotKey(hwnd, FinishId, 0x4000, 13);
                    escape = Native.RegisterHotKey(hwnd, CancelId, 0x4000, 27);
                }
                SetHints(escape || Program.Testing, enter || Program.Testing);
            };
            MouseDoubleClick += (_, e) =>
            {
                if (e.ChangedButton == MouseButton.Left && sheet.IsMouseOver) Finish();
            };
            MouseRightButtonUp += (_, _) => BackOrCancel();
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; if (!e.IsRepeat) BackOrCancel(); }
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
                    Warn(L("请重新框选，至少 6 × 24 像素，单边最多 5000 像素，最多 2400 万像素。",
                        "Reselect at least 6 × 24 px, up to 5000 px per side and 24 MP."));
                    return;
                }
                try { outline = CaptureFrame.Show(area); }
                catch (Exception) { /* A failed outline must never disable an otherwise safe capture. */ }
                outline?.Update(Colors.White, "");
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
                if (wParam == CancelId && escape) { handled = true; BackOrCancel(); }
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
            double controls = confirmation.IsVisible ? 132 : 76;
            if (Math.Max(work.Right-area.Right,area.Left-work.Left) < Width*dpi.DpiScaleX)
            {
                double strip = Math.Max(area.Top-work.Top,work.Bottom-area.Bottom) / dpi.DpiScaleY;
                if (strip >= controls + 50) available = strip;
            }
            double maxHeight = Math.Max(50, available - controls);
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
            if (note.Text == text) return;
            note.Text = text;
            note.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            outline?.Update(text.Length == 0 ? Colors.White : Colors.Silver, "");
        }

        private void ShowProgress(Sequence joined, BitmapSource frame)
        {
            // Reuse committed strips. The dashed viewport is an overlay, never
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
        }

        private Task CaptureView()
        {
            if (!CanSample) return activeCapture;
            return activeCapture = CaptureBurst();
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

        private async void AskReselect()
        {
            if (!IsCurrent || finishing || changeArea.Visibility != Visibility.Visible) return;
            finishing = true;
            StopAuto();
            await activeCapture;
            // Idle probes are independent of activeCapture. StopAuto prevents
            // new work while the last read returns to the dispatcher.
            while (IsCurrent && probing) await Task.Delay(16);
            if (!IsCurrent) return;
            hints.Visibility = note.Visibility = Visibility.Collapsed;
            question.Text = sequence == null ? L("重新框选长截图区域？", "Select another area?") :
                L("重选将丢弃当前长图。继续吗？", "Discard this preview and select another area?");
            question.Visibility = confirmation.Visibility = Visibility.Visible;
            ResizePreview();
        }

        private void BackOrCancel()
        {
            if (!IsCurrent) return;
            if (!confirmation.IsVisible) { Close(); return; }
            question.Visibility = confirmation.Visibility = Visibility.Collapsed;
            hints.Visibility = Visibility.Visible;
            note.Visibility = note.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            finishing = false;
            ResizePreview();
            UpdateButtons();
            if (ready && !limitReached) StartAuto();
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

        private void ReadFailed()
        {
            if (!IsCurrent || limitReached) return;
            overlapMisses = 0;
            retryNeeded = true;
            lastProbe = null;
            wheel.Stop();
            if (sequence == null) Warn(L("正在重试…", "Retrying…"));
            if (sampler != null) sampler.Interval = TimeSpan.FromMilliseconds(400);
            UpdateButtons();
        }

        private async Task ReadAndJoin(bool replaceFirst = false, BitmapSource? buffered = null)
        {
            bool appending = false;
            try
            {
                BitmapSource? frame = buffered;
                if (frame == null) await Dispatcher.Yield(DispatcherPriority.Background);
                if (!IsCurrent || limitReached) return;
                if (frame == null && !controlsExcluded && (!Native.GetWindowRect(this.Handle(), out var r) ||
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
                bool? added = await Task.Run<bool?>(() => EmptyFrame(frame) ? null : previous == null || previous.Append(frame));
                appending = false;
                if (!IsCurrent) return;
                overlapMisses = 0;
                if (!added.HasValue)
                {
                    retryNeeded = true;
                    lastProbe = null;
                    wheel.Stop();
                    if (sequence == null) Warn(L("首屏空白，正在重试…", "First view is blank. Retrying…"));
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
                if (note.Text.Length != 0) Warn("");
                retryNeeded = stalled = false;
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
            }
            catch (OverlapException)
            {
                if (!IsCurrent) return;
                // Several samples can belong to one compositor transition.
                // Freeze wheel dispatch immediately, but keep sampling at full
                // cadence against the last verified frame until it settles.
                retryNeeded = true;
                if (++overlapMisses == 1) firstMiss = Environment.TickCount64;
                if (finishing || overlapMisses < 3 || Environment.TickCount64 - firstMiss < 330)
                {
                    tracking = true;
                    lastProbe = null;
                    if (sampler != null) sampler.Interval = ActiveInterval;
                    return;
                }
                stalled = true;
                wheel.Stop();
            }
            catch (Exception) { ReadFailed(); }
            finally
            {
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
            if (!limitReached)
            {
                // Smooth scrolling may still be in flight when Enter arrives.
                // Drain it for a bounded interval, validating each intermediate
                // frame against the last accepted one. Never append a gap.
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
                UpdateButtons();
                StartAuto();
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

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (e.Cancel) { ReselectRequested = false; return; }
            // Release only registrations owned by this controller while the
            // HWND is still alive, before the next selector handles Enter.
            if (enter) Native.UnregisterHotKey(this.Handle(), FinishId);
            if (escape) Native.UnregisterHotKey(this.Handle(), CancelId);
            enter = escape = false;
        }

        protected override void OnClosed(EventArgs e)
        {
            StopAuto();
            closed.Cancel();
            closed.Dispose();
            outline?.Dispose();
            outline = null;
            if (current == this) current = null;
            var result = accepted;
            accepted = null;
            sequence = null;
            probe = null;
            pieces.Children.Clear();
            base.OnClosed(e);
            Completion.TrySetResult(result);
        }
    }
}
