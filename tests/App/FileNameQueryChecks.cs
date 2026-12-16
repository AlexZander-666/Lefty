using System.Linq;

namespace Luobi;

internal static partial class Checks
{
    internal static void FileNameQueryChecks()
    {
        var empty = new FileNameQuery("  　 ");
        Expect(empty.IsEmpty && empty.Terms.Length == 0 && empty.Rank("anything.txt") == -1,
            "empty file queries do not enumerate every name");
        var report = new FileNameQuery("  年度　Ｒeport  ");
        Expect(!report.IsEmpty && report.Terms.SequenceEqual(new[] { "年度", "Report" }) &&
            report.Rank("年度 report") == 0 && report.Rank("年度 REPORT.pdf") == 1 &&
            report.Rank("年度 report2.pdf") == 2 && report.Rank("report-年度.pdf") == 3 &&
            report.Rank("年度总结.pdf") == -1, "all name terms required, with exact name, stem and prefix first");
        Expect(new FileNameQuery("café.txt").Rank("Ｃａｆｅ\u0301．ＴＸＴ") == 0 &&
            new FileNameQuery("Ｌｅｆｔｙ").Rank("Lefty.md") == 1,
            "filename lookup folds full-width ASCII, spaces and decomposed accents");
        Expect(new FileNameQuery("A.B").Rank("a.b.pdf") == 1 &&
            new FileNameQuery("a").Rank("a.b.pdf") == 2 && new FileNameQuery(".PDF").Rank("年度.pdf") == 3,
            "filename rank removes only the final extension for a stem match");
        Expect(new FileNameQuery("100%_[v2]").Rank("100%_[V2].txt") == 1 &&
            new FileNameQuery("100%_[v2]").Rank("100xxv.txt") == -1 &&
            new FileNameQuery("*.txt").Rank("draft.txt") == -1 &&
            new FileNameQuery("nd").Rank("年度.txt") == -1,
            "file search treats query punctuation literally and does not expand pinyin");
        var order = SearchNameOrderComparer.Instance;
        var folded = new FileNameQuery("report");
        Expect(folded.RankEntry("file.txt", out var miss) == -1 && miss == null &&
            folded.RankEntry("Report2.txt", out var direct) == 2 && direct == null &&
            folded.RankEntry("Ｒｅｐｏｒｔ.txt", out var retained) == 1 && retained == "Ｒｅｐｏｒｔ.txt",
            "ASCII entries can be ranked in place and normalized matches keep the original spelling");
        Expect(order.Compare("文件2.txt", "文件10.txt") < 0 && order.Compare("file2", "file02") == 0 &&
            order.Compare("x99999999999999999999", "x100000000000000000000") < 0 &&
            order.Compare("a2", "a2b") < 0 && order.Compare("a2b", "a2") > 0,
            "Lertaro natural filename ordering handles long numbers, leading zeros and prefixes");
    }
}
