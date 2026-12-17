using System;
using System.Windows;

namespace Luobi;

internal static class NeutralControls
{
    [ThreadStatic] private static ResourceDictionary? controls;

    internal static void Apply(Window window)
    {
        if (SystemParameters.HighContrast) return;
        // Keep local templates above these defaults. Dynamic brushes
        // resolve on the receiving window, including after theme changes.
        controls ??= new ResourceDictionary
        {
            Source = new Uri("/Lefty;component/NeutralControls.xaml", UriKind.Relative)
        };
        var dictionaries = window.Resources.MergedDictionaries;
        if (!dictionaries.Contains(controls)) dictionaries.Insert(0,controls);
    }
}
