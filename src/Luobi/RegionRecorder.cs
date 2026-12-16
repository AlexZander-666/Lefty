using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal sealed partial class RegionRecorder : Window
{
    private static RegionRecorder? current;
    private readonly Appearance style;
    private readonly bool english;
    private readonly Rectangle area;
    private readonly ComboBox format = new() { ItemsSource = new[] { "MP4", "GIF", "APNG", "WebP" }, SelectedIndex = 0 };
    private readonly CheckBox system = new(), mic = new();
    private readonly StackPanel options = new();
    private readonly TextBlock notice = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 12) };
    private readonly Button action = new() { Padding = new Thickness(14, 7, 14, 7), IsDefault = true };
    private readonly Button pause = new() { Visibility = Visibility.Collapsed, Focusable = false,
        Padding = new Thickness(14,7,14,7), Margin = new Thickness(0,0,8,0) };
    private CancellationTokenSource? stop;
    private Task<bool>? encoding;
    private bool quitting;
    private volatile bool displayChanged;

    private CaptureFrame? outline;

    internal static void Start(Window owner, Rectangle area, Appearance style)
    {
        if (current != null) return;
        var window = new RegionRecorder(area, style);
        if (new WindowInteropHelper(owner).Handle != 0) window.Owner = owner;
        current = window;
        // Keep the caller suspended until the controls close, without the
        // forced activation and disabled application windows of ShowDialog.
        var loop = new DispatcherFrame();
        window.Closed += (_, _) => loop.Continue = false;
        try
        {
            window.Show();
            if (window.IsVisible) Dispatcher.PushFrame(loop);
        }
        finally
        {
            StopAll();
            window.outline?.Dispose();
            window.outline = null;
            current = null;
        }
    }

    internal static void StopAll()
    {
        if (current is not { } window || window.quitting) return;
        window.quitting = true;
        window.stop?.Cancel();
        // Leave time for the native stop watchdog, but never wait indefinitely for a driver on exit.
        try { window.encoding?.Wait(TimeSpan.FromSeconds(6)); }
        catch (AggregateException) { }
        if (window.IsVisible) window.Close();
    }

    private string T(string zh, string en) => english ? en : zh;

    private RegionRecorder(Rectangle area, Appearance style)
    {
        this.area = area;
        this.style = style;
        english = style.English;
        Palette.Apply(this, style);
        SetResourceReference(BackgroundProperty, "Paper");
        SetResourceReference(ForegroundProperty, "Ink");
        Title = T("左助 · ", "Lefty · ") + Features.Name(Feature.Record, english);
        Width = 370;
        SizeToContent = SizeToContent.Height;
        FontSize = 14;
        Topmost = true;
        ShowInTaskbar = ShowActivated = false;
        action.Focusable = false;
        Activated += (_, _) => action.Focusable = true;
        Deactivated += (_, _) => action.Focusable = false;
        SourceInitialized += (_, _) => HwndSource.FromHwnd(this.Handle())!.AddHook(ControlMessages);
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        bool positioned = false;
        void Adjust()
        {
            if (!IsLoaded || !IsVisible) return;
            PlaceControls(positioned);
            positioned = true;
        }
        Loaded += (_, _) =>
        {
            Adjust();
            if (displayChanged) return;
            if (!CaptureArea.ValidRecording(area))
            {
                action.IsEnabled = options.IsEnabled = false;
                notice.Text = T("请关闭录屏并改选较小的区域。", "Close the recorder and select a smaller region.");
                return;
            }
            try
            {
                outline = CaptureFrame.Show(area);
                outline.Update(Colors.DeepSkyBlue, T("录屏 · 准备", "Record · Ready"));
            }
            catch (Exception)
            {
                action.IsEnabled = options.IsEnabled = false;
                notice.Text = T("无法安全显示录屏边框，请关闭并在屏幕边缘留出少许空间后重试。",
                    "Cannot safely show the recording frame. Close and retry with a small margin around the selection.");
            }
        };
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Adjust));
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Adjust));
        DockPanel.SetDock(pause, Dock.Left);
        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children = { options, notice, new DockPanel { Children = { pause, action } } }
        };
        options.Children.Add(new TextBlock
        {
            Text = $"{area.Width} × {area.Height} px   ·   X {area.X}   Y {area.Y}",
            FontWeight = FontWeights.SemiBold, FontSize = 16, Margin = new Thickness(0, 0, 0, 12)
        });
        var advanced = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        options.Children.Add(new Expander { Header = T("高级设置", "Advanced"), Content = advanced,
            Foreground = Foreground });
        advanced.Children.Add(format);
        system.Content = T("默认设备的全部系统声音", "All sound on the default output");
        mic.Content = T("默认麦克风", "Default microphone");
        foreach (var check in new[] { system, mic })
        {
            check.SetResourceReference(ForegroundProperty, "Ink");
            check.Margin = new Thickness(0, 8, 0, 0);
            advanced.Children.Add(check);
            check.Click += (_, _) => Explain();
        }
        action.Content = T("开始录制", "Start recording");
        format.SelectionChanged += (_, _) => Explain();
        Explain();
        action.Click += (_, _) =>
        {
            if (stop == null) Record();
            else RequestStop();
        };
        Closing += (_, e) =>
        {
            if (quitting || stop == null) return;
            e.Cancel = true;
            RequestStop();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && !format.IsDropDownOpen)
            {
                e.Handled = true;
                Close();
            }
        };
    }

    private nint ControlMessages(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        // Physical coordinates may now refer to unrelated windows.
        if (message == 0x007E && !displayChanged && !quitting) // WM_DISPLAYCHANGE
        {
            displayChanged = true;
            pause.IsEnabled = false;
            stop?.Cancel();
            action.IsEnabled = options.IsEnabled = false;
            notice.Text = T("显示器配置已改变，录制已取消。请关闭并重新选择区域。",
                "Display changed. Recording cancelled. Close and select the region again.");
            outline?.Dispose();
            outline = null;
        }
        if (message == 0x0232) PlaceControls(true); // WM_EXITSIZEMOVE
        // Start/Stop can be clicked without taking focus from the recorded app.
        // The title and Advanced controls still allow deliberate keyboard focus.
        if (message == 0x0021 && (stop != null || action.IsMouseOver)) // WM_MOUSEACTIVATE
        {
            handled = true;
            return 3; // MA_NOACTIVATE
        }
        return 0;
    }

    private void PlaceControls(bool keepPosition)
    {
        if (!IsLoaded || !IsVisible || !Native.GetWindowRect(this.Handle(), out var r)) return;
        var frame = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        var screen = keepPosition ? System.Windows.Forms.Screen.FromHandle(this.Handle()) :
            System.Windows.Forms.Screen.FromRectangle(area);
        var placed = ScrollCapture.PlaceOnDesktop(area, screen, frame, keepPosition);
        if (placed.Location != frame.Location)
            Native.SetWindowPos(this.Handle(), 0, placed.Left, placed.Top, 0, 0, 0x15);
    }

    private void Explain()
    {
        if (displayChanged) return;
        bool video = format.SelectedIndex == 0;
        system.Visibility = mic.Visibility = video ? Visibility.Visible : Visibility.Collapsed;
        bool native = video && mic.IsChecked != true && system.IsChecked != true;
        var output = NativeMp4.OutputSize(area.Size);
        string sizing = native && output != area.Size
            ? T($"仅录选区，输出 {output.Width} × {output.Height} 像素。", $"Selected pixels only. Output {output.Width} × {output.Height} px. ")
            : "";
        notice.Text = (video ? T("MP4 · 24 帧/秒，最长 10 分钟。", "MP4 · 24 fps, up to 10 minutes. ") :
            T("无声动图，12 帧/秒，最长 30 秒。", "Silent animation, 12 fps, up to 30 seconds. ")) +
            (native ? T("无声。", "Silent. ") : T("此选项需要 FFmpeg。", "This option requires FFmpeg. ")) +
            sizing +
            T("倒计时 3 秒后录制选区内的一切，包括通知。自动保存到视频文件夹下的 Lefty。",
                "After 3 seconds, everything in the region is recorded, including notifications. Saved in Videos / Lefty.");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share,
        nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, [Out] char[] path, uint size, uint flags);

    // A Windows known folder or the entire user profile may be redirected to another local volume.
    // Check the resolved destination, not just the drive letter or the presence of a junction.
    internal static string LocalRecordingFolder(string folder)
    {
        if (!LocalPath(Path.Combine(folder, "Lefty"))) throw new IOException();
        using var handle = CreateFileW(folder, 0x80, FileShare.ReadWrite | FileShare.Delete, 0, 3, 0x02000000, 0);
        if (handle.IsInvalid || !File.GetAttributes(handle).HasFlag(FileAttributes.Directory)) throw new IOException();
        // A redirected folder can be longer than the requested path. Retry on the
        // same handle using Windows' required size, including its trailing NUL.
        var buffer = new char[128];
        uint count = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        if (count >= buffer.Length && count <= 32768)
        {
            buffer = new char[count];
            count = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Length, 0);
        }
        if (count <= 4 || count >= buffer.Length || !buffer.AsSpan(0, 4).SequenceEqual(@"\\?\")) throw new IOException();
        string path = new(buffer, 4, (int)count - 4);
        if (!LocalPath(Path.Combine(path, "Lefty"))) throw new IOException();
        return path;
    }

    internal static string NewRecordingPath(string videos, string extension, DateTime now)
    {
        if (extension is not ("mp4" or "gif" or "apng" or "webp")) throw new IOException();
        string expected = Path.Combine(LocalRecordingFolder(videos), "Lefty");
        Directory.CreateDirectory(expected);
        string folder = Path.Combine(videos, "Lefty");
        if (!LocalRecordingFolder(folder).Equals(expected, StringComparison.OrdinalIgnoreCase)) throw new IOException();
        string stem = $"Lefty-{now:yyyyMMdd-HHmmss}";
        for (int n = 0; n < 1000; n++)
        {
            string name = n == 0 ? stem : $"{stem}-{n}";
            string path = Path.Combine(expected, $"{name}.{extension}");
            if (ValidOutput(path, extension)) return path;
        }
        throw new IOException();
    }

    private void RequestStop()
    {
        if (displayChanged) return;
        stop?.Cancel();
        pause.IsEnabled = false;
        action.IsEnabled = false;
        notice.Text = T("正在结束录制…", "Finishing…");
        outline?.Update(Colors.Orange, T("正在结束录制…", "Finishing…"));
    }

    private async void Record()
    {
        using var session = new CancellationTokenSource();
        bool native = false, locatingFolder = false;
        stop = session;
        options.IsEnabled = false;
        action.Content = T("取消", "Cancel");
        try
        {
            if (displayChanged) return;
            if (!CaptureArea.ValidRecording(area))
                throw new InvalidOperationException(T("请改选较小的区域。", "Please select a smaller region."));
            // Windows 11 WDA_EXCLUDEFROMCAPTURE, including when recording the entire monitor.
            if (outline == null || !CaptureFrame.Exclude(this.Handle()))
                throw new InvalidOperationException(T("无法从录屏中排除控制窗。", "Cannot exclude recorder controls from the capture."));
            var ext = ((string)format.SelectedItem).ToLowerInvariant();
            bool loopback = ext == "mp4" && system.IsChecked == true;
            bool microphone = ext == "mp4" && mic.IsChecked == true;
            string? local = ext == "mp4" && !loopback && !microphone ? null :
                await Task.Run(FeaturePackages.LocalFfmpeg, session.Token);
            var plan = await PrepareEncodingAsync(ext, loopback || microphone, () => local, FindAsync,
                token => FeaturePackages.EnsureFfmpegAsync(this, style, token),
                token => FeaturePackages.EnsureAsync(this, style, Feature.Record, token), session.Token);
            if (!plan.Ready || quitting || session.IsCancellationRequested) return;
            native = plan.Encoder == null;
            locatingFolder = true;
            string path = await Task.Run(() => NewRecordingPath(
                Environment.GetFolderPath(Environment.SpecialFolder.MyVideos, Environment.SpecialFolderOption.Create),
                ext, DateTime.Now), session.Token);
            locatingFolder = false;
            session.Token.ThrowIfCancellationRequested();
            options.Visibility = Visibility.Collapsed;
            for (int count = 3; count > 0; count--)
            {
                notice.Text = T($"{count} 秒后录制选区…", $"Recording starts in {count}…");
                outline?.Update(Colors.Orange, T($"倒计时 {count}", $"Starting in {count}"));
                await Task.Delay(1000, session.Token);
            }
            string channels = (loopback ? T(" · 系统声", " · System") : "") + (microphone ? T(" · 麦克风", " · Mic") : "");
            var clock = new Stopwatch();
            var timeline = new NativeMp4.Timeline();
            void Tick()
            {
                string elapsed = (native ? timeline.Elapsed : clock.Elapsed).ToString(@"mm\:ss");
                if (native && timeline.Paused)
                {
                    notice.Text = T("已暂停   ", "Paused   ") + elapsed;
                    outline?.Update(Colors.Orange, T("已暂停 · ", "Paused · ") + elapsed);
                    return;
                }
                notice.Text = T("● 正在录制   ", "● Recording   ") + elapsed + " · " + format.SelectedItem + channels;
                outline?.Update(Colors.OrangeRed, T("录制中 · ", "REC · ") + elapsed);
            }
            void TogglePause(object sender, RoutedEventArgs args)
            {
                if (session.IsCancellationRequested) return;
                if (timeline.Paused) timeline.Resume(); else timeline.Pause();
                pause.Content = timeline.Paused ? T("继续", "Resume") : T("暂停", "Pause");
                Tick();
            }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => { if (!session.IsCancellationRequested) Tick(); };
            void Started()
            {
                if (quitting || session != stop || session.IsCancellationRequested) return;
                action.Content = T("停止并保存", "Stop and save");
                if (native)
                {
                    pause.Content = T("暂停", "Pause");
                    pause.IsEnabled = true;
                    pause.Visibility = Visibility.Visible;
                    pause.Click += TogglePause;
                }
                clock.Start();
                Tick();
                timer.Start();
            }
            if (native) notice.Text = T("正在准备首帧…", "Preparing the first frame…");
            else Started();
            session.CancelAfter(TimeSpan.FromSeconds(ext == "mp4" ? 600 : 30));
            bool saved;
            try
            {
                encoding = Task.Run(async () =>
                {
                    session.Token.ThrowIfCancellationRequested();
                    string folder = Path.GetDirectoryName(path)!;
                    if (!LocalRecordingFolder(folder).Equals(folder, StringComparison.OrdinalIgnoreCase) ||
                        !ValidOutput(path, ext)) return false;
                    if (native) return await NativeMp4.RecordAsync(area, path, session.Token,
                        firstFrame: () => Dispatcher.BeginInvoke(new Action(Started)), discard: () => displayChanged,
                        timeline: timeline).ConfigureAwait(false);
                    return await EncodeStagedAsync(path, temporary => loopback || microphone
                        ? EncodeAudioAsync(plan.Encoder!, area, temporary, loopback, microphone, session.Token)
                        : EncodeAsync(StagedCommand(plan.Encoder!, area, temporary, ext, null), null, session.Token),
                        () => displayChanged).ConfigureAwait(false);
                });
                if (native)
                {
                    // Some drivers can ignore cancellation. Let the worker own its resources
                    // until it returns, but release the dialog even if Windows never responds.
                    using var deadline = new CancellationTokenSource();
                    using var registration = session.Token.Register(() => deadline.CancelAfter(TimeSpan.FromSeconds(6)));
                    try { saved = await encoding.WaitAsync(deadline.Token); }
                    catch (OperationCanceledException) when (deadline.IsCancellationRequested) { saved = false; }
                }
                else saved = await encoding;
            }
            finally
            {
                timer.Stop();
                pause.Click -= TogglePause;
                pause.Visibility = Visibility.Collapsed;
            }
            if (!quitting && saved)
            {
                outline?.Update(Colors.MediumSpringGreen, T("已保存", "Saved"));
                MessageBox.Show(this, T("录制已保存。", "Recording saved.") + Environment.NewLine + path, Title);
                quitting = true;
                Close();
            }
            else if (!quitting && !displayChanged) ReportFailure(native);
        }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException e) when (encoding == null && !quitting)
        {
            MessageBox.Show(this, e.Message, Title);
        }
        catch (Exception ex)
        {
            if (!quitting && !displayChanged) ReportFailure(native, locatingFolder || ex is IOException or UnauthorizedAccessException, ex.HResult);
        }
        finally
        {
            stop = null;
            encoding = null;
            if (!quitting && !displayChanged)
            {
                options.IsEnabled = action.IsEnabled = true;
                options.Visibility = Visibility.Visible;
                action.Content = T("开始录制", "Start recording");
                outline?.Update(Colors.DeepSkyBlue, T("录屏 · 准备", "Record · Ready"));
                Explain();
            }
        }
    }

    // Keep the optional NAudio types out of both the native MP4 path and the
    // animation encoder, including their compiler-generated async state machines.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<bool> EncodeAudioAsync(string encoder, Rectangle area, FileStream reservation,
        bool loopback, bool microphone, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var audio = new RegionRecorderAudio();
        audio.Start(loopback, microphone, token);
        return await EncodeAsync(StagedCommand(encoder, area, reservation, "mp4", audio.Name), audio.FeedAsync, token)
            .ConfigureAwait(false);
    }

    private void ReportFailure(bool native, bool storage = false, int? code = null)
    {
        var reason = storage
            ? T("无法写入「视频」下的 Lefty 文件夹。请检查本地磁盘空间和写入权限。",
                "Cannot write to Videos / Lefty. Check local disk space and write access.")
            : native
                ? T("未能保存无声 MP4。请缩小选区重试，并检查 Windows H.264 编码支持和磁盘空间。",
                    "Could not save the silent MP4. Try a smaller region and check Windows H.264 support and disk space.")
                : T("未能保存录制。请检查 FFmpeg、所选音频设备和磁盘空间。",
                    "Could not save the recording. Check FFmpeg, selected audio devices and disk space.");
        MessageBox.Show(this, reason + (code.HasValue ? $"\n0x{code:X8}" : ""), Title);
    }
}
