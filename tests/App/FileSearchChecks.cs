using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task CheckFileSearch(Desk panel)
    {
        FileNameQueryChecks();
        WindowsFileIndexChecks();
        Expect(FileSearch.Selection(["b", "a"], null) == 0 && FileSearch.Selection(["c", "b", "a"], "b") == 1 &&
            FileSearch.Selection(["c", "a"], "b") == -1, "a refreshed search cannot silently replace a manual selection");
        await FileSearchWindowChecks();
        var root = Directory.CreateTempSubdirectory("Lefty-find-");
        try
        {
            string a = Directory.CreateDirectory(Path.Combine(root.FullName, "A")).FullName;
            string b = Directory.CreateDirectory(Path.Combine(root.FullName, "B")).FullName;
            string New(string folder, string file)
            {
                string path = Path.Combine(folder, file);
                File.WriteAllText(path, "unique body only");
                return path;
            }
            var exact = New(a, "报告.docx");
            var same = New(b, "报告.docx");
            var ten = New(a, "报告10.docx");
            var two = New(a, "报告2.docx");
            var other = New(b, "原始报告.docx");
            var removed = New(a, "报告3.docx");
            File.Delete(removed);
            var folder = Directory.CreateDirectory(Path.Combine(root.FullName, "报告.docx")).FullName;
            var hidden = New(b, "报告4.docx");
            File.SetAttributes(hidden, FileAttributes.Hidden);
            var hiddenParent = Directory.CreateDirectory(Path.Combine(a, "hidden"));
            hiddenParent.Attributes |= FileAttributes.Hidden;
            var underHidden = New(hiddenParent.FullName, "报告5.docx");
            string[] Index(string[] terms, CancellationToken token) =>
                [ten, ten, ten.ToUpperInvariant(), same, removed, hidden, underHidden, folder,
                 @"\\invalid\share\报告.docx", "relative.docx"];
            var results = await FileSearch.FindInAsync("报告", [root.FullName], Index, default);
            Expect(results.SequenceEqual(new[] { exact, same, two, ten, other }),
                "merged file results keep separate folders, deduplicate and naturally order names");
            Expect((await FileSearch.FindInAsync("unique body only", [root.FullName], Index, default)).Length == 0 &&
                (await FileSearch.FindInAsync("   ", [a], (_, _) => throw new InvalidOperationException(), default)).Length == 0,
                "file search never matches contents, directories or an empty query");
            New(a, "报告.pdf");
            var multiple = await FileSearch.FindInAsync("报告 DOCX", [removed, a], (_, _) => [], default);
            Expect(multiple.SequenceEqual(new[] { two, ten, exact }),
                "unindexed multi-term results follow numeric order before punctuation even with a missing root");
            Expect((await FileSearch.FindInAsync("报告2", [a], (_, _) => throw new InvalidOperationException(), default))
                .SequenceEqual(new[] { two }), "a failed index provider cannot erase direct file matches");
            string punctuation = New(a, "会议：记录100%_1.txt");
            Expect((await FileSearch.FindInAsync("会议：记录100%_", [a], (_, _) => [], default))
                .SequenceEqual(new[] { punctuation }), "full-width punctuation remains searchable without SQL");
            for (int i = 100; i > 0; i--) New(b, $"sample{i}.txt");
            var watch = Stopwatch.StartNew();
            var limited = await FileSearch.FindInAsync("sample", [b], (_, _) => [], default);
            Expect(limited.Length == 50 && Path.GetFileName(limited[0]) == "sample1.txt" &&
                Path.GetFileName(limited[^1]) == "sample50.txt", "file list shows the best 50 natural matches");
            Console.WriteLine($"Synthetic file lookup (100 matches): {watch.Elapsed.TotalMilliseconds:F1} ms");
            var later = New(a, "sample.txt");
            var tied = New(a, "sample049.txt");
            var displaced = await FileSearch.FindInAsync("sample", [b, a], (_, _) => [], default);
            Expect(displaced.Length == 50 && displaced[0] == later && displaced[^1] == tied,
                "later stem hits and path ties can displace a full batch of natural-order matches");
            try
            {
                await FileSearch.FindInAsync("report", [a], Index, new CancellationToken(true));
                Expect(false, "file search cancellation");
            }
            catch (OperationCanceledException) { Expect(true, "cancellation before the first disk query"); }
            try { FileSearch.Reveal(removed); Expect(false, "do not reveal a stale file"); }
            catch (FileNotFoundException) { Expect(true, "stale files never launch a shell action"); }
        }
        finally { root.Delete(recursive: true); }

        var original = panel.Shortcuts;
        string before = panel.Editor.Text;
        try
        {
            panel.Shortcuts = KeyMap.Default;
            panel.UpdateShortcutHints();
            panel.Show();
            panel.UpdateLayout();
            var find = panel.Header.Children.OfType<Button>().First();
            Expect(find.IsVisible && find.ToolTip is "找个东西  Ctrl+G" && find.ContentTemplate != null &&
                panel.HandleKey(System.Windows.Input.Key.G, System.Windows.Input.ModifierKeys.Control, repeat: true),
                "Find files is the first icon after the logo and accepts Ctrl+G");
            void CheckDialog(Action open, string source)
            {
                bool shown = false;
                var close = panel.Dispatcher.InvokeAsync(() =>
                {
                    var window = panel.OwnedWindows.OfType<FileSearchWindow>().SingleOrDefault();
                    shown = window is { IsVisible: true } && window.Filter.Text.Length == 0;
                    window?.Close();
                }, DispatcherPriority.ApplicationIdle);
                try { open(); }
                finally { close.Abort(); }
                Expect(shown && panel.Editor.Text == before && !panel.IsModal,
                    source + " opens an empty Find files dialog and preserves the draft");
            }
            CheckDialog(() => find.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)), "The header");
            panel.Shortcuts = KeyMap.Default with { InMore = [Feature.FileSearch] };
            panel.UpdateShortcutHints();
            Expect(!find.IsVisible, "file search leaves the header when moved to More");
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var command = panel.More.ContextMenu!.Items.OfType<MenuItem>().Single(i => i.Tag is Feature.FileSearch);
            CheckDialog(() => command.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)), "More");
            foreach (bool cleared in new[] { false, true })
            {
                panel.Shortcuts = KeyMap.Default.WithKeys(Feature.FileSearch, cleared ? [] :
                    [new(System.Windows.Input.Key.J, System.Windows.Input.ModifierKeys.Control),
                     new(System.Windows.Input.Key.F7, System.Windows.Input.ModifierKeys.Alt)]);
                panel.UpdateShortcutHints();
                Expect(find.ToolTip is string hint && hint.Contains("Ctrl+J") == !cleared &&
                    !hint.Contains("Alt+F7") && !hint.Contains("Ctrl+G") &&
                    !panel.HandleKey(System.Windows.Input.Key.G, System.Windows.Input.ModifierKeys.Control, repeat: true) &&
                    panel.HandleKey(System.Windows.Input.Key.J, System.Windows.Input.ModifierKeys.Control, repeat: true) == !cleared &&
                    !panel.HandleKey(System.Windows.Input.Key.F7, System.Windows.Input.ModifierKeys.Alt, repeat: true),
                    "the header accepts and displays only the first file search shortcut until cleared");
                panel.Shortcuts = panel.Shortcuts with { InMore = [Feature.FileSearch] };
                panel.UpdateShortcutHints();
                panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var menu = panel.More.ContextMenu!;
                var item = menu.Items.OfType<MenuItem>().Single(i => i.Tag is Feature.FileSearch);
                menu.UpdateLayout();
                item.ApplyTemplate();
                var keyText = item.Template.FindName("Shortcut", item) as TextBlock;
                Expect(keyText?.Text == (cleared ? "" : "Ctrl+J") &&
                    item.ToolTip == null && item.Header is "找个东西" &&
                    !find.IsVisible, "moving to More preserves bindings without a duplicate in the header");
                menu.IsOpen = false;
            }
            panel.Shortcuts = KeyMap.Default.WithPins([Feature.Search]).WithRemoval(true);
            panel.UpdateShortcutHints();
            panel.UpdateLayout();
            Expect(!find.IsVisible && panel.More.IsVisible && panel.WebSearch.IsVisible,
                "removing local file lookup keeps web search and the More drop target");
            panel.PressHomeIcon(panel.Favorites, panel.WebSearch.TranslatePoint(
                new Point(panel.WebSearch.ActualWidth / 2, panel.WebSearch.ActualHeight / 2), panel));
            var target = panel.More.TranslatePoint(new Point(panel.More.ActualWidth / 2, panel.More.ActualHeight / 2), panel);
            Expect(panel.MoveHomeIcon(target) && panel.ReleaseHomeIcon(target), "drop web search into empty More");
            panel.UpdateLayout();
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(panel.More.ContextMenu is { IsOpen: true } collected && collected.Items.OfType<MenuItem>()
                .Single().Tag is Feature.Search, "the empty menu accepts its first tool");
            panel.More.ContextMenu!.IsOpen = false;
        }
        finally
        {
            panel.Hide();
            panel.Shortcuts = original;
            panel.UpdateShortcutHints();
        }
    }
}
