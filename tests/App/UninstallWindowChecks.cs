using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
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
                (_, _) => { ++runs; return completion.Task; }, _ => leftovers, (_, paths) => { cleaned = paths; return paths.Length; });
            void Layout(string stage)
            {
                var size = style.Dark ? new Size(390, 420) : new Size(window.Width, window.Height);
                var view = (FrameworkElement)window.Content;
                view.Measure(size);
                view.Arrange(new Rect(size));
                view.UpdateLayout();
                Expect(window.ListScroll.ActualHeight > 36 && window.Cancel.ActualWidth > 45 &&
                    window.Cancel.TranslatePoint(new Point(0, window.Cancel.ActualHeight), view).Y <= size.Height,
                    "uninstall controls fit " + stage);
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
                var choices = window.Rows.Children.Cast<RadioButton>().ToArray();
                Expect(choices.Length == 2 && !window.Proceed.IsEnabled, "no default uninstall target");
                choices[1].IsChecked = true;
                window.Filter.Text = "studio";
                Expect(!window.Proceed.IsEnabled && choices[1].Visibility == Visibility.Collapsed,
                    "filtering out a selected app prevents accidental uninstall");
                choices[0].IsChecked = true;
                await window.ReviewAsync();
                Layout("review");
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
                Expect(window.Cancel.IsEnabled && (string)window.Cancel.Content == (english ? "Stop waiting" : "停止等待") &&
                    window.Message.Text.Contains(english ? "skips cleanup" : "跳过清理"),
                    "pending uninstall explains how to leave without cleanup");
                completion.SetResult(result);
                await started;
                await window.ConfirmAsync();
                Expect(runs == 1 && (result == UninstallResult.Removed && !english
                    ? cleaned != null && cleaned.SequenceEqual(leftovers.Skip(1)) : cleaned == null),
                    "cleanup only runs for checked paths after verified removal");
            }
            finally { window.Close(); }
        }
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
