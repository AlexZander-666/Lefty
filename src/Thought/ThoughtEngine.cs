using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Luobi.Thought;

public sealed record Edit(int Start, int Length, string Replacement);

public sealed class ThoughtEngine
{
    private const long PauseMs = 800;
    private string _text = "";
    private long _changedAt;
    private List<int> _pauses = new();
    private (string Text, List<int> Pauses)? _previous;

    public void Observe(string text, int caret, long nowMs)
    {
        if (text == _text) return; // Selection changes are not keystrokes.

        if (text.Length == 0)
        {
            _previous = null;
            _pauses.Clear();
        }
        else if (_previous is { } previous && text == previous.Text)
        {
            // The host handles undo. Recover the exact pauses for a one-step reversal.
            _previous = (_text, _pauses);
            _pauses = previous.Pauses;
        }
        else if (text.StartsWith(_text, StringComparison.Ordinal))
        {
            _previous = null;
            // WPF can raise TextChanged for SelectedText before the caret advances.
            bool atEnd = caret == text.Length || caret == _text.Length;
            if (_text.Length > 0 && atEnd && nowMs - _changedAt >= PauseMs)
                _pauses.Add(_text.Length);
        }
        else
        {
            _previous = (_text, _pauses);
            _pauses = RemapPauses(text);
        }
        _text = text;
        _changedAt = nowMs;
    }

    private List<int> RemapPauses(string text)
    {
        var result = new List<int>();
        if (_pauses.Count == 0) return result;
        int prefix = _text.AsSpan().CommonPrefixLength(text.AsSpan());
        int suffix = 0;
        int shorter = Math.Min(_text.Length, text.Length);
        while (suffix < shorter - prefix && _text[^(suffix + 1)] == text[^(suffix + 1)])
            suffix++;

        // Drop boundaries inside replaced text, shift boundaries in the surviving suffix.
        foreach (int pause in _pauses)
        {
            int mapped = pause <= prefix ? pause :
                pause >= _text.Length - suffix ? pause + text.Length - _text.Length : -1;
            if (mapped > 0 && mapped < text.Length && (result.Count == 0 || result[^1] != mapped))
                result.Add(mapped);
        }
        return result;
    }

    public Edit? Propose(string operation, bool english = false)
    {
        if (_text.Length == 0 || operation is not ("trim" or "comma" or "wrap")) return null;
        int[] elements = StringInfo.ParseCombiningCharacters(_text);
        var pauses = EligiblePauses();
        int line = _text.LastIndexOfAny(['\r', '\n']) + 1;
        int end = _text.Length;
        int start = end;
        int depth = 0;
        // Only split at grapheme boundaries outside paired punctuation.
        for (int i = elements.Length - 1; i >= 0 && elements[i] >= line; i--)
        {
            int offset = elements[i];
            bool delimiter = IsDelimiter(offset);
            if (start == end && (delimiter || char.IsWhiteSpace(_text[offset])))
            {
                start = end = offset;
                continue;
            }
            if (depth == 0 && delimiter) break;
            if ("）)】]》”’」』".Contains(_text[offset])) depth++;
            if ("（(【[《“‘「『".Contains(_text[offset]) && --depth < 0) return null;
            start = offset;
            if (depth == 0 && pauses.Contains(offset))
            {
                if (operation == "comma")
                    return new Edit(offset, 0, english ? (char.IsWhiteSpace(_text[offset]) ? "," : ", ") : "，");
                break;
            }
        }
        if (depth != 0 || operation == "comma") return null;
        while (start < end && char.IsWhiteSpace(_text[start])) start++;
        if (start >= end || Array.BinarySearch(elements, start) < 0) return null;
        string clause = _text[start..end];
        return operation switch
        {
            "trim" => new Edit(start, _text.Length - start, ""),
            "wrap" when !(clause.StartsWith('（') && clause.EndsWith('）')) &&
                        !(clause.StartsWith('(') && clause.EndsWith(')'))
                => new Edit(start, end - start, english ? $"({clause})" : $"（{clause}）"),
            _ => null
        };
    }

    private HashSet<int> EligiblePauses()
    {
        var result = new HashSet<int>();
        if (_pauses.Count == 0) return result;
        // Walk sorted pauses and tokens together, excluding cuts inside a clock or number.
        var tokens = Tokens.EnumerateMatches(_text);
        bool hasToken = tokens.MoveNext();
        foreach (int pause in _pauses)
        {
            int at = pause;
            while (at > 0 && _text[at - 1] is ' ' or '\t' or '　') at--;
            if (at == 0 || IsDelimiter(at - 1) || IsDelimiter(at)) continue;
            if (char.IsAsciiLetterOrDigit(_text[at - 1]) && char.IsAsciiLetterOrDigit(_text[at]))
                continue;
            while (hasToken && tokens.Current.Index + tokens.Current.Length <= at)
                hasToken = tokens.MoveNext();
            if (!hasToken || tokens.Current.Index >= at) result.Add(at);
        }
        return result;
    }

    private bool IsDelimiter(int index)
    {
        char c = _text[index];
        if (c == ':' && _text.AsSpan(index).StartsWith("://")) return false;
        if (c == '.' && index > 0 && index + 1 < _text.Length &&
            char.IsAsciiLetterOrDigit(_text[index - 1]) && char.IsAsciiLetterOrDigit(_text[index + 1]))
            return false;
        if (c is ':' or '：' or '.' && index > 0 && index + 1 < _text.Length &&
            char.IsDigit(_text[index - 1]) && char.IsDigit(_text[index + 1]))
            return false;
        if (c == ',' && index > 0 && char.IsDigit(_text[index - 1]) &&
            GroupSeparator.IsMatch(_text, index))
            return false;
        return "，。！？；：、…,.!?;:\r\n".Contains(c);
    }

    private const string Numeral = "[0-9０-９零〇一二两三四五六七八九十百千万亿]+";
    private const string Thousands = ",[0-9０-９]{3}(?![0-9０-９])";
    private static readonly Regex GroupSeparator = new(@"\G" + Thousands);
    private static readonly Regex Tokens = new(
        @"(?<time>[0-9０-９]{1,2}[:：][0-9０-９]{2}(?:[:：][0-9０-９]{2})?|" +
        Numeral + "[点时](?:半|整|钟|[一三13１３]刻|" + Numeral +
        "分|[一二三四五]?十[一二三四五六七八九]?|[零〇][一二三四五六七八九]|[0-9０-９]{1,2})?)|" +
        "(?<day>大前天|前天|昨天|今天|明天|大后天|后天|(?:星期|周|礼拜)[一二三四五六日天])|" +
        "(?<period>凌晨|早上|上午|中午|下午|傍晚|晚上)|" +
        "(?<number>(?:[0-9０-９]{1,3}(?:" + Thousands + ")+|" + Numeral + @")(?:\.[0-9０-９]+)?)");

    public IReadOnlyList<Edit> Find(string replacement, string? original = null)
        => Find(replacement, original, int.MaxValue);

    public IReadOnlyList<Edit> Find(string replacement, string? original, int limit)
    {
        if (limit <= 0 || string.IsNullOrWhiteSpace(replacement) || _text.Length == 0 || original == replacement)
            return [];

        var edits = new List<Edit>();
        int[] elements = StringInfo.ParseCombiningCharacters(_text);
        void Offer(int start, int length)
        {
            int end = start + length;
            if (Array.BinarySearch(elements, start) >= 0 &&
                (end == _text.Length || Array.BinarySearch(elements, end) >= 0))
                edits.Add(new Edit(start, length, replacement));
        }

        if (!string.IsNullOrEmpty(original))
        {
            int at = 0;
            while (edits.Count < limit && (at = _text.IndexOf(original, at, StringComparison.Ordinal)) >= 0)
            {
                Offer(at, original.Length);
                at++; // Overlapping occurrences are separate choices.
            }
        }
        else
        {
            Match target = Tokens.Match(replacement);
            if (target.Length != replacement.Length) return [];
            string kind = target.Groups["time"].Success ? "time" :
                target.Groups["day"].Success ? "day" :
                target.Groups["period"].Success ? "period" : "number";
            foreach (Match token in Tokens.Matches(_text))
            {
                if (token.Groups[kind].Success && !token.ValueSpan.SequenceEqual(replacement))
                    Offer(token.Index, token.Length);
                if (edits.Count == limit) break;
            }
        }
        return edits;
    }
}
