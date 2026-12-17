using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Luobi;

// Commands use Lucide 1.92.0, 24 × 24 viewboxes. See docs/licenses/Lucide.txt.
internal static class FeatureIcons
{
    private static readonly Dictionary<Feature, Geometry> cache = new();
    internal static Geometry For(Feature f)
    {
#if LEFTY_LITE
        if (f == Feature.Translate) return Geometry.Empty;
#endif
        if (cache.TryGetValue(f, out var icon)) return icon;
        if (PixelIcons.Create(f) is { } pixel) return cache[f] = pixel;
        string path = f switch
        {
            Feature.Trick => "M3 6h3c5 0 7 12 12 12h3m-3-3 3 3-3 3M3 18h3c2 0 3-2 4-3m4-6c1-1 2-3 4-3h3m-3-3 3 3-3 3",
            Feature.Entry => "M13 21h8 M15 5l 4 4 M21.174 6.812a1 1 0 0 0-3.986-3.987L3.842 16.174a2 2 0 0 0-.5.83l-1.321 4.352a.5.5 0 0 0 .623.622l4.353-1.32a2 2 0 0 0 .83-.497z",
            Feature.Recent => "M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8 M3 3v5h5 M12 7v5l4 2",
            Feature.Desk => "M5,3h14q2,0 2,2v14q0,2 -2,2h-14q-2,0 -2,-2v-14q0,-2 2,-2Z M3 9h18 M9 21V9",
            Feature.Scan => "M3 7V5a2 2 0 0 1 2-2h2 M17 3h2a2 2 0 0 1 2 2v2 M21 17v2a2 2 0 0 1-2 2h-2 M7 21H5a2 2 0 0 1-2-2v-2 M7 8h8 M7 12h10 M7 16h6",
            Feature.Pick => "M2,12a10,10 0 1 0 20,0a10,10 0 1 0 -20,0Z M22,12L18,12 M6,12L2,12 M12,6L12,2 M12,22L12,18",
            Feature.Simulate => "M4,4h16q2,0 2,2v12q0,2 -2,2h-16q-2,0 -2,-2v-12q0,-2 2,-2Z M6 8h4 M14 8h.01 M18 8h.01 M2 12h20 M6 12v4 M10 12v4 M14 12v4 M18 12v4",
            Feature.Save => "M15.2 3a2 2 0 0 1 1.4.6l3.8 3.8a2 2 0 0 1 .6 1.4V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M17 21v-7a1 1 0 0 0-1-1H8a1 1 0 0 0-1 1v7 M7 3v4a1 1 0 0 0 1 1h7",
            Feature.Voice => "M12 19v3 M19 10v2a7 7 0 0 1-14 0v-2 M12,2h0q3,0 3,3v7q0,3 -3,3h0q-3,0 -3,-3v-7q0,-3 3,-3Z",
            Feature.Edit => "M12 3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2v-7 M18.375 2.625a1 1 0 0 1 3 3l-9.013 9.014a2 2 0 0 1-.853.505l-2.873.84a.5.5 0 0 1-.62-.62l.84-2.873a2 2 0 0 1 .506-.852z",
            Feature.OpenDesk => "M5,3h14q2,0 2,2v14q0,2 -2,2h-14q-2,0 -2,-2v-14q0,-2 2,-2Z M3 9h18 M15 14l-3 3-3-3",
            Feature.Appearance => "M12 22a1 1 0 0 1 0-20 10 9 0 0 1 10 9 5 5 0 0 1-5 5h-2.25a1.75 1.75 0 0 0-1.4 2.8l.3.4a1.75 1.75 0 0 1-1.4 2.8z M13,6.5a0.5,0.5 0 1 0 1,0a0.5,0.5 0 1 0 -1,0Z M17,10.5a0.5,0.5 0 1 0 1,0a0.5,0.5 0 1 0 -1,0Z M6,12.5a0.5,0.5 0 1 0 1,0a0.5,0.5 0 1 0 -1,0Z M8,7.5a0.5,0.5 0 1 0 1,0a0.5,0.5 0 1 0 -1,0Z",
            Feature.Deliver => "M12 20h-1a2 2 0 0 1-2-2 2 2 0 0 1-2 2H6 M13 8h7a2 2 0 0 1 2 2v4a2 2 0 0 1-2 2h-7 M5 16H4a2 2 0 0 1-2-2v-4a2 2 0 0 1 2-2h1 M6 4h1a2 2 0 0 1 2 2 2 2 0 0 1 2-2h1 M9 6v12",
            Feature.Copy => "M10,8h10q2,0 2,2v10q0,2 -2,2h-10q-2,0 -2,-2v-10q0,-2 2,-2Z M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2",
            Feature.Pin => "M12 17v5 M9 10.76a2 2 0 0 1-1.11 1.79l-1.78.9A2 2 0 0 0 5 15.24V16a1 1 0 0 0 1 1h12a1 1 0 0 0 1-1v-.76a2 2 0 0 0-1.11-1.79l-1.78-.9A2 2 0 0 1 15 10.76V7a1 1 0 0 1 1-1 2 2 0 0 0 0-4H8a2 2 0 0 0 0 4 1 1 0 0 1 1 1z",
            Feature.Follow => "M13.97 15.76a3 3 0 0 1 1.8-1.8l5.71-2.08a1 1 0 0 0-.1-1.8l-17-7a1 1 0 0 0-1.3 1.3l7 17a1 1 0 0 0 1.86-.04z",
            Feature.Drag => "M11,5a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M18,5a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M4,5a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M11,12a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M18,12a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M4,12a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M11,19a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M18,19a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M4,19a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z",
            Feature.Search => "M21 21l-4.34-4.34 M3,11a8,8 0 1 0 16,0a8,8 0 1 0 -16,0Z",
            Feature.Undo => "M9 14 4 9l5-5 M4 9h10.5a5.5 5.5 0 0 1 5.5 5.5 5.5 5.5 0 0 1-5.5 5.5H11",
            Feature.Clear => "M21 21H8a2 2 0 0 1-1.42-.587l-3.994-3.999a2 2 0 0 1 0-2.828l10-10a2 2 0 0 1 2.829 0l5.999 6a2 2 0 0 1 0 2.828L12.834 21 M5.082 11.09l 8.828 8.828",
            Feature.StartTyping => "M10 8h.01 M12 12h.01 M14 8h.01 M16 12h.01 M18 8h.01 M6 8h.01 M7 16h10 M8 12h.01 M4,4h16q2,0 2,2v12q0,2 -2,2h-16q-2,0 -2,-2v-12q0,-2 2,-2Z",
            Feature.VoiceSettings => "M2 10v3 M6 6v11 M10 3v18 M14 8v7 M18 5v13 M22 10v3",
            Feature.ImageTools => "M22 11l-1.296-1.296a2.4 2.4 0 0 0-3.408 0L11 16 M4 8a2 2 0 0 0-2 2v10a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2 M12,7a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M10,2h10q2,0 2,2v10q0,2 -2,2h-10q-2,0 -2,-2v-10q0,-2 2,-2Z",
            Feature.Window => "M4,4h16q2,0 2,2v12q0,2 -2,2h-16q-2,0 -2,-2v-12q0,-2 2,-2Z M14 4v4 M18 4v4 M2 8h20",
            Feature.Monitor => "M4,3h16q2,0 2,2v10q0,2 -2,2h-16q-2,0 -2,-2v-10q0,-2 2,-2Z M8,21L16,21 M12,17L12,21",
            Feature.Delay => "M10,2L14,2 M12,14L15,11 M4,14a8,8 0 1 0 16,0a8,8 0 1 0 -16,0Z",
            Feature.Scroll => "M15 12h-5 M15 8h-5 M19 17V5a2 2 0 0 0-2-2H4 M8 21h12a2 2 0 0 0 2-2v-1a1 1 0 0 0-1-1H11a1 1 0 0 0-1 1v1a2 2 0 1 1-4 0V5a2 2 0 1 0-4 0v2a1 1 0 0 0 1 1h3",
            Feature.Record => "M16 13l 5.223 3.482a.5.5 0 0 0 .777-.416V7.87a.5.5 0 0 0-.752-.432L16 10.5 M4,6h10q2,0 2,2v8q0,2 -2,2h-10q-2,0 -2,-2v-8q0,-2 2,-2Z",
            Feature.Board => "M2 3h20 M21 3v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V3 M7 21l 5-5 5 5",
            Feature.OpenImage => "M16 5h6 M19 2v6 M21 11.5V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h7.5 M21 15l-3.086-3.086a2 2 0 0 0-2.828 0L6 21 M7,9a2,2 0 1 0 4,0a2,2 0 1 0 -4,0Z",
            Feature.ClipboardImage => "M16 4h2a2 2 0 0 1 2 2v2 M21.34 15.664a1 1 0 1 0-3.004-3.004l-5.01 5.012a2 2 0 0 0-.506.854l-.837 2.87a.5.5 0 0 0 .62.62l2.87-.837a2 2 0 0 0 .854-.506z M8 22H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2 M9,2h6q1,0 1,1v2q0,1 -1,1h-6q-1,0 -1,-1v-2q0,-1 1,-1Z",
            Feature.PinImage => "M5,3h14q2,0 2,2v14q0,2 -2,2h-14q-2,0 -2,-2v-14q0,-2 2,-2Z M7,9a2,2 0 1 0 4,0a2,2 0 1 0 -4,0Z M21 15l-3.086-3.086a2 2 0 0 0-2.828 0L6 21",
            Feature.PinText => "M21 9a2.4 2.4 0 0 0-.706-1.706l-3.588-3.588A2.4 2.4 0 0 0 15 3H5a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2z M15 3v5a1 1 0 0 0 1 1h5",
            Feature.HidePins => "M10.733 5.076a10.744 10.744 0 0 1 11.205 6.575 1 1 0 0 1 0 .696 10.8 10.8 0 0 1-1.444 2.49 M14.084 14.158a3 3 0 0 1-4.242-4.242 M17.479 17.499a10.75 10.75 0 0 1-15.417-5.151 1 1 0 0 1 0-.696 10.75 10.75 0 0 1 4.446-5.143 M2 2l 20 20",
            Feature.ShowPins => "M2.062 12.348a1 1 0 0 1 0-.696 10.75 10.75 0 0 1 19.876 0 1 1 0 0 1 0 .696 10.75 10.75 0 0 1-19.876 0 M9,12a3,3 0 1 0 6,0a3,3 0 1 0 -6,0Z",
            Feature.ClosePins => "M2,12a10,10 0 1 0 20,0a10,10 0 1 0 -20,0Z M15 9l-6 6 M9 9l 6 6",
            Feature.PinCapture => "M20 10c0 4.993-5.539 10.193-7.399 11.799a1 1 0 0 1-1.202 0C9.539 20.193 4 14.993 4 10a8 8 0 0 1 16 0 M9,10a3,3 0 1 0 6,0a3,3 0 1 0 -6,0Z",
            Feature.CopyCapture => "M15,12L15,18 M12,15L18,15 M10,8h10q2,0 2,2v10q0,2 -2,2h-10q-2,0 -2,-2v-10q0,-2 2,-2Z M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2",
            Feature.CopyFull => "M12 15l 2 2 4-4 M10,8h10q2,0 2,2v10q0,2 -2,2h-10q-2,0 -2,-2v-10q0,-2 2,-2Z M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2",
            Feature.Markup => "M11 10l 3 3 M6.5 21A3.5 3.5 0 1 0 3 17.5a2.62 2.62 0 0 1-.708 1.792A1 1 0 0 0 3 21z M9.969 17.031 21.378 5.624a1 1 0 0 0-3.002-3.002L6.967 14.031",
            Feature.Qr => "M4,3h3q1,0 1,1v3q0,1 -1,1h-3q-1,0 -1,-1v-3q0,-1 1,-1Z M17,3h3q1,0 1,1v3q0,1 -1,1h-3q-1,0 -1,-1v-3q0,-1 1,-1Z M4,16h3q1,0 1,1v3q0,1 -1,1h-3q-1,0 -1,-1v-3q0,-1 1,-1Z M21 16h-3a2 2 0 0 0-2 2v3 M21 21v.01 M12 7v3a2 2 0 0 1-2 2H7 M3 12h.01 M12 3h.01 M12 16v.01 M16 12h1 M21 12v.01 M12 21v-1",
            Feature.Table => "M3 9h18 M9 3v18 M5,3h14q2,0 2,2v14q0,2 -2,2h-14q-2,0 -2,-2v-14q0,-2 2,-2Z",
            Feature.Paddle => "M3 7V5a2 2 0 0 1 2-2h2 M17 3h2a2 2 0 0 1 2 2v2 M21 17v2a2 2 0 0 1-2 2h-2 M7 21H5a2 2 0 0 1-2-2v-2 M11,12a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M18.944 12.33a1 1 0 0 0 0-.66 7.5 7.5 0 0 0-13.888 0 1 1 0 0 0 0 .66 7.5 7.5 0 0 0 13.888 0",
            Feature.Ocr => "M21 5H3 M10 12H3 M10 19H3 M14,15a3,3 0 1 0 6,0a3,3 0 1 0 -6,0Z M21 19l-1.9-1.9",
            Feature.SaveImage or Feature.LinkDownload => "M12 15V3 M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M7 10l 5 5 5-5",
            Feature.Comma => "M16 5H3 M11 12H3 M16 19H3 M18 9v6 M21 12h-6",
            Feature.Wrap => "M8 21s-4-3-4-9 4-9 4-9 M16 3s4 3 4 9-4 9-4 9",
            Feature.Trim => "M3,6a3,3 0 1 0 6,0a3,3 0 1 0 -6,0Z M8.12 8.12 12 12 M20 4 8.12 15.88 M3,18a3,3 0 1 0 6,0a3,3 0 1 0 -6,0Z M14.8 14.8 20 20",
            Feature.Detach => "M11 6l 1.5-1.5a5 5 0 0 1 8.415 3.51A5 5 0 0 1 19.5 11.5L18 13 M13 18l-1.5 1.5a5 5 0 0 1-8.415-3.51A5 5 0 0 1 4.5 12.5L6 11 M17 20v2 M2 7h2 M20 17h2 M7 2v2",
            Feature.More => "M11,12a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M18,12a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z M4,12a1,1 0 1 0 2,0a1,1 0 1 0 -2,0Z",
            Feature.Tutorial => "M21.42 10.922a1 1 0 0 0-.019-1.838L12.83 5.18a2 2 0 0 0-1.66 0L2.6 9.08a1 1 0 0 0 0 1.832l8.57 3.908a2 2 0 0 0 1.66 0z M22 10v6 M6 12.5V16a6 3 0 0 0 12 0v-3.5",
            Feature.Help => "M2,12a10,10 0 1 0 20,0a10,10 0 1 0 -20,0Z M9 9.5a3 2.5 0 0 1 6 0c0 2-2 2-3 3.5 M12 17h.01",
            Feature.Updates => "M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8 M21 3v5h-5 M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16 M8 16H3v5",
            Feature.ResetAppearance => "M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8 M3 3v5h5",
            Feature.CopyNote => "M15 11l-3 3 3 3 M16 4h2a2 2 0 0 1 2 2v4 M20 14h-8 M8 4H6a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2v-2 M9,2h6q1,0 1,1v2q0,1 -1,1h-6q-1,0 -1,-1v-2q0,-1 1,-1Z",
            Feature.ClearRecent => "M10 11v6 M14 11v6 M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6 M3 6h18 M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2",
            Feature.Favorites => "M11.525 2.295a.53.53 0 0 1 .95 0l2.31 4.679a2.12 2.12 0 0 0 1.595 1.16l5.166.756a.53.53 0 0 1 .294.904l-3.736 3.638a2.12 2.12 0 0 0-.611 1.878l.882 5.14a.53.53 0 0 1-.771.56l-4.618-2.428a2.12 2.12 0 0 0-1.973 0L6.396 21.01a.53.53 0 0 1-.77-.56l.881-5.139a2.12 2.12 0 0 0-.611-1.879L2.16 9.795a.53.53 0 0 1 .294-.906l5.165-.755a2.12 2.12 0 0 0 1.597-1.16z",
            Feature.Shortcuts => "M15 6v12a3 3 0 1 0 3-3H6a3 3 0 1 0 3 3V6a3 3 0 1 0-3 3h12a3 3 0 1 0-3-3",
            Feature.Mold => "M8,9a7,7 0 1 0 14,0a7,7 0 1 0 -14,0Z M2,15a7,7 0 1 0 14,0a7,7 0 1 0 -14,0Z",
#if !LEFTY_LITE
            Feature.Translate => "M5 8L11 14 M4 14L10 8L12 5 M2 5h12 M7 2h1 M22 22L17 12L12 22 M14 18h6",
#endif
            Feature.FileSearch => "M11 22H5Q3 22 3 20V4Q3 2 5 2H14L20 8V11 M14 2V8H20 M20 16A4 4 0 1 1 12 16A4 4 0 1 1 20 16 M19 19L22 22",
            Feature.MinerU => "M14 2H6Q4 2 4 4V20Q4 22 6 22H18Q20 22 20 20V8L14 2V8H20 M8 8H10 M8 17V12L12 16L16 12V17",
            _ => throw new ArgumentOutOfRangeException(nameof(f))
        };
        icon = Geometry.Parse(path);
        icon.Freeze();
        cache[f] = icon;
        return icon;
    }

    internal static readonly object ShortcutVisibility = new();

    internal static TextBlock Heading(Feature feature, string label)
    {
        var block = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        SetHeading(block, feature, label);
        return block;
    }

    internal static void SetHeading(TextBlock element, Feature feature, string label)
    {
        var icon = new Path
        {
            Style = null, Data = For(feature), Width = 24, Height = 24, StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false
        };
        icon.SetResourceReference(Shape.StrokeProperty, "Ink");
        // Preserve the header's original layout and drag target through language changes.
        element.Inlines.Clear();
        element.Inlines.Add(new InlineUIContainer(icon) { BaselineAlignment = BaselineAlignment.Center });
        element.Background ??= Brushes.Transparent;
        element.ToolTip = label;
        AutomationProperties.SetName(element, label);
        ToolTipService.SetInitialShowDelay(element, 200);
    }

    internal static void Apply(Button button, Feature feature, string name, string hint, string shortcut)
    {
        var path = new FrameworkElementFactory(typeof(Path));
        path.SetValue(FrameworkElement.StyleProperty, null);
        path.SetValue(Path.DataProperty, For(feature));
        path.SetValue(FrameworkElement.WidthProperty, 24d);
        path.SetValue(FrameworkElement.HeightProperty, 24d);
        path.SetValue(Shape.StrokeThicknessProperty, 1.8d);
        if (feature is Feature.Avatar or Feature.Logo)
        {
            path.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            path.SetValue(RenderOptions.EdgeModeProperty, EdgeMode.Aliased);
        }
        else
        {
            path.SetValue(Shape.StrokeStartLineCapProperty, PenLineCap.Round);
            path.SetValue(Shape.StrokeEndLineCapProperty, PenLineCap.Round);
            path.SetValue(Shape.StrokeLineJoinProperty, PenLineJoin.Round);
        }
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
