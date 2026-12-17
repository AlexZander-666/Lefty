using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;

namespace Luobi;

internal partial class FeatureRename : Window
{
    private readonly Feature feature;
    private readonly string original;
    private readonly Action<string?> apply;

    internal static void Open(Window owner, Appearance style, Feature feature, KeyMap current, Action<string?> apply)
    {
        var existing = Application.Current.Windows.OfType<FeatureRename>()
            .FirstOrDefault(w => w.Owner == owner && w.feature == feature);
        if (existing != null)
        {
            existing.Activate();
            existing.Field.Focus();
            return;
        }
        var window = new FeatureRename(style, feature, current, apply) { Topmost = owner.Topmost };
        if (owner.IsVisible) window.Owner = owner;
        else window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.ShowBeside(owner);
    }

    internal FeatureRename(Appearance style, Feature feature, KeyMap current, Action<string?> apply)
    {
        this.feature = feature;
        this.apply = apply;
        original = Features.DefaultName(feature, style.English);
        InitializeComponent();
        Palette.Apply(this, style);
        Title = style.English ? "Rename" : "重命名";
        FeatureIcons.SetHeading(Heading, feature, original);
        SymbolButtons.Set(Reset, "↺", style.English ? "Restore original name" : "恢复原名");
        SymbolButtons.Set(Cancel, "×", style.English ? "Cancel" : "取消");
        SymbolButtons.Set(Accept, "✓", style.English ? "Save name" : "保存名称");
        AutomationProperties.SetName(Field, Title);
        Field.MaxLength = KeyMap.LabelLimit;
        Field.TextChanged += (_, _) => Accept.IsEnabled = KeyMap.ValidLabel(Field.Text);
        Field.Text = current.Label(feature, style.English);
        Loaded += (_, _) => { Field.Focus(); Field.SelectAll(); };
    }

    private void ApplyClick(object sender, RoutedEventArgs e)
    {
        string label = Field.Text.Trim();
        if (!KeyMap.ValidLabel(label)) return;
        Close();
        apply(label == original ? null : label);
    }

    private void ResetClick(object sender, RoutedEventArgs e)
    {
        Field.Text = original;
        Field.Focus();
        Field.SelectAll();
    }

    private void CancelClick(object sender, RoutedEventArgs e) => Close();
    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }
}
