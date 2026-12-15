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

    internal IReadOnlyList<Edit> Find(string replacement, string? original = null)
        => engine.Find(replacement, original);

    internal Edit? Propose(string operation, bool english = false) => engine.Propose(operation, english);

    internal string? Preview(Edit edit)
    {
        if (edit.Start < 0 || edit.Start > text.Length || edit.Length < 0 ||
            edit.Length > text.Length - edit.Start) return null;
        return text.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Replacement);
    }

    internal static string SearchUrl(string query)
        => "https://www.bing.com/search?q=" + Uri.EscapeDataString(query);
}
