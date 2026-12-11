using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Scryer;

// Offline probe only. Do not connect this policy to the application.
static class Probe
{
    const int Limit = 500;
    const string Mark = "[truncated]";
    static readonly HashSet<string> Stop = new(("a an and are as at be both by can did do does for from had has have how i in is it just not of on or so that the their there they through to was what when where which who why with would you your this these those its s t came thought").Split(' '));
    static readonly Regex Word = new(@"[\p{L}\p{N}]+", RegexOptions.Compiled);
    static HashSet<string> Terms(string s) => Word.Matches(s.ToLowerInvariant()).Select(m => m.Value).Where(w => w.Length > 1 && !Stop.Contains(w)).ToHashSet();
    static string Safe(string s, int start, int length)
    {
        if (start > 0 && start < s.Length && char.IsLowSurrogate(s[start]) && char.IsHighSurrogate(s[start - 1])) { start++; length--; }
        int end = Math.Min(s.Length, start + Math.Max(length, 0));
        if (end > start && end < s.Length && char.IsHighSurrogate(s[end - 1]) && char.IsLowSurrogate(s[end])) end--;
        return s[start..end];
    }
    // Sentence-like blocks: punctuation followed by whitespace or any line break.
    // Markdown and abbreviations are intentionally not parsed.
    static (string excerpt, bool fallback, int start) Window(string text, string query)
    {
        if (text.Length <= Limit) return (text, true, 0);
        var terms = Terms(query);
        var matches = Word.Matches(text).Cast<Match>().Where(m => terms.Contains(m.Value.ToLowerInvariant())).ToArray();
        if (matches.Length == 0) return (text, true, 0); // actual prefix and marker supplied by production projection
        var starts = new List<int> { 0 };
        foreach (Match m in Regex.Matches(text, @"(?<=[.!?])\s+|\r?\n+"))
            if (m.Index + m.Length < text.Length) starts.Add(m.Index + m.Length);
        // Include hit-centered start for a block longer than the available window.
        starts.AddRange(matches.Select(m => Math.Max(0, m.Index - 160)));
        int best = 0, bestDistinct = -1, bestCount = -1;
        foreach (int start in starts.Distinct().Order())
        {
            int capacity = Limit - (start > 0 ? Mark.Length : 0) - Mark.Length;
            var inside = matches.Where(m => m.Index >= start && m.Index + m.Length <= start + capacity).ToArray();
            int distinct = inside.Select(m => m.Value.ToLowerInvariant()).Distinct().Count();
            if (distinct > bestDistinct || distinct == bestDistinct && inside.Length > bestCount)
                (best, bestDistinct, bestCount) = (start, distinct, inside.Length);
        }
        int cap = Limit - (best > 0 ? Mark.Length : 0) - (best + Limit - (best > 0 ? Mark.Length : 0) < text.Length ? Mark.Length : 0);
        string body = Safe(text, best, cap);
        string result = (best > 0 ? Mark : "") + body + (best + body.Length < text.Length ? Mark : "");
        return (result, false, best);
    }
    // Reserve up to 200 units for the prefix; spend the remainder on one
    // sentence-like block containing query tokens. Mark every omitted interval.
    static (string excerpt, bool combined, bool fragment) Combined(string text, string query)
    {
        if (text.Length <= Limit) return (text, false, false);
        var terms = Terms(query);
        var boundaries = new List<int> { 0 };
        boundaries.AddRange(Regex.Matches(text, @"(?<=[.!?])\s+|\r?\n+")
            .Cast<Match>().Select(m => m.Index + m.Length).Where(i => i < text.Length));
        boundaries.Add(text.Length);
        boundaries = boundaries.Distinct().Order().ToList();
        int prefixEnd = boundaries.Where(i => i > 0 && i <= 200).DefaultIfEmpty(200).Max();
        string prefix = Safe(text, 0, prefixEnd);
        prefixEnd = prefix.Length;
        var matches = Word.Matches(text).Cast<Match>()
            .Where(m => m.Index >= prefixEnd && terms.Contains(m.Value.ToLowerInvariant())).ToArray();
        int bestStart = -1, bestEnd = -1, bestDistinct = 0, bestCount = 0;
        bool bestFragment = false;
        foreach (int start in boundaries.Where(i => i >= prefixEnd && i < text.Length))
        {
            int capacity = Limit - prefix.Length - Mark.Length * 2;
            int end = boundaries.Where(i => i > start && i <= start + capacity).DefaultIfEmpty(start).Max();
            bool fragment = end == start;
            if (fragment) end = start + Safe(text, start, capacity).Length;
            var inside = matches.Where(m => m.Index >= start && m.Index + m.Length <= end).ToArray();
            int distinct = inside.Select(m => m.Value.ToLowerInvariant()).Distinct().Count();
            if (distinct > bestDistinct || distinct == bestDistinct && inside.Length > bestCount)
                (bestStart, bestEnd, bestDistinct, bestCount, bestFragment) = (start, end, distinct, inside.Length, fragment);
        }
        if (bestStart < 0) return (text, false, false);
        string excerpt = prefix + (bestStart > prefixEnd ? Mark : "") + text[bestStart..bestEnd] + (bestEnd < text.Length ? Mark : "");
        return (excerpt, true, bestFragment);
    }
    // Split first, independent of inquiry. Oversized blocks are hard-split.
    static (string excerpt, bool used, int fragments, int selected) Chunks(string text, string query)
    {
        if (text.Length <= Limit) return (text, false, 0, 0);
        var ends = Regex.Matches(text, @"(?<=[.!?])\s+|\r?\n+").Cast<Match>()
            .Select(m => m.Index + m.Length).Where(x => x < text.Length).Append(text.Length).Distinct().Order().ToArray();
        var chunks = new List<(int start, int end, bool fragment)>();
        int pos = 0;
        foreach (int end in ends)
        {
            bool oversized = end - pos > Limit - 2 * Mark.Length;
            while (pos < end)
            {
                int n = Safe(text, pos, Math.Min(end - pos, Limit - 2 * Mark.Length)).Length;
                if (n == 0) throw new Exception("chunk split made no progress");
                chunks.Add((pos, pos + n, oversized));
                pos += n;
            }
        }
        var terms = Terms(query);
        var matches = chunks.Select(c => Word.Matches(text[c.start..c.end]).Cast<Match>()
            .Select(m => m.Value.ToLowerInvariant()).Where(terms.Contains).ToArray()).ToArray();
        var selected = new List<int>();
        string Render(IEnumerable<int> ids)
        {
            var ordered = ids.OrderBy(i => chunks[i].start).ToArray();
            int cursor = 0;
            var result = new System.Text.StringBuilder();
            foreach (int i in ordered)
            {
                var c = chunks[i];
                if (c.start > cursor) result.Append(Mark);
                result.Append(text[c.start..c.end]);
                cursor = c.end;
            }
            if (cursor < text.Length) result.Append(Mark);
            return result.ToString();
        }
        var covered = new HashSet<string>();
        while (true)
        {
            int best = -1, bestNew = -1, bestCount = -1;
            for (int i = 0; i < chunks.Count; i++)
            {
                if (selected.Contains(i) || matches[i].Length == 0 || Render(selected.Append(i)).Length > Limit) continue;
                int novel = matches[i].Distinct().Count(t => !covered.Contains(t));
                if (novel > bestNew || novel == bestNew && matches[i].Length > bestCount)
                    (best, bestNew, bestCount) = (i, novel, matches[i].Length);
            }
            if (best < 0) break;
            selected.Add(best);
            covered.UnionWith(matches[best]);
        }
        if (selected.Count == 0) return (text, false, 0, 0);
        return (Render(selected), true, selected.Count(i => chunks[i].fragment), selected.Count);
    }
    static TwoCallCandidate[] Project(TwoCallCandidate[] offers, int budget)
    {
        var type = typeof(TwoCall).Assembly.GetType("Scryer.ScryContext")!;
        return (TwoCallCandidate[])type.GetMethod("Candidates", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, [offers, budget])!;
    }
    static void Check(bool ok, string name) { if (!ok) throw new Exception("synthetic: " + name); }
    static void Tests()
    {
        var late = new string('x', 600) + "\nThe yuan-ti appear here. " + new string('z', 600);
        var w = Window(late, "Who are yuan-ti?");
        Check(w.excerpt.Contains("yuan-ti") && w.start > 0 && w.excerpt.Length <= 500, "late hyphen");
        Check(Window(new string('x', 600), "who is it").fallback, "stop fallback");
        Check(Window("short", "short").excerpt == "short", "short");
        var unicode = Window(new string('x', 520) + "😀 alpha " + new string('a', 600), "alpha").excerpt;
        Check(unicode.Length <= 500 && !char.IsHighSurrogate(unicode[^1]), "unicode");
        Check(Window(late, "yuan-ti") == Window(late, "yuan-ti"), "deterministic");
        Check(Terms("the yuan-ti").SetEquals(["yuan", "ti"]), "tokenization");
        Check(Window(new string('x', 600) + "\n- **wolves:** here.", "wolves").excerpt.Contains("wolves"), "markdown line");
        Check(Window(new string('x', 600) + " elementals", "elemental").fallback, "no stemming");
        var tail = Window(new string('x', 700) + "\nalpha ends.", "alpha").excerpt;
        Check(tail.EndsWith("alpha ends.") && tail.StartsWith(Mark) && tail.Length <= Limit, "end bound");
        var split = Safe("a😀b", 2, 2);
        Check(split == "b", "surrogate start");
        var c = Combined("First sentence. " + new string('x', 600) + "\nAlpha ends.", "alpha");
        Check(c.combined && c.excerpt.Contains("First sentence.") && c.excerpt.Contains("Alpha ends.") && c.excerpt.Length <= Limit, "combined late sentence");
        Check(!Combined(new string('x', 600), "alpha").combined, "combined fallback");
        Check(Combined("short", "short").excerpt == "short", "combined short");
        Check(Combined(new string('a', 500), "alpha").excerpt.Length == 500, "combined exact limit");
        Check(!Combined(new string('a', 501), "alpha").combined, "combined just over limit fallback");
        var huge = Combined("Intro. " + new string('x', 210) + "\nalpha " + new string('z', 600), "alpha");
        Check(huge.combined && huge.fragment && huge.excerpt.Length <= Limit, "combined oversized sentence");
        var emoji = Combined("Intro. " + new string('x', 210) + "\nalpha " + new string('z', 260) + "😀" + new string('q', 600), "alpha").excerpt;
        Check(emoji.Length <= Limit && !Regex.IsMatch(emoji, @"(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]|[\uD800-\uDBFF](?![\uDC00-\uDFFF])"), "combined surrogate");
        Check(Combined(late, "yuan-ti") == Combined(late, "yuan-ti"), "combined deterministic");
        Check(Chunks("short", "short").excerpt == "short", "chunk short");
        Check(Chunks(new string('x', 500), "x").excerpt.Length == 500, "chunk exact");
        Check(!Chunks(new string('x', 501), "absent").used, "chunk no match fallback");
        var chunk = Chunks(late, "yuan-ti");
        Check(chunk.used && chunk.excerpt.Contains("yuan-ti") && chunk.excerpt.Length <= Limit, "chunk hyphen");
        Check(chunk == Chunks(late, "yuan-ti"), "chunk deterministic");
        var longChunk = Chunks(new string('x', 600) + " alpha " + new string('z', 600), "alpha");
        Check(longChunk.used && longChunk.fragments > 0 && longChunk.excerpt.Contains("alpha"), "chunk long sentence");
        var sur = Chunks(new string('x', 477) + "😀 alpha " + new string('z', 700), "alpha").excerpt;
        Check(!Regex.IsMatch(sur, @"(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]|[\uD800-\uDBFF](?![\uDC00-\uDFFF])"), "chunk surrogate");
        var disjoint = Chunks("alpha. " + new string('x', 600) + "\nbeta.", "alpha beta");
        Check(disjoint.excerpt.Contains("alpha.") && disjoint.excerpt.Contains("beta.") && disjoint.excerpt.Contains(Mark), "chunk disjoint marks");
    }
    static int Count(string text, HashSet<string> terms) => Word.Matches(text.ToLowerInvariant()).Count(m => terms.Contains(m.Value));
    static int Distinct(string text, HashSet<string> terms) => Word.Matches(text.ToLowerInvariant()).Select(m => m.Value).Where(terms.Contains).Distinct().Count();
    static void Main(string[] args)
    {
        Tests();
        if (args.Length != 2) throw new ArgumentException("Usage: query-window <package.sqlite> <queries.json>");
        var search = new SqliteKnowledgeSearch(args[0]);
        var rows = new List<object>();
        foreach (var q in JsonDocument.Parse(File.ReadAllText(args[1])).RootElement.EnumerateArray())
        {
            string id = q.GetProperty("id").GetString()!, inquiry = q.GetProperty("question").GetString()!;
            var hits = TwoCall.Candidates(inquiry, search.Search(inquiry));
            var windows = hits.Select(h => Window(h.Section.Text, inquiry)).ToArray();
            var combined = hits.Select(h => Combined(h.Section.Text, inquiry)).ToArray();
            var chunks = hits.Select(h => Chunks(h.Section.Text, inquiry)).ToArray();
            var source = hits.Select((h, i) => new TwoCallCandidate($"c{i+1}", h.Section.Title, h.Section.Heading, h.Section.Text, search.GetArticleContext(h.Section)?.Text, h.Section.Aliases)).ToArray();
            var baseline = Project(source, 80000 - inquiry.Length);
            var alternative = Project(source.Select((c, i) => c with { Excerpt = windows[i].excerpt }).ToArray(), 80000 - inquiry.Length);
            var third = Project(source.Select((c, i) => c with { Excerpt = combined[i].excerpt }).ToArray(), 80000 - inquiry.Length);
            var fourth = Project(source.Select((c, i) => c with { Excerpt = chunks[i].excerpt }).ToArray(), 80000 - inquiry.Length);
            var terms = Terms(inquiry);
            for (int i = 0; i < hits.Count; i++)
            {
                var a = baseline[i].Excerpt; var b = alternative[i].Excerpt;
                var c = third[i].Excerpt;
                var d = fourth[i].Excerpt;
                Check(c.Length <= Limit, "projected combined bound");
                Check(d.Length <= Limit, "projected chunk bound");
                rows.Add(new { id, index = i+1, path = hits[i].Section.Path, heading = hits[i].Section.Heading,
                    fullLength = hits[i].Section.Text.Length, start = windows[i].start, fallback = windows[i].fallback,
                    combinedUsed = combined[i].combined, fragment = combined[i].fragment,
                    prefixLength = a.Length, windowLength = b.Length, prefixDistinct = Distinct(a, terms), windowDistinct = Distinct(b, terms),
                    combinedLength = c.Length, combinedDistinct = Distinct(c, terms), combinedCount = Count(c, terms),
                    chunkLength = d.Length, chunkDistinct = Distinct(d, terms), chunkCount = Count(d, terms),
                    chunkUsed = chunks[i].used, chunkFragments = chunks[i].fragments, chunkSelected = chunks[i].selected,
                    prefixCount = Count(a, terms), windowCount = Count(b, terms),
                    introductionSame = baseline[i].Context == alternative[i].Context && baseline[i].Context == third[i].Context && baseline[i].Context == fourth[i].Context,
                    baseline = a, window = b, combined = c, chunk = d, full = hits[i].Section.Text, introduction = baseline[i].Context });
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(rows));
    }
}
