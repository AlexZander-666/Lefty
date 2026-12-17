using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Luobi;

internal static partial class Checks
{
    private static async Task CheckIndependentWords(Desk host)
    {
        const string sample = "左助  Windows 2026\r\n中国银行";
        var draft = host.Editor.Text;
        var previous = host.PicturePreview.Source;
        var image = PictureTools.Blank(64, 48);
        string? copied = null;
        BitmapSource? picture = null, pinned = null;
        var custom = KeyMap.Default.WithKeys(Feature.CopyCapture, [new Chord(Key.J, ModifierKeys.Alt)]);
        IndependentWords Create(Appearance appearance, string text, KeyMap keys) => new(host, appearance,
            image, text, () => keys, value => copied = value, source => picture = source,
            source => { pinned = source; return true; }) { ShowActivated = false, Opacity = 0 };
        foreach (bool english in new[] { false, true })
        foreach (string theme in new[] { "light", "dark", "ivory" })
        {
            var style = Appearance.Default with { English = english, Dark = theme == "dark", Ivory = theme == "ivory" };
            var view = Create(style, sample, custom);
            try
            {
                view.Show();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                view.UpdateLayout();
                var tiles = view.Tiles!;
                Expect(tiles.IsVisible && !view.CopySelection.IsEnabled && ReferenceEquals(view.Foreground, view.Resources["Ink"]) &&
                    view.Title.Length == 0 && view.Icon is System.Windows.Media.DrawingImage &&
                    AutomationProperties.GetName(view).Contains(english ? "Select text" : "涂抹选择文字"),
                    "independent OCR opens with themed text tiles, a vector caption and localized name");
                var actions = ((Panel)view.CopySelection.Parent).Children.OfType<Button>().ToArray();
                Expect(actions.Length == 5 && actions.All(b => b.ToolTip is string { Length: > 0 } &&
                    AutomationProperties.GetName(b).Length > 0 &&
                    (b.ContentTemplate != null || b.Content is not string label || label.Length <= 2)) &&
                    AutomationProperties.GetName(view.CopySelection) == (english ? "Copy selection" : "复制所选"),
                    "independent OCR buttons expose localized labels and shortcuts behind symbols");
                tiles.BeginAt(tiles.Cell(0).Location + new Vector(5, 5));
                tiles.ExtendTo(tiles.Cell(2).Location + new Vector(5, 5));
                tiles.EndGesture();
                copied = null;
                view.CopySelection.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Expect(copied == "左助  Windows", "independent OCR copies a painted range with original spacing");
                picture = pinned = null;
                Expect(view.HandleKey(Key.J, ModifierKeys.Alt) && picture == image &&
                    view.HandleKey(Key.T, ModifierKeys.Control | ModifierKeys.Shift) && pinned == image &&
                    view.HandleKey(Key.S, ModifierKeys.Control | ModifierKeys.Shift) && copied == sample,
                    "independent OCR honors remapped image, pin and full-text shortcuts");
                if (theme == "light")
                {
                    view.Query.Text = "missing";
                    view.Query.Text = "indo";
                    await view.Filtered.WaitAsync(TimeSpan.FromSeconds(5));
                    Expect(view.HandleKey(Key.Enter, ModifierKeys.None) && copied == "Windows",
                        "only the newest OCR filter may copy a match");
                    view.Query.Text = "zgyh";
                    copied = null;
                    Expect(view.HandleKey(Key.Enter, ModifierKeys.None) && copied == null,
                        "pressing Enter while reindexing never copies an old match");
                    await view.Filtered.WaitAsync(TimeSpan.FromSeconds(5));
                    Expect(view.HandleKey(Key.Enter, ModifierKeys.None) && copied == "中国银行",
                        "independent OCR accepts pinyin initials without touching the draft");
                    view.Query.Clear();
                    Expect(view.Tiles == tiles && tiles.Selection.SelectedText == "左助  Windows",
                        "clearing a filter restores the prior paint selection");
                }
                view.Query.Text = "late";
            }
            finally { view.Close(); }
            await view.Filtered.WaitAsync(TimeSpan.FromSeconds(5));
            Expect(view.Tiles == null && view.Content == null && view.Query.Text.Length == 0 &&
                !view.HandleKey(Key.J, ModifierKeys.Alt), "closed OCR panels release results and ignore late input");
        }
        var limited = Create(Appearance.Default, string.Concat(Enumerable.Repeat(sample, 1000)),
            custom.WithPins([Feature.Scan]).WithRemoval(true));
        try
        {
            limited.Show();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Expect(limited.Tiles!.Selection.Count > 5000 && !limited.HandleKey(Key.J, ModifierKeys.Alt) &&
                !limited.HandleKey(Key.T, ModifierKeys.Control | ModifierKeys.Shift) &&
                !limited.HandleKey(Key.S, ModifierKeys.Control | ModifierKeys.Shift),
                "large independent OCR retains a single tile surface and respects disabled commands");
        }
        finally { limited.Close(); }
        Expect(host.Editor.Text == draft && host.PicturePreview.Source == previous,
            "independent text review never replaces a draft or the open image");
    }
}
