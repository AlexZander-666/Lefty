using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Luobi;

internal static partial class Checks
{
    private static void PhoneticChecks()
    {
        static string First(string keys) => PinyinLexicon.Find(keys).First().Text;
        Expect(First("nihao") == "你好" && First("nh") == "你好" &&
            First("srf") == "输入法" && First("zhibowen") == "纸波纹", "pinyin and initials use offline words");
        Expect(First("xi'an") == "西安" && First("nü") == "女" &&
            PinyinLexicon.Find("lvxing").Take(6).Any(c => c.Text == "旅行"),
            "pinyin syllable boundary and umlaut");
        Expect(First("nihaoshijie") == "你好世界" && First("jintianxiawusandiankaihui") == "今天下午三点开会",
            "pinyin sentence composed from dictionary words");
        var ni = PinyinLexicon.Find("ni");
        Expect(First("n") == "你" && ni.Count > 12 && ni.First().Text == "你" &&
            ni.DistinctBy(c => c.Text).Count() == ni.Count,
            "single character ranked candidates are unique");
        Expect(PinyinLexicon.Find("").Count == 0 && PinyinLexicon.Find("n1").Count == 0 &&
            PinyinLexicon.Find(new string('x', 100)).Count == 0, "reject invalid pinyin and bound work");

        var pad = new Phonetic();
        pad.Composition.Text = "jintianxiawusandiankaihui";
        Expect(pad.Guide.Text.Contains("今天下午三点开会"), "preview full sentence on narrow layouts");
        string output = "";
        pad.Accepted += text => output += text;
        bool Press(Key key) => pad.Handle(key, ModifierKeys.None);
        pad.Composition.Text = "ni";
        Expect(Press(Key.PageDown) && Press(Key.D2) && output == ni[7].Text && pad.Composition.Text == "",
            "select by number on second page");
        output = "";
        pad.Composition.Text = "nihao";
        Expect(Press(Key.Space) && output == "你好", "space accepts first word");
        pad.Composition.Text = "shijie";
        ((Button)pad.ChoiceGrid.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expect(output == "你好世界" && Press(Key.OemPeriod) && output == "你好世界。", "continuous mouse and punctuation input");
        pad.Composition.Text = "nihaoshijie";
        int index = PinyinLexicon.Find(pad.Composition.Text).FindIndex(c => c.Text == "你好");
        Expect(index is >= 0 and < 6 && Press(Key.D1 + index) && pad.Composition.Text == "shijie",
            "choosing a prefix retains the unconverted tail");
        Expect(!pad.Handle(Key.Enter, ModifierKeys.Control) && pad.ClearComposition() && !pad.ClearComposition(),
            "modified shortcuts bypass composition and escape cancels once");
        pad.Composition.Text = "foo";
        Expect(Press(Key.Enter) && output.EndsWith("foo"), "enter commits literal spelling");
        pad.Composition.Text = "zhongguo";
        pad.Reset();
        Expect(pad.Composition.Text == "" && pad.ChoiceGrid.Children.Count == 0 &&
            !pad.Composition.CanUndo, "reset forgets spelling, undo and candidates");
        pad.Resources["English"] = true;
        pad.Reset();
        Expect(pad.Example.Text == "Pinyin or initials" && pad.Guide.Text.Contains("Try nihao"), "English pinyin placeholder");
        pad.Composition.Text = "n1";
        Expect(pad.Guide.Text.Contains("No candidates"), "English empty candidate guidance");
        pad.Composition.Text = "nihao";
        Expect(pad.Guide.Text.Contains("Space") && Press(Key.Space) && output.EndsWith("你好"),
            "English pinyin controls preserve the selected Chinese candidate");
    }
}
