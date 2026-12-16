using System.Windows;

namespace Luobi;

public partial class Desk
{
    private void TranslateClick(object sender, RoutedEventArgs e) => ToggleTranslation();
    private void ToggleTranslation()
    {
        if (!Shortcuts.Enabled(Feature.Translate)) return;
        CommandRequested?.Invoke(Feature.Translate);
        Editor.Focus();
    }

    internal void ConfigureTranslation(bool enabled, bool english)
    {
#if !LEFTY_LITE
        Translation.Configure(enabled, english);
        string title = Features.Name(Feature.Translate, english);
        TranslateButton.Content = title;
        SetToggleIcon(TranslateButton, Feature.Translate, enabled, english);
        FitEditor();
#endif
    }
}
