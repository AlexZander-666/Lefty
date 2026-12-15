using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ToolGood.Words.Pinyin;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace Luobi.Screen;

public static class ScreenReader
{
    private static OcrEngine CreateEngine(bool preferEnglish)
    {
        // A Chinese recognizer can also read Latin characters in mixed captures.
        var languages = OcrEngine.AvailableRecognizerLanguages;
        var preferred = languages.OrderBy(l => l.LanguageTag switch
        {
            var tag when preferEnglish && tag.StartsWith("en", StringComparison.OrdinalIgnoreCase) => -1,
            var tag when tag.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase) => 0,
            var tag when tag.StartsWith("zh", StringComparison.OrdinalIgnoreCase) => 1,
            var tag when tag.StartsWith("en", StringComparison.OrdinalIgnoreCase) => 2,
            _ => 3
        });
        foreach (var language in preferred)
        {
            if (OcrEngine.TryCreateFromLanguage(language) is { } engine)
                return engine;
        }
        throw new InvalidOperationException("没有可用的 Windows OCR 语言。请在系统语言选项中安装中文或英文的光学字符识别功能。");
    }

    public static async Task<string> RecognizeAsync(byte[] png, bool preferEnglish = false)
    {
        if (!png.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new InvalidOperationException("无法读取 PNG 图像，请重新框选。");

        using var input = new MemoryStream(png, writable: false).AsRandomAccessStream();
        SoftwareBitmap bitmap;
        try
        {
            var decoder = await BitmapDecoder.CreateAsync(BitmapDecoder.PngDecoderId, input);
            var max = OcrEngine.MaxImageDimension;
            if (decoder.PixelWidth > max || decoder.PixelHeight > max)
                throw new InvalidOperationException($"框选尺寸过大。请缩小范围，每边不超过 {max} 像素。");
            bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        }
        catch (Exception ex) when (ex is COMException or ArgumentException or IOException)
        {
            throw new InvalidOperationException("PNG 图像损坏或无法解码，请重新框选。", ex);
        }

        using (bitmap)
        {
            try
            {
                var result = await CreateEngine(preferEnglish).RecognizeAsync(bitmap);
                return string.Join(Environment.NewLine, result.Lines.Select(line => line.Text)).Trim();
            }
            catch (Exception ex) when (ex is COMException or ArgumentException)
            {
                throw new InvalidOperationException("Windows OCR 识别失败，请检查系统语言功能或重新框选。", ex);
            }
        }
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
    {
        if (limit <= 0 || string.IsNullOrWhiteSpace(text)) return Array.Empty<string>();
        var options = Candidates(text).Distinct(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(query)) return options.Take(limit).ToArray();

        var needle = query.Trim();
        var initials = needle.All(char.IsAsciiLetter);
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        bool Matches(string value) =>
            value.Contains(needle, comparison) ||
            (initials && WordsHelper.HasChinese(value) &&
             WordsHelper.GetFirstPinyin(value).Contains(needle, comparison));

        return options.Where(Matches)
            .OrderByDescending(value => value.Equals(needle, comparison))
            .ThenBy(value => value.Length)
            .Take(limit).ToArray();
    }
}
