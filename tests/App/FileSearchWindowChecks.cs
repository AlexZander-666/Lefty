using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task FileSearchWindowChecks()
    {
        static async Task WaitFor(Func<bool> ready)
        {
            for (int i = 0; i < 150 && !ready(); i++) await Task.Delay(20);
            if (!ready()) throw new InvalidOperationException("Timed out waiting for the synthetic file search.");
        }
        static void KeyPress(FileSearchWindow window, Key key) =>
            window.Filter.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

        // No disk enumeration, Explorer process or personal files in these checks.
        string[] samples = [@"C:\Example\North\Report.docx", @"C:\Example\South\Report.docx",
            @"D:\Example\项目资料\Report 2026.pdf"];
        foreach (bool english in new[] { false, true })
        foreach (string theme in new[] { "light", "dark", "ivory" })
        {
            var style = Appearance.Default with { English = english, Dark = theme == "dark", Ivory = theme == "ivory" };
            var calls = new List<string>();
            var slow = new TaskCompletionSource<string[]>();
            CancellationToken slowToken = default;
            Task<string[]> Find(string query, CancellationToken token)
            {
                calls.Add(query);
                if (query == "old") { slowToken = token; return slow.Task; }
                if (query == "error") throw new IOException("private error");
                return Task.FromResult(query == "report" ? samples : Array.Empty<string>());
            }
            string? located = null;
            bool unavailable = false;
            var window = new FileSearchWindow(style, Find, path =>
            {
                if (unavailable) throw new IOException("private error");
                located = path;
            }) { Opacity = 0, ShowActivated = false };
            if (style.Dark) { window.Width = 390; window.Height = 390; }
            try
            {
                window.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Expect(window.Filter.Text.Length == 0 && window.Prompt.IsVisible && !window.Locate.IsEnabled &&
                    window.Title == (english ? "Find files" : "查找文件") &&
                    AutomationProperties.GetName(window.Filter) == window.Prompt.Text,
                    "file search starts empty with a localized accessible prompt");
                if (style.Dark)
                {
                    window.Filter.Text = "old";
                    await WaitFor(() => calls.Count > 0);
                }
                window.Filter.Text = "r";
                window.Filter.Text = " report ";
                await WaitFor(() => window.Matches.Items.Count == samples.Length);
                Expect(calls.Count == (style.Dark ? 2 : 1) && calls[^1] == "report" &&
                    window.Matches.SelectedIndex == 0 && window.Locate.IsEnabled, "coalesce edits and select the first file");
                if (style.Dark)
                {
                    slow.SetResult([@"C:\Example\stale.pdf"]);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Expect(slowToken.IsCancellationRequested && window.Matches.Items.Count == samples.Length,
                        "late search results cannot overwrite a newer query");
                }
                KeyPress(window, Key.Down);
                KeyPress(window, Key.Up);
                KeyPress(window, Key.Down);
                window.UpdateLayout();
                var second = (ListBoxItem)window.Matches.ItemContainerGenerator.ContainerFromIndex(1);
                Expect(window.Matches.SelectedIndex == 1 && AutomationProperties.GetName(second) == samples[1] &&
                    second.ActualHeight > 32 && window.Matches.ActualHeight > second.ActualHeight &&
                    window.Locate.TranslatePoint(new Point(0, window.Locate.ActualHeight), window).Y <= window.ActualHeight,
                    "file search distinguishes identical names by path and fits the work area");
                if (snapshots != null)
                {
                    var view = (FrameworkElement)window.Content;
                    var image = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    image.Render(view);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(image));
                    using var output = File.Create(Path.Combine(snapshots, $"file-search-{(english ? "en" : "zh")}-{theme}.png"));
                    png.Save(output);
                }
                if (style.Ivory)
                {
                    window.Filter.Text = "   ";
                    Expect(!window.Locate.IsEnabled && window.Matches.Items.Count == 0, "blank queries immediately clear results");
                    window.Filter.Text = "error";
                    await WaitFor(() => window.Message.Text.Contains(english ? "interrupted" : "中断"));
                    Expect(!window.Message.Text.Contains("private") && !calls.Contains(""), "do not display provider errors");
                    window.Filter.Text = "missing";
                    await WaitFor(() => window.Message.Text.Contains(english ? "No matching" : "没有找到"));
                    window.Filter.Text = "old";
                    await WaitFor(() => slowToken.CanBeCanceled);
                    KeyPress(window, Key.Escape);
                    slow.SetResult(samples);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    Expect(slowToken.IsCancellationRequested && !window.IsVisible && window.Matches.Items.Count == 0 &&
                        located == null, "Escape cancels the lookup and discards even a late result");
                }
                else
                {
                    unavailable = true;
                    window.Locate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Expect(window.IsVisible && located == null && !window.Message.Text.Contains("private"),
                        "a missing file keeps the query available for retry");
                    unavailable = false;
                    if (style.Dark)
                        second.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left)
                            { RoutedEvent = Control.MouseDoubleClickEvent });
                    else KeyPress(window, Key.Enter);
                    Expect(!window.IsVisible && located == samples[1], "Enter or double-click locates only the selected file");
                }
            }
            finally { if (window.IsVisible) window.Close(); }
        }
    }
}
