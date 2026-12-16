using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static async Task UninstallWindowChecks()
    {
        var sample = new InstalledProgram(@"HKEY_CURRENT_USER\Software\Example", "Example", "1.3", "Sample Studio", "fixture-only");
        string[] leftovers = [@"C:\Synthetic\Example", @"HKEY_CURRENT_USER\Software\Sample Studio\Example"];
        foreach (bool english in new[] { false, true })
        foreach (string theme in new[] { "light", "dark", "ivory" })
        {
            int runs = 0;
            string[]? cleaned = null;
            var result = theme == "light" ? UninstallResult.Removed :
                theme == "dark" ? UninstallResult.Cancelled : UninstallResult.StillInstalled;
            var completion = new TaskCompletionSource<UninstallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var style = Appearance.Default with { English = english, Dark = theme == "dark", Ivory = theme == "ivory" };
            var window = new UninstallWindow(style, () => [sample, new("other", "Other", "", "", "")],
                (_, _) => { ++runs; return completion.Task; }, _ => leftovers, (_, paths) => { cleaned = paths; return paths.Length; })
            {
                ReadPlan = () => new(UninstallRoute.Nsis, NsisRole.Uninstaller)
            };
            if (style.Dark) window.Width = 390;
            void Layout(string stage)
            {
                var size = style.Dark ? new Size(390, Math.Min(420, window.Height)) : new Size(window.Width, window.Height);
                var view = (FrameworkElement)window.Content;
                view.Measure(size);
                view.Arrange(new Rect(size));
                view.UpdateLayout();
                // A descendant of a collapsed frame can retain its previous ActualHeight.
                bool bodyFits = stage == "waiting"
                    ? window.ListFrame.Visibility == Visibility.Collapsed && window.Height < 300 &&
                        window.Message.Visibility == Visibility.Visible && window.Message.ActualHeight > 0
                    : window.ListFrame.Visibility == Visibility.Visible && window.ListScroll.ActualHeight > 36;
                double bottom = window.Cancel.TranslatePoint(new Point(0, window.Cancel.ActualHeight), view).Y;
                bool fits = bodyFits && window.Cancel.ActualWidth > 45 && window.Cancel.IsEnabled && bottom <= size.Height;
                Expect(fits, "uninstall controls fit " + stage + (fits ? "" :
                    $" ({theme}, en={english}, size={size}, frame={window.ListFrame.Visibility}, " +
                    $"list={window.ListScroll.ActualHeight}, message={window.Message.ActualHeight}, " +
                    $"cancel={window.Cancel.ActualWidth}/{bottom}, enabled={window.Cancel.IsEnabled})"));
                if (stage == "list")
                {
                    var second = (RadioButton)window.Rows.Children[1];
                    double last = second.TranslatePoint(new Point(0, second.ActualHeight), window.ListScroll).Y;
                    Expect(window.Heading.Text == window.Title &&
                        window.Title == (english ? "Good Riddance · Uninstall software" : "滚 · 卸载软件"),
                        "app list names the uninstall tool and its purpose");
                    Expect(window.ListScroll.ActualHeight > 170 && second.ActualHeight > 24 &&
                        last <= window.ListScroll.ActualHeight && window.Filter.ActualHeight >= 28,
                        $"keep the software list usable on a small screen ({size}, list={window.ListScroll.ActualHeight}, second={last})");
                }
                if (stage == "result")
                {
                    double gap = window.ResultApp.TranslatePoint(new Point(), view).Y -
                        window.ResultBadge.TranslatePoint(new Point(0, window.ResultBadge.ActualHeight), view).Y;
                    Expect(window.Height < 420 && gap is >= 0 and <= 24 && window.Proceed.ActualWidth > 45 &&
                        window.Proceed.TranslatePoint(new Point(0, window.Proceed.ActualHeight), view).Y <= size.Height,
                        "a short outcome fits its contents and leaves both buttons reachable");
                }
                if (snapshots == null) return;
                var image = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
                image.Render(view);
                var output = new PngBitmapEncoder();
                output.Frames.Add(BitmapFrame.Create(image));
                using var file = File.Create(Path.Combine(snapshots, $"uninstall-{stage}-{(english ? "en" : "zh")}-{theme}.png"));
                output.Save(file);
            }
            try
            {
                await window.LoadAsync();
                Layout("list");
                Expect(window.Guide.Visibility == Visibility.Collapsed && window.Message.Visibility == Visibility.Collapsed &&
                    AutomationProperties.GetHelpText(window.Filter).Contains(english ? "review" : "核对"),
                    "the app list reserves no space for selection instructions or a count footer");
                var choices = window.Rows.Children.Cast<RadioButton>().ToArray();
                Expect(choices.Length == 2 && !window.Proceed.IsEnabled, "no default uninstall target");
                window.Filter.Text = "absent";
                Expect(window.Message.Visibility == Visibility.Visible && window.Message.Text.Contains(english ? "No matching" : "没有找到"),
                    "an empty app search still reports no matches");
                window.Filter.Clear();
                choices[1].IsChecked = true;
                window.Filter.Text = "studio";
                Expect(!window.Proceed.IsEnabled && choices[1].Visibility == Visibility.Collapsed &&
                    window.Message.Visibility == Visibility.Collapsed,
                    "filtering out a selected app prevents accidental uninstall");
                choices[0].IsChecked = true;
                await window.ReviewAsync();
                Layout("review");
                Expect(((TextBlock)window.Rows.Children[0]).Text.Contains(english ? "Setup" : "安装向导") &&
                    ((TextBlock)window.Rows.Children[0]).Text.Contains(english ? "Uninstall" : "卸载"),
                    "review distinguishes the language picker from the actual removal step");
                Expect(window.Rows.Children.OfType<CheckBox>().Count(item => item.IsChecked == true) == 2 &&
                    window.Guide.Text.Contains(english ? "permanently" : "永久") &&
                    !((TextBlock)window.Rows.Children[0]).Text.Contains("fixture-only"), "review lists checked paths without command arguments");
                window.Cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await window.ConfirmAsync();
                Expect(runs == 0 && cleaned == null, "cancelled review is inert");
                await window.ReviewAsync();
                var checks = window.Rows.Children.OfType<CheckBox>().ToArray();
                checks[0].IsChecked = false;
                if (english && theme == "light") checks[1].IsChecked = false;
                var started = window.ConfirmAsync();
                Layout("waiting");
                Expect(window.Message.Text.Contains(english ? "language" : "语言") &&
                    window.Message.Text.Contains(english ? "Uninstall" : "卸载"),
                    "waiting reminds the user to verify the removal page after choosing a language");
                Expect(window.Cancel.IsEnabled && (string)window.Cancel.Content == (english ? "Stop waiting" : "停止等待") &&
                    window.Message.Text.Contains(english ? "skips cleanup" : "跳过清理"),
                    "pending uninstall explains how to leave without cleanup");
                completion.SetResult(result);
                await started;
                await window.ConfirmAsync();
                Expect(runs == 1 && (result == UninstallResult.Removed && !english
                    ? cleaned != null && cleaned.SequenceEqual(leftovers.Skip(1)) : cleaned == null),
                    "cleanup only runs for checked paths after verified removal");
                Layout("result");
                string status = result switch
                {
                    UninstallResult.Removed => english ? "Uninstalled" : "卸载成功",
                    UninstallResult.Cancelled => english ? "Uninstall cancelled" : "已取消卸载",
                    _ => english ? "Removal not verified" : "未能验证卸载结果"
                };
                Expect(window.Heading.Text == status && window.ResultApp.Text == sample.Name &&
                    window.ResultGlyph.Data != null && window.ResultCard.Visibility == Visibility.Visible &&
                    window.Confirm.Visibility == Visibility.Collapsed && window.Proceed.IsEnabled &&
                    window.CleanupTitle.Text.Length > 0 && window.PendingRows.Children.Count == 0,
                    "result separates application status and cleanup in every theme");
                await window.LoadAsync();
                Expect(window.Height == 570 && window.ResultCard.Visibility == Visibility.Collapsed && window.Rows.Children.Count == 2 &&
                    !window.Proceed.IsEnabled && runs == 1, "refresh returns to the list without repeating the uninstall");
            }
            finally { window.Close(); }
        }
        foreach (bool english in new[] { false, true })
        foreach (var route in new[] { UninstallRoute.Installer, UninstallRoute.Unavailable, UninstallRoute.Silent })
        {
            bool started = false, cleaned = false;
            var blocked = new UninstallWindow(Appearance.Default with { English = english }, () => [sample],
                (_, _) => { started = true; return Task.FromResult(UninstallResult.Removed); }, _ => leftovers,
                (_, _) => { cleaned = true; return 1; }) { ReadPlan = () => new(route) };
            try
            {
                await blocked.LoadAsync();
                ((RadioButton)blocked.Rows.Children[0]).IsChecked = true;
                await blocked.ReviewAsync();
                await blocked.ConfirmAsync();
                Expect(!started && !cleaned && blocked.Confirm.Visibility == Visibility.Collapsed &&
                    blocked.Settings.Visibility == Visibility.Visible && blocked.ExitCode.Visibility == Visibility.Collapsed &&
                    blocked.ResultDetail.Text.Length > 0 && blocked.CleanupTitle.Text == (english ? "Cleanup skipped" : "未执行清理"),
                    "questionable commands have an explanation and no path to launch or cleanup");
            }
            finally { blocked.Close(); }
        }
        foreach (var result in new[] { UninstallResult.Removed, UninstallResult.RestartRequired,
            UninstallResult.Changed, UninstallResult.Failed })
        {
            bool ranCleanup = false;
            var window = new UninstallWindow(Appearance.Default, () => [sample], (_, _) => Task.FromResult(result),
                _ => leftovers, (_, _) => { ranCleanup = true; return 1; })
            {
                ReadOutcome = () => (new UninstallCode(result == UninstallResult.RestartRequired ? 3010 : 0),
                    [leftovers[1], "unreviewed"])
            };
            try
            {
                await window.LoadAsync();
                ((RadioButton)window.Rows.Children[0]).IsChecked = true;
                await window.ReviewAsync();
                await window.ConfirmAsync();
                Expect(ranCleanup == (result == UninstallResult.Removed) &&
                    window.ExitCode.Text.StartsWith("卸载程序退出码") &&
                    window.ExitCode.Text.Contains(result == UninstallResult.RestartRequired ? "3010" : "0"),
                    "exit code is visible but cannot independently authorize cleanup");
                if (ranCleanup)
                {
                    Expect(window.Heading.Text == "卸载成功" && window.CleanupTitle.Text.Contains("部分") &&
                        window.PendingRows.Children.OfType<TextBlock>().Single().Text == leftovers[1],
                        "a partial cleanup names only the pending reviewed item");
                }
                else
                {
                    string title = result == UninstallResult.RestartRequired ? "需要重启" :
                        result == UninstallResult.Changed ? "安装信息已更改" : "卸载失败";
                    Expect(window.Heading.Text == title && window.CleanupTitle.Text == "未执行清理" &&
                        window.PendingRows.Children.Count == 0, "unverified removal cannot claim cleanup");
                }
            }
            finally { window.Close(); }
        }
        foreach (bool english in new[] { false, true })
        foreach (var source in new[] { UninstallCodeSource.Worker, UninstallCodeSource.Launcher, UninstallCodeSource.Windows })
        {
            bool cleaned = false;
            var result = source == UninstallCodeSource.Windows ? UninstallResult.Failed : UninstallResult.MissingAfterError;
            var window = new UninstallWindow(Appearance.Default with { English = english }, () => [sample],
                (_, _) => Task.FromResult(result), _ => leftovers, (_, _) => { cleaned = true; return 0; })
            {
                Width = 390,
                ReadOutcome = () => (new UninstallCode(128, source), [])
            };
            try
            {
                await window.LoadAsync();
                ((RadioButton)window.Rows.Children[0]).IsChecked = true;
                await window.ReviewAsync();
                await window.ConfirmAsync();
                var expected = source switch
                {
                    UninstallCodeSource.Worker => english ? "Worker exit code 128" : "辅助进程退出码 128",
                    UninstallCodeSource.Windows => english ? "Windows error 128" : "Windows 错误码 128",
                    _ => english ? "Uninstaller exit code 128" : "卸载程序退出码 128"
                };
                Expect(!cleaned && window.ExitCode.Text == expected && window.Settings.Visibility == Visibility.Visible &&
                    window.CleanupDetail.Visibility == Visibility.Collapsed &&
                    window.CleanupTitle.Text == (english ? "Cleanup skipped" : "未执行清理") &&
                    (source == UninstallCodeSource.Windows || window.ResultDetail.Text.Contains(english ? "no longer listed" : "安装记录已消失")),
                    "code 128 names its source and offers a manual check without changing cleanup permissions");
                await window.LoadAsync();
                Expect(window.Settings.Visibility == Visibility.Collapsed && window.ExitCode.Text.Length == 0,
                    "refresh clears the previous diagnosis and recovery action");
            }
            finally { window.Close(); }
        }
        var interrupted = new UninstallWindow(Appearance.Default, () => [sample],
            (_, _) => Task.FromResult(UninstallResult.Removed), _ => leftovers, (_, _) => throw new IOException())
            { ReadOutcome = () => throw new IOException() };
        try
        {
            await interrupted.LoadAsync();
            ((RadioButton)interrupted.Rows.Children[0]).IsChecked = true;
            await interrupted.ReviewAsync();
            await interrupted.ConfirmAsync();
            Expect(interrupted.Heading.Text == "卸载成功" && interrupted.CleanupTitle.Text == "清理中断" &&
                interrupted.PendingHeading.Text.Contains("核对") && interrupted.PendingRows.Children.Count == 2 &&
                interrupted.ExitCode.Visibility == Visibility.Collapsed, "an unavailable cleanup report preserves the uninstall outcome");
        }
        finally { interrupted.Close(); }
        var many = Enumerable.Range(0, 30).Select(i => $@"C:\Synthetic\Example\pending-{i}").ToArray();
        var uncertain = new UninstallWindow(Appearance.Default, () => [sample],
            (_, _) => Task.FromResult(UninstallResult.Removed), _ => many, (_, paths) => paths.Length)
            { ReadOutcome = () => (new UninstallCode(0), [many[0]]) };
        try
        {
            await uncertain.LoadAsync();
            ((RadioButton)uncertain.Rows.Children[0]).IsChecked = true;
            await uncertain.ReviewAsync();
            await uncertain.ConfirmAsync();
            var root = (FrameworkElement)uncertain.Content;
            root.Measure(new Size(390, 420));
            root.Arrange(new Rect(0, 0, 390, 420));
            root.UpdateLayout();
            Expect(uncertain.CleanupTitle.Text.Contains("待核对") && uncertain.PendingRows.Children.Count == many.Length &&
                uncertain.ListScroll.ScrollableHeight > 0 && uncertain.ListScroll.ActualHeight > 170 &&
                uncertain.Cancel.TranslatePoint(new Point(0, uncertain.Cancel.ActualHeight), root).Y <= 420 &&
                uncertain.Proceed.IsEnabled, "conflicting reports stay unverified and long lists scroll above the buttons");
        }
        finally { uncertain.Close(); }
        var pending = new TaskCompletionSource<UninstallResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool cleanupStarted = false;
        System.Threading.CancellationToken observed = default;
        var waiting = new UninstallWindow(Appearance.Default, () => [sample], (_, token) => { observed = token; return pending.Task; },
            _ => leftovers, (_, _) => { cleanupStarted = true; return 0; });
        await waiting.LoadAsync();
        ((RadioButton)waiting.Rows.Children[0]).IsChecked = true;
        await waiting.ReviewAsync();
        var confirmation = waiting.ConfirmAsync();
        bool canLeave = waiting.Cancel.IsEnabled;
        waiting.Cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        pending.SetResult(UninstallResult.Removed);
        await confirmation;
        Expect(canLeave && observed.IsCancellationRequested && !cleanupStarted,
            "leaving a pending uninstall prevents cleanup on late success");
        foreach (bool scanFails in new[] { false, true })
        {
            int runs = 0;
            string[]? cleaned = null;
            var window = new UninstallWindow(Appearance.Default, () => [sample],
                (_, _) => { ++runs; return Task.FromResult(UninstallResult.Removed); },
                _ => scanFails ? throw new IOException() : leftovers,
                (_, paths) => { cleaned = paths; return paths.Length; });
            try
            {
                await window.LoadAsync();
                ((RadioButton)window.Rows.Children[0]).IsChecked = true;
                await window.ReviewAsync();
                Expect(runs == 0 && cleaned == null && (!scanFails || window.Message.Text.Contains("无法检查")),
                    "review never starts an uninstall and reports a failed scan");
                await window.ConfirmAsync();
                Expect(runs == 1 && (scanFails ? cleaned == null : cleaned != null && cleaned.SequenceEqual(leftovers)),
                    "one confirmation cleans the reviewed defaults only when the scan succeeds");
            }
            finally { window.Close(); }
        }
    }
}
