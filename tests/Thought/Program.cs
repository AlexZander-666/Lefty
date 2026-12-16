using System;
using System.Linq;
using Luobi.Thought;

int checks = 0;
void Check(bool pass, string name)
{
    if (!pass) throw new Exception("Failed: " + name);
    checks++;
}

var engine = new ThoughtEngine();
long t = (long)int.MaxValue + Environment.TickCount64;
void See(string text, long delta = 10, int? caret = null) =>
    engine.Observe(text, caret ?? text.Length, t += delta);

Check(engine.Propose("trim") is null && engine.Find("四点").Count == 0, "empty");
See("把资料带上");
See("把资料带上", 1000, 2);
See("把资料带上明天开会", 100);
Check(engine.Propose("comma") == new Edit(5, 0, "，"), "pause is measured between changes");
Check(engine.Propose("trim") == new Edit(5, 4, ""), "last group");
Check(engine.Propose("wrap") == new Edit(5, 4, "（明天开会）"), "preview leaves draft alone");
Check(engine.Propose("unknown") is null, "unknown operation");

See("把资料带上，明天开会");
Check(engine.Propose("comma") is null, "avoid duplicate punctuation");
See("把资料带上，明天开会。");
Check(engine.Propose("wrap") == new Edit(6, 4, "（明天开会）"), "keep sentence ending");
Check(engine.Propose("trim") == new Edit(6, 5, ""), "remove trailing punctuation with group");
See("第一段\r\n第二段");
Check(engine.Propose("wrap") == new Edit(5, 3, "（第二段）"), "CRLF");
See("第一段\r\n第二段\n");
Check(engine.Propose("trim") is null, "blank last line");

See("上午三点开会，三点提醒");
Check(engine.Find("四点").SequenceEqual(new[] {new Edit(2, 2, "四点"), new Edit(7, 2, "四点")}), "all matching times");
Check(engine.Find("四点", "三点").Count == 2, "explicit repeated target");
Check(engine.Find("三点").Count == 0, "skip no-op");
Check(engine.Find("随便").Count == 0, "unknown correction");
See("明天 09:30 开会，14：05 回来，另付 100 元");
Check(engine.Find("16:00").SequenceEqual(new[] {new Edit(3, 5, "16:00"), new Edit(12, 5, "16:00")}), "clock times");
Check(engine.Find("200").SequenceEqual(new[] {new Edit(24, 3, "200")}), "avoid parts of clock");
Check(engine.Propose("wrap") == new Edit(21, 8, "（另付 100 元）"), "wrap last clause");

See("🙂我们");
See("🙂我们明天见", 1000);
See("🙂大家明天见", 1000, 4);
Check(engine.Propose("comma") == new Edit(4, 0, "，"), "middle edit preserves unaffected break");
See("🙂我们明天见", 100, 4);
Check(engine.Propose("trim") == new Edit(4, 3, ""), "undo and observe again");
Check(engine.Find("你们", "我们").Single() == new Edit(2, 2, "你们"), "UTF-16 offsets");
See("");
See("👨");
See("👨‍👩‍👧", 1000);
Check(engine.Propose("comma") is null, "no break within emoji");
Check(engine.Find("🙂", "👩").Count == 0, "no partial grapheme replacement");
See("明天");
See("明天见", 100);
Check(engine.Propose("comma") is null, "no invented pause");

See("");
See("明天12:");
See("明天12:30出发", 1200);
Check(engine.Propose("comma") is null, "no comma inside clock");
Check(engine.Propose("wrap") == new Edit(0, 9, "（明天12:30出发）"), "wrap intact clock");
Check(engine.Propose("trim") == new Edit(0, 9, ""), "trim intact clock");
See("三点一起走，三点一刻出发，三点半回家，十五点十分签到");
Check(engine.Find("四点").SequenceEqual(new[] {
    new Edit(0, 2, "四点"), new Edit(6, 4, "四点"),
    new Edit(13, 3, "四点"), new Edit(19, 5, "四点")
}), "clock suffixes do not consume next word");
See("先走，（别忘了，带伞）。");
Check(engine.Propose("wrap") is null, "do not wrap twice or split a balanced pair");
Check(engine.Propose("trim") == new Edit(3, 9, ""), "keep bracket pair together");
See("一起走， ");
See("一起走， 明天", 1000);
Check(engine.Propose("comma") is null, "no comma after punctuation plus space");
See("嗨 ");
See("嗨 朋友", 1000);
Check(engine.Propose("comma") == new Edit(1, 0, "，"), "punctuate before space");
See("Hello");
See("Hello world", 1000);
Check(engine.Propose("comma", true) == new Edit(5, 0, ","), "English comma before whitespace");
Check(engine.Propose("wrap", true) == new Edit(6, 5, "(world)"), "English parentheses");
See("计划");
See("计划明天", 800);
See("计划明天出发", 800);
Check(engine.Propose("trim") == new Edit(4, 2, ""), "latest pause wins");
See("计划明天");
Check(engine.Propose("trim") == new Edit(2, 2, ""), "previous pause remains after trim");
See("计划明天出发");
Check(engine.Propose("trim") == new Edit(4, 2, ""), "undo after trim restores pause");
See("新计划明天出发", 5000, 1);
Check(engine.Propose("trim") == new Edit(5, 2, ""), "shift pauses past inserted prefix");
See("");
See("计划明天出发");
Check(engine.Propose("comma") is null, "no pauses retained when draft cleared");
See("哈哈哈");
Check(engine.Find("呵呵", "哈哈").Count == 2, "overlapping explicit target");
See("星期一早上开会");
Check(engine.Find("明天").Single() == new Edit(0, 3, "明天"), "weekday");
Check(engine.Find("下午").Single() == new Edit(3, 2, "下午"), "period");
Check(engine.Find("", "开会").Count == 0, "empty correction");
See("价格1,");
See("价格1,200元", 1000);
Check(engine.Propose("comma") is null, "no pause after thousands separator");
Check(engine.Find("500").Single() == new Edit(2, 5, "500"), "one grouped number");
See("共1,234,567.89元");
Check(engine.Find("500").Single() == new Edit(1, 12, "500"), "grouped decimal");
See("1,20 和 3,4567");
Check(engine.Find("500").Select(e => e.Length).SequenceEqual(new[] {1, 2, 1, 4}),
    "do not merge non-three-digit groups");
Check(engine.Propose("wrap") == new Edit(9, 4, "（4567）"), "ordinary list comma");
See("");
See("📆明天", 10, 0);
See("📆明天下午三点见", 1200, 4);
Check(engine.Propose("wrap") == new Edit(4, 5, "（下午三点见）"), "WPF append event still reports old caret");
See("📆明天下午四点见", 20, 6);
See("📆明天下午三点见", 20, 8);
Check(engine.Propose("comma") == new Edit(4, 0, "，"), "WPF replacement and undo preserve pause");
See("明天三点");
See("明天三点十五出发", 1000);
Check(engine.Propose("comma") is null, "spoken minutes stay together");
Check(engine.Find("四点").Single() == new Edit(2, 4, "四点"), "replace whole spoken clock");
See("请访问 https://example.org");
Check(engine.Propose("wrap") == new Edit(0, "请访问 https://example.org".Length, "（请访问 https://example.org）"), "keep simple URL intact");
See(new string('哈', 32767));
Check(engine.Find("呵", "哈哈", 31).SequenceEqual(engine.Find("呵", "哈哈").Take(31)),
    "bounded overlapping matches preserve order and overflow indication");
See("1 2 3 4 5");
Check(engine.Find("6", null, 2).SequenceEqual(engine.Find("6").Take(2)) &&
    engine.Find("6", null, 0).Count == 0, "bounded token matches");
Console.WriteLine($"Thought: {checks} checks passed");
