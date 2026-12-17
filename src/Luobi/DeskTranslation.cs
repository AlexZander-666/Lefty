using System.Windows;
using System.Windows.Controls;

namespace Luobi;

// Only the Full build compiles this file. The shared XAML has no placeholder
// controls, resources or input listeners for translation.
internal partial class Quick
{
    internal TranslationPreview Translation { get; } = new() { Margin = new Thickness(21,0,21,12) };

    partial void AddTranslation()
    {
        var items = ((Panel)Voice.Parent).Children;
        items.Insert(items.IndexOf(Voice), Translation);
        RegisterName(nameof(Translation), Translation);
    }
}

public partial class Desk
{
    internal Button TranslateButton { get; } = new();
    internal TranslationPreview Translation { get; } = new() { Margin = new Thickness(3,0,3,12) };

    partial void AddTranslation()
    {
        RegisterName(nameof(TranslateButton), TranslateButton);
        RegisterName(nameof(Translation), Translation);
        TranslateButton.Click += (_,_) => ToggleTranslation();
        Body.Children.Insert(Body.Children.IndexOf(Voice), Translation);
        Translation.IsVisibleChanged += (_, _) => FitEditor();
        Translation.SizeChanged += (_, _) => FitEditor();
    }

    private void ToggleTranslation()
    {
        if (!Shortcuts.Enabled(Feature.Translate)) return;
        CommandRequested?.Invoke(Feature.Translate);
        Editor.Focus();
    }

    internal void ConfigureTranslation(bool enabled, bool english)
    {
        Translation.Configure(enabled, english);
        string title = Shortcuts.Label(Feature.Translate, english);
        TranslateButton.Content = title;
        SetToggleIcon(TranslateButton, Feature.Translate, enabled, english);
        FitEditor();
    }
}
