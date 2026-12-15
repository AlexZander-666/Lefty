using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    private static async Task InkChecks()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static Stroke Line(params Point[] points) => new(new StylusPointCollection(points));
        var input = new Handwriting();
        string? inserted = null;
        input.Accepted += value => inserted = value;
        input.LoadLanguages(Array.Empty<string>());
        Expect(!input.Pad.IsEnabled && input.Message.Text.Contains("语言选项") && input.Retry.IsEnabled,
            "missing handwriting support gives offline installation guidance");
        input.Resources["English"] = true;
        input.LoadLanguages(Array.Empty<string>());
        Expect(input.Message.Text.Contains("Windows language") && (string)input.LanguageButton.Content == "Ink language",
            "English missing handwriting guidance");
        input.LoadLanguages(new[] { "Microsoft 中文(简体)手写识别器", "Microsoft 英语(美国)手写识别器", "未知语言" });
        Expect((string)input.LanguageButton.Content == "English (US)" &&
            (string)input.LanguageButton.ToolTip == "English (US)" &&
            input.LanguageLabel("Microsoft 中文(简体)手写识别器") == "Chinese (Simplified)" &&
            input.LanguageLabel("未知语言") == "Recognizer 3" && input.Message.Text.Contains("Pause"),
            "English display labels hide OS-localized recognizer names");
        input.Resources["English"] = false;
        input.LoadLanguages(new[] { "English", "中文(简体)" });
        Expect(input.Pad.IsEnabled && input.LanguageButton.Content.ToString()!.Contains("中文"),
            "handwriting prefers installed Chinese language");
        input.Pad.Strokes.Add(Line(new(20, 72), new(55, 68), new(102, 65)));
        input.Pad.Strokes.Add(Line(new(58, 15), new(55, 56), new(54, 110)));
        Click(input.Back);
        Expect(input.Pad.Strokes.Count == 1 && input.Options.Children.Count == 0, "undo one stroke");
        Click(input.Clear);
        Expect(input.Pad.Strokes.Count == 0 && !input.Back.IsEnabled, "clear ink");
        input.LoadLanguages(InkReader.Languages());
        if (input.Pad.IsEnabled)
        {
            input.Pad.Strokes.Add(Line(new(20, 72), new(55, 68), new(102, 65)));
            input.Pad.Strokes.Add(Line(new(58, 15), new(55, 56), new(54, 110)));
            for (int attempt = 0; attempt < 100 && input.Options.Children.Count == 0; attempt++)
                await Task.Delay(50);
            var choices = input.Options.Children.OfType<Button>().ToArray();
            Expect(choices.Length > 0 && inserted == null, "Windows Ink recognizes strokes without automatic insertion");
            var choice = choices[0];
            if (input.LanguageButton.Content.ToString()!.Contains("中文"))
            {
                Expect(choices.Any(b => (string)b.Content == "十"), "Chinese handwriting candidates include 十");
                choice = choices.First(b => (string)b.Content == "十");
            }
            Click(choice);
            Expect(inserted == (string)choice.Content && input.Pad.Strokes.Count == 0 &&
                input.Options.Children.Count == 0, "only confirmed ink candidate accepted");
            inserted = null;
            Click(choice);
            Expect(inserted == null, "stale handwriting choice ignored");
            input.Pad.Strokes.Add(Line(new(10, 20), new(90, 25)));
            var pending = input.ReadAsync();
            input.Reset();
            await pending;
            Expect(input.Options.Children.Count == 0 && inserted == null, "discard recognition after closing drawer");
        }
        else Console.WriteLine("SKIP Windows Ink recognition: no installed recognizer");
    }
}
