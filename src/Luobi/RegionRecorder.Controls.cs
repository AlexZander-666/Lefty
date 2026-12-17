using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

internal sealed partial class RegionRecorder
{
    private Border RecorderHeader()
    {
        var title = FeatureIcons.Heading(Feature.Record, Title);
        title.Margin = new Thickness(0, 0, 10, 0);
        var close = new Button
        {
            Template = Snip.CaptureButtonTemplate, Background = Brushes.Transparent,
            Foreground = Foreground, Cursor = Cursors.Hand, Padding = new Thickness(6)
        };
        SymbolButtons.Set(close, "×", T("关闭录屏，录制中将停止并保存", "Close recorder and save an active recording"));
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        var dimensions = new TextBlock
        {
            Text = $"{area.Width} × {area.Height} px   ·   X {area.X}   Y {area.Y}",
            VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap
        };
        var header = new Border
        {
            Background = Brushes.Transparent, Margin = new Thickness(0,0,0,8),
            Child = new DockPanel { Children = { close, title, dimensions } }
        };
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || close.IsMouseOver) return;
            e.Handled = true;
            if (!IsActive) Activate();
            DragMove();
        };
        return header;
    }

    private static void ActionIcon(Button button, string glyph, string label, string key = "")
    {
        SymbolButtons.Set(button, glyph, label);
        button.Template = Snip.CaptureButtonTemplate;
        button.Background = Brushes.DimGray;
        button.Foreground = Brushes.White;
        button.Cursor = Cursors.Hand;
        button.FontSize = 18;
        button.MinHeight = 38;
        button.MinWidth = 44;
        button.ToolTip = key.Length == 0 ? label : $"{label}   {key}";
        AutomationProperties.SetAcceleratorKey(button, key);
    }

    private void AddFormatOptions()
    {
        var choices = new UniformGrid { Rows = 1 };
        foreach (string name in new[] { "MP4", "GIF", "APNG", "WebP" })
        {
            var choice = new RadioButton { Content = name, IsChecked = name == format };
            StyleOption(choice);
            choice.Checked += (_, _) => { format = name; UpdateOptions(); };
            choices.Children.Add(choice);
        }
        options.Children.Add(choices);
    }

    // Keep native toggle semantics and keyboard navigation without the system accent.
    private void StyleOption(ToggleButton button)
    {
        bool radio = button is RadioButton;
        button.Margin = radio ? new Thickness(2,0,2,0) : new Thickness(2,8,2,0);
        button.Cursor = Cursors.Hand;
        button.Foreground = Foreground;
        button.ToolTip = button.Content;
        AutomationProperties.SetName(button, (string)button.Content);
        var edge = new FrameworkElementFactory(typeof(Border), "OptionEdge");
        edge.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        edge.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        edge.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
        edge.SetValue(Border.BackgroundProperty, (Brush)Resources["Layer"]);
        edge.SetValue(Border.PaddingProperty, new Thickness(6,5,6,5));
        var row = new FrameworkElementFactory(typeof(StackPanel));
        row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        row.SetValue(HorizontalAlignmentProperty, radio ? HorizontalAlignment.Center : HorizontalAlignment.Left);
        if (!radio)
        {
            var mark = new FrameworkElementFactory(typeof(TextBlock), "Mark");
            mark.SetValue(TextBlock.TextProperty, "□");
            mark.SetValue(WidthProperty, 22d);
            row.AppendChild(mark);
        }
        row.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        edge.AppendChild(row);
        var template = new ControlTemplate(typeof(ToggleButton)) { VisualTree = edge };
        var selected = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        selected.Setters.Add(new Setter(Border.BackgroundProperty, Foreground, "OptionEdge"));
        selected.Setters.Add(new Setter(TextBlock.ForegroundProperty, Background, "OptionEdge"));
        if (!radio) selected.Setters.Add(new Setter(TextBlock.TextProperty, "✓", "Mark"));
        template.Triggers.Add(selected);
        foreach (var property in new[] { IsKeyboardFocusedProperty, IsMouseOverProperty })
        {
            var focus = new Trigger { Property = property, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Brushes.Gray, "OptionEdge"));
            template.Triggers.Add(focus);
        }
        button.Template = template;
    }
}
