using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static async Task UpdateWindowChecks()
    {
        string package = Features.TranslationAvailable ? "Lefty-v2.0-win-x64.zip" : "Lefty-v2.0-win-x64-lite.zip";
        var sample = new ReleaseAsset("2.0", package, 12345678, 10, new string('a', 64));
        foreach (bool english in new[] { false, true })
        foreach (string theme in new[] { "light", "ivory", "dark" })
        {
            var style = Appearance.Default with { English = english, Dark = theme == "dark", Ivory = theme == "ivory" };
            var window = new UpdateWindow(style);
            try
            {
                string name = $"update-{(english ? "en" : "zh")}-{theme}";
                bool? queriedLite = null;
                await window.CheckAsync((lite, _) =>
                {
                    queriedLite = lite;
                    return Task.FromResult<ReleaseAsset?>(null);
                });
                Expect(queriedLite == !Features.TranslationAvailable &&
                    window.Installed.Text.Contains(" Lite") == !Features.TranslationAvailable,
                    "updates match the compiled edition even when the launcher is moved");
                Expect(window.Message.Text.Contains(english ? "No newer" : "暂无新版") &&
                    window.Primary.Content.Equals(english ? "Check again" : "重新检查") &&
                    window.Guide.Visibility == Visibility.Collapsed, "no downgrade " + name);
                await window.CheckAsync((_, _) => throw new FileNotFoundException());
                Expect(window.Message.Text.Contains("GitHub CLI") && window.Primary.IsEnabled &&
                    window.FindName("Browser") == null, "private release guidance stays in the app " + name);
                await window.CheckAsync((_, _) => Task.FromResult<ReleaseAsset?>(sample));
                bool GuideShown() => window.Guide.Visibility == Visibility.Visible &&
                    window.Guide.Text.Contains(english ? "tray" : "托盘") &&
                    window.Guide.Text.Contains(english ? "backup" : "备份") &&
                    window.Guide.Text.Contains(english ? "original path" : "原路径") &&
                    window.AppFolder.Visibility == Visibility.Visible;
                Expect(GuideShown(), "show how to keep the current app path before downloading " + name);
                var view = (FrameworkElement)window.Content;
                var size = new Size(theme == "dark" ? 390 : window.Width, 330);
                view.Measure(size);
                view.Arrange(new Rect(new Size(size.Width, view.DesiredSize.Height)));
                view.UpdateLayout();
                Expect(window.Message.Text.Contains(sample.Name) && window.Primary.IsEnabled &&
                    window.Primary.Content.Equals(english ? "Download ZIP" : "下载 ZIP") &&
                    window.AppFolder.ActualWidth > 60 && window.AppFolder.TranslatePoint(new Point(), view).X >= 0 &&
                    window.Primary.ActualWidth > 60 && window.Primary.TranslatePoint(new Point(), view).X +
                    window.Primary.ActualWidth <= size.Width && view.ActualHeight < size.Height, "update ready " + name);
                if (snapshots != null)
                {
                    var image = new RenderTargetBitmap((int)size.Width, (int)Math.Ceiling(view.DesiredSize.Height), 96, 96, PixelFormats.Pbgra32);
                    image.Render(view);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(image));
                    using var file = File.Create(Path.Combine(snapshots, name + ".png"));
                    encoder.Save(file);
                }
                string folder = Path.GetTempPath();
                await window.DownloadAsync(folder, (_, _, _, _) => throw new InvalidDataException());
                Expect(window.Primary.Content.Equals(english ? "Check again" : "重新检查") &&
                    window.Guide.Visibility == Visibility.Collapsed && window.AppFolder.Visibility == Visibility.Collapsed,
                    "invalid package requires a new check " + name);
                await window.CheckAsync((_, _) => Task.FromResult<ReleaseAsset?>(sample));
                if (theme == "light")
                {
                    await window.DownloadAsync(folder, (candidate, path, _, _) =>
                    {
                        Expect(candidate == sample && path == ReleaseClient.AvailablePath(folder, sample.Name), "use default folder " + name);
                        return Task.CompletedTask;
                    });
                    Expect(window.Primary.Content.Equals(english ? "Open folder" : "打开文件夹") &&
                        window.Message.Text.Contains(sample.Name) && GuideShown(), "offer verified download folder and keep the guide " + name);
                    window.Close();
                    continue;
                }
                var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var started = new TaskCompletionSource<IProgress<double>>(TaskCreationOptions.RunContinuationsAsynchronously);
                var pending = window.DownloadAsync(folder, (_, _, meter, token) =>
                {
                    started.SetResult(meter);
                    return theme == "dark" ? finish.Task : Task.Delay(-1, token);
                });
                Expect(!window.Primary.IsEnabled && window.Meter.Visibility == Visibility.Visible, "one transfer at a time " + name);
                var progress = await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
                window.Close();
                if (theme == "dark")
                {
                    progress.Report(.9);
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    Expect(!window.Dismiss.IsEnabled && !window.Primary.IsEnabled && window.Meter.Value == 0 &&
                        window.Message.Text.Contains(english ? "Cancelling" : "正在取消"),
                        "cancelling an update locks actions and rejects late progress " + name);
                    finish.SetResult();
                }
                await pending.WaitAsync(TimeSpan.FromSeconds(2));
                Expect(!window.Primary.IsEnabled && !window.Primary.Content.Equals(english ? "Open folder" : "打开文件夹"),
                    "late completion cannot offer a cancelled update " + name);
            }
            finally { if (window.IsVisible) window.Close(); }
        }
    }
}
