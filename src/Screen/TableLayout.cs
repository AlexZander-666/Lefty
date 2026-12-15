using System;
using System.Collections.Generic;
using System.Linq;

namespace Luobi.Screen;

// Only regular grids with one line per cell. Require matching row widths
// and aligned left edges before treating wide gaps as column separators.
internal static class TableLayout
{
    private sealed record Word(int X, int Center, int Right, int Height, string Text);

    internal static string Markdown(string boxes)
    {
        var words = new List<Word>();
        foreach (var line in boxes.Split('\n',StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split('\t',5);
            if (fields.Length != 5 || !int.TryParse(fields[0],out int x) || !int.TryParse(fields[1],out int y)
                || !int.TryParse(fields[2],out int width) || !int.TryParse(fields[3],out int height)
                || height < 1 || width < 1 || string.IsNullOrWhiteSpace(fields[4])) return "";
            words.Add(new Word(x,y+height/2,x+width,height,fields[4].Trim()));
        }
        if (words.Count < 4) return "";
        int unit = words.Select(w => w.Height).Order().ElementAt(words.Count/2);
        var rows = new List<List<Word>>();
        foreach (var word in words.OrderBy(w => w.Center))
        {
            if (rows.Count == 0 || word.Center-rows[^1][0].Center > unit*.65) rows.Add(new List<Word>());
            rows[^1].Add(word);
        }
        if (rows.Count < 2) return "";
        int[]? starts = null;
        var result = new List<string>();
        foreach (var row in rows)
        {
            var left = new List<int>();
            var cells = new List<string>();
            int right = -1;
            foreach (var w in row.OrderBy(w => w.X))
            {
                string text = w.Text.Replace("\\","\\\\").Replace("|","\\|")
                    .Replace("<","&lt;").Replace(">","&gt;");
                if (cells.Count == 0 || w.X-right > unit*1.35)
                {
                    left.Add(w.X);
                    cells.Add(text);
                }
                else cells[^1] += (w.X-right > unit*.18 ? " " : "") + text;
                right = w.Right;
            }
            starts ??= left.ToArray();
            if (left.Count < 2 || left.Count != starts.Length ||
                left.Where((value,i) => Math.Abs(value-starts[i]) > unit).Any()) return "";
            result.Add("| " + string.Join(" | ",cells) + " |");
            if (result.Count == 1) result.Add("| " + string.Join(" | ",Enumerable.Repeat("---",cells.Count)) + " |");
        }
        return string.Join(Environment.NewLine,result);
    }
}
