using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Luobi;

// Reuse the existing monochrome toolbar geometry. Display labels stay
// available to screen readers and keyboard users even in a compact layout.
internal static class SymbolButtons
{
    private static readonly Dictionary<string, DataTemplate> Templates = new();

    internal static void Set(Button button, string glyph, string label)
    {
        button.Content = glyph;
        Show(button, glyph, label);
    }

    internal static Geometry? GeometryFor(string glyph)
    {
        var data = glyph switch
        {
            "⛁" => FeatureIcons.For(Feature.Save),
            "⧉" => FeatureIcons.For(Feature.CopyCapture),
            "⌨" => FeatureIcons.For(Feature.StartTyping),
            "⌕" => FeatureIcons.For(Feature.FileSearch),
            "↶" => FeatureIcons.For(Feature.Undo),
            _ => null
        };
        string? figure = glyph switch
        {
            "✓" => "M4 12L9.5 17.5L20 6.5",
            "×" => "M5.5 5.5L18.5 18.5M18.5 5.5L5.5 18.5",
            "☰" => "M3 5H21M3 12H21M3 19H21",
            "↓" => "M12 2V15M7 10L12 15L17 10M3 15V20H21V15",
            "↑" => "M12 15V2M7 7L12 2L17 7M3 15V20H21V15",
            "←" => "M20 12H4L11 5M4 12L11 19",
            "→" => "M4 12H20L13 5M20 12L13 19",
            "↩" => "M9 5L3 11L9 17M3 11H16Q21 11 21 16V19",
            "↷" => "M21 4V10H15M21 10A9.5 9.5 0 0 0 3 15",
            "↻" => "M21 3V9H15M21 9A9 9 0 1 0 20 16",
            "↺" => "M3 3V9H9M3 9A9 9 0 1 1 4 16",
            "‖" or "Ⅱ" or "⏸" => "M6 4H9V20H6ZM15 4H18V20H15Z",
            "▶" => "M6 4L20 12L6 20Z",
            "■" => "M5 5H19V19H5Z",
            "▶|" => "M4 5L15 12L4 19ZM19 5V19",
            "⊕" => "M3 12A9 9 0 1 1 21 12A9 9 0 1 1 3 12M7 12H17M12 7V17",
            "🗑" => "M3 6H21M9 6V3H15V6M5 6L6 21H18L19 6M10 10V17M14 10V17",
            "⌂" => "M3 10L12 3L21 10M5 9V21H10V14H14V21H19V9",
            "▱" => "M2 20V4H9L12 7H21V11M2 20L5 11H22L19 20Z",
            "☀" => "M7 12A5 5 0 1 1 17 12A5 5 0 1 1 7 12M12 1V3M12 21V23M1 12H3M21 12H23M4 4L6 6M18 18L20 20M4 20L6 18M18 6L20 4",
            "☾" => "M20 15A9 9 0 1 1 9 3A9 9 0 0 0 20 15Z",
            "◐" => "M12 3A9 9 0 1 1 12 21A9 9 0 1 1 12 3M12 3V21M9 4V20M6 6V18",
            "!" => "M12 3V14M12 19V20",
            "…" => "M4 12H4.2M12 12H12.2M20 12H20.2",
            _ => null
        };
        if (figure != null) data = Geometry.Parse(figure);
        return data;
    }

    // Keep a localized content value when a state machine or dynamic resource
    // updates it. Only the vector is drawn by the button's ContentPresenter.
    internal static void Show(Button button, string glyph, string? label = null)
    {
        label ??= button.Content as string ?? "";
        AutomationProperties.SetName(button, label);
        button.ToolTip = label;
        ToolTipService.SetShowOnDisabled(button, true);
        ToolTipService.SetShowsToolTipOnKeyboardFocus(button, true);
        ToolTipService.SetInitialShowDelay(button, 250);
        button.HorizontalContentAlignment = HorizontalAlignment.Center;
        if (button.MinWidth > 42) button.MinWidth = 36;
        if (!Templates.TryGetValue(glyph, out var template))
        {
            var data = GeometryFor(glyph);
            FrameworkElementFactory face;
            if (data == null)
            {
                face = new FrameworkElementFactory(typeof(TextBlock));
                face.SetValue(TextBlock.TextProperty, glyph);
                face.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe UI Symbol, Segoe UI, Microsoft YaHei UI"));
                face.SetValue(TextBlock.FontSizeProperty, 15d);
            }
            else
            {
                data.Freeze();
                face = new FrameworkElementFactory(typeof(Path));
                face.SetValue(FrameworkElement.StyleProperty, null);
                face.SetValue(Path.DataProperty, data);
                face.SetValue(FrameworkElement.WidthProperty, 24d);
                face.SetValue(FrameworkElement.HeightProperty, 24d);
                face.SetValue(Shape.StrokeThicknessProperty, glyph == "…" ? 3.8d : 2d);
                face.SetValue(Shape.StrokeLineJoinProperty, PenLineJoin.Round);
                face.SetValue(Shape.StrokeStartLineCapProperty, PenLineCap.Round);
                face.SetValue(Shape.StrokeEndLineCapProperty, PenLineCap.Round);
                face.SetValue(FrameworkElement.LayoutTransformProperty, new ScaleTransform(.75,.75));
                Binding Ink() => new("Foreground")
                    { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) };
                face.SetBinding(Shape.StrokeProperty, Ink());
                if (glyph is "■" or "▶" or "‖" or "Ⅱ" or "⏸") face.SetBinding(Shape.FillProperty, Ink());
            }
            face.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            face.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            Templates.Add(glyph, template = new DataTemplate { VisualTree = face });
        }
        button.ContentTemplate = template;
    }
}
