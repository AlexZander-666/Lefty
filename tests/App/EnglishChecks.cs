using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    private static void EnglishChecks()
    {
        var pad = new EnglishPad();
        var buttons = pad.KeyGrid.Children.Cast<Button>().ToArray();
        Button Keycap(string code) => buttons.Single(button => (string)button.Tag == code);
        void Tap(string code) => Keycap(code).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        string draft = "";
        int erases = 0;
        pad.Accepted += text => draft += text;
        pad.Backspace += () => erases++;

        Tap("Shift");
        Tap("q");
        Tap("7");
        Tap(",");
        Tap("Space");
        Tap("a");
        Tap("Shift");
        Tap("/");
        Tap("Backspace");
        Expect(draft == "Q7, a?" && erases == 1, "English keyboard one-shot shift, punctuation, space, backspace");
        Tap("Shift");
        pad.Reset();
        Tap("b");
        Expect(draft.EndsWith("b") && !InputMethod.GetIsInputMethodEnabled(pad), "reset clears shift and isolates system IME");
        draft = "";
        Expect(pad.TypeText("Hi, 42!", ModifierKeys.None) && pad.TypeText("X", ModifierKeys.Shift)
            && pad.CommandKey(Key.Space, ModifierKeys.None) && pad.CommandKey(Key.Enter, ModifierKeys.None)
            && draft == "Hi, 42!X " + Environment.NewLine, "English hardware input preserves case, digits and punctuation");
        Expect(!pad.TypeText("a", ModifierKeys.Control) && !pad.TypeText("中文", ModifierKeys.None)
            && !pad.TypeText("\t", ModifierKeys.None) && !pad.CommandKey(Key.Enter, ModifierKeys.Control)
            && !pad.CommandKey(Key.Escape, ModifierKeys.None) && pad.CommandKey(Key.Back, ModifierKeys.None)
            && erases == 2, "English keyboard leaves shortcuts and control characters untouched");

        foreach (bool english in new[] { false, true })
        foreach (double width in new[] { 260.0, 430.0 })
        {
            pad.Resources["English"] = english;
            pad.Reset();
            pad.Measure(new Size(width, double.PositiveInfinity));
            pad.Arrange(new Rect(0, 0, width, pad.DesiredSize.Height));
            pad.UpdateLayout();
            var bounds = buttons.Select(b => new Rect(b.TranslatePoint(new Point(), pad), b.RenderSize)).ToArray();
            if (english)
            {
                Expect(pad.Guide.Text == "Type in English or use the keyboard below." &&
                    AutomationProperties.GetName(pad) == "English keyboard" &&
                    AutomationProperties.GetName(Keycap("Backspace")) == "Backspace" &&
                    AutomationProperties.GetName(Keycap("Shift")) == "Shift" &&
                    (string)Keycap("Enter").Content == "Enter" &&
                    buttons.All(b => !AutomationProperties.GetName(b).Any(c => c is >= '\u3400' and <= '\u9fff')),
                    $"English keyboard labels and accessibility text at {width}");
            }
            Expect((string)Keycap("Space").Content == (english ? "Space" : "空格") &&
                pad.DesiredSize.Height <= 200 && bounds.Length >= 42 &&
                bounds.All(r => r.X >= 0 && r.Right <= width && r.Width >= 20 && r.Height >= 26) &&
                !bounds.Where((r, i) => bounds.Skip(i + 1).Any(r.IntersectsWith)).Any(),
                $"English keyboard layout {width}, English labels = {english}");
        }
    }
}
