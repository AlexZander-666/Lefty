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

    [DllImport("kernel32.dll")] private static extern nint GlobalLock(nint memory);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(nint memory);
    [DllImport("kernel32.dll")] private static extern nint GlobalFree(nint memory);

    private static async Task CheckNoteClipboard()
    {
        // Use a real movable memory block but substitute every clipboard operation.
        object? contents = new byte[] { 0, 127, 255 };
        int blocked = 3, attempts = 0, waited = 0, emptied = 0, published = 0, closed = 0, otherCopies = 0;
        bool held = false, reject = false;
        bool Open(nint owner)
        {
            if (held || owner != 123) throw new InvalidOperationException();
            ++attempts;
            return held = blocked-- <= 0;
        }
        bool Empty()
        {
            if (!held) throw new InvalidOperationException();
            ++emptied;
            contents = null;
            return true;
        }
        nint Publish(uint format, nint memory)
        {
            if (!held || contents != null || format != 13 || memory == 0) throw new InvalidOperationException();
            if (reject) return 0;
            nint address = GlobalLock(memory);
            if (address == 0) throw new InvalidOperationException();
            try { contents = Marshal.PtrToStringUni(address); }
            finally { GlobalUnlock(memory); }
            ++published;
            GlobalFree(memory);
            return memory;
        }
        bool Close()
        {
            ++closed;
            held = false;
            return true;
        }
        var quick = new Quick(_ => ++otherCopies, saveNote: text =>
            NoteClipboard.Write(123, text, Open, Empty, Publish, Close, delay => waited += delay));
        var desk = new Desk();
        try
        {
            const string exact = "  笔记 🌙\r\nA\tB  ";
            quick.Entry.Text = exact;
            quick.SaveEntry();
            Expect(Equals(contents, exact) && quick.Count == 1 && quick.Entry.Text == "" && otherCopies == 0 &&
                attempts == 4 && waited > 0 && emptied == 1 && published == 1 && closed == 1 && !held,
                "quick save replaces a synthetic image after transient locks with one complete UTF-16 note");
            contents = new[] { "fixture-one", "fixture-two" };
            desk.Editor.Text = "workspace fixture";
            desk.SaveDraft(quick);
            Expect(Equals(contents, desk.Editor.Text) && quick.Count == 2 && emptied == 2 &&
                published == 2 && closed == 2 && !held && otherCopies == 0,
                "workspace save replaces an existing file list without inspecting or clearing the draft");
            blocked = int.MaxValue;
            attempts = waited = 0;
            quick.Entry.Text = "retry fixture";
            quick.SaveEntry();
            Expect(quick.Entry.Text == "retry fixture" && quick.Count == 2 && quick.Failure.Text.Contains("草稿") &&
                Equals(contents, desk.Editor.Text) && attempts is > 1 and < 12 && waited is > 0 and <= 350 &&
                emptied == 2 && published == 2 && closed == 2, "persistent contention is bounded and never empties the clipboard");
            blocked = 0;
            contents = "subsequent copy";
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(Equals(contents, "subsequent copy") && published == 2, "a failed save cannot overwrite a later copy");
            reject = true;
            quick.SaveEntry();
            Expect(quick.Entry.Text == "retry fixture" && quick.Count == 2 && emptied == 3 && published == 2 &&
                closed == 3 && !held, "a rejected publication closes the clipboard and leaves the note available");
            reject = false;
            quick.SaveEntry();
            Expect(Equals(contents, "retry fixture") && quick.Count == 3 && emptied == 4 && published == 3 &&
                closed == 4 && !held && otherCopies == 0, "manual retry creates just one new history item");
        }
        finally { quick.Shutdown(); desk.CleanUp(); desk.Close(); }
    }

    private static async Task QuickChecks()
    {
        await CheckNoteClipboard();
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
            Expect(quick.Title == "左助 · 说写就写" && quick.Entry.IsVisible && !quick.Recent.IsVisible &&
                HasActionIcon(quick.SaveButton, "⛁") && HasActionIcon((Button)quick.TypingRow.Children[0], "■") &&
                quick.ActualHeight < 100 && !quick.HasDraft,
                "quick entry consists of one compact text field");
            Expect(quick.ActualWidth is >= 589 and <= 591 && quick.ActualHeight is >= 59 and <= 62 &&
                quick.Prompt.Text == "此刻想记下什么？" && Math.Abs(quick.Mark.ActualWidth - 21) < 1 &&
                quick.Mark.Source == Wordmark.Bolt && Wordmark.Bolt.IsFrozen && Wordmark.Bolt.PixelWidth == 24,
                "compact single-line entry with embedded pixel bolt and no shortcut label");
            quick.Configure(light with { Dark = true, English = true });
            await Render("quick-dark-entry");
            Expect(quick.Title == "Lefty · Jot It Down" && quick.Prompt.Text == "What’s on your mind?" &&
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
                !quick.Failure.IsVisible && quick.IsVisible && quick.Entry.Text == beforeVoice,
                "quick dictation cancellation removes its warning and preserves the open draft");
            var recording = new SyntheticRecording();
            quick.Voice.Recognize = (_, _, _) => Task.FromResult("joined");
            quick.Entry.Select(0, 5);
            quick.Voice.BeginRecording(VoiceStore.Defaults("fixture"), "Test input", recording);
            quick.ShowRecent();
            Expect(!quick.Voice.Active && recording.Stops == 1 && recording.Released &&
                quick.Entry.Text == "joined" + beforeVoice[5..] && quick.Recent.IsVisible,
                "history ends capture while retaining the transcript in the quick draft");
            quick.ShowEntry();
            quick.Entry.Undo();
            Expect(quick.Entry.Text == beforeVoice, "undo a completed transcript after returning to quick entry");
            await quick.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            Expect(quick.ActualHeight > 92 && !quick.Prompt.IsVisible, "multiline quick draft grows with input");
            Expect(quick.Glass.CornerRadius == new CornerRadius(16) && (quick.AllowsTransparency ||
                GetWindowRgnBox(quick.Handle(), out var clip) > 1 &&
                Math.Abs(clip.Bottom - quick.ActualHeight * VisualTreeHelper.GetDpi(quick).DpiScaleY) <= 2),
                "rounded frame includes the last line after resizing");
            quick.Entry.Clear();
            quick.Configure(light);
            quick.HandleKey(Key.S, ModifierKeys.Control);
            Expect(quick.IsVisible && !quick.HasDraft && !quick.Failure.IsVisible && copied == null,
                "empty quick save stays open without a footer or clipboard changes");
            quick.Entry.Text = " \r\n\t";
            quick.HandleKey(Key.S, ModifierKeys.Control);
            Expect(!quick.Failure.IsVisible && quick.Entry.Text == " \r\n\t" && quick.Count == 0 && copied == null,
                "whitespace-only save preserves the draft silently");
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
            Expect(quick.Entry.Text == "仍在写" && System.Windows.Automation.AutomationProperties.GetName(quick.Heading) == "Memory Lane" &&
                AutomationProperties.GetAcceleratorKey(quick.Recent) == "Ctrl+D" &&
                quick.Position.HorizontalAlignment == HorizontalAlignment.Center &&
                quick.Position.Parent == quick.Heading.Parent &&
                ((TextBlock)((Button)quick.Rows.Children[0]).Content).Text == "第一行 Second line ✨",
                "English UI preserves Chinese drafts and original note summaries");
            blocked = true;
            quick.HandleKey(Key.Enter, ModifierKeys.None);
            Expect(quick.IsVisible && quick.Count == 1 && copied == exact && quick.Failure.Text.Contains("Clipboard"),
                "English clipboard warning keeps the original note visible");
            blocked = false;
            Expect(quick.HandleKey(Key.D, ModifierKeys.Control) && !quick.IsVisible &&
                copied == exact && quick.Entry.Text == "仍在写", "Ctrl+D copies a recent note without changing pending text");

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
            Expect(quick.HandleKey(Key.PageDown, ModifierKeys.None) && quick.Position.Text == "6 / 50" &&
                quick.HandleKey(Key.End, ModifierKeys.None) && quick.Position.Text == "50 / 50" &&
                quick.HandleKey(Key.PageUp, ModifierKeys.None) && quick.Position.Text == "45 / 50" &&
                quick.HandleKey(Key.Home, ModifierKeys.None) && quick.Position.Text == "1 / 50",
                "recent notes support page navigation and jumps to both ends");
            blocked = true;
            Click((Button)quick.Rows.Children[3]);
            Expect(quick.IsVisible && quick.Position.Text == "4 / 50" && quick.Failure.IsVisible,
                "failed copy keeps the clicked row selected");
            blocked = false;
            Expect(quick.HandleKey(Key.D, ModifierKeys.Control) && copied == "快写 48" && !quick.IsVisible,
                "retry copies the clicked note instead of the previous selection");
            quick.ShowRecent();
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
            Expect(System.Windows.Automation.AutomationProperties.GetName(quick.Heading) == "Memory Lane" && !quick.Guide.IsVisible &&
                HasActionIcon(quick.ClearRecent, "🗑") &&
                (string)quick.ClearRecent.Content == "Clear Recent  Ctrl+Shift+2" &&
                ((TextBlock)((Button)quick.Rows.Children[0]).Content).Text == examples[^1],
                "English history shows original English fixtures and localized controls");
            Expect(quick.HandleKey(Key.D2, ModifierKeys.Control | ModifierKeys.Shift) &&
                quick.HandleKey(Key.D2, ModifierKeys.Control | ModifierKeys.Shift, repeat: true) &&
                HasActionIcon(quick.ClearRecent, "✓") && quick.Failure.IsVisible && quick.Failure.Text.Contains("Esc") &&
                quick.Count == 50 && (string)quick.ClearRecent.Content == "Clear all notes?  Ctrl+Shift+2",
                "confirm before clearing history in English");
            quick.ShowRecent(confirmClear: true);
            Expect(quick.Count == 50 && (string)quick.ClearRecent.Content == "Clear all notes?  Ctrl+Shift+2",
                "reopening the clear command never confirms a pending deletion");
            Expect(quick.HandleKey(Key.Escape, ModifierKeys.None) && quick.IsVisible && quick.Count == 50 &&
                (string)quick.ClearRecent.Content == "Clear Recent  Ctrl+Shift+2",
                "Escape cancels the pending clear without closing history");
            quick.ShowRecent(confirmClear: true);
            quick.ShowRecent();
            Expect(quick.Count == 50 && (string)quick.ClearRecent.Content == "Clear Recent  Ctrl+Shift+2",
                "ordinary history resets the prompt");
            quick.ShowRecent(confirmClear: true);
            Expect(quick.Count == 50 && (string)quick.ClearRecent.Content == "Clear all notes?  Ctrl+Shift+2",
                "the workspace clear command asks for confirmation");
            Click(quick.ClearRecent);
            Expect(!quick.HasDraft && quick.Count == 0 && copied == examples[^1], "clear removes notes without touching clipboard");
            quick.ShowEntry();
            quick.Entry.Text = "单手快写";
            Expect(quick.HandleKey(Key.S, ModifierKeys.Control) && !quick.IsVisible && quick.Count == 1 && copied == "单手快写",
                "Ctrl+S saves, copies and hides");
            quick.IsSaveShortcut = (key, mods) => key == Key.J && mods == (ModifierKeys.Control | ModifierKeys.Shift);
            quick.SaveShortcutLabel = "Ctrl+Shift+J";
            quick.ShowEntry();
            Expect(AutomationProperties.GetHelpText(quick.Entry).Contains("Ctrl+Shift+J") &&
                !quick.HandleKey(Key.S, ModifierKeys.Control), "custom quick shortcut updates accessibility help");
            quick.Entry.Text = "自定义快捷键";
            Expect(quick.HandleKey(Key.J, ModifierKeys.Control | ModifierKeys.Shift) && quick.Count == 2 && copied == "自定义快捷键",
                "save with custom shortcut");
            quick.ShowEntry();
            quick.Entry.Text = new string('x', 32767);
            Expect(!quick.HandleKey(Key.Enter, ModifierKeys.Control) &&
                quick.HandleKey(Key.J, ModifierKeys.Control | ModifierKeys.Shift) &&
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
            .WithKeys(Feature.Search, [new(Key.G, ctrl), new(Key.F11, ctrl)])
            .WithKeys(Feature.Pin, [new(Key.P, ctrl)])
            .WithKeys(Feature.Drag, [new(Key.T, ctrl)])
            .WithKeys(Feature.Follow, [new(Key.E, ctrl)])
            .WithKeys(Feature.StartTyping, [new(Key.L, ctrl)])
            .WithKeys(Feature.FileSearch, [new(Key.J, ctrl)])
            .WithKeys(Feature.More, [new(Key.M, ctrl)]);
        var profile = AppearanceProfile.Default with { Shortcuts = map, AutoTranslate = !Features.TranslationAvailable };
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
#if LEFTY_LITE
            // Let the normal 450 ms preview delay elapse with an enabled Full preference.
            await Task.Delay(550);
            Expect(quick.FindName("Translation") == null && !quick.HandleKey(Key.Q, ctrl) &&
                quick.Entry.Text == "快写 text" && quick.Entry.SelectedText == "text" && copied == null,
                "Lite Quick Note ignores translation even with a mixed draft and AutoTranslate enabled");
#endif
            Expect(map.Valid && !quick.HandleKey(Key.H, ctrl) && !quick.HandleKey(Key.D, ctrl) &&
                !quick.HandleKey(Key.E, ctrl) && !quick.HandleKey(Key.T, ctrl) && copied == null &&
                quick.Count == 0 && quick.IsVisible && !desk.IsVisible &&
                quick.Entry.Text == "快写 text" && desk.Editor.Text == "工作台",
                "legacy draft copy, dual cursor and drag aliases leave quick note and clipboard untouched");
            string? query = null;
            quick.Search = url => query = url;
            Expect(!quick.HandleKey(Key.F11, ctrl) && query == null &&
                quick.HandleKey(Key.G, ctrl) && query == Draft.SearchUrl("text"),
                "only the first quick search binding runs, using just the selected text");
            Expect(!quick.HandleKey(Key.C, ctrl) && !quick.HandleKey(Key.D3, ctrl) &&
                !quick.HandleKey(Key.D5, ctrl) && !quick.HandleKey(Key.R, ctrl, imeActive: true) &&
                !quick.HandleKey(Key.ImeProcessed, ctrl),
                "quick leaves editing, global, confirmation and composition keys alone");
            Expect(quick.HandleKey(Key.P, ctrl) && !quick.Topmost &&
                quick.HandleKey(Key.P, ctrl, repeat: true) && !quick.Topmost,
                "quick pin changes once per physical press");
            quick.Entry.Clear();
            query = null;
            Expect(quick.HandleKey(Key.G, ctrl) && query == null && !quick.Failure.IsVisible,
                "empty search does not open a browser or display a footer");
            Expect(quick.HandleKey(Key.L, ctrl) && !quick.Failure.IsVisible &&
                !quick.TypingRow.IsVisible && !desk.IsVisible,
                "typing validates the quick draft and cannot arm from a nonempty workspace");
            quick.Entry.Text = "unfinished";
            quick.PrepareForTool();
            Expect(quick.Entry.IsVisible && quick.Entry.Text == "unfinished",
                "starting a tray tool keeps the quick draft");
            quick.ShowRecent();
            Expect(!quick.HandleKey(Key.G, ctrl) && !quick.HandleKey(Key.M, ctrl),
                "recent notes do not run writing commands");
            quick.ShowEntry();
            quick.ConfigureKeys(map.WithPins([Feature.Entry]).WithRemoval(true));
            Expect(!quick.HandleKey(Key.G, ctrl) && !quick.HandleKey(Key.J, ctrl),
                "removed commands cannot run in quick entry");
            quick.ConfigureKeys(map);
            bool OpensDialog<T>(Key key) where T : Window
            {
                if (!quick.HandleKey(key, ctrl)) return false;
                var dialog = Application.Current.Windows.OfType<T>().Single(w => w.IsVisible);
                try { return quick.IsEnabled && quick.IsVisible && !desk.IsVisible && !desk.IsModal; }
                finally { dialog.Close(); }
            }
            Expect(OpensDialog<FileSearchWindow>(Key.J) && OpensDialog<Studio>(Key.R) &&
                desk.Editor.Text == "工作台" && quick.Entry.Text == "unfinished",
                "file search and default appearance shortcut return to the intact quick draft");
            Expect(quick.HandleKey(Key.M, ctrl) && desk.IsVisible && !quick.IsVisible &&
                desk.More.ContextMenu is { IsOpen: true } && quick.Entry.Text == "unfinished" &&
                desk.Editor.Text == "工作台", "quick More opens workspace menu with both drafts preserved");
            desk.HandleKey(Key.Escape, ModifierKeys.None);
            var tray = session.PrepareTrayMenu()!;
#if LEFTY_LITE
            await Task.Delay(550);
            Expect(desk.FindName("TranslateButton") == null && desk.FindName("Translation") == null &&
                !desk.HandleKey(Key.Q, ctrl) && desk.Editor.Text == "工作台" && copied == null &&
                !tray.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().Any(item => item.Tag is Feature.Translate),
                "Lite workspace and tray omit translation even when the saved preference is on");
#endif
            Expect(!tray.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().Any(item => item.Tag is Feature.Uninstall),
                "tray omits retired commands");
            Expect(tray.Items.OfType<System.Windows.Forms.ToolStripMenuItem>()
                .Any(item => item.Tag is Feature.Entry && item.ShortcutKeyDisplayString == "Ctrl+1" &&
                    item.ShortcutKeys == System.Windows.Forms.Keys.None),
                "tray shows the current shortcut without installing a second handler");
            // No global or confirmation keys are registered by the isolated session.
            var single = map.WithPins([Feature.Appearance, Feature.Save, Feature.Voice]).WithRemoval(true)
                .WithKeys(Feature.Appearance, [new(Key.F6, ctrl), new(Key.F7, ctrl)])
                .WithKeys(Feature.Save, [new(Key.S, ctrl), new(Key.F8, ctrl)])
                .WithKeys(Feature.Voice, [new(Key.F9, ctrl), new(Key.F10, ctrl)]);
            Expect(session.TryKeys(single) == null && session.PrepareTrayMenu()!.Items
                .OfType<System.Windows.Forms.ToolStripMenuItem>().Any(item => item.Tag is Feature.Appearance &&
                    item.ShortcutKeyDisplayString == "Ctrl+F6") &&
                quick.Entry.ToolTip is string save && save.Contains("Ctrl+S") && !save.Contains("Ctrl+F8") &&
                quick.Mic.ToolTip is string mic && mic.Contains("Ctrl+F9") && !mic.Contains("Ctrl+F10"),
                "tray, save and microphone hints immediately show only the first shortcut");
            Expect(desk.HandleKey(Key.F6, ctrl, repeat: true) && desk.HandleKey(Key.S, ctrl, repeat: true) &&
                desk.HandleKey(Key.F9, ctrl, repeat: true) && !desk.HandleKey(Key.F7, ctrl, repeat: true) &&
                !desk.HandleKey(Key.F8, ctrl, repeat: true) && !desk.HandleKey(Key.F10, ctrl, repeat: true),
                "discarded shortcut alternatives do not dispatch through the workspace");
            quick.ConfigureKeys(map.WithKeys(Feature.CopyNote, [new(Key.F6, ctrl)])
                .WithKeys(Feature.ClearRecent, [new(Key.F7, ctrl)]));
            quick.SaveNote("fixture");
            quick.SaveNote("newest");
            quick.ShowRecent();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var row = (Button)quick.Rows.Children[1];
            Expect(row.Focus() && quick.Position.Text == "2 / 2" &&
                quick.HandleKey(Key.F6, ctrl) && copied == "fixture",
                "keyboard focus, row highlight and custom copy shortcut select the same note");
            quick.ShowRecent();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(quick.ClearRecent.Focus() && quick.HandleKey(Key.F7, ctrl) &&
                quick.HandleKey(Key.Enter, ModifierKeys.None, repeat: true) && quick.Count == 2,
                "holding Enter on the clear button cannot confirm deletion");
            quick.HandleKey(Key.Escape, ModifierKeys.None);
            Expect(AutomationProperties.GetAcceleratorKey(quick.Recent) == "Ctrl+F6" &&
                quick.ClearRecent.Content is string clear && clear.Contains("Ctrl+F7") &&
                Equals(quick.ClearRecent.ToolTip, clear) &&
                AutomationProperties.GetHelpText(quick.ClearRecent) == Features.Description(Feature.ClearRecent, false),
                "history exposes copy and clear bindings alongside their actions");
            quick.ConfigureKeys(map.WithPins([Feature.Recent]).WithRemoval(true));
            Expect(AutomationProperties.GetAcceleratorKey(quick.Recent) == "" && !quick.ClearRecent.IsVisible &&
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
