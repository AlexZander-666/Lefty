using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Luobi;

internal static class TranslationText
{
    private static bool Han(int value) => value is >= 0x3400 and <= 0x4dbf or >= 0x4e00 and <= 0x9fff
        or >= 0xf900 and <= 0xfaff or >= 0x20000 and <= 0x2fa1f or >= 0x30000 and <= 0x323af;
    private static bool Latin(int value) => value is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
        or >= 0xff21 and <= 0xff3a or >= 0xff41 and <= 0xff5a or >= 0xc0 and <= 0x24f && Rune.IsLetter(new Rune(value));

    internal static (bool Chinese, bool English) Detect(string text)
    {
        bool chinese = false, english = false;
        int start = 0;
        // This runs synchronously on each edit, before the preview debounce.
        // Skip literal ranges without allocating a second copy of the draft.
        if (text.Contains('@') || text.Contains("://", StringComparison.Ordinal))
        {
            foreach (var match in Literal.EnumerateMatches(text))
            {
                Scan(text.AsSpan(start, match.Index - start));
                if (chinese && english) return (true, true);
                start = match.Index + match.Length;
            }
        }
        Scan(text.AsSpan(start));
        return (chinese, english);

        void Scan(ReadOnlySpan<char> span)
        {
            foreach (var r in span.EnumerateRunes())
            {
                chinese |= Han(r.Value);
                english |= Latin(r.Value);
                if (chinese && english) break;
            }
        }
    }

    // Preserve line breaks, links, email addresses and emoji verbatim. Keep
    // target-language passages out of the unidirectional model.
    private static readonly Regex Literal = new(
        @"https?://[!-~]+|[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]+|[\r\n\t]+|[\ud83c-\ud83e][\udc00-\udfff]|[\u2600-\u27bf\u200d\ufe0f]",
        RegexOptions.NonBacktracking | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static string Convert(string text, bool targetEnglish, Func<string, CancellationToken, string> translate,
        CancellationToken token)
    {
        var output = new StringBuilder();
        // Just the previous translated segment. Nothing survives this request.
        string? previous = null;
        string result = "";
        int start = 0;
        foreach (var match in Literal.EnumerateMatches(text))
        {
            Segment(text[start..match.Index]);
            output.Append(text, match.Index, match.Length);
            start = match.Index + match.Length;
        }
        Segment(text[start..]);
        return output.ToString();

        void Segment(string line)
        {
            bool? source = null;
            int offset = 0, index = 0;
            foreach (var rune in line.EnumerateRunes())
            {
                bool? next = Han(rune.Value) ? targetEnglish : Latin(rune.Value) ? !targetEnglish : null;
                if (next != null)
                {
                    if (source != null && source != next)
                    {
                        Append(line[offset..index], source == true);
                        offset = index;
                    }
                    source = next;
                }
                index += rune.Utf16SequenceLength;
            }
            Append(line[offset..], source == true);
        }

        void Append(string run, bool source)
        {
            token.ThrowIfCancellationRequested();
            if (run.Length == 0) return;
            if (targetEnglish && output.Length > 0 && char.IsAsciiLetterOrDigit(output[^1]) && char.IsLetterOrDigit(run[0]))
                output.Append(' ');
            if (!source) { output.Append(run); return; }
            int limit = targetEnglish ? 140 : 380;
            for (int i = 0; i < run.Length;)
            {
                token.ThrowIfCancellationRequested();
                int end = Math.Min(i + limit, run.Length);
                if (end < run.Length)
                {
                    int cut = run.LastIndexOfAny(['。','！','？','!','?','.','，',',',' '], end - 1, end - i);
                    if (cut >= i + limit / 3) end = cut + 1;
                    if (char.IsHighSurrogate(run[end - 1])) end--;
                }
                string part = run[i..end];
                i = end;
                string body = part.Trim();
                if (body.Length == 0 || Detect(body) == (false, false)) { output.Append(part); continue; }
                int left = part.Length - part.TrimStart().Length;
                output.Append(part, 0, left);
                if (body != previous)
                {
                    result = translate(body, token).Trim();
                    token.ThrowIfCancellationRequested();
                    if (result.Length == 0) throw new InvalidOperationException();
                    previous = body;
                }
                if (targetEnglish && output.Length > 0 && char.IsAsciiLetterOrDigit(output[^1]) &&
                    char.IsAsciiLetterOrDigit(result[0])) output.Append(' ');
                output.Append(result);
                output.Append(part.AsSpan(left + body.Length));
            }
        }
    }
}
