using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Luobi;

internal static partial class Checks
{
    // These screens use only English fixture text. Never scan or rewrite a real user's content.
    private static void EnglishSurface(Window window, string state)
    {
        static void Check(string? value)
        {
            if (value == null) return;
            foreach (char ch in value)
                if (ch is >= '\u3400' and <= '\u9fff' or >= '\u3001' and <= '\u301f' or >= '\uff01' and <= '\uff5e')
                    throw new InvalidOperationException($"Non-English label U+{(int)ch:X4} in {value}");
        }
        static void Inspect(DependencyObject node)
        {
            if (node is UIElement { IsVisible: false }) return;
            if (node is TextBlock label) Check(label.Text);
            if (node is TextBox field) Check(field.Text);
            if (node is FrameworkElement element)
            {
                Check(element.ToolTip as string);
                Check(AutomationProperties.GetName(element));
                Check(AutomationProperties.GetHelpText(element));
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                Inspect(VisualTreeHelper.GetChild(node, i));
        }
        Check(window.Title);
        Inspect(window);
        Expect(window.IsVisible, "English visible text, tooltips and accessibility names: " + state);
    }
}
