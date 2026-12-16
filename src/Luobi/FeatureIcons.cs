using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Luobi;

// Inactive legacy tools retain Lucide 1.92.0 paths. See docs/licenses/Lucide.txt.
internal static class FeatureIcons
{
    private static readonly Dictionary<Feature, Geometry> cache = new();
    internal static Geometry For(Feature f)
    {
        if (cache.TryGetValue(f, out var icon)) return icon;
        if (PixelIcons.Create(f) is { } pixel) return cache[f] = pixel;
        string path = f switch
        {
            Feature.Pick => "M2,12a10,10 0 1 0 20,0a10,10 0 1 0 -20,0Z M22,12L18,12 M6,12L2,12 M12,6L12,2 M12,22L12,18",
            Feature.Edit => "M12 3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-7 M18.375 2.625a1 1 0 0 1 3 3l-9.013 9.014a2 2 0 0 1-.853.505l-2.873.84a.5.5 0 0 1-.62-.62l.84-2.873a2 2 0 0 1 .506-.852z",
            Feature.OpenDesk => "M5,3h14q2,0 2,2v14q0,2 -2,2h-14q-2,0 -2,-2v-14q0,-2 2,-2Z M3 9h18 M15 14l-3 3-3-3",
            Feature.Deliver => "M12 20h-1a2 2 0 0 1-2-2 2 2 0 0 1-2 2H6 M13 8h7a2 2 0 0 1 2 2v4a2 2 0 0 1-2 2h-7 M5 16H4a2 2 0 0 1-2-2v-4a2 2 0 0 1 2-2h1 M6 4h1a2 2 0 0 1 2 2 2 2 0 0 1 2-2h1 M9 6v12",
            Feature.Clear => "M21 21H8a2 2 0 0 1-1.42-.587l-3.994-3.999a2 2 0 0 1 0-2.828l10-10a2 2 0 0 1 2.829 0l5.999 6a2 2 0 0 1 0 2.828L12.834 21 M5.082 11.09l 8.828 8.828",
            Feature.Window => "M4,4h16q2,0 2,2v12q0,2 -2,2h-16q-2,0 -2,-2v-12q0,-2 2,-2Z M14 4v4 M18 4v4 M2 8h20",
            Feature.Monitor => "M4,3h16q2,0 2,2v10q0,2 -2,2h-16q-2,0 -2,-2v-10q0,-2 2,-2Z M8,21L16,21 M12,17L12,21",
            Feature.Delay => "M10,2L14,2 M12,14L15,11 M4,14a8,8 0 1 0 16,0a8,8 0 1 0 -16,0Z",
            Feature.Board => "M2 3h20 M21 3v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V3 M7 21l 5-5 5 5",
            Feature.OpenImage => "M16 5h6 M19 2v6 M21 11.5V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h7.5 M21 15l-3.086-3.086a2 2 0 0 0-2.828 0L6 21 M7,9a2,2 0 1 0 4,0a2,2 0 1 0 -4,0Z",
            Feature.ClipboardImage => "M16 4h2a2 2 0 0 1 2 2v2 M21.34 15.664a1 1 0 1 0-3.004-3.004l-5.01 5.012a2 2 0 0 0-.506.854l-.837 2.87a.5.5 0 0 0 .62.62l2.87-.837a2 2 0 0 0 .854-.506z M8 22H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2 M9,2h6q1,0 1,1v2q0,1 -1,1h-6q-1,0 -1,-1v-2q0,-1 1,-1Z",
            Feature.PinImage => "M5,3h14q2,0 2,2v14q0,2 -2,2h-14q-2,0 -2,-2v-14q0,-2 2,-2Z M7,9a2,2 0 1 0 4,0a2,2 0 1 0 -4,0Z M21 15l-3.086-3.086a2 2 0 0 0-2.828 0L6 21",
            Feature.PinText => "M21 9a2.4 2.4 0 0 0-.706-1.706l-3.588-3.588A2.4 2.4 0 0 0 15 3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2z M15 3v5a1 1 0 0 0 1 1h5",
            Feature.ClosePins => "M2,12a10,10 0 1 0 20,0a10,10 0 1 0 -20,0Z M15 9l-6 6 M9 9l 6 6",
            Feature.Markup => "M11 10l 3 3 M6.5 21A3.5 3.5 0 1 0 3 17.5a2.62 2.62 0 0 1-.708 1.792A1 1 0 0 0 3 21z M9.969 17.031 21.378 5.624a1 1 0 0 0-3.002-3.002L6.967 14.031",
            Feature.Qr => "M4,3h3q1,0 1,1v3q0,1 -1,1h-3q-1,0 -1,-1v-3q0,-1 1,-1Z M17,3h3q1,0 1,1v3q0,1 -1,1h-3q-1,0 -1,-1v-3q0,-1 1,-1Z M4,16h3q1,0 1,1v3q0,1 -1,1h-3q-1,0 -1,-1v-3q0,-1 1,-1Z M21 16h-3a2 2 0 0 0-2 2v3 M21 21v.01 M12 7v3a2 2 0 0 1-2 2H7 M3 12h.01 M12 3h.01 M12 16v.01 M16 12h1 M21 12v.01 M12 21v-1",
            Feature.Table => "M3 9h18 M9 3v18 M5,3h14q2,0 2,2v14q0,2 -2,2h-14q-2,0 -2,-2v-14q0,-2 2,-2Z",
            Feature.Paddle => "M3 7V5a2 2 0 0 1 2-2h2 M17 3h2a2 2 0 0 1 2 2v2 M21 17v2a2 2 0 0 1-2 2h-2 M7 21H5a2 2 0 0 1-2-2v-2 M11,12a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M18.944 12.33a1 1 0 0 0 0-.66 7.5 7.5 0 0 0-13.888 0 1 1 0 0 0 0 .66 7.5 7.5 0 0 0 13.888 0",
            Feature.Ocr => "M21 5H3 M10 12H3 M10 19H3 M14,15a3,3 0 1 0 6,0a3,3 0 1 0 -6,0Z M21 19l-1.9-1.9",
            Feature.Comma => "M16 5H3 M11 12H3 M16 19H3 M18 9v6 M21 12h-6",
            Feature.Wrap => "M8 21s-4-3-4-9 4-9 4-9 M16 3s4 3 4 9-4 9-4 9",
            Feature.Detach => "M11 6l 1.5-1.5a5 5 0 0 1 8.415 3.51A5 5 0 0 1 19.5 11.5L18 13 M13 18l-1.5 1.5a5 5 0 0 1-8.415-3.51A5 5 0 0 1 4.5 12.5L6 11 M17 20v2 M2 7h2 M20 17h2 M7 2v2",
            Feature.Help => "M2,12a10,10 0 1 0 20,0a10,10 0 1 0 -20,0Z M9 9.5a3 2.5 0 0 1 6 0c0 2-2 2-3 3.5 M12 17h.01",
            Feature.Mold => "M8,9a7,7 0 1 0 14,0a7,7 0 1 0 -14,0Z M2,15a7,7 0 1 0 14,0a7,7 0 1 0 -14,0Z",
            Feature.MinerU => "M14 2H6Q4 2 4 4V20Q4 22 6 22H18Q20 22 20 20V8L14 2V8H20 M8 8H10 M8 17V12L12 16L16 12V17",
            _ => throw new ArgumentOutOfRangeException(nameof(f))
        };
        icon = Geometry.Parse(path);
        icon.Freeze();
        cache[f] = icon;
        return icon;
    }

    internal static readonly object ShortcutVisibility = new();

    internal static void Apply(Button button, Feature feature, string name, string hint, string shortcut)
    {
        var path = new FrameworkElementFactory(typeof(Path));
        path.SetValue(FrameworkElement.StyleProperty, null);
        path.SetValue(Path.DataProperty, For(feature));
        path.SetValue(FrameworkElement.WidthProperty, 24d);
        path.SetValue(FrameworkElement.HeightProperty, 24d);
        path.SetValue(Shape.StrokeThicknessProperty, 1.8d);
        path.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        path.SetValue(RenderOptions.EdgeModeProperty, EdgeMode.Aliased);
        path.SetBinding(Shape.StrokeProperty, new Binding("Foreground")
            { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) });
        path.SetValue(FrameworkElement.LayoutTransformProperty, new ScaleTransform(.82, .82));
        var content = path;
        if (shortcut.Length > 0)
        {
            button.Resources[ShortcutVisibility] = Visibility.Visible;
            var label = new FrameworkElementFactory(typeof(TextBlock));
            label.SetValue(TextBlock.TextProperty, shortcut);
            label.SetValue(TextBlock.FontSizeProperty, 11d);
            label.SetValue(TextBlock.FontWeightProperty, FontWeights.Medium);
            label.SetValue(UIElement.OpacityProperty, .8);
            label.SetValue(FrameworkElement.MarginProperty, new Thickness(5, 0, 0, 0));
            label.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            label.SetResourceReference(UIElement.VisibilityProperty, ShortcutVisibility);
            content = new FrameworkElementFactory(typeof(StackPanel));
            content.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            content.AppendChild(path);
            content.AppendChild(label);
        }
        else button.Resources.Remove(ShortcutVisibility);
        button.ContentTemplate = new DataTemplate { VisualTree = content };
        button.Padding = new Thickness(7, 6, 7, 6);
        button.ToolTip = shortcut.Length == 0 ? name : name + "  " + shortcut;
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetHelpText(button, hint);
        ToolTipService.SetShowOnDisabled(button, true);
        ToolTipService.SetShowsToolTipOnKeyboardFocus(button, true);
        ToolTipService.SetInitialShowDelay(button, 260);
    }
}
