using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Luobi;

internal partial class Studio : Window
{
    internal Appearance Result { get; private set; }
    private readonly List<Appearance> history = new();

    internal Studio(Appearance initial)
    {
        Result = initial;
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            bool compact = e.NewSize.Width < 550;
            Grid.SetRow(Actions, compact ? 1 : 0);
            Grid.SetColumn(Actions, compact ? 0 : 3);
            Grid.SetColumnSpan(Actions, compact ? 4 : 1);
            Actions.Margin = compact ? new Thickness(0, 10, 0, 0) : new Thickness(12, 0, 0, 0);
        };
        AppearancePreview.Data = FeatureIcons.For(Feature.Appearance);
        PinPreview.Data = FeatureIcons.For(Feature.Pin);
        if (Features.TranslationAvailable) TranslationPreview.Data = FeatureIcons.For(Feature.Translate);
        else TranslationPreview.Visibility = Visibility.Collapsed;
        TypingPreview.Data = FeatureIcons.For(Feature.StartTyping);
        VoicePreview.Data = FeatureIcons.For(Feature.Voice);
        CapturePreview.Data = FeatureIcons.For(Feature.Scan);
        SourceInitialized += (_, _) =>
        {
            var area = ShapeLayout.WorkArea(Owner ?? this);
            MaxHeight = area.Height;
            MaxWidth = area.Width;
        };
        Refresh();
    }

    private void Change(Appearance value)
    {
        if (Result != value)
        {
            if (history.Count == 32) history.RemoveAt(0);
            history.Add(Result);
            Result = value;
        }
        Refresh();
    }

    private void Refresh()
    {
        Palette.Apply(this, Result);
        Resources["Subtle"] = Resources["Secondary"];
        Resources["Wash"] = Resources["Layer"];
        Chinese.Background = Result.English ? Brushes.Transparent : (Brush)Resources["Paper"];
        English.Background = Result.English ? (Brush)Resources["Paper"] : Brushes.Transparent;
        IvoryMode.Background = Result.Ivory ? (Brush)Resources["Paper"] : Brushes.Transparent;
        LightMode.Background = Result.Dark || Result.Ivory ? Brushes.Transparent : (Brush)Resources["Paper"];
        DarkMode.Background = Result.Dark ? (Brush)Resources["Paper"] : Brushes.Transparent;
    }

    private void DragHeader(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void StudioKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Z || Keyboard.Modifiers != ModifierKeys.Control || history.Count == 0)
            return;
        Result = history[^1];
        history.RemoveAt(history.Count - 1);
        Refresh();
        e.Handled = true;
    }

    private void ModeClick(object sender, RoutedEventArgs e) => Change(Result with { Dark = sender == DarkMode, Ivory = sender == IvoryMode });
    private void LanguageClick(object sender, RoutedEventArgs e) => Change(Result with { English = sender == English });
    // Leave legacy shape data intact even when resetting the palette.
    private void ResetClick(object sender, RoutedEventArgs e) =>
        Change(Result with { Dark = false, Ivory = false, Accent = Appearance.Default.Accent });

    private void ApplyClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
