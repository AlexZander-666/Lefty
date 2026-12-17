using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

internal static class Confirmation
{
    internal static void Notify(Window owner, Appearance appearance, string message)
    {
        var dialog = new Dialog(owner, appearance, message, null);
        dialog.ShowDialog();
    }

    internal static bool Ask(Window? owner, Appearance appearance, string message, string accept)
    {
        var dialog = new Dialog(owner, appearance, message, accept);
        dialog.ShowDialog();
        return dialog.Accepted;
    }

    internal sealed class Dialog : Window
    {
        internal bool Accepted { get; private set; }
        internal Border Surface { get; }
        internal TextBlock Message { get; }
        internal Button CancelAction { get; }
        internal Button AcceptAction { get; }

        internal Dialog(Window? owner, Appearance appearance, string message, string? accept)
        {
            Palette.Apply(this, appearance);
            Title = (string)Resources["Text.App"];
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            Width = 426;
            SizeToContent = SizeToContent.Height;
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            FontSize = 14;
            Foreground = Tone("Ink");
            UseLayoutRounding = true;
            if (owner is { IsVisible: true, WindowState: not WindowState.Minimized })
            {
                Owner = owner;
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var header = new TextBlock
            {
                Text = Title, FontWeight = FontWeights.SemiBold, FontSize = 18,
                Background = Brushes.Transparent
            };
            header.MouseLeftButtonDown += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); };
            Message = new TextBlock
            {
                Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 22),
                LineHeight = 22
            };
            AutomationProperties.SetHelpText(this, message);
            CancelAction = accept == null
                ? Choice(appearance.English ? "OK" : "知道了", "Accent", "OnAccent")
                : Choice((string)Resources["Text.Cancel"], "Layer", "Ink");
            SymbolButtons.Set(CancelAction, accept == null ? "✓" : "×",
                AutomationProperties.GetName(CancelAction));
            CancelAction.IsCancel = true;
            CancelAction.IsDefault = true;
            CancelAction.Click += (_, _) => Close();
            AcceptAction = Choice(accept ?? "", "Accent", "OnAccent");
            if (accept == null) AcceptAction.Visibility = Visibility.Collapsed;
            AcceptAction.Margin = new Thickness(10, 0, 0, 0);
            AcceptAction.Click += (_, _) => { Accepted = true; Close(); };

            var actions = new WrapPanel
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                Children = { CancelAction, AcceptAction }
            };
            var content = new StackPanel { Children = { header, Message, actions } };
            Content = Surface = new Border
            {
                Margin = new Thickness(12), Padding = new Thickness(22, 20, 22, 20),
                Background = Tone("Paper"), BorderBrush = Tone("Edge"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(18),
                Child = content
            };
            FocusManager.SetFocusedElement(this, CancelAction);
            Loaded += (_, _) => CancelAction.Focus();
        }

        private Brush Tone(string key) => (Brush)Resources[key];

        private Button Choice(string text, string background, string foreground)
        {
            // Use WPF's button semantics but keep the system's default blue
            // chrome and locale-specific labels out of this themed dialog.
            var face = new FrameworkElementFactory(typeof(Border), "Face");
            face.SetValue(Border.BackgroundProperty, Tone(background));
            face.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            face.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            face.SetValue(FrameworkElement.MinWidthProperty, 88d);
            face.SetValue(Border.PaddingProperty, new Thickness(16,8,16,8));
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ContentControl.ContentProperty));
            presenter.SetValue(ContentPresenter.ContentTemplateProperty, new TemplateBindingExtension(ContentControl.ContentTemplateProperty));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            face.AppendChild(presenter);
            var template = new ControlTemplate(typeof(Button)) { VisualTree = face };
            foreach (var property in new[] { IsKeyboardFocusedProperty, IsMouseOverProperty })
            {
                var highlight = new Trigger { Property = property, Value = true };
                highlight.Setters.Add(new Setter(Border.BorderBrushProperty, Tone("Secondary"), "Face"));
                template.Triggers.Add(highlight);
            }
            var button = new Button
            {
                // Destructive actions keep a visible description of their consequence.
                Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center },
                Foreground = Tone(foreground), Cursor = Cursors.Hand, ToolTip = text, Template = template
            };
            AutomationProperties.SetName(button, text);
            return button;
        }
    }
}
