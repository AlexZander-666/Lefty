using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ToolGood.Words.Pinyin;

namespace Luobi.Screen;

public static class ScreenReader
{
    [DllImport("Zephyr.Windows.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
    private static extern int Recognize([In] byte[] input, int length, int width, int height, int options,
        out uint limit, [MarshalAs(UnmanagedType.BStr)] out string? text);

    public static async Task<string> RecognizeAsync(byte[] png, bool preferEnglish = false)
    {
        if (!png.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new InvalidOperationException("无法读取 PNG 图像，请重新框选。");
        return await ReadAsync(png, 0, 0, preferEnglish).ConfigureAwait(false);
    }

    public static Task<string> RecognizeGrayAsync(byte[] pixels, int width, int height, bool preferEnglish = false)
    {
        if (width <= 0 || height <= 0 || (long)width * height != pixels.Length)
            throw new InvalidOperationException("无法读取该区域，请重新框选。");
        return ReadAsync(pixels, width, height, preferEnglish);
    }

    // The native WinRT calls wait on a pool thread, never on the WPF dispatcher.
    private static Task<string> ReadAsync(byte[] input, int width, int height, bool english, bool boxes = false) => Task.Run(() =>
    {
        const string failure = "Windows OCR 识别失败，请检查系统语言功能或重新框选。";
        try
        {
            int flags = (english ? 1 : 0) | (boxes ? 2 : 0);
            return Recognize(input, input.Length, width, height, flags, out uint max, out string? text) switch
            {
                0 => text!.Trim(),
                1 => throw new InvalidOperationException("PNG 图像损坏或无法解码，请重新框选。"),
                2 => throw new InvalidOperationException($"框选尺寸过大。请缩小范围，每边不超过 {max} 像素。"),
                3 => throw new InvalidOperationException("没有可用的 Windows OCR 语言。请在系统语言选项中安装中文或英文的光学字符识别功能。"),
                _ => throw new InvalidOperationException(failure)
            };
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            throw new InvalidOperationException(failure, ex);
        }
    });

    public static async Task<string> TableAsync(byte[] pixels, int width, int height, bool english)
    {
        if (width <= 0 || height <= 0 || (long)width * height != pixels.Length)
            throw new InvalidOperationException("无法读取该区域，请重新框选。");
        string boxes = await ReadAsync(pixels,width,height,english,boxes:true).ConfigureAwait(false);
        return TableLayout.Markdown(boxes);
    }

    // Windows OCR often separates individual Han characters with spaces. Keep
    // the original line too, so that intentional spacing remains selectable.
    private static readonly Regex HanGap = new(@"(?<=[\u3400-\u9fff])\s+(?=[\u3400-\u9fff])");
    private static readonly Regex HanPhrase = new(@"[\u3400-\u9fff]{2,}");
    private static readonly Regex Word = new(@"[\p{L}\p{N}_][\p{L}\p{M}\p{N}_]*(?:[.+-][\p{L}\p{N}_][\p{L}\p{M}\p{N}_]*)*");
    private static readonly Regex Part = new(@"[\u3400-\u9fff]+|[a-zA-Z0-9_]+");

    private static IEnumerable<string> Candidates(string text)
    {
        using var lines = new StringReader(text);
        while (lines.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var joined = HanGap.Replace(line, "");
            yield return joined;
            if (joined != line)
            {
                yield return line;
                foreach (Match phrase in HanPhrase.Matches(line))
                    yield return phrase.Value;
            }
            foreach (Match match in Word.Matches(joined))
            {
                yield return match.Value;
                foreach (Match part in Part.Matches(match.Value))
                    yield return part.Value;
            }
        }
    }

    public static IReadOnlyList<string> Suggest(string text, string query, int limit = 30)
        => new Search(text).Suggest(query, limit);

    // Scoped to a single open results panel. A capture that is only pinned or
    // copied never pays for a full index or loads the pinyin dictionary.
    public sealed class Search(string text)
    {
        private string[]? words;
        private readonly Dictionary<string, string> initials = new();

        private string Initials(string value)
        {
            if (!initials.TryGetValue(value, out var result))
                initials[value] = result = WordsHelper.HasChinese(value) ? WordsHelper.GetFirstPinyin(value) : "";
            return result;
        }

        public IReadOnlyList<string> Suggest(string query, int limit = 30)
        {
            if (limit <= 0 || string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
            IEnumerable<string> options = words ?? Candidates(text).Distinct(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(query)) return options.Take(limit).ToArray();

            words ??= options.ToArray();
            var needle = query.Trim();
            bool phonetic = needle.All(char.IsAsciiLetter);
            const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
            return words.Where(value => value.Contains(needle, comparison) ||
                    (phonetic && Initials(value).Contains(needle, comparison)))
                .OrderByDescending(value => value.Equals(needle, comparison))
                .ThenBy(value => value.Length)
                .Take(limit).ToArray();
        }
    }
}
