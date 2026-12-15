// Filename folding and natural ordering adapted from Lertaro (MIT), commit
// 56f8f3cc6d8e942ace3c4cd03f3d618978a63a20. See docs/licenses/Lertaro.md.
using System;
using System.Collections.Generic;
using System.Text;

namespace Luobi;

internal sealed class FileNameQuery
{
    private const StringComparison Comparison = StringComparison.OrdinalIgnoreCase;
    private readonly string phrase;
    internal string[] Terms { get; }
    internal bool IsEmpty => Terms.Length == 0;

    internal FileNameQuery(string query)
    {
        Terms = Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        phrase = string.Join(' ', Terms);
    }

    internal int Rank(string name)
    {
        if (IsEmpty) return -1;
        string folded = Normalize(name);
        if (folded.StartsWith(phrase, Comparison))
        {
            if (folded.Length == phrase.Length) return 0;
            return folded.LastIndexOf('.') == phrase.Length ? 1 : 2;
        }
        foreach (string term in Terms)
            if (!folded.Contains(term, Comparison)) return -1;
        return 3;
    }

    // Fold only the comparison text. The caller keeps the real display name and path.
    private static string Normalize(string text)
    {
        if (Ascii.IsValid(text)) return text;
        foreach (char c in text)
        {
            if (FoldWidth(c) == c) continue;
            text = string.Create(text.Length, text, static (chars, original) =>
            {
                for (int i = 0; i < chars.Length; i++) chars[i] = FoldWidth(original[i]);
            });
            break;
        }
        try { return text.IsNormalized(NormalizationForm.FormC) ? text : text.Normalize(NormalizationForm.FormC); }
        catch (ArgumentException) { return text; } // A filename can contain an unpaired UTF-16 surrogate.
    }

    private static char FoldWidth(char c) => c switch
    {
        '\u3000' => ' ',
        >= '\uFF01' and <= '\uFF5E' => (char)(c - 0xFEE0),
        _ => c
    };
}

// Compare numeric runs by significant length and then ordinal. This puts
// a2 before a10 without parsing a potentially overflowing timestamp.
internal sealed class SearchNameOrderComparer : IComparer<string>
{
    internal static readonly SearchNameOrderComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x == null) return -1;
        if (y == null) return 1;

        int i = 0, j = 0;
        while (i < x.Length && j < y.Length)
        {
            var cx = x[i];
            var cy = y[j];
            if (char.IsDigit(cx) && char.IsDigit(cy))
            {
                var si = i;
                while (i < x.Length && char.IsDigit(x[i])) i++;
                var sj = j;
                while (j < y.Length && char.IsDigit(y[j])) j++;

                var nx = SkipLeadingZeros(x.AsSpan(si, i - si));
                var ny = SkipLeadingZeros(y.AsSpan(sj, j - sj));
                if (nx.Length != ny.Length)
                    return nx.Length.CompareTo(ny.Length);

                var digits = nx.SequenceCompareTo(ny);
                if (digits != 0)
                    return digits;
                continue;
            }

            var kx = ClassOf(cx);
            var ky = ClassOf(cy);
            if (kx != ky) return kx.CompareTo(ky);
            if (cx != cy) return cx.CompareTo(cy);
            i++;
            j++;
        }

        return (x.Length - i).CompareTo(y.Length - j);
    }

    private static ReadOnlySpan<char> SkipLeadingZeros(ReadOnlySpan<char> digits)
    {
        var start = 0;
        while (start < digits.Length && digits[start] == '0')
            start++;
        return digits[start..];
    }

    private static int ClassOf(char c) => char.IsDigit(c) ? 0 : char.IsLetter(c) ? 1 : 2;
}
