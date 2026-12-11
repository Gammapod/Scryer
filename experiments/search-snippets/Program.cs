using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Scryer;

// Disposable offline experiment; never used by the application.
static class Probe
{
    const int Limit = 500, GroupSize = 230;
    const string Mark = "[truncated]";
    static readonly HashSet<string> Stop = new(("a an and are as at be both by can did do does for from had has have how i in is it just not of on or so that the their there they through to was what when where which who why with would you your this these those its s t came thought").Split(' '));
    static readonly Regex Word = new(@"[\p{L}\p{N}]+", RegexOptions.Compiled);
    static HashSet<string> Terms(string s) => Word.Matches(s.ToLowerInvariant()).Select(m => m.Value).Where(w => w.Length > 1 && !Stop.Contains(w)).ToHashSet();
    record Chunk(int Start, int End, bool Fragment);
    record Result(string Text, Chunk[] Chunks, string Mode);

    static int SafeEnd(string text, int start, int end)
    {
        end = Math.Min(end, text.Length);
        if (end > start && end < text.Length && char.IsHighSurrogate(text[end - 1]) && char.IsLowSurrogate(text[end])) end--;
        return end;
    }
    static List<Chunk> Segment(string text)
    {
        var ends = Regex.Matches(text, @"(?<=[.!?])\s+|\r?\n+").Cast<Match>()
            .Select(m => m.Index + m.Length).Where(i => i < text.Length).Append(text.Length).Distinct().Order().ToArray();
        var pieces = new List<Chunk>();
        int pos = 0;
        foreach (int end in ends)
        {
            bool fragment = end - pos > GroupSize;
            while (pos < end)
            {
                int next = SafeEnd(text, pos, Math.Min(end, pos + GroupSize));
                if (next <= pos) throw new Exception("segmentation made no progress");
                pieces.Add(new(pos, next, fragment)); pos = next;
            }
        }
        // Pack consecutive whole sentence-like pieces independently of query.
        var groups = new List<Chunk>();
        foreach (var p in pieces)
        {
            if (groups.Count > 0 && !groups[^1].Fragment && !p.Fragment && p.End - groups[^1].Start <= GroupSize)
                groups[^1] = groups[^1] with { End = p.End };
            else groups.Add(p);
        }
        return groups;
    }
    static string Render(string text, Chunk[] chunks)
    {
        var b = new StringBuilder(); int cursor = 0;
        for (int i = 0; i < chunks.Length; i++)
        {
            var c = chunks[i];
            if (c.Start > cursor) b.Append(Mark);
            b.Append($"[chunk {i + 1}] ").Append(text[c.Start..c.End]);
            cursor = c.End;
        }
        if (cursor < text.Length) b.Append(Mark);
        return b.ToString();
    }
    static Result Select(string text, string query, int maxChunks)
    {
        if (text.Length <= Limit) return new(text, [new(0, text.Length, false)], "full");
        var terms = Terms(query);
        var chunks = Segment(text);
        var matches = chunks.Select(c => Word.Matches(text[c.Start..c.End].ToLowerInvariant())
            .Select(m => m.Value).Where(terms.Contains).ToArray()).ToArray();
        int bestDistinct = 0, bestCount = 0;
        Chunk[] best = [];
        void Consider(int i, int j)
        {
            var ids = j < 0 ? new[] { i } : new[] { i, j };
            if (ids.Any(k => matches[k].Length == 0)) return;
            var chosen = ids.Select(k => chunks[k]).ToArray();
            if (Render(text, chosen).Length > Limit) return;
            var tokens = ids.SelectMany(k => matches[k]).ToArray();
            int distinct = tokens.Distinct().Count();
            if (distinct > bestDistinct || distinct == bestDistinct && tokens.Length > bestCount)
                (bestDistinct, bestCount, best) = (distinct, tokens.Length, chosen);
        }
        for (int i = 0; i < chunks.Count; i++)
        {
            Consider(i, -1);
            if (maxChunks == 2) for (int j = i + 1; j < chunks.Count; j++) Consider(i, j);
        }
        return best.Length == 0 ? new(text, [], "prefix-fallback") : new(Render(text, best), best, "chunks");
    }
    static TwoCallCandidate[] Project(TwoCallCandidate[] offers, int budget) =>
        (TwoCallCandidate[])typeof(TwoCall).Assembly.GetType("Scryer.ScryContext")!.GetMethod("Candidates", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, [offers, budget])!;
    static void Check(bool ok, string name) { if (!ok) throw new Exception("synthetic: " + name); }
    static void Tests()
    {
        Check(Terms("the yuan-ti").SetEquals(["yuan", "ti"]), "hyphen");
        Check(Select("short.", "short", 2).Text == "short.", "short");
        Check(Select(new string('x', 500), "x", 1).Mode == "full", "exact");
        Check(Select(new string('x', 501), "absent", 2).Mode == "prefix-fallback", "no match");
        string text = "Alpha first. Beta follows!\n- **Gamma:** item?\n" + new string('z', 500) + "\nDelta end.";
        var seg = Segment(text);
        Check(seg[0].Start == 0 && seg[^1].End == text.Length && seg.Zip(seg.Skip(1)).All(p => p.First.End == p.Second.Start), "partition");
        Check(text[seg[0].Start..seg[0].End].Contains("Beta follows") && text[seg[0].Start..seg[0].End].Contains("**Gamma:**"), "punctuation markdown grouping");
        Check(seg.Any(c => c.Fragment), "long sentence");
        var r = Select(text, "alpha delta", 2);
        Check(r.Chunks.Length == 2 && r.Text.Contains("[chunk 1]") && r.Text.Contains("[chunk 2]") && r.Text.Contains(Mark), "two explicit disjoint");
        Check(r.Text == Render(text, r.Chunks) && r.Chunks[0].End <= r.Chunks[1].Start, "no invented adjacency");
        Check(r.Text == Select(text, "alpha delta", 2).Text, "deterministic");
        Check(Select(text, "alpha delta", 1).Chunks.Length == 1, "one limit");
        string unicode = new string('x', 229) + "😀 alpha. " + new string('y', 600);
        var u = Select(unicode, "alpha", 2);
        Check(u.Text.Length <= Limit && !Regex.IsMatch(u.Text, @"(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]|[\uD800-\uDBFF](?![\uDC00-\uDFFF])"), "surrogates");
        string duplicate = "Alpha one. " + new string('x', 300) + "\nAlpha one. " + new string('y', 300);
        Check(Select(duplicate, "alpha", 1).Chunks[0].Start == 0, "duplicate earliest");
        Check(Select(new string('x', 600) + "\nyuan-ti appears.", "yuan-ti", 1).Text.Contains("yuan-ti"), "hyphen selection");
        Check(r.Text.Length <= Limit && Select(text, "alpha delta", 1).Text.Length <= Limit, "budgets");
    }
    static int Count(string text, HashSet<string> terms) => Word.Matches(text.ToLowerInvariant()).Count(m => terms.Contains(m.Value));
    static int Distinct(string text, HashSet<string> terms) => Word.Matches(text.ToLowerInvariant()).Select(m => m.Value).Where(terms.Contains).Distinct().Count();
    static void Main(string[] args)
    {
        Tests();
        if (args.Length != 2) throw new ArgumentException("Usage: search-snippets <package.sqlite> <queries.json>");
        var search = new SqliteKnowledgeSearch(args[0]);
        var rows = new List<object>();
        foreach (var q in JsonDocument.Parse(File.ReadAllText(args[1])).RootElement.EnumerateArray())
        {
            string id = q.GetProperty("id").GetString()!, inquiry = q.GetProperty("question").GetString()!;
            var hits = TwoCall.Candidates(inquiry, search.Search(inquiry));
            var one = hits.Select(h => Select(h.Section.Text, inquiry, 1)).ToArray();
            var two = hits.Select(h => Select(h.Section.Text, inquiry, 2)).ToArray();
            var source = hits.Select((h, i) => new TwoCallCandidate($"c{i+1}", h.Section.Title, h.Section.Heading, h.Section.Text, search.GetArticleContext(h.Section)?.Text, h.Section.Aliases)).ToArray();
            var baseline = Project(source, 80000 - inquiry.Length);
            var a = Project(source.Select((c, i) => c with { Excerpt = one[i].Text }).ToArray(), 80000 - inquiry.Length);
            var b = Project(source.Select((c, i) => c with { Excerpt = two[i].Text }).ToArray(), 80000 - inquiry.Length);
            var terms = Terms(inquiry);
            for (int i = 0; i < hits.Count; i++)
            {
                Check(baseline[i].Excerpt.Length <= Limit && a[i].Excerpt.Length <= Limit && b[i].Excerpt.Length <= Limit, "projected bounds");
                rows.Add(new { id, index = i + 1, title = hits[i].Section.Title, heading = hits[i].Section.Heading, path = hits[i].Section.Path,
                    full = hits[i].Section.Text, introduction = baseline[i].Context,
                    introductionSame = baseline[i].Context == a[i].Context && baseline[i].Context == b[i].Context,
                    prefix = baseline[i].Excerpt, one = a[i].Excerpt, two = b[i].Excerpt,
                    oneMode = one[i].Mode, twoMode = two[i].Mode, oneBounds = one[i].Chunks, twoBounds = two[i].Chunks,
                    prefixDistinct = Distinct(baseline[i].Excerpt, terms), oneDistinct = Distinct(a[i].Excerpt, terms), twoDistinct = Distinct(b[i].Excerpt, terms),
                    prefixCount = Count(baseline[i].Excerpt, terms), oneCount = Count(a[i].Excerpt, terms), twoCount = Count(b[i].Excerpt, terms) });
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(rows));
    }
}
