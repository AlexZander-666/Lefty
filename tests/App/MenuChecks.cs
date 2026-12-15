using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    private static void MenuChecks()
    {
        var draft = new TextBox { Text = "用户内容 • Draft" };
        var hex = new TextBox { Text = "#224466" };
        var pinyin = new Phonetic { Visibility = Visibility.Collapsed };
        var quick = new TextBox { ContextMenu = null };
        var original = new ContextMenu();
        var custom = new TextBox { ContextMenu = original };
        var panel = new StackPanel
        {
            Children = { draft, new Border { Child = hex }, pinyin, quick, custom }
        };
        var window = new Window { Content = panel };
        var fields = new[] { draft, hex, pinyin.Composition };
        var commands = new[] { ApplicationCommands.Undo, ApplicationCommands.Redo,
            ApplicationCommands.Cut, ApplicationCommands.Copy, ApplicationCommands.Paste, ApplicationCommands.SelectAll };
        var shortcuts = new[] { "Ctrl+Z", "Ctrl+Y", "Ctrl+X", "Ctrl+C", "Ctrl+V", "Ctrl+A" };
        try
        {
            draft.Select(1, 3);
            foreach (bool english in new[] { false, true, false })
            {
                Ui.Apply(window, english);
                string[] labels = english ? new[] { "Undo", "Redo", "Cut", "Copy", "Paste", "Select All" }
                    : new[] { "撤销", "重做", "剪切", "复制", "粘贴", "全选" };
                Expect(fields.All(field => field.ContextMenu != null &&
                    field.ContextMenu.Items.OfType<MenuItem>().Select(item => (string)item.Header).SequenceEqual(labels)),
                    "text editing menus follow the interface language, English = " + english);
                foreach (var field in fields)
                {
                    var items = field.ContextMenu!.Items.OfType<MenuItem>().ToArray();
                    Expect(items.Select(item => item.Command).SequenceEqual(commands) &&
                        items.Select(item => item.InputGestureText).SequenceEqual(shortcuts) &&
                        items.All(item => item.CommandTarget == field), "routed editing commands target their own field");
                }
                Expect(quick.ContextMenu == null && custom.ContextMenu == original &&
                    draft.SelectedText == "户内容" && hex.Text == "#224466",
                    "preserve disabled and custom menus, selection and text");
            }
            // Exercise routing without touching the user's clipboard or active window.
            var select = hex.ContextMenu!.Items.OfType<MenuItem>().Last();
            ((RoutedCommand)select.Command).Execute(null, select.CommandTarget);
            Expect(hex.SelectedText == hex.Text && draft.SelectedText == "户内容",
                "Select All operates on the requested editor only");
        }
        finally { window.Close(); }
    }
}
