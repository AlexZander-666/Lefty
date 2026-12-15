using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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
    [DllImport("user32.dll")]
    private static extern int GetWindowRgnBox(nint window, out Native.WinRect region);

    private static async Task QuickChecks()
    {
        await QuickShortcutChecks();
        string? copied = null;
        bool blocked = false;
        var quick = new Quick(value =>
        {
            if (blocked) throw new InvalidOperationException();
            copied = value;
        }) { ShowActivated = false, Opacity = 0, Topmost = false };
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Render(string name)
        {
            await quick.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            quick.UpdateLayout();
            var view = (FrameworkElement)quick.Content;
            Expect(view.ActualWidth >= 300 && view.ActualHeight is > 40 and < 400, "quick layout " + name);
            bool testTint = quick.Prompt.IsVisible && !quick.Acrylic;
            if (snapshots == null && !testTint) return;
            var image = new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth), (int)Math.Ceiling(view.ActualHeight),
                96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            if (testTint)
            {
                // Sample our offscreen view, away from text. Composite this
                // premultiplied pixel over solid black and white backgrounds.
                var pixel = new byte[4];
                image.CopyPixels(new Int32Rect(image.PixelWidth - 60, image.PixelHeight / 2, 1, 1), pixel, 4, 0);
                static double Linear(int value)
                {
                    double v = value / 255d;
                    return v <= .04045 ? v / 12.92 : Math.Pow((v + .055) / 1.055, 2.4);
                }
                static double Luminance(int r, int g, int b) =>
                    .2126 * Linear(r) + .7152 * Linear(g) + .0722 * Linear(b);
                var text = ((SolidColorBrush)quick.Prompt.Foreground).Color;
                double foreground = Luminance(text.R, text.G, text.B);
                double contrast = 21;
                foreach (int baseValue in new[] { 0, 255 - pixel[3] })
                {
                    double background = Luminance(pixel[2] + baseValue, pixel[1] + baseValue, pixel[0] + baseValue);
                    double ratio = (Math.Max(background, foreground) + .05) / (Math.Min(background, foreground) + .05);
                    contrast = Math.Min(contrast, ratio);
                }
                Expect(contrast >= 4.5, $"quick fallback {name} prompt contrast {contrast:F2}");
            }
            if (snapshots == null) return;
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var stream = File.Create(Path.Combine(snapshots, name + ".png"));
            encoder.Save(stream);
        }

        try
        {
            var light = Appearance.Default;
            quick.Configure(light);
            quick.ShowEntry();
            await Render("quick");
            if (snapshots != null) SaveLaunchFrames();
            Console.WriteLine("Lefty Quick Note backdrop: " + (quick.Acrylic ? "DWM request accepted" : "WPF fallback"));
            Expect(quick.Title == "左助 · 快写" && quick.Entry.IsVisible && !quick.Recent.IsVisible &&
                quick.ActualHeight < 100 && !quick.HasDraft,
                "quick entry consists of one compact text field");
            Expect(quick.ActualWidth is >= 589 and <= 591 && quick.ActualHeight is >= 59 and <= 62 &&
                quick.Prompt.Text == "此刻想记下什么？" && Math.Abs(quick.Mark.ActualWidth - 21) < 1 &&
                quick.Mark.OpacityMask is ImageBrush { Stretch: Stretch.Uniform, ImageSource: BitmapSource { PixelWidth: > 0 } },
                "compact single-line entry with embedded pen mark and no shortcut label");
            quick.Configure(light with { Dark = true, English = true });
            await Render("quick-dark-entry");
            Expect(quick.Title == "Lefty · Quick Note" && quick.Prompt.Text == "What’s on your mind?" &&
                quick.Sheen.IsVisible, "English prompt and dark highlight");
            Expect(quick.Glass.Opacity == (SystemParameters.HighContrast ? 1 : quick.Acrylic ? .61 : .90),
                "quick entry uses readable transparency or high contrast");
            quick.Configure(light with { Ivory = true, English = true });
            await Render("quick-ivory-entry");
            quick.Entry.Text = "Ideas for tomorrow\r\nReview the sketches\r\nCall the printer";
            await Render("quick-lines");
            var beforeVoice = quick.Entry.Text;
            quick.Voice.ShowLevel(TimeSpan.FromSeconds(8), 0.25);
            Expect(quick.HandleKey(Key.S, ModifierKeys.Control) && quick.Voice.Active &&
                quick.Entry.Text == beforeVoice && quick.Count == 0 && copied == null,
                "save cannot discard a pending dictation");
            await Render("quick-voice");
            Expect(quick.Mic.IsVisible && quick.Voice.IsVisible && quick.Voice.State.Text.Contains("00:08") &&
                quick.HandleKey(Key.Escape, ModifierKeys.None) && !quick.Voice.Active &&
                quick.IsVisible && quick.Entry.Text == beforeVoice, "quick dictation cancellation preserves the open draft");
            quick.Voice.ShowLevel(TimeSpan.FromSeconds(1), 0.1);
            quick.ShowRecent();
            Expect(!quick.Voice.Active && quick.Entry.Text == beforeVoice, "leaving quick entry cancels recording");
            quick.ShowEntry();
            await quick.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Expect(quick.ActualHeight > 92 && !quick.Prompt.IsVisible, "multiline quick draft grows with input");
            Expect(quick.AllowsTransparency ? quick.Glass.CornerRadius.TopLeft == 16 :
                GetWindowRgnBox(quick.Handle(), out var clip) > 1 &&
                Math.Abs(clip.Bottom - quick.ActualHeight * VisualTreeHelper.GetDpi(quick).DpiScaleY) <= 2,
                "rounded frame includes the last line after resizing");
            quick.Entry.Clear();
            quick.Configure(light);
            quick.HandleKey(Key.S, ModifierKeys.Control);
            Expect(quick.IsVisible && !quick.HasDraft, "empty quick note stays open");
            quick.Entry.Text = "未存";
            Expect(!quick.HandleKey(Key.S, ModifierKeys.Control, true) &&
                !quick.HandleKey(Key.E, ModifierKeys.Control, true) &&
                !quick.HandleKey(Key.Enter, ModifierKeys.Control) && !quick.HandleKey(Key.Enter, ModifierKeys.None) &&
                quick.Count == 0 && quick.IsVisible, "IME composition and return keys untouched");
            quick.HandleKey(Key.Escape, ModifierKeys.None);
            Expect(!quick.IsVisible && quick.HasDraft, "Escape hides but retains pending text");
            quick.ShowEntry();
            Expect(!quick.HandleKey(Key.E, ModifierKeys.Control) && quick.IsVisible && quick.Entry.Text == "未存",
                "the old workspace shortcut leaves the quick note intact");
            quick.ShowEntry();
            quick.Entry.Text = new string('x', 32768);
            quick.HandleKey(Key.S, ModifierKeys.Control);
            Expect(quick.IsVisible && quick.Entry.Text.Length == 32768 && quick.Count == 0, "oversized note retained for correction");
            quick.Entry.Text = "第一行\r\nSecond line ✨";
            string exact = quick.Entry.Text;
            blocked = true;
            quick.HandleKey(Key.S, ModifierKeys.Control);
            Expect(quick.IsVisible && quick.Entry.Text == exact && quick.Count == 0 && copied == null &&
                quick.Failure.Text.Contains("剪贴板"), "clipboard contention keeps the pending note ready for retry");
            blocked = false;
            quick.HandleKey(Key.S, ModifierKeys.Control);
            Expect(!quick.IsVisible && quick.Count == 1 && quick.Entry.Text.Length == 0 && !quick.Entry.CanUndo &&
                quick.HasDraft && copied == exact, "save prepares exact Unicode and multiline content for paste");
            quick.ShowEntry();
            quick.Entry.Text = "仍在写";
            quick.Configure(light with { English = true });
            quick.ShowRecent();
            Expect(quick.Entry.Text == "仍在写" && quick.Heading.Text == "Recent notes" &&
                ((TextBlock)((Button)quick.Rows.Children[0]).Content).Text == "第一行 Second line ✨",
                "English UI preserves Chinese drafts and original note summaries");
            blocked = true;
            quick.HandleKey(Key.Enter, ModifierKeys.None);
            Expect(quick.IsVisible && quick.Count == 1 && copied == exact && quick.Failure.Text.Contains("Clipboard"),
                "English clipboard warning keeps the original note visible");
            blocked = false;
            quick.HandleKey(Key.Enter, ModifierKeys.None);
            Expect(!quick.IsVisible && copied == exact && quick.Entry.Text == "仍在写", "copy exact note without sending or touching pending text");

            quick.Configure(light with { Dark = true });
            for (int i = 1; i <= 51; i++)
            {
                quick.Entry.Text = "快写 " + i;
                quick.SaveEntry();
            }
            quick.ShowRecent();
            await Render("quick-dark");
            Expect(quick.Count == 50 && quick.Rows.Children.Count == 5, "keeps 50 notes and renders five");
            var firstRow = (Button)quick.Rows.Children[0];
            for (int i = 0; i < 9; i++) quick.Scroll(-12);
            Expect(quick.Position.Text == "1 / 50", "partial wheel movement keeps the selected note");
            quick.Scroll(-12);
            Expect(quick.Position.Text == "2 / 50", "ten high-resolution ticks advance one note");
            Expect(firstRow == quick.Rows.Children[0] && firstRow.ReadLocalValue(Control.BackgroundProperty) == DependencyProperty.UnsetValue,
                "selection reuses the row and removes its previous highlight");
            quick.Scroll(-300);
            Expect(quick.Position.Text == "4 / 50", "multiple wheel detents advance multiple notes");
            quick.Scroll(-60);
            Expect(quick.Position.Text == "5 / 50", "wheel remainder carries into the next movement");
            quick.Scroll(360);
            quick.HandleKey(Key.Down, ModifierKeys.None);
            quick.HandleKey(Key.Up, ModifierKeys.None);
            quick.HandleKey(Key.Enter, ModifierKeys.None);
            Expect(copied == "快写 50", "wheel and arrow selection");
            quick.ShowRecent();
            quick.Scroll(-60);
            quick.HandleKey(Key.Escape, ModifierKeys.None);
            quick.ShowRecent();
            quick.Scroll(-60);
            Expect(quick.Position.Text == "1 / 50", "reopening history resets fractional wheel movement");
            quick.Scroll(60);
            for (int i = 0; i < 55; i++) quick.Scroll(-120);
            Expect(firstRow == quick.Rows.Children[0] && (int)firstRow.Tag == 45 &&
                ((TextBlock)firstRow.Content).Text == "快写 6", "recycled row follows the visible page");
            quick.HandleKey(Key.Enter, ModifierKeys.None);
            Expect(copied == "快写 2", "scroll clamps at oldest retained item");
            quick.Configure(light with { Ivory = true, English = true });
            quick.ShowRecent();
            Expect(quick.Count == 50 && quick.Rows.Children.Count == 5, "appearance changes preserve all 50 notes");
            Click((Button)quick.Rows.Children[4]);
            Expect(copied == "快写 47" && !quick.IsVisible, "click copies the indicated history row");
            // Use separate sample content for English images. History never translates a user's notes.
            string[] examples =
            {
                "Check proofs before lunch", "Pick a cover for the journal", "Book a table for six",
                "Call the studio tomorrow", "Bring the blue notebook"
            };
            foreach (string note in examples)
            {
                quick.Entry.Text = note;
                quick.SaveEntry();
            }
            Expect(quick.Count == 50, "new notes replace only the oldest items after switching language");
            quick.ShowRecent();
            await Render("quick-ivory");
            Expect(quick.Heading.Text == "Recent notes" && !quick.Guide.IsVisible &&
                (string)quick.ClearRecent.Content == "Clear" &&
                ((TextBlock)((Button)quick.Rows.Children[0]).Content).Text == examples[^1],
                "English history shows original English fixtures and localized controls");
            Click(quick.ClearRecent);
            Expect(quick.Count == 50 && (string)quick.ClearRecent.Content == "Clear all notes?",
                "confirm before clearing history in English");
            quick.ShowRecent(confirmClear: true);
            Expect(quick.Count == 50 && (string)quick.ClearRecent.Content == "Clear all notes?",
                "reopening the clear command never confirms a pending deletion");
            quick.ShowRecent();
            Expect(quick.Count == 50 && (string)quick.ClearRecent.Content == "Clear", "ordinary history resets the prompt");
            quick.ShowRecent(confirmClear: true);
            Expect(quick.Count == 50 && (string)quick.ClearRecent.Content == "Clear all notes?",
                "the workspace clear command asks for confirmation");
            Click(quick.ClearRecent);
            Expect(!quick.HasDraft && quick.Count == 0 && copied == examples[^1], "clear removes notes without touching clipboard");
            quick.ShowEntry();
            quick.Entry.Text = "单手快写";
            Expect(quick.HandleKey(Key.S, ModifierKeys.Control) && !quick.IsVisible && quick.Count == 1 && copied == "单手快写",
                "Ctrl+S saves, copies and hides");
            quick.IsSaveShortcut = (key, mods) => key == Key.D && mods == (ModifierKeys.Control | ModifierKeys.Shift);
            quick.SaveShortcutLabel = "Ctrl+Shift+D";
            quick.ShowEntry();
            Expect(AutomationProperties.GetHelpText(quick.Entry).Contains("Ctrl+Shift+D") &&
                !quick.HandleKey(Key.S, ModifierKeys.Control), "custom quick shortcut updates accessibility help");
            quick.Entry.Text = "自定义快捷键";
            Expect(quick.HandleKey(Key.D, ModifierKeys.Control | ModifierKeys.Shift) && quick.Count == 2 && copied == "自定义快捷键",
                "save with custom shortcut");
            quick.ShowEntry();
            quick.Entry.Text = new string('x', 32767);
            Expect(!quick.HandleKey(Key.Enter, ModifierKeys.Control) &&
                quick.HandleKey(Key.D, ModifierKeys.Control | ModifierKeys.Shift) &&
                quick.Count == 3 && !quick.IsVisible, "only the configured shortcut saves a maximum-size note");
            quick.ShowEntry();
            quick.Entry.Text = "临时内容";
        }
        finally { quick.Shutdown(); }
        Expect(!quick.HasDraft && !quick.IsVisible, "shutdown releases notes and draft");
    }

    private static async Task QuickShortcutChecks()
    {
        const ModifierKeys ctrl = ModifierKeys.Control;
        var map = KeyMap.Default.WithKeys(Feature.Copy, [new(Key.D, ctrl), new(Key.H, ctrl)])
            .WithKeys(Feature.Search, [new(Key.G, ctrl)])
            .WithKeys(Feature.Pin, [new(Key.P, ctrl)])
            .WithKeys(Feature.Drag, [new(Key.T, ctrl)])
            .WithKeys(Feature.Follow, [new(Key.B, ctrl)])
            .WithKeys(Feature.StartTyping, [new(Key.L, ctrl)])
            .WithKeys(Feature.FileSearch, [new(Key.J, ctrl)])
            .WithKeys(Feature.More, [new(Key.M, ctrl)]);
        var profile = AppearanceProfile.Default with { Shortcuts = map, AutoTranslate = false };
        var desk = new Desk(profile);
        string? copied = null;
        using var session = new DesktopSession(profile, desk, value => copied = value);
        try
        {
            desk.Editor.Text = "工作台";
            session.ShowEntry();
            var quick = Application.Current.Windows.OfType<Quick>().Single(q => q.IsVisible);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            quick.Entry.Text = "快写 text";
            quick.Entry.Select(3, 4);
            Expect(map.Valid && quick.HandleKey(Key.H, ctrl) && copied == quick.Entry.Text &&
                quick.Count == 0 && quick.IsVisible && !desk.IsVisible,
                "copy alias uses the quick draft without saving or switching windows");
            string? query = null;
            quick.Search = url => query = url;
            Expect(quick.HandleKey(Key.G, ctrl) && query == Draft.SearchUrl("text"),
                "quick web search uses only the selected quick text");
            Expect(!quick.HandleKey(Key.C, ctrl) && !quick.HandleKey(Key.D3, ctrl) &&
                !quick.HandleKey(Key.F, ctrl) && !quick.HandleKey(Key.R, ctrl, imeActive: true) &&
                !quick.HandleKey(Key.ImeProcessed, ctrl),
                "quick leaves editing, global, confirmation and composition keys alone");
            Expect(quick.HandleKey(Key.P, ctrl) && !quick.Topmost &&
                quick.HandleKey(Key.P, ctrl, repeat: true) && !quick.Topmost,
                "quick pin changes once per physical press");
            Expect(quick.HandleKey(Key.B, ctrl) && quick.Topmost && quick.FollowButton.IsVisible &&
                quick.FollowButton.Content is string follow && follow.Contains("Ctrl+B") &&
                quick.HandleKey(Key.B, ctrl) && !quick.FollowButton.IsVisible,
                "quick dual cursor can be enabled and dismissed in place");
            Expect(quick.HandleKey(Key.T, ctrl) && quick.DragButton.IsVisible &&
                quick.DragButton.Content is string drag && drag.Contains("Ctrl+T") &&
                quick.Entry.Text == "快写 text" && desk.Editor.Text == "工作台",
                "quick drag command offers a handle without replacing either draft");
            quick.Entry.Clear();
            Expect(quick.HandleKey(Key.L, ctrl) && quick.Failure.Text == SimulatedTyping.Rejection("") &&
                !quick.TypingRow.IsVisible && !desk.IsVisible,
                "typing validates the quick draft and cannot arm from a nonempty workspace");
            quick.Entry.Text = "unfinished";
            quick.HandleKey(Key.B, ctrl);
            quick.PrepareForTool();
            Expect(quick.Entry.IsVisible && !quick.FollowButton.IsVisible && quick.Entry.Text == "unfinished",
                "starting a tray tool stops quick dual cursor without discarding the draft");
            quick.HandleKey(Key.B, ctrl);
            quick.ShowRecent();
            Expect(!quick.HandleKey(Key.H, ctrl) && !quick.HandleKey(Key.M, ctrl) &&
                quick.FollowButton.Visibility == Visibility.Collapsed && !quick.DragButton.IsVisible,
                "recent notes stop dual cursor and do not run writing commands");
            quick.ShowEntry();
            quick.ConfigureKeys(map.WithPins([Feature.Entry]).WithRemoval(true));
            Expect(!quick.HandleKey(Key.H, ctrl) && !quick.HandleKey(Key.J, ctrl),
                "removed commands cannot run in quick entry");
            quick.ConfigureKeys(map);
            bool OpensDialog<T>(Key key) where T : Window
            {
                bool shown = false;
                var close = quick.Dispatcher.InvokeAsync(() =>
                {
                    var dialog = desk.OwnedWindows.OfType<T>().Concat(quick.OwnedWindows.OfType<T>())
                        .FirstOrDefault(w => w.IsVisible);
                    if (dialog == null) return;
                    shown = true;
                    dialog.Close();
                }, DispatcherPriority.ApplicationIdle);
                try { return quick.HandleKey(key, ctrl) && shown && quick.Entry.IsKeyboardFocused && !desk.IsVisible; }
                finally { close.Abort(); }
            }
            Expect(OpensDialog<FileSearchWindow>(Key.J) && OpensDialog<Studio>(Key.R) &&
                desk.Editor.Text == "工作台" && quick.Entry.Text == "unfinished",
                "file search and default appearance shortcut return to the intact quick draft");
            Expect(quick.HandleKey(Key.M, ctrl) && desk.IsVisible && !quick.IsVisible &&
                desk.More.ContextMenu is { IsOpen: true } && quick.Entry.Text == "unfinished" &&
                desk.Editor.Text == "工作台", "quick More opens workspace menu with both drafts preserved");
            desk.HandleKey(Key.Escape, ModifierKeys.None);
            var tray = session.PrepareTrayMenu()!;
            Expect(tray.Items.OfType<System.Windows.Forms.ToolStripMenuItem>()
                .Any(item => item.Tag is Feature.Entry && item.ShortcutKeyDisplayString == "Ctrl+1" &&
                    item.ShortcutKeys == System.Windows.Forms.Keys.None),
                "tray shows the current shortcut without installing a second handler");
            // No global or confirmation keys are registered by the isolated session.
            var aliases = map.WithPins([Feature.Appearance, Feature.Save, Feature.Voice]).WithRemoval(true)
                .WithKeys(Feature.Appearance, [new(Key.F6, ctrl), new(Key.F7, ctrl)])
                .WithKeys(Feature.Save, [new(Key.S, ctrl), new(Key.F8, ctrl)])
                .WithKeys(Feature.Voice, [new(Key.F9, ctrl), new(Key.F10, ctrl)]);
            Expect(session.TryKeys(aliases) == null && session.PrepareTrayMenu()!.Items
                .OfType<System.Windows.Forms.ToolStripMenuItem>().Any(item => item.Tag is Feature.Appearance &&
                    item.ShortcutKeyDisplayString == "Ctrl+F6 / Ctrl+F7") &&
                quick.Entry.ToolTip is string save && save.Contains("Ctrl+S / Ctrl+F8") &&
                quick.Mic.ToolTip is string mic && mic.Contains("Ctrl+F9 / Ctrl+F10"),
                "applying aliases updates tray, quick save and microphone hints immediately");
            quick.ConfigureKeys(map.WithKeys(Feature.CopyNote, [new(Key.F6, ctrl)])
                .WithKeys(Feature.ClearRecent, [new(Key.F7, ctrl)]));
            quick.SaveNote("fixture");
            quick.ShowRecent();
            Expect(quick.CopyHint.Text.Contains("Ctrl+F6") &&
                quick.ClearRecent.Content is string clear && clear.Contains("Ctrl+F7"),
                "history exposes copy and clear bindings alongside their actions");
            quick.ConfigureKeys(map.WithPins([Feature.Recent]).WithRemoval(true));
            Expect(quick.CopyHint.Visibility == Visibility.Collapsed && !quick.ClearRecent.IsVisible &&
                quick.Entry.ToolTip == null, "removed actions leave no stale quick or history hints");
        }
        finally { session.Dispose(); desk.Close(); }
    }

    private static void SaveLaunchFrames()
    {
        const int cell = (int)LaunchLight.Size;
        var grid = new StackPanel();
        double[] times = { 0, .20, .4, .53, .75, .97, 1.1, 1.35, 1.6 };
        foreach (var backdrop in new[] { Brushes.White, Brushes.Black, Brushes.FloralWhite })
        {
            var strip = new StackPanel { Orientation = Orientation.Horizontal, Background = backdrop };
            foreach (double t in times)
                strip.Children.Add(new LaunchLight { Seconds = t });
            grid.Children.Add(strip);
        }
        grid.Measure(new Size(cell * times.Length, cell * 3));
        grid.Arrange(new Rect(0, 0, cell * times.Length, cell * 3));
        grid.UpdateLayout();
        var image = new RenderTargetBitmap(cell * times.Length, cell * 3, 96, 96, PixelFormats.Pbgra32);
        image.Render(grid);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var output = File.Create(Path.Combine(snapshots!, "launch.png"));
        encoder.Save(output);
    }
}
