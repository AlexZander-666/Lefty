using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task TypingEntryChecks(Desk panel)
    {
        var original = panel.Shortcuts;
        var draft = panel.Editor.Text;
        async Task Layout()
        {
            await panel.Dispatcher.InvokeAsync(() => {}, DispatcherPriority.ApplicationIdle);
            panel.UpdateLayout();
        }
        MenuItem TypingItem()
        {
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var items = panel.More.ContextMenu!.Items.OfType<MenuItem>().ToArray();
            Expect(!items.Any(item => item.Tag is Feature.Simulate), "More never exposes a temporary confirmation action");
            return items.Single(item => item.Tag is Feature.StartTyping);
        }
        try
        {
            Expect(KeyMap.Default.Simulate.ToString() == "Ctrl+5" && Features.Description(Feature.Simulate, false) == "确认模拟输入" &&
                KeyMap.Default.Hint(Feature.StartTyping) == "Ctrl+Shift+D" && !panel.HandleKey(Key.D5, ModifierKeys.Control),
                "Ctrl+Shift+D starts the request and Ctrl+5 only confirms a pending request");
            var old = KeyMap.Default.WithPins([Feature.Edit, Feature.Scan]);
            var pinned = old.ChangePin(Feature.StartTyping, true);
            foreach (var map in new[] { KeyMap.Default, pinned, pinned.WithRemoval(true) })
            {
                panel.Shortcuts = map;
                panel.UpdateShortcutHints();
                await Layout();
                Expect(panel.Simulate.IsVisible && panel.Simulate.IsEnabled && panel.Simulate.Content is "不让粘贴？" &&
                    panel.Simulate.ContentTemplate != null && panel.Simulate.ToolTip is string hint &&
                    hint == "不让粘贴？  Ctrl+Shift+D" &&
                    panel.Favorites.Children.Contains(panel.Simulate) &&
                    panel.Header.Children.OfType<Button>().Concat(panel.Favorites.Children.OfType<Button>())
                        .Single(b => b == panel.Simulate || b.Tag is Feature.Simulate or Feature.StartTyping) == panel.Simulate,
                    "the home screen offers one labeled keyboard icon for old and pinned layouts");
            }
            panel.Editor.Clear();
            panel.Shortcuts = old;
            panel.UpdateShortcutHints();
            await Layout();
            var request = TypingItem();
            Expect(!panel.Simulate.IsVisible && request.InputGestureText == "Ctrl+Shift+D" &&
                AutomationProperties.GetAcceleratorKey(request) == "Ctrl+Shift+D" &&
                AutomationProperties.GetHelpText(request).Contains("Ctrl+5"), "More advertises the launch key and explains confirmation");
            request.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Expect(!panel.TypingRow.IsVisible && !panel.Status.IsVisible && panel.Editor.Text.Length == 0,
                "the menu cannot arm or show a footer for a blank note");
            panel.Shortcuts = original;
            panel.UpdateShortcutHints();
            await Layout();
            panel.Voice.ShowLevel(System.TimeSpan.FromSeconds(1), .1);
            panel.Simulate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(panel.Voice.Active && panel.Status.Text.Contains("听写") && !panel.TypingRow.IsVisible,
                "typing cannot start with a draft that is still being dictated");
            panel.Voice.Cancel();
            Expect(panel.HandleKey(Key.D, ModifierKeys.Control | ModifierKeys.Shift) &&
                !panel.Status.IsVisible && !panel.TypingRow.IsVisible,
                "empty drafts cannot start a typing session");
            panel.Shortcuts = original.WithKeys(Feature.Simulate, []) with { FromMore = [Feature.Simulate] };
            panel.UpdateShortcutHints();
            await Layout();
            panel.Editor.Text = "Sample";
            var onHome = panel.Simulate;
            Expect(onHome.IsVisible && onHome.ToolTip is "不让粘贴？  Ctrl+Shift+D" &&
                !panel.Favorites.Children.OfType<Button>().Any(b => b.Tag is Feature.Simulate),
                "a saved confirmation icon without a key shares the single typing request");
            onHome.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!panel.TypingRow.IsVisible && panel.Status.Text.Contains("设置确认") && panel.Editor.Text == "Sample",
                "the docked shortcut requests setup and never confirms typing");
            panel.TypingRow.Visibility = Visibility.Visible;
            try { Expect(!onHome.IsEnabled, "the docked shortcut cannot repeat a pending request"); }
            finally { panel.TypingRow.Visibility = Visibility.Collapsed; }
            Expect(onHome.IsEnabled, "the docked shortcut recovers after cancellation");
            panel.Shortcuts = old.WithKeys(Feature.Simulate, []);
            panel.UpdateShortcutHints();
            await Layout();
            var unset = TypingItem();
            Expect(unset.InputGestureText == "Ctrl+Shift+D" && !AutomationProperties.GetHelpText(unset).Contains("Ctrl+5"),
                "an unbound confirmation does not advertise a default key");
            unset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Expect(!panel.TypingRow.IsVisible && panel.Status.Text.Contains("设置确认") && panel.Editor.Text == "Sample",
                "the menu uses the existing shortcut setup guidance without typing");
            panel.TypingRow.Visibility = Visibility.Visible;
            try
            {
                var pending = TypingItem();
                Expect(!pending.IsEnabled, "a pending confirmation cannot be repeated from More");
                panel.More.ContextMenu!.IsOpen = false;
            }
            finally { panel.TypingRow.Visibility = Visibility.Collapsed; }
            var blocker = new Window();
            var handle = new WindowInteropHelper(blocker).EnsureHandle();
            var occupied = new Chord(Key.F23, ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift);
            bool reserved = occupied.Register(handle, 77);
            try
            {
                panel.Shortcuts = old.WithKeys(Feature.Simulate, [occupied]);
                panel.UpdateShortcutHints();
                panel.Editor.Text = "Sample";
                var custom = TypingItem();
                Expect(custom.InputGestureText == "Ctrl+Shift+D" && AutomationProperties.GetHelpText(custom).Contains(occupied.ToString()),
                    "More distinguishes the configured confirmation shortcut from launch");
                bool opened = false;
                void Command(Feature f) => opened = f == Feature.Shortcuts;
                panel.CommandRequested += Command;
                string? warning = null;
                var close = panel.Dispatcher.InvokeAsync(() =>
                {
                    var dialog = panel.OwnedWindows.OfType<Confirmation.Dialog>().FirstOrDefault();
                    if (dialog == null) return;
                    warning = dialog.Message.Text;
                    dialog.AcceptAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }, DispatcherPriority.ApplicationIdle);
                try { custom.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); }
                finally { close.Abort(); panel.CommandRequested -= Command; }
                Expect(opened && warning?.Contains(occupied.ToString()) == true && !panel.TypingRow.IsVisible &&
                    panel.Editor.Text == "Sample", "occupied confirmation key opens settings prompt without typing");
            }
            finally
            {
                if (reserved) Native.UnregisterHotKey(handle, 77);
                blocker.Close();
                panel.Shortcuts = original;
            }
            panel.ApplyAppearance(Appearance.Default with { English = true, Dark = true });
            await Layout();
            Expect(panel.Simulate.Content is "Type for Me" && panel.Simulate.IsVisible && panel.Simulate.IsEnabled &&
                panel.Simulate.Parent == panel.Favorites, "English typing entry is available on the lower bar");
            panel.Shortcuts = old;
            panel.UpdateShortcutHints();
            await Layout();
            Expect(TypingItem().Header is "Type for Me", "the typing launcher follows the interface language");
            panel.More.ContextMenu!.IsOpen = false;
            panel.Shortcuts = old.WithRemoval(true);
            panel.UpdateShortcutHints();
            await Layout();
            Expect(!panel.Simulate.IsVisible && !panel.HandleKey(Key.D, ModifierKeys.Control | ModifierKeys.Shift, repeat: true),
                "an explicitly removed typing action stays hidden and unbound");
            panel.More.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!panel.More.ContextMenu!.Items.OfType<MenuItem>().Any(item => item.Tag is Feature.Simulate or Feature.StartTyping),
                "removing the typing pair also removes its sole menu item");
        }
        finally
        {
            if (panel.More.ContextMenu is { } menu) menu.IsOpen = false;
            panel.Shortcuts = original;
            panel.Editor.Text = draft;
            panel.ApplyAppearance(Appearance.Default);
            panel.Editor.Focus();
            await Layout();
        }
    }
}
