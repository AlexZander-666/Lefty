using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Luobi;

internal sealed class OcrSelection
{
    private readonly record struct Block(int Start, int End);
    private readonly string text;
    private readonly List<Block> blocks = new();
    private readonly bool[] selected, before;
    private int anchor = -1, last;

    internal OcrSelection(string text)
    {
        this.text = text;
        var starts = StringInfo.ParseCombiningCharacters(text);
        Rune At(int i) => Rune.TryGetRuneAt(text, starts[i], out var rune) ? rune : Rune.ReplacementChar;
        for (int i = 0; i < starts.Length;)
        {
            int first = i++;
            var rune = At(first);
            if (Rune.IsWhiteSpace(rune)) continue;
            if (Word(rune))
            {
                while (i < starts.Length && i - first < 16)
                {
                    var next = At(i);
                    if (Word(next)) { i++; continue; }
                    // Only keep a separator if the next character fits in the same block.
                    if (i + 1 >= starts.Length || i - first >= 15) break;
                    bool number = next.Value is ':' or '：' or '-' or '/' or '.' &&
                        Rune.IsDigit(At(i - 1)) && Rune.IsDigit(At(i + 1));
                    bool contraction = next.Value is '\'' or '’' && Word(At(i + 1));
                    if (!number && !contraction) break;
                    i += 2;
                }
            }
            blocks.Add(new(starts[first], i == starts.Length ? text.Length : starts[i]));
        }
        selected = new bool[Count];
        before = new bool[Count];
    }

    private static bool Word(Rune rune) => Rune.IsLetterOrDigit(rune) && rune.Value is not
        (>= 0x3400 and <= 0x9fff or >= 0xf900 and <= 0xfaff or >= 0x20000 and <= 0x2fa1f or >= 0x30000 and <= 0x3347f);

    internal int Count => blocks.Count;
    internal int SelectedCount { get; private set; }
    internal string Label(int index) => text[blocks[index].Start..blocks[index].End];
    internal bool IsSelected(int i) => selected[i];
    private ReadOnlySpan<char> Gap(int left, int right) => text.AsSpan(blocks[left].End, blocks[right].Start - blocks[left].End);
    private static int Break(ReadOnlySpan<char> gap) => gap.IndexOfAny("\r\n\u0085\u2028\u2029");
    internal bool StartsLine(int i) => i > 0 && Break(Gap(i - 1, i)) >= 0;
    internal bool HasSpace(int i) => i > 0 && blocks[i - 1].End < blocks[i].Start && !StartsLine(i);

    internal string SelectedText
    {
        get
        {
            if (SelectedCount == 0) return string.Empty;
            if (SelectedCount == Count) return text;
            var result = new StringBuilder();
            int previous = -1;
            for (int i = 0; i < Count; i++)
            {
                if (!selected[i]) continue;
                if (previous >= 0)
                {
                    var gap = Gap(previous, i);
                    if (i == previous + 1) result.Append(gap);
                    else if (Break(gap) is int p && p >= 0)
                        result.Append(gap.Slice(p, gap[p..].StartsWith("\r\n") ? 2 : 1));
                    else result.Append(' ');
                }
                result.Append(text, blocks[i].Start, blocks[i].End - blocks[i].Start);
                previous = i;
            }
            return result.ToString();
        }
    }

    internal void Begin(int i)
    {
        selected.CopyTo(before, 0);
        anchor = last = i;
        Extend(i);
    }

    internal void Extend(int i)
    {
        if (anchor < 0) return;
        int start = Math.Min(anchor, i), end = Math.Max(anchor, i);
        // Paint or erase from the initial press. Restore the pre-drag state
        // wherever the pointer has moved back out of the range.
        for (int j = Math.Min(last, i); j <= Math.Max(last, i); j++)
        {
            bool value = j >= start && j <= end ? !before[anchor] : before[j];
            if (selected[j] == value) continue;
            selected[j] = value;
            SelectedCount += value ? 1 : -1;
        }
        last = i;
    }

    internal void End() => anchor = -1;

    internal void SelectAll(bool value)
    {
        End();
        Array.Fill(selected, value);
        SelectedCount = value ? Count : 0;
    }
}
