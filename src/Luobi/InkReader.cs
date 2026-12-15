using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Ink;
using Windows.UI.Input.Inking;
using InkPoint = Windows.Foundation.Point;

namespace Luobi;

// WPF owns pen/mouse input. Windows Ink recognizes an in-memory copy without
// touching the clipboard or serializing ink to a file.
internal static class InkReader
{
    internal static string[] Languages()
    {
        try
        {
            return new InkRecognizerContainer().GetRecognizers().Select(r => r.Name).Distinct().ToArray();
        }
        catch (Exception) { return Array.Empty<string>(); }
    }

    internal static bool Chinese(string name) =>
        name.Contains("中文") || name.Contains("Chinese", StringComparison.OrdinalIgnoreCase);

    internal static async Task<string[]> RecognizeAsync(StrokeCollection strokes, string language)
    {
        var recognizer = new InkRecognizerContainer();
        recognizer.SetDefaultRecognizer(recognizer.GetRecognizers().First(r => r.Name == language));
        var copy = new InkStrokeContainer();
        var builder = new InkStrokeBuilder();
        foreach (var stroke in strokes)
        {
            var points = stroke.StylusPoints.Select(p => new InkPoint(p.X, p.Y)).ToArray();
            copy.AddStroke(builder.CreateStroke(points));
        }
        var results = await recognizer.RecognizeAsync(copy, InkRecognitionTarget.All);
        var groups = results.Select(result => result.GetTextCandidates()
            .Where(value => !string.IsNullOrWhiteSpace(value)).Distinct().Take(12).ToArray()).ToArray();
        if (groups.Length == 0 || groups.Any(group => group.Length == 0)) return Array.Empty<string>();

        // A short phrase can come back as separate words. Keep each candidate
        // complete and vary one word at a time instead of dropping other words.
        string separator = Chinese(language) || language.Contains("日本語") ? "" : " ";
        string[] words = groups.Select(group => group[0]).ToArray();
        var options = new List<string> { string.Join(separator, words) };
        for (int rank = 1; rank < 12 && options.Count < 12; rank++)
        {
            for (int i = 0; i < groups.Length && options.Count < 12; i++)
            {
                if (rank >= groups[i].Length) continue;
                words[i] = groups[i][rank];
                options.Add(string.Join(separator, words));
                words[i] = groups[i][0];
            }
        }
        return options.Distinct().ToArray();
    }
}
