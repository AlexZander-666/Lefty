using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    // No window activation, OS hotkeys, network requests or user profile writes.
    internal static async Task InterfaceChecks()
    {
        HomeDefaultsChecks();
        LinkDownloadChecks();
        await BackgroundTransferChecks();
        FeatureLabelChecks();
        FeatureMenuChecks();
        CheckTourShortcutUpdates();
        await ReleaseChecks();
        await UpdateWindowChecks();
        Console.WriteLine($"Interface self-test passed {count} checks.");
    }

    private static async Task BackgroundTransferChecks()
    {
        var dialog = new LinkDownloadWindow(Appearance.Default);
        try
        {
            dialog.Link.Text = "https://example.org/sample";
            var finish = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            string? result = null;
            dialog.BackgroundFinished += text => result = text;
            var transfer = dialog.RunTransferAsync(LinkKind.Video, token => finish.Task.WaitAsync(token));
            dialog.SendBack.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!transfer.IsCompleted && !dialog.IsVisible && result == null, "background keeps the current download running");
            finish.SetResult(1);
            await transfer;
            Expect(result?.Contains("已保存") == true && !dialog.IsVisible && dialog.Link.Text == "",
                "background completion clears the URL and reports the result without opening a window");
        }
        finally { dialog.Close(); }

        var quick = new LinkDownloadWindow(Appearance.Default, quick: true);
        try
        {
            quick.Link.Text = "https://example.org/sample";
            quick.ChooseType();
            var transfer = quick.RunTransferAsync(LinkKind.Audio, async token => { await Task.Delay(-1, token); return 0; });
            quick.Dismiss.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await transfer.WaitAsync(TimeSpan.FromSeconds(2));
            Expect(quick.Status.Text == "已取消。" && quick.Choices.Visibility == Visibility.Visible,
                "cancel stops transfer and restores quick choices");
        }
        finally { quick.Close(); }
    }

    private static void FeatureMenuChecks()
    {
        foreach (bool english in new[] { false, true })
        {
            var style = Appearance.Default with { English = english };
            var editor = new ShortcutEditor(style, KeyMap.Default, _ => null, favorites: true);
            try
            {
                foreach (Feature feature in Features.All)
                {
                    Feature? selected = null;
                    var menu = FeatureMenu.Create(style, feature, (action, command) =>
                    {
                        if (command == FeatureEdit.Rename) selected = action;
                        else editor.RecordShortcut(action);
                    });
                    var rename = (MenuItem)menu.Items[0];
                    var shortcut = (MenuItem)menu.Items[1];
                    rename.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    shortcut.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Expect(selected == feature && rename.Header.Equals(english ? "Rename" : "重命名") &&
                        shortcut.Header.Equals(english ? "Set shortcut" : "设置快捷键") &&
                        !editor.Apply.IsEnabled && editor.Record(Key.Escape, ModifierKeys.None) &&
                        editor.Apply.IsEnabled, $"feature menu targets {feature}, English={english}");
                }
                editor.RecordShortcut(Feature.Scan);
                Expect(editor.Record(Key.F8, ModifierKeys.Alt) && editor.Value.Hint(Feature.Scan) == "Alt+F8",
                    "direct shortcut recording edits only the selected command");
                editor.SyncNames(KeyMap.Default.WithLabel(Feature.Scan, english, "Alias"));
                Expect(editor.Value.Label(Feature.Scan, english) == "Alias" && editor.Value.Hint(Feature.Scan) == "Alt+F8",
                    "a rename retains the pending shortcut");
            }
            finally { editor.Close(); }
        }
    }

    internal static void FeatureLabelChecks()
    {
        var original = KeyMap.Default;
        var zh = original.WithLabel(Feature.Scan, false, "  抓图  ");
        var both = zh.WithLabel(Feature.Scan, true, "Capture");
        Expect(original.Label(Feature.Scan, false) != "抓图" && both.Label(Feature.Scan, false) == "抓图" &&
            both.Label(Feature.Scan, true) == "Capture" && both.Hint(Feature.Scan) == original.Hint(Feature.Scan) &&
            both.Valid && both.ResetLayout().Label(Feature.Scan, true) == "Capture", "labels are localized and preserve shortcuts");
        Expect(both.WithLabel(Feature.Scan, true, null).Label(Feature.Scan, true) == Features.DefaultName(Feature.Scan, true) &&
            both.WithLabel(Feature.Scan, true, null).Label(Feature.Scan, false) == "抓图",
            "reset restores only the selected language");
        string? value = null;
        var dialog = new FeatureRename(Appearance.Default, Feature.Scan, both, label => value = label);
        try
        {
            Expect(dialog.Field.Text == "抓图", "rename starts with the current caption");
            dialog.Field.Text = "  ";
            Expect(!dialog.Accept.IsEnabled, "blank display names are not accepted");
            dialog.Field.Text = "新名称";
            dialog.Accept.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(value == "新名称", "rename applies only on confirmation");
        }
        finally { if (dialog.IsVisible) dialog.Close(); }
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            string file = Path.Combine(temp.FullName, "settings.json");
            var start = AppearanceProfile.Default;
            var named = start with { Shortcuts = both };
            var pinned = start with { Shortcuts = original with { Favorites = [Feature.Save] } };
            Expect(AppearanceStore.SaveChanges(file, start, pinned) &&
                AppearanceStore.SaveChanges(file, start, named), "rename can be saved after an independent layout change");
            var saved = AppearanceStore.Load(file).Shortcuts!;
            Expect(saved.Favorites is [Feature.Save] && saved.Label(Feature.Scan, true) == "Capture" &&
                saved.Label(Feature.Scan, false) == "抓图", "saved names and concurrent favorites survive reload");
        }
        finally { temp.Delete(true); }
    }
}
