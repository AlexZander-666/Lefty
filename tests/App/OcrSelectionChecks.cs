using System.Linq;

namespace Luobi;

internal static partial class Checks
{
    private static void CheckOcrSelection()
    {
        static void Drag(OcrSelection model, int start, int end)
        {
            model.Begin(start);
            model.Extend(end);
            model.End();
        }
        const string sample = "中𠀋文  5G\t10:47、09-22！\r\n\r\n  cafe\u0301 👩🏽‍💻";
        var model = new OcrSelection(sample);
        string[] labels = ["中", "𠀋", "文", "5G", "10:47", "、", "09-22", "！", "cafe\u0301", "👩🏽‍💻"];
        Expect(Enumerable.Range(0, model.Count).Select(model.Label).SequenceEqual(labels) &&
            !model.StartsLine(0) && !model.HasSpace(2) && model.HasSpace(3) && model.HasSpace(4) &&
            model.StartsLine(8) && !model.HasSpace(8) && model.HasSpace(9),
            "OCR keeps Han, alphanumeric words, dates, times and grapheme clusters intact");
        Drag(model, 9, 2);
        Expect(model.SelectedCount == 8 && model.SelectedText == sample[sample.IndexOf('文')..],
            "a backward OCR selection keeps original whitespace, punctuation and blank lines");
        model.Begin(5);
        model.End();
        Expect(!model.IsSelected(5) && model.SelectedCount == 7 && !model.SelectedText.Contains('、'),
            "tapping a selected block removes it");
        model.SelectAll(false);
        Drag(model, 8, 9);
        Drag(model, 6, 6);
        Drag(model, 3, 3);
        Expect(model.SelectedText == "5G 09-22\r\ncafe\u0301 👩🏽‍💻",
            "nonadjacent OCR fragments follow source order without unselected text");
        model.SelectAll(true);
        Expect(model.SelectedText == sample && model.SelectedCount == labels.Length, "OCR select all is lossless");

        var sweep = new OcrSelection("甲乙丙丁戊己");
        Drag(sweep, 1, 1);
        Drag(sweep, 4, 4);
        sweep.Begin(2);
        sweep.Extend(5);
        sweep.Extend(0);
        sweep.End();
        Expect(sweep.SelectedCount == 4 && sweep.IsSelected(0) && sweep.IsSelected(1) && sweep.IsSelected(2) &&
            !sweep.IsSelected(3) && sweep.IsSelected(4) && !sweep.IsSelected(5),
            "reversing an OCR drag restores previous selections outside the current range");
        sweep.Begin(1);
        sweep.Extend(5);
        sweep.Extend(2);
        sweep.End();
        sweep.Extend(4);
        Expect(sweep.SelectedCount == 2 && sweep.IsSelected(0) && sweep.IsSelected(4),
            "shrinking an erase gesture restores mixed state and release ends the gesture");
        sweep.Begin(1);
        sweep.SelectAll(false);
        sweep.Extend(5);
        Expect(sweep.SelectedCount == 0 && sweep.SelectedText == "", "clearing selection ends the active drag");

        string word = string.Concat(Enumerable.Repeat("a\u0301", 16));
        var longWord = new OcrSelection(word + "bc\r第三\n行");
        Expect(longWord.Count == 5 && longWord.Label(0) == word && longWord.Label(1) == "bc" &&
            !longWord.HasSpace(1) && longWord.StartsLine(2) && longWord.StartsLine(4),
            "OCR word wrapping counts 16 graphemes and recognizes CR and LF");
        var empty = new OcrSelection(" \t\r\n");
        empty.SelectAll(true);
        Expect(empty.Count == 0 && empty.SelectedCount == 0 && empty.SelectedText == "", "blank OCR has no blocks");
    }
}
