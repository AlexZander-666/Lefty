using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Luobi.Screen;
using Windows.Media.Ocr;

internal static class Program
{
    private static int _passed;

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("FAIL " + name);
        Console.WriteLine("PASS " + name);
        _passed++;
    }

    private static byte[] Sample(string title, string subtitle, int width = 1150)
    {
        using var bitmap = new Bitmap(width, 220);
        using (var g = Graphics.FromImage(bitmap))
        using (var font = new Font("Microsoft YaHei", 58, FontStyle.Regular, GraphicsUnit.Pixel))
        using (var english = new Font("Georgia", 58, FontStyle.Regular, GraphicsUnit.Pixel))
        {
            g.Clear(Color.White);
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.DrawString(title, font, Brushes.Black, 38, 18);
            g.DrawString(subtitle, english, Brushes.Black, 38, 115);
        }
        using var buffer = new MemoryStream();
        bitmap.Save(buffer, ImageFormat.Png);
        return buffer.ToArray();
    }

    private static async Task Reject(byte[] png, string reason)
    {
        try
        {
            await ScreenReader.RecognizeAsync(png);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains(reason))
        {
            Check(true, "reject " + reason);
            return;
        }
        throw new Exception("Missing error " + reason);
    }

    public static async Task Main()
    {
        const string hall = "重庆国际博览中心";
        const string text = "地点：重庆国际博览中心，Luobi Studio 2026\r\n中国银行\n中国银行";
        Check(ScreenReader.Suggest("", "").Count == 0, "blank source");
        Check(ScreenReader.Suggest(text, "  ").Contains(hall), "empty query includes phrase");
        Check(ScreenReader.Suggest(text, "博览").First() == hall, "Chinese substring");
        Check(ScreenReader.Suggest(text, "uOb").First() == "Luobi", "partial English ignores case");
        Check(ScreenReader.Suggest(text, "cq").First() == hall, "polyphonic Chongqing");
        Check(ScreenReader.Suggest(text, "  GJbl ").First() == hall, "inner initials");
        Check(ScreenReader.Suggest("重 庆 国 际 博 览 中 心", "cqgjblzx").Contains(hall), "spaced OCR");
        Check(ScreenReader.Suggest("重 庆 国 际 博 览 中 心", "").Contains("重 庆 国 际 博 览 中 心"), "original spacing");
        Check(ScreenReader.Suggest("中国银行 重庆国际博览中心", "cq").Contains(hall), "separate Chinese names");
        Check(ScreenReader.Suggest("Hello hello\r\nHELLO", "hello").Count(s => s.Equals("Hello", StringComparison.OrdinalIgnoreCase)) == 1, "case-insensitive deduplication");
        Check(ScreenReader.Suggest(text, "zgyh").SequenceEqual(new[] { "中国银行" }), "deduplicate");
        Check(ScreenReader.Suggest(text, "没有这个词").Count == 0, "no match");
        Check(ScreenReader.Suggest(text, "", 0).Count == 0 && ScreenReader.Suggest(text, "", -1).Count == 0, "nonpositive limit");
        Check(ScreenReader.Suggest(text, "", 2).Count == 2, "specified limit");
        Check(ScreenReader.Suggest(string.Join('\n', Enumerable.Range(0, 40)), "").Count == 30, "default limit");
        Check(ScreenReader.Suggest("回归测试 OpenAI研究院", "openai").Contains("OpenAI研究院"), "mixed word");
        Check(ScreenReader.Suggest("主题 👋 会议", "👋").Any(), "symbol lookup");
        Check(ScreenReader.Suggest("🖊️落笔", "lb").SequenceEqual(new[] { "落笔", "🖊️落笔" }), "no dangling variation selector");
        await Reject(Array.Empty<byte>(), "PNG");
        await Reject(new byte[] { 1, 2, 3 }, "PNG");
        await Reject(Sample("", "")[..22], "PNG");
        await Reject(Sample("", "", (int)OcrEngine.MaxImageDimension + 1), "尺寸");
        Console.WriteLine("OCR languages " + string.Join(", ", OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag)));
        Check(await ScreenReader.RecognizeAsync(Sample("", "")) == "", "blank image");
        var result = await ScreenReader.RecognizeAsync(Sample(hall, "Hello World 2026"));
        Console.WriteLine("Synthetic OCR " + result);
        Check(string.Concat(result.Where(c => !char.IsWhiteSpace(c))).Contains(hall), "real Chinese OCR");
        Check(result.Contains("Hello World 2026", StringComparison.OrdinalIgnoreCase), "real English OCR");
        Check(ScreenReader.Suggest(result, "cqgj").Contains(hall), "OCR to initials");
        var mixed = await ScreenReader.RecognizeAsync(Sample("重庆 Windows 2026", ""));
        Console.WriteLine("Synthetic mixed OCR " + mixed);
        Check(ScreenReader.Suggest(mixed, "cq").Contains("重庆") &&
              ScreenReader.Suggest(mixed, "indo").Contains("Windows"), "single-line mixed OCR");
        Console.WriteLine($"Passed {_passed} screen checks");
    }
}
