using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Luobi;

internal static class PinyinLexicon
{
    internal readonly record struct Candidate(string Text, int Used);
    private readonly record struct Word(string Text, string Spelling, string Initials, int Cost);
    private static readonly Lazy<List<Word>[]> Words = new(Load);

    // See Lexicon/README.md for source, license and the offline conversion.
    private static List<Word>[] Load()
    {
        var buckets = Enumerable.Range(0, 26).Select(_ => new List<Word>()).ToArray();
        buckets['z' - 'a'].Add(new Word("纸波纹", "zhi'bo'wen", "zbw", 1000));
        buckets['l' - 'a'].Add(new Word("落笔", "luo'bi", "lb", 1000));
        using var resource = typeof(PinyinLexicon).Assembly.GetManifestResourceStream("Luobi.pinyin.gz")
            ?? throw new InvalidDataException("缺少拼音词库。");
        using var reader = new StreamReader(new GZipStream(resource, CompressionMode.Decompress));
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#')) continue;
            var fields = line.Split(' ');
            var spelling = fields[1];
            var initials = new string(spelling.Split('\'').Select(s => s[0]).ToArray());
            buckets[spelling[0] - 'a'].Add(new Word(fields[0], spelling, initials,
                int.Parse(fields[2], CultureInfo.InvariantCulture)));
        }
        return buckets;
    }

    // Apostrophes are optional in input, but any explicit boundary must agree
    // with the written syllables. A negative result means an unfinished word.
    private static int Match(ReadOnlySpan<char> input, string spelling)
    {
        int used = 0;
        foreach (char c in spelling)
        {
            if (used == input.Length) return -1;
            if (c == '\'' && input[used] != c) continue;
            if (input[used++] != c) return 0;
        }
        return used < input.Length && input[used] == '\'' ? used + 1 : used;
    }

    internal static List<Candidate> Find(string input)
    {
        if (input.Length is 0 or > 48) return new();
        input = input.ToLowerInvariant().Replace('ü', 'v');
        if (input[0] == '\'' || input.Any(c => c is not (>= 'a' and <= 'z' or '\''))) return new();
        var exact = new List<Candidate>();
        var initials = new List<Candidate>();
        var completions = new List<Candidate>();
        var parts = new List<Candidate>();
        // Lowest sum of negative log frequencies gives one whole-phrase guess.
        // Shorter matches stay selectable for correcting individual words.
        int n = input.Length;
        var cost = new int[n + 1];
        var phrase = new string[n + 1];
        for (int start = n - 1; start >= 0; --start)
        {
            cost[start] = int.MaxValue;
            if (input[start] == '\'') continue;
            foreach (var word in Words.Value[input[start] - 'a'])
            {
                int used = Match(input.AsSpan(start), word.Spelling);
                if (start == 0)
                {
                    if (used == n && n > 1) exact.Add(new Candidate(word.Text, n));
                    else if (word.Initials == input) initials.Add(new Candidate(word.Text, n));
                    else if (used < 0 && completions.Count < 6) completions.Add(new Candidate(word.Text, n));
                    else if (used > 0) parts.Add(new Candidate(word.Text, used));
                }
                if (used <= 0 || cost[start + used] == int.MaxValue) continue;
                int total = cost[start + used] + word.Cost;
                if (total >= cost[start]) continue;
                cost[start] = total;
                phrase[start] = word.Text + phrase[start + used];
            }
        }
        if (n > 1 && exact.Count == 0 && phrase[0] != null) exact.Add(new Candidate(phrase[0], n));
        return exact.Concat(initials).Concat(completions).Concat(parts.OrderByDescending(c => c.Used))
            .DistinctBy(c => c.Text).ToList();
    }
}
