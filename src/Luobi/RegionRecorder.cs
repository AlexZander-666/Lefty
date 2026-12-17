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
    private readonly Rectangle desktop = System.Windows.Forms.SystemInformation.VirtualScreen;
    private readonly Stopwatch sinceStart = new();
    private string format = "MP4";
    private readonly CheckBox system = new(), mic = new();
    private readonly StackPanel options = new() { Margin = new Thickness(0,0,0,10) };
    private readonly TextBlock notice = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 12) };
    private readonly Button action = new() { Padding = new Thickness(14, 7, 14, 7), IsDefault = true };
    private readonly Button pause = new() { Visibility = Visibility.Collapsed, Focusable = false,
        Padding = new Thickness(14,7,14,7), Margin = new Thickness(0,0,8,0) };
    private readonly Button discard = new() { Visibility = Visibility.Collapsed,
        Padding = new Thickness(10,7,10,7), Margin = new Thickness(8,0,0,0) };
    private readonly StackPanel confirmation = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0,12,0,0) };
    private RecordingDecision? recording;
    private Action? togglePause;
    private CancellationTokenSource? stop;
    private Task<bool>? encoding;
    private bool quitting;
    private volatile bool displayChanged;

    private CaptureFrame? outline;

    // Only the encoder may publish a staged file. A late click cannot undo
    // publication or delete an existing destination, even after a timeout.
    internal sealed class RecordingDecision
    {
        private const int Open = 0, Discard = 1, Publishing = 2;
        private int state;
        internal bool Discarded => Volatile.Read(ref state) == Discard;
        internal bool TryDiscard() => Interlocked.CompareExchange(ref state, Discard, Open) == Open;
        internal bool ShouldDiscard() => Interlocked.CompareExchange(ref state, Publishing, Open) == Discard;
    }

    internal enum RecordingKey { Ignore, Save, TogglePause, KeepRecording }
    internal static TimeSpan NativeStopDelay(TimeSpan elapsed, bool paused)
    {
        var remaining = TimeSpan.FromSeconds(NativeMp4.MaxSeconds) - elapsed;
        return remaining <= TimeSpan.Zero ? TimeSpan.Zero : paused ? Timeout.InfiniteTimeSpan : remaining;
    }

    internal static RecordingKey CommandFor(Key key, bool repeat, bool canPause, bool confirming) =>
        (key, repeat) switch
        {
            (Key.Enter or Key.Escape, false) => confirming ? RecordingKey.KeepRecording : RecordingKey.Save,
            (Key.Space, false) when canPause && !confirming => RecordingKey.TogglePause,
            _ => RecordingKey.Ignore
        };

    internal static (string Extension, bool Loopback, bool Microphone, int Countdown) PlanFor(
        bool immediate, string selectedFormat, bool systemAudio, bool microphone)
    {
        if (immediate) return ("mp4", false, false, 0);
        bool video = selectedFormat == "MP4";
        return (selectedFormat.ToLowerInvariant(), video && systemAudio, video && microphone, 3);
    }

    // A held or double-tapped Enter can cross the selector/recorder window boundary.
    // Ignore it throughout preparation and briefly after the first frame.
    internal static bool IgnoreEnter(bool repeat, bool preparing, TimeSpan elapsed) =>
        repeat || preparing || elapsed < TimeSpan.FromMilliseconds(500);

    private bool ValidArea() => !displayChanged && CaptureArea.ValidRecording(area) &&
        desktop.Contains(area) && desktop == System.Windows.Forms.SystemInformation.VirtualScreen;

    internal static void Start(Window owner, Rectangle area, Appearance style, bool startRecording = false)
    {
        if (current != null) return;
        var window = new RegionRecorder(area, style, startRecording);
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

    private RegionRecorder(Rectangle area, Appearance style, bool startRecording)
    {
        this.area = area;
        this.style = style;
        english = style.English;
        Palette.Apply(this, style);
        SetResourceReference(BackgroundProperty, "Paper");
        SetResourceReference(ForegroundProperty, "Ink");
        Title = T("左助 · ", "Lefty · ") + Features.Name(Feature.Record, english);
        WindowStyle = WindowStyle.None;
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
            if (!ValidArea())
            {
                action.IsEnabled = options.IsEnabled = false;
                notice.Visibility = Visibility.Visible;
                notice.Text = T("请关闭录屏并改选较小的区域。", "Close the recorder and select a smaller region.");
                return;
            }
            try
            {
                outline = CaptureFrame.Show(area);
                outline.Update(Colors.White, T("录屏 · 准备", "Record · Ready"));
            }
            catch (Exception)
            {
                action.IsEnabled = options.IsEnabled = false;
                notice.Visibility = Visibility.Visible;
                notice.Text = T("无法安全显示录屏边框，请关闭并在屏幕边缘留出少许空间后重试。",
                    "Cannot safely show the recording frame. Close and retry with a small margin around the selection.");
                return;
            }
            if (startRecording) Record(immediate: true);
        };
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Adjust));
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Adjust));
        DockPanel.SetDock(pause, Dock.Left);
        DockPanel.SetDock(discard, Dock.Right);
        ActionIcon(discard, "🗑", T("丢弃…", "Discard…"));
        discard.Click += (_, _) =>
        {
            if (stop is { IsCancellationRequested: false } && recording != null)
                confirmation.Visibility = Visibility.Visible;
        };
        // Keep the question inside the excluded recorder HWND. Put the
        // destructive action opposite the original click to avoid double taps.
        var confirm = new Button { Padding = new Thickness(10,6,10,6) };
        var keep = new Button { Padding = confirm.Padding };
        ActionIcon(confirm, "✓", T("确认丢弃", "Discard recording"));
        ActionIcon(keep, "↩", T("返回并继续录制", "Go back and keep recording"));
        confirm.Click += (_, _) =>
        {
            if (confirmation.IsVisible && stop is { IsCancellationRequested: false } &&
                recording?.TryDiscard() == true) RequestStop();
        };
        keep.Click += (_, _) => confirmation.Visibility = Visibility.Collapsed;
        confirmation.Children.Add(new TextBlock
        {
            Text = T("停止并丢弃本次录制？无法撤销。", "Stop and discard this recording? This cannot be undone."),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,8)
        });
        DockPanel.SetDock(confirm, Dock.Left);
        DockPanel.SetDock(keep, Dock.Right);
        confirmation.Children.Add(new DockPanel { LastChildFill = false, Children = { confirm, keep } });
        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children = { RecorderHeader(), options, notice, new DockPanel { Children = { pause, discard, action } }, confirmation }
        };
        AddFormatOptions();
        system.Content = T("默认设备的全部系统声音", "All sound on the default output");
        mic.Content = T("默认麦克风", "Default microphone");
        foreach (var check in new[] { system, mic })
        {
            StyleOption(check);
            options.Children.Add(check);
        }
        ActionIcon(action, "●", T("开始录制", "Start recording"), "Enter");
        ActionIcon(pause, "Ⅱ", T("暂停", "Pause"), "Space");
        pause.Click += (_, _) => togglePause?.Invoke();
        if (startRecording)
        {
            options.Visibility = Visibility.Collapsed;
            notice.Visibility = Visibility.Visible;
            notice.Text = T("正在准备无声 MP4…", "Preparing silent MP4…");
        }
        else UpdateOptions();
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
            if (e.Key == Key.Enter && stop != null &&
                IgnoreEnter(e.IsRepeat, !sinceStart.IsRunning, sinceStart.Elapsed))
            {
                e.Handled = true;
                return;
            }
            if (recording != null && e.Key is Key.Enter or Key.Space or Key.Escape)
            {
                // Let keyboard users operate focused buttons with Space.
                if (e.Key == Key.Space && Keyboard.FocusedElement is Button button && button != action) return;
                e.Handled = true;
                if (Keyboard.Modifiers != ModifierKeys.None || stop?.IsCancellationRequested != false) return;
                switch (CommandFor(e.Key, e.IsRepeat, togglePause != null, confirmation.IsVisible))
                {
                    case RecordingKey.Save: RequestStop(); break;
                    case RecordingKey.TogglePause: togglePause?.Invoke(); break;
                    case RecordingKey.KeepRecording: confirmation.Visibility = Visibility.Collapsed; break;
                }
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (!e.IsRepeat) Close();
            }
            else if (e.IsRepeat && e.Key == Key.Enter) e.Handled = true;
        };
    }

    private nint ControlMessages(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        // Physical coordinates may now refer to unrelated windows.
        if (message == 0x007E && !displayChanged && !quitting) // WM_DISPLAYCHANGE
        {
            displayChanged = true;
            pause.IsEnabled = false;
            discard.Visibility = confirmation.Visibility = Visibility.Collapsed;
            stop?.Cancel();
            action.IsEnabled = options.IsEnabled = false;
            notice.Visibility = Visibility.Visible;
            notice.Text = T("显示器配置已改变，录制已取消。请关闭并重新选择区域。",
                "Display changed. Recording cancelled. Close and select the region again.");
            outline?.Dispose();
            outline = null;
        }
        if (message == 0x0232) PlaceControls(true); // WM_EXITSIZEMOVE
        // Start/Stop can be clicked without taking focus from the recorded app.
        // The title and format controls still allow deliberate keyboard focus.
        if (message == 0x0021 && (lParam & 0xffff) == 1 && (stop != null || action.IsMouseOver)) // WM_MOUSEACTIVATE, HTCLIENT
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

    private void UpdateOptions()
    {
        if (displayChanged) return;
        bool video = format == "MP4";
        system.Visibility = mic.Visibility = video ? Visibility.Visible : Visibility.Collapsed;
        notice.Text = "";
        notice.Visibility = Visibility.Collapsed;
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
        if (displayChanged || stop is not { IsCancellationRequested: false } session) return;
        // Between the first read and the dispatcher notification the action
        // still says Cancel. Do not publish a one-frame movie in that gap.
        if (discard.Visibility != Visibility.Visible) recording?.TryDiscard();
        session.Cancel();
        discard.Visibility = confirmation.Visibility = Visibility.Collapsed;
        pause.IsEnabled = false;
        action.IsEnabled = false;
        notice.Text = recording?.Discarded == true ? T("正在丢弃录制…", "Discarding…") : T("正在结束录制…", "Finishing…");
        outline?.Update(Colors.Silver, notice.Text);
    }

    private async void Record(bool immediate = false)
    {
        if (stop != null || quitting || displayChanged || !IsVisible) return;
        using var session = new CancellationTokenSource();
        var decision = new RecordingDecision();
        bool DiscardOutput() => displayChanged || decision.ShouldDiscard();
        bool native = false, locatingFolder = false;
        stop = session;
        sinceStart.Reset();
        action.IsDefault = false;
        options.IsEnabled = false;
        notice.Visibility = Visibility.Visible;
        ActionIcon(action, "×", T("取消", "Cancel"), "Esc");
        try
        {
            if (displayChanged) return;
            if (!ValidArea())
                throw new InvalidOperationException(T("请改选较小的区域。", "Please select a smaller region."));
            // Windows 11 WDA_EXCLUDEFROMCAPTURE, including when recording the entire monitor.
            if (outline == null || !CaptureFrame.Exclude(this.Handle()))
                throw new InvalidOperationException(T("无法从录屏中排除控制窗。", "Cannot exclude recorder controls from the capture."));
            var (ext, loopback, microphone, countdown) = PlanFor(immediate, format,
                system.IsChecked == true, mic.IsChecked == true);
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
            for (int count = countdown; count > 0; count--)
            {
                notice.Text = T($"{count} 秒后录制选区…", $"Recording starts in {count}…");
                outline?.Update(Colors.Silver, T($"倒计时 {count}", $"Starting in {count}"));
                await Task.Delay(1000, session.Token);
            }
            // Ensure the selector is gone even without a countdown. Revalidate after
            // asynchronous setup before any encoder, loopback device or microphone starts.
            await Task.Run(Snip.FlushDesktop, session.Token);
            session.Token.ThrowIfCancellationRequested();
            if (quitting || !IsVisible || !ValidArea() || outline == null || !CaptureFrame.Exclude(this.Handle()))
                throw new InvalidOperationException(T("无法核实录制区域，请关闭并重新框选。",
                    "Could not verify the recording region. Close and reselect."));
            string channels = (loopback ? T(" · 系统声", " · System") : "") + (microphone ? T(" · 麦克风", " · Mic") : "");
            var clock = new Stopwatch();
            var timeline = new NativeMp4.Timeline();
            bool pausing = false;
            void Tick()
            {
                string elapsed = (native ? timeline.Elapsed : clock.Elapsed).ToString(@"mm\:ss");
                if (native && timeline.Paused)
                {
                    notice.Text = (pausing ? T("正在暂停…  ", "Pausing…  ") : T("已暂停   ", "Paused   ")) + elapsed;
                    outline?.Update(Colors.Silver, notice.Text);
                    return;
                }
                notice.Text = T("● 正在录制   ", "● Recording   ") + elapsed + " · " + format + channels;
                outline?.Update(Colors.White, T("录制中 · ", "REC · ") + elapsed);
            }
            async void TogglePause()
            {
                if (pausing || session.IsCancellationRequested) return;
                if (timeline.Paused) timeline.Resume();
                else
                {
                    pausing = true;
                    pause.IsEnabled = false;
                    var drained = timeline.PauseAsync();
                    Tick();
                    try { await drained.WaitAsync(session.Token); }
                    catch (OperationCanceledException) { return; }
                    if (quitting || session != stop || session.IsCancellationRequested || recording != decision) return;
                    pausing = false;
                    pause.IsEnabled = true;
                }
                // Acknowledged pauses consume no recording time. Keep the
                // deadline armed while a potentially stuck driver drains.
                session.CancelAfter(NativeStopDelay(timeline.Elapsed, timeline.Paused));
                ActionIcon(pause, timeline.Paused ? "▶" : "Ⅱ", timeline.Paused ? T("继续", "Resume") : T("暂停", "Pause"), "Space");
                Tick();
            }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => { if (!session.IsCancellationRequested) Tick(); };
            void Started()
            {
                if (quitting || session != stop || session.IsCancellationRequested || recording != decision) return;
                sinceStart.Restart();
                discard.Visibility = Visibility.Visible;
                ActionIcon(action, "■", T("停止并保存", "Stop and save"), "Enter / Esc");
                if (native)
                {
                    session.CancelAfter(NativeStopDelay(timeline.Elapsed, timeline.Paused));
                    ActionIcon(pause, "Ⅱ", T("暂停", "Pause"), "Space");
                    pause.IsEnabled = true;
                    pause.Visibility = Visibility.Visible;
                    togglePause = TogglePause;
                }
                clock.Start();
                Tick();
                timer.Start();
            }
            recording = decision;
            if (native) notice.Text = T("正在准备首帧…", "Preparing the first frame…");
            else Started();
            session.CancelAfter(TimeSpan.FromSeconds(ext == "mp4" ? NativeMp4.MaxSeconds : 30));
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
                        firstFrame: () => Dispatcher.BeginInvoke(new Action(Started)), discard: DiscardOutput,
                        timeline: timeline).ConfigureAwait(false);
                    return await EncodeStagedAsync(path, temporary => loopback || microphone
                        ? EncodeAudioAsync(plan.Encoder!, area, temporary, loopback, microphone, session.Token)
                        : EncodeAsync(StagedCommand(plan.Encoder!, area, temporary, ext, null), null, session.Token),
                        DiscardOutput).ConfigureAwait(false);
                });
                if (native)
                {
                    // Some drivers can ignore cancellation. Let the worker own its resources
                    // until it returns, but release the dialog even if Windows never responds.
                    using var deadline = new CancellationTokenSource();
                    using var registration = session.Token.Register(() => deadline.CancelAfter(TimeSpan.FromSeconds(6)));
                    try { saved = await encoding.WaitAsync(deadline.Token); }
                    catch (OperationCanceledException) when (deadline.IsCancellationRequested)
                    {
                        decision.TryDiscard();
                        throw new TimeoutException();
                    }
                }
                else saved = await encoding;
            }
            finally
            {
                timer.Stop();
                togglePause = null;
                recording = null;
                action.ToolTip = null;
                pause.Visibility = discard.Visibility = confirmation.Visibility = Visibility.Collapsed;
            }
            if (!quitting && saved)
            {
                outline?.Update(Colors.White, T("已保存", "Saved"));
                MessageBox.Show(this, T("录制已保存。", "Recording saved.") + Environment.NewLine + path, Title);
                quitting = true;
                Close();
            }
            else if (!quitting && !displayChanged && !decision.Discarded) ReportFailure(native);
        }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException e) when (encoding == null && !quitting)
        {
            MessageBox.Show(this, e.Message, Title);
        }
        catch (Exception ex)
        {
            if (!quitting && !displayChanged)
            {
                if (decision.Discarded)
                    MessageBox.Show(this, T("录制未正常结束。请检查「视频」下的 Lefty 文件夹，可能留有临时文件。",
                        "Recording did not finish cleanly. Check Videos / Lefty for temporary files."), Title);
                else ReportFailure(native, locatingFolder || ex is IOException or UnauthorizedAccessException, ex.HResult);
            }
        }
        finally
        {
            stop = null;
            encoding = null;
            // Cancelling a direct start before the first frame should return to
            // the caller, even if the encoder hasn't acquired its decision yet.
            bool cancelledStart = immediate && session.IsCancellationRequested && !sinceStart.IsRunning;
            if (!quitting && !displayChanged && (decision.Discarded || cancelledStart))
            {
                quitting = true;
                Close();
            }
            if (!quitting && !displayChanged)
            {
                options.IsEnabled = action.IsEnabled = true;
                options.Visibility = Visibility.Visible;
                action.IsDefault = true;
                ActionIcon(action, "●", T("开始录制", "Start recording"), "Enter");
                outline?.Update(Colors.White, T("录屏 · 准备", "Record · Ready"));
                UpdateOptions();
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
