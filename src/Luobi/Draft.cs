using System;
using System.Collections.Generic;
using Luobi.Thought;

namespace Luobi;

internal sealed class Draft
{
    private readonly ThoughtEngine engine = new();
    private string text = "";

    internal void Set(string value, int caret, long tick)
    {
        text = value;
        engine.Observe(value, Math.Clamp(caret, 0, value.Length), tick);
    }

    internal IReadOnlyList<Edit> Find(string replacement, string? original = null, int limit = int.MaxValue)
        => engine.Find(replacement, original, limit);

    internal Edit? Propose(string operation, bool english = false) => engine.Propose(operation, english);

    internal string? Preview(Edit edit, int? context = null, bool original = false)
    {
        if (edit.Start < 0 || edit.Start > text.Length || edit.Length < 0 ||
            edit.Length > text.Length - edit.Start) return null;
        int end = edit.Start + edit.Length;
        int left = context.HasValue ? Math.Max(0, edit.Start - context.Value) : 0;
        int right = context.HasValue ? Math.Min(text.Length, end + context.Value) : text.Length;
        if (left > 0 && left < text.Length && char.IsLowSurrogate(text[left])) left--;
        if (right < text.Length && char.IsLowSurrogate(text[right])) right++;
        string result = original ? text[left..right] :
            string.Concat(text.AsSpan(left, edit.Start - left), edit.Replacement, text.AsSpan(end, right - end));
        return (left > 0 ? "…" : "") + result + (right < text.Length ? "…" : "");
    }

    internal static string SearchUrl(string query)
        => "https://www.bing.com/search?q=" + Uri.EscapeDataString(query);
}
