using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Luobi;

internal static partial class Checks
{
    private static void NeutralControlChecks()
    {
        if (SystemParameters.HighContrast) return;
        var radio = new RadioButton { IsChecked = true, Content = "60 s" };
        var box = new CheckBox { IsChecked = true };
        var field = new TextBox { Text = "Lefty" };
        var vertical = new ScrollBar { Orientation = Orientation.Vertical, Height = 90 };
        var horizontal = new ScrollBar { Orientation = Orientation.Horizontal, Width = 90 };
        var host = new StackPanel { Children = { radio,box,field,vertical,horizontal } };
        var window = new Window { Content = host };
        try
        {
            foreach (var style in new[] { Appearance.Default, Appearance.Default with { Dark = true },
                Appearance.Default with { Ivory = true } })
            {
                Palette.Apply(window,style);
                host.Measure(new Size(200,260));
                host.Arrange(new Rect(0,0,200,260));
                host.UpdateLayout();
                bool TrackWorks(ScrollBar bar, bool reverse, System.Windows.Input.RoutedCommand command) =>
                    bar.Template.FindName("PART_Track",bar) is Track track && track.Orientation == bar.Orientation &&
                    track.IsDirectionReversed == reverse && track.DecreaseRepeatButton.Command == command &&
                    track.Thumb.Template.FindName("Handle",track.Thumb) is Border handle &&
                    handle.Background == (Brush)window.Resources["Secondary"];
                Expect(radio.Foreground == (Brush)window.Resources["Ink"] && radio.Margin == new Thickness(0,4,10,4) &&
                    radio.Template.FindName("Choice",radio) is FrameworkElement { Visibility: Visibility.Visible } &&
                    box.Template.FindName("Check",box) is FrameworkElement { Visibility: Visibility.Visible } &&
                    field.SelectionBrush == (Brush)window.Resources["Secondary"],
                    "neutral selection controls follow the live theme and preserve radio spacing");
                Expect(TrackWorks(vertical,true,ScrollBar.PageUpCommand) && TrackWorks(horizontal,false,ScrollBar.PageLeftCommand),
                    "neutral scroll bars preserve track orientation, commands and theme");
            }
        }
        finally { window.Close(); }
    }

    private static async Task StudioChecks()
    {
        NeutralControlChecks();
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        // An old profile can contain a sliver that cannot hold an editor.
        // Changing themes must not try to fit it or overwrite the saved layout.
        var initial = Appearance.Default with
        {
            Outline = [new(0, 0), new(1, .99), new(1, 1), new(0, .01)], Aspect = 3,
            Clay = true, Places = new() { [Feature.Edit] = new(.2, .85, .85) }, Accent = "#2E619A"
        };
        var studio = new Studio(initial) { ShowActivated = false, Opacity = 0 };
        var view = (FrameworkElement)studio.Content;
        double normalWidth = studio.Width, normalHeight = studio.Height;
        async Task Render(string file, double width, double height)
        {
            studio.Width = width;
            studio.Height = height;
            await studio.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            view.UpdateLayout();
            Expect(studio.Preview.ActualWidth > 40 && studio.Preview.ActualHeight > 40 &&
                !studio.Preview.IsHitTestVisible && studio.Apply.ActualWidth > 40 &&
                (Features.TranslationAvailable
                    ? studio.FindName("TranslationPreview") is System.Windows.Shapes.Path { IsVisible: true, Data: not null }
                    : studio.FindName("TranslationPreview") == null),
                "studio layout " + file);
            Rect Bounds(FrameworkElement part) => new(part.TranslatePoint(new Point(), view), part.RenderSize);
            var themes = Bounds(studio.Themes);
            var languages = Bounds(studio.Languages);
            var apply = Bounds(studio.Apply);
            var reset = Bounds(studio.Reset);
            string title = Features.Name(Feature.Appearance,studio.Result.English);
            Expect(studio.AppearanceHeader.Inlines.FirstInline is System.Windows.Documents.InlineUIContainer
                    { Child: System.Windows.Shapes.Path icon } && icon.Data == FeatureIcons.For(Feature.Appearance) &&
                icon.Stroke == (Brush)studio.Resources["Ink"] && studio.AppearanceHeader.ToolTip as string == title &&
                AutomationProperties.GetName(studio.AppearanceHeader) == title &&
                Bounds(studio.AppearanceHeader).Right <= reset.Left && studio.TipPreview.Fill == (Brush)studio.Resources["TipRed"] &&
                studio.TipPreview.Stroke == studio.TipPreview.Fill,
                "studio uses the named appearance icon and the same red heart as the workspace " + file);
            Expect(reset.Bottom <= Bounds(studio.Preview).Top && Math.Abs(reset.Right - apply.Right) <= 1 &&
                Math.Abs(themes.Width - languages.Width) <= 1 && themes.Height == languages.Height &&
                themes.Right <= languages.Left && apply.Bottom <= view.ActualHeight &&
                (width < 550 ? apply.Top >= languages.Bottom :
                    Math.Abs(apply.Top - themes.Top) <= 1 && languages.Right < Bounds(studio.Cancel).Left),
                "reset above preview, equal selector groups and aligned actions " + file);
            if (snapshots == null) return;
            var image = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
            image.Render(view);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using var fileStream = File.Create(Path.Combine(snapshots, file + ".png"));
            encoder.Save(fileStream);
        }
        try
        {
            studio.Show();
            await studio.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await Render("editor", normalWidth, normalHeight);
            bool Symbol(Button button) => button.ContentTemplate != null && button.ToolTip is string label &&
                label == (string)button.Content && AutomationProperties.GetName(button) == label;
            Expect(Symbol(studio.Reset) && Symbol(studio.LightMode) && Symbol(studio.DarkMode) &&
                Symbol(studio.IvoryMode) && Symbol(studio.Apply) && Symbol(studio.Cancel) &&
                studio.IvoryMode.Content is "米白", "theme and action icons have Chinese tooltips and accessible names");
            Expect(studio.Result == initial && studio.Apply.IsEnabled && !studio.AllowDrop &&
                studio.Title == "左助 · 皮肤" && studio.TypingPreview.IsVisible, "legacy shape opens with a static preview");
            Expect(studio.FindName("Hex") == null && studio.FindName("ColorsRow") == null &&
                studio.FindName("AccentSample") == null, "only themes and languages are editable");
            foreach (var name in new[] { "Board", "Guide", "Round", "Oval", "Bubble", "Undo", "Import", "ClaySwitch", "ClayLayer" })
                Expect(studio.FindName(name) == null, "no shape editing control " + name);
            Click(studio.English);
            Click(studio.IvoryMode);
            await studio.Dispatcher.InvokeAsync(() => {}, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            await Render("editor-en", normalWidth, normalHeight);
            EnglishSurface(studio, "editor-en");
            Expect(studio.Result == (initial with { English = true, Ivory = true }) && studio.Apply.Content is "Apply" &&
                studio.Title == "Lefty · Make It Mine" && studio.Apply.IsEnabled &&
                ((SolidColorBrush)studio.Preview.Background).Color == Color.FromRgb(231,225,209),
                "language and ivory preview preserve the old profile");
            CheckThemePalette(studio, studio.Result);
            Expect(studio.IvoryMode.Content is "Ivory" && Symbol(studio.Reset) && Symbol(studio.LightMode) &&
                Symbol(studio.DarkMode) && Symbol(studio.IvoryMode) && Symbol(studio.Apply) && Symbol(studio.Cancel),
                "switching languages refreshes accessible names and icon tooltips immediately");
            Click(studio.Chinese);
            Click(studio.LightMode);
            Click(studio.DarkMode);
            await Render("editor-dark", normalWidth, normalHeight);
            Expect(studio.Result == (initial with { Dark = true }) &&
                ((SolidColorBrush)studio.Preview.Background).Color == Color.FromRgb(18, 18, 18),
                "live dark theme preserves the legacy profile");
            Click(studio.Reset);
            var reset = initial with { Accent = Appearance.Default.Accent };
            Expect(studio.Apply.IsEnabled && studio.Result == reset, "reset restores the default palette and preserves old layout data");
            Click(studio.English);
            Click(studio.DarkMode);
            await Render("editor-small", 390, 390);
            EnglishSurface(studio, "editor-small");
            Expect(studio.Result == (reset with { English = true, Dark = true }) &&
                studio.English.IsVisible && studio.DarkMode.IsVisible && studio.Apply.IsEnabled && studio.FindName("Pro") == null,
                "theme and language controls remain available in a narrow window");
            Click(studio.Reset);
            Expect(studio.Result == (reset with { English = true }) && studio.Apply.IsEnabled,
                "reset keeps the selected language and the legacy profile");
        }
        finally { studio.Close(); }
    }
}
