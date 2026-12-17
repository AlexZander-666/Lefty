using System;
using System.Collections.Generic;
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
        Expect(!FileSearch.ValidQuery(@"C:\foo\bar") && !FileSearch.ValidQuery("*.txt") &&
            !FileSearch.ValidQuery(new string('x', 256)) && FileSearch.ValidQuery("会议：记录100%_"),
            "validate literal file names before width folding");
        foreach (var flag in new[] { (FileAttributes)0x40000, (FileAttributes)0x400000, FileAttributes.Offline,
            FileAttributes.Hidden, FileAttributes.System, FileAttributes.ReparsePoint })
            Expect(!FileSearch.Eligible(flag, false) && !FileSearch.Eligible(flag | FileAttributes.Directory, true),
                "skip hidden, linked and cloud recall entries in local and indexed searches");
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
            Expect(!results.Partial && results.Paths.SequenceEqual(new[] { exact, same, two, ten, other }),
                "merged file results keep separate folders, deduplicate and naturally order names");
            var capped = await FileSearch.FindInAsync("报告", [root.FullName], (_, _) => [], default,
                queueBudget: root.FullName.Length);
            Expect(capped.Partial && capped.Paths.Length == 0, "bounded paths cannot expand the directory queue indefinitely");
            var changed = Directory.CreateDirectory(Path.Combine(root.FullName, "changed"));
            var stale = New(changed.FullName, "stale.txt");
            IEnumerable<string> ChangedRoot()
            {
                yield return changed.FullName;
                changed.Attributes |= FileAttributes.Hidden;
            }
            var hiddenAfterEnqueue = await FileSearch.FindInAsync("stale", ChangedRoot(), (_, _) => [stale], default);
            Expect(hiddenAfterEnqueue.Paths.Length == 0, "recheck queued roots and index hits after attributes change");
            Expect((await FileSearch.FindInAsync("unique body only", [root.FullName], Index, default)).Paths.Length == 0 &&
                (await FileSearch.FindInAsync("   ", [a], (_, _) => throw new InvalidOperationException(), default)).Paths.Length == 0,
                "file search never matches contents, directories or an empty query");
            New(a, "报告.pdf");
            var multiple = await FileSearch.FindInAsync("报告 DOCX", [removed, a], (_, _) => [], default);
            Expect(multiple.Paths.SequenceEqual(new[] { two, ten, exact }),
                "unindexed multi-term results follow numeric order before punctuation even with a missing root");
            Expect((await FileSearch.FindInAsync("报告2", [a], (_, _) => throw new InvalidOperationException(), default))
                .Paths.SequenceEqual(new[] { two }), "a failed index provider cannot erase direct file matches");
            string punctuation = New(a, "会议：记录100%_1.txt");
            Expect((await FileSearch.FindInAsync("会议：记录100%_", [a], (_, _) => [], default))
                .Paths.SequenceEqual(new[] { punctuation }), "full-width punctuation remains searchable without SQL");
            for (int i = 100; i > 0; i--) New(b, $"sample{i}.txt");
            var watch = Stopwatch.StartNew();
            var limited = await FileSearch.FindInAsync("sample", [b], (_, _) => [], default);
            Expect(limited.More && !limited.Partial && limited.Paths.Length == 50 && Path.GetFileName(limited.Paths[0]) == "sample1.txt" &&
                Path.GetFileName(limited.Paths[^1]) == "sample50.txt", "file list shows the best 50 natural matches");
            Console.WriteLine($"Synthetic file lookup (100 matches): {watch.Elapsed.TotalMilliseconds:F1} ms");
            var later = New(a, "sample.txt");
            var tied = New(a, "sample049.txt");
            var displaced = await FileSearch.FindInAsync("sample", [b, a], (_, _) => [], default);
            Expect(displaced.Paths.Length == 50 && displaced.Paths[0] == later && displaced.Paths[^1] == tied,
                "later stem hits and path ties can displace a full batch of natural-order matches");
            try
            {
                await FileSearch.FindInAsync("report", [a], Index, new CancellationToken(true));
                Expect(false, "file search cancellation");
            }
            catch (OperationCanceledException) { Expect(true, "cancellation before the first disk query"); }
            try { await FileSearch.RevealAsync(removed, default); Expect(false, "do not reveal a stale file"); }
            catch (FileNotFoundException) { Expect(true, "stale files never launch a shell action"); }
            try { await FileSearch.RevealAsync(removed, new CancellationToken(true)); Expect(false, "cancelled reveal"); }
            catch (OperationCanceledException) { Expect(true, "a cancelled request cannot reach the shell"); }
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
            var visible = panel.Header.Children.OfType<Button>().Where(b => b.IsVisible).ToArray();
            var find = panel.FindFilesButton;
            Expect(visible.Length == 5 && visible[4] == find && visible[3].Tag is Feature.Entry &&
                find.IsVisible && find.ToolTip is "找个东西  Ctrl+G" && find.ContentTemplate != null &&
                panel.HandleKey(System.Windows.Input.Key.G, System.Windows.Input.ModifierKeys.Control, repeat: true),
                "Find files follows Quick Note as the fifth header command and accepts Ctrl+G");
            void CheckDialog(Action open, string source)
            {
                open();
                var window = Application.Current.Windows.OfType<FileSearchWindow>().Single(w => w.IsVisible);
                try
                {
                    Expect(window.Filter.Text.Length == 0 && panel.Editor.Text == before &&
                        panel.IsEnabled && panel.IsVisible && !panel.IsModal,
                        source + " opens Find files without blocking Home or changing its draft");
                }
                finally { window.Close(); }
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
                .Single().Tag is Feature.Search && !panel.Shortcuts.Pins.Contains(Feature.Search) &&
                panel.Shortcuts.Enabled(Feature.Search) && panel.Shortcuts.Hint(Feature.Search) == "Ctrl+Shift+F" &&
                !panel.Shortcuts.Enabled(Feature.FileSearch),
                "dragging into empty More removes the star without uninstalling or reviving other tools");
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
