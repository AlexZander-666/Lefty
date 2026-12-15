using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal sealed partial class RegionRecorder : Window
{
    private static RegionRecorder? current;
    private readonly bool english;
    private readonly Rectangle area;
    private readonly ComboBox format = new() { ItemsSource = new[] { "MP4", "GIF", "APNG", "WebP" }, SelectedIndex = 0 };
    private readonly CheckBox system = new(), mic = new();
    private readonly StackPanel options = new();
    private readonly TextBlock notice = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 12) };
    private readonly Button action = new() { Padding = new Thickness(14, 7, 14, 7), IsDefault = true };
    private CancellationTokenSource? stop;
    private Task<bool>? encoding;
    private bool quitting;

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(nint handle, uint affinity);

    internal static void Start(Window owner, Rectangle area, Appearance style)
    {
        if (current != null) { current.Activate(); return; }
        var window = new RegionRecorder(area, style);
        if (new WindowInteropHelper(owner).Handle != 0) window.Owner = owner;
        current = window;
        try { window.ShowDialog(); }
        finally { StopAll(); current = null; }
    }

    internal static void StopAll()
    {
        if (current is not { } window) return;
        window.quitting = true;
        window.stop?.Cancel();
        // Session finalization never needs the UI thread.
        try { window.encoding?.Wait(); }
        catch (AggregateException) { }
        if (window.IsVisible) window.Close();
    }

    private string T(string zh, string en) => english ? en : zh;

    private RegionRecorder(Rectangle area, Appearance style)
    {
        this.area = area;
        english = style.English;
        Palette.Apply(this, style);
        SetResourceReference(BackgroundProperty, "Paper");
        SetResourceReference(ForegroundProperty, "Ink");
        Title = T("左助 · 区域录屏", "Lefty · Record region");
        Width = 370;
        SizeToContent = SizeToContent.Height;
        FontSize = 14;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        bool positioned = false;
        void Adjust()
        {
            if (!IsLoaded || !IsVisible) return;
            PlaceControls(positioned);
            positioned = true;
        }
        Loaded += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Adjust));
        SizeChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Adjust));
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(Adjust));
        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children = { options, notice, action }
        };
        options.Children.Add(new TextBlock
        {
            Text = $"{area.Width} × {area.Height} px   ·   X {area.X}   Y {area.Y}",
            FontWeight = FontWeights.SemiBold, FontSize = 16, Margin = new Thickness(0, 0, 0, 12)
        });
        options.Children.Add(format);
        system.Content = T("默认设备的全部系统声音", "All sound on the default output");
        mic.Content = T("默认麦克风", "Default microphone");
        foreach (var check in new[] { system, mic })
        {
            check.SetResourceReference(ForegroundProperty, "Ink");
            check.Margin = new Thickness(0, 8, 0, 0);
            options.Children.Add(check);
        }
        action.Content = T("选择新文件并开始录制…", "Choose a new file and record…");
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

    private void PlaceControls(bool keepPosition)
    {
        if (!IsLoaded || !IsVisible || !Native.GetWindowRect(this.Handle(), out var r)) return;
        var frame = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
        var screen = keepPosition ? System.Windows.Forms.Screen.FromHandle(this.Handle()) :
            System.Windows.Forms.Screen.FromRectangle(area);
        var placed = ScrollCapture.PlaceControls(area, screen.WorkingArea, frame, keepPosition);
        if (placed.Location != frame.Location)
            Native.SetWindowPos(this.Handle(), 0, placed.Left, placed.Top, 0, 0, 0x15);
    }

    private void Explain()
    {
        bool video = format.SelectedIndex == 0;
        system.Visibility = mic.Visibility = video ? Visibility.Visible : Visibility.Collapsed;
        notice.Text = (video ? T("24 帧/秒，最长 10 分钟。", "24 fps, up to 10 minutes. ") :
            T("无声动图，12 帧/秒，最长 30 秒。", "Silent animation, 12 fps, up to 30 seconds. ")) +
            T("将录制选区内的一切，包括通知。保存后倒计时 3 秒。需本机 FFmpeg。",
                "Records everything inside the region, including notifications. A 3-second countdown follows Save. Requires local FFmpeg.");
    }

    private void RequestStop()
    {
        stop?.Cancel();
        action.IsEnabled = false;
        notice.Text = T("正在结束录制…", "Finishing…");
    }

    private async void Record()
    {
        using var session = new CancellationTokenSource();
        stop = session;
        options.IsEnabled = false;
        action.Content = T("取消", "Cancel");
        try
        {
            if (area.Width < 6 || area.Height < 6 || area.Width > 8192 || area.Height > 8192 ||
                (long)area.Width * area.Height > 9_000_000)
                throw new InvalidOperationException(T("请改选较小的区域。", "Please select a smaller region."));
            // Windows 11 WDA_EXCLUDEFROMCAPTURE, including when recording the entire monitor.
            if (!SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle, 0x11))
                throw new InvalidOperationException(T("无法从录屏中排除控制窗。", "Cannot exclude recorder controls from the capture."));
            notice.Text = T("正在检查本机 FFmpeg…", "Checking local FFmpeg…");
            var ffmpeg = await FindAsync(session.Token);
            session.Token.ThrowIfCancellationRequested();
            if (ffmpeg == null)
                throw new InvalidOperationException(T("请安装支持 gdigrab 的 FFmpeg 并将其加入 PATH，重启左助后重试。",
                    "Install FFmpeg with gdigrab, add it to PATH and restart Lefty."));
            var ext = ((string)format.SelectedItem).ToLowerInvariant();
            var save = new SaveFileDialog
            {
                AddToRecent = false, DefaultExt = "." + ext, Filter = $"{format.SelectedItem}|*.{ext}",
                FileName = $"Lefty-{DateTime.Now:yyyyMMdd-HHmmss}.{ext}", OverwritePrompt = false
            };
            if (save.ShowDialog(this) != true || session.IsCancellationRequested) return;
            string path = save.FileName;
            if (!ValidOutput(path, ext))
                throw new InvalidOperationException(T("请选择本地磁盘上的新文件，不会覆盖已有文件。",
                    "Choose a new local file. Existing files are never overwritten."));
            bool loopback = ext == "mp4" && system.IsChecked == true;
            bool microphone = ext == "mp4" && mic.IsChecked == true;
            options.Visibility = Visibility.Collapsed;
            for (int count = 3; count > 0; count--)
            {
                notice.Text = T($"{count} 秒后录制选区…", $"Recording starts in {count}…");
                await Task.Delay(1000, session.Token);
            }
            action.Content = T("停止并保存", "Stop and save");
            string channels = (loopback ? T(" · 系统声", " · System") : "") + (microphone ? T(" · 麦克风", " · Mic") : "");
            var clock = Stopwatch.StartNew();
            void Tick() => notice.Text = T("● 正在录制   ", "● Recording   ") +
                clock.Elapsed.ToString(@"mm\:ss") + " · " + format.SelectedItem + channels;
            Tick();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) => { if (!session.IsCancellationRequested) Tick(); };
            timer.Start();
            session.CancelAfter(TimeSpan.FromSeconds(ext == "mp4" ? 600 : 30));
            bool saved;
            try
            {
                encoding = Task.Run(async () =>
                {
                    session.Token.ThrowIfCancellationRequested();
                    using var audio = loopback || microphone ? new RegionRecorderAudio() : null;
                    audio?.Start(loopback, microphone);
                    var info = Command(ffmpeg, area, path, ext, audio?.Name);
                    return await EncodeAsync(info, audio, session.Token).ConfigureAwait(false)
                        && new FileInfo(path).Length > 0;
                });
                saved = await encoding;
            }
            finally { timer.Stop(); }
            if (!quitting && saved)
            {
                MessageBox.Show(this, T("录制已保存。", "Recording saved."), Title);
                quitting = true;
                Close();
            }
            else if (!quitting) ReportFailure();
        }
        catch (OperationCanceledException) { }
        catch (InvalidOperationException e) when (encoding == null && !quitting)
        {
            MessageBox.Show(this, e.Message, Title);
        }
        catch (Exception) { if (!quitting) ReportFailure(); }
        finally
        {
            stop = null;
            encoding = null;
            if (!quitting)
            {
                options.IsEnabled = action.IsEnabled = true;
                options.Visibility = Visibility.Visible;
                action.Content = T("选择新文件并开始录制…", "Choose a new file and record…");
                Explain();
            }
        }
    }

    private void ReportFailure() => MessageBox.Show(this,
        T("录制未完成，请检查音频权限、编码器和磁盘空间。所选位置可能留有未完成文件。",
          "Recording failed. Check audio permissions, codecs and disk space. A partial file may remain at the chosen location."), Title);
}
