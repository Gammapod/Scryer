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
            var source = hits.Select((h, i) => new TwoCallCandidate($"c{i+1}", h.Section.Title, h.Section.Heading, h.Section.Text, search.GetArticleContext(h.Section)?.Text, h.Section.Aliases)).ToArray();
            var baseline = Project(source, 80000 - inquiry.Length);
            var alternative = Project(source.Select((c, i) => c with { Excerpt = windows[i].excerpt }).ToArray(), 80000 - inquiry.Length);
            var terms = Terms(inquiry);
            for (int i = 0; i < hits.Count; i++)
            {
                var a = baseline[i].Excerpt; var b = alternative[i].Excerpt;
                rows.Add(new { id, index = i+1, path = hits[i].Section.Path, heading = hits[i].Section.Heading,
                    fullLength = hits[i].Section.Text.Length, start = windows[i].start, fallback = windows[i].fallback,
                    prefixLength = a.Length, windowLength = b.Length, prefixDistinct = Distinct(a, terms), windowDistinct = Distinct(b, terms),
                    prefixCount = Count(a, terms), windowCount = Count(b, terms),
                    introductionSame = baseline[i].Context == alternative[i].Context,
                    baseline = a, window = b, introduction = baseline[i].Context });
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(rows));
    }
}
