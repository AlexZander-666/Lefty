using System;
using System.Linq;
using Luobi.Screen;
using Luobi.Thought;

namespace Luobi;

internal static partial class Checks
{
    private static int count;
    private static void Expect(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
        Console.WriteLine("PASS " + name);
        ++count;
    }

    private static void Basics()
    {
        var state = new Draft();
        state.Set("今天出发", 4, 0);
        state.Set("今天出发带上材料", 8, 2400);
        var op = state.Propose("wrap");
        Expect(op != null && state.Preview(op) == "今天出发（带上材料）", "pause + parentheses");
        Expect(state.Preview(new Edit(8, 9, "")) == null, "reject stale range");
        state.Set("xx🙂甲🙂yy", 4, 2600);
        Expect(state.Preview(new Edit(4, 1, "乙"), 1) == "…🙂乙🙂…", "bounded preview preserves surrounding emoji");
        state.Set("明天下午三点见", 7, 3000);
        Expect(state.Find("四点", "三点").Any(e => state.Preview(e) == "明天下午四点见"), "replace earlier text");
        Expect(ScreenReader.Suggest("DaVinci Resolve Studio", "dav").Count > 0, "screen suggestions");
        Expect(Draft.SearchUrl("a+b & #中").EndsWith("a%2Bb%20%26%20%23%E4%B8%AD"), "escape query as data");
    }
}
