using System.Linq;
using System.Threading.Tasks;
using System.Windows;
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
        try
        {
            Expect(KeyMap.Default.Simulate.ToString() == "Ctrl+F" && Features.Name(Feature.Simulate, false) == "确认模拟输入",
                "the confirmation command and its shortcut are unchanged");
            var old = KeyMap.Default.WithPins([Feature.Edit, Feature.Scan]);
            var pinned = old.ChangePin(Feature.StartTyping, true);
            foreach (var map in new[] { KeyMap.Default, old, pinned, pinned.WithRemoval(true) })
            {
                panel.Shortcuts = map;
                panel.UpdateShortcutHints();
                await Layout();
                Expect(panel.Simulate.IsVisible && panel.Simulate.IsEnabled && panel.Simulate.Content is "模拟手动输入" &&
                    panel.Simulate.ContentTemplate != null && panel.Simulate.ToolTip is string hint && hint.Contains("模拟手动输入") &&
                    panel.Header.Children.Contains(panel.Simulate) &&
                    panel.Favorites.Children.OfType<Button>()
                        .All(b => b != panel.Simulate && b.Tag is not (Feature.Simulate or Feature.StartTyping)),
                    "the home screen offers one labeled keyboard icon for old and pinned layouts");
            }
            panel.Editor.Clear();
            panel.Voice.ShowLevel(System.TimeSpan.FromSeconds(1), .1);
            panel.Simulate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(panel.Voice.Active && panel.Status.Text.Contains("听写") && !panel.TypingRow.IsVisible,
                "typing cannot start with a draft that is still being dictated");
            panel.Voice.Cancel();
            panel.Simulate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(panel.Status.Text == SimulatedTyping.Rejection("") && !panel.TypingRow.IsVisible,
                "empty drafts cannot start a typing session");
            var blocker = new Window();
            var handle = new WindowInteropHelper(blocker).EnsureHandle();
            var occupied = new Chord(Key.F23, ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift);
            bool reserved = occupied.Register(handle, 77);
            try
            {
                panel.Shortcuts = original.WithKeys(Feature.Simulate, [occupied]);
                panel.Editor.Text = "Sample";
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
                try { panel.Simulate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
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
            Expect(panel.Simulate.Content is "Simulate typing" && panel.Simulate.IsVisible && panel.Simulate.IsEnabled,
                "English typing entry is available in the header");
            panel.Shortcuts = old.WithRemoval(true);
            panel.UpdateShortcutHints();
            await Layout();
            Expect(!panel.Simulate.IsVisible, "an explicitly removed typing action stays hidden");
        }
        finally
        {
            panel.Shortcuts = original;
            panel.Editor.Text = draft;
            panel.ApplyAppearance(Appearance.Default);
            panel.Editor.Focus();
            await Layout();
        }
    }
}
