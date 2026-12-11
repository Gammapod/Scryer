using System.Text.RegularExpressions;
using System.Text;

namespace Scryer;

public sealed record SnippetSpan(int Start, int End);
public sealed record SnippetResult(string Text, bool Fallback, IReadOnlyList<SnippetSpan> Spans, IReadOnlyList<string> Terms);

// Shared deterministic experimental selector presentation.
public static class SnippetPreview
{
    private const string Omitted = "[...]";
    private static readonly HashSet<string> Stopwords = new(StringComparer.Ordinal) {
        "a", "an", "the", "and", "or", "but", "not", "no", "nor", "never", "neither", "without",
        "don", "doesn", "didn", "isn", "aren", "wasn", "weren", "won", "wouldn", "couldn", "shouldn", "cannot",
        "what", "who", "whom", "whose", "which", "where", "when", "why", "how",
        "is", "are", "was", "were", "be", "been", "being", "do", "does", "did",
        "can", "could", "would", "should", "will", "shall", "may", "might",
        "of", "in", "on", "at", "to", "for", "from", "with", "by", "about",
        "as", "it", "its", "this", "that", "these", "those", "tell", "me", "i", "you"
    };
    public static TwoCallRequest Project(string inquiry, TwoCallCandidate[] candidates) => TwoCall.Project(inquiry, candidates);

    public static (TwoCallRequest Request, SnippetResult[] Snippets) Prepare(string inquiry, IReadOnlyList<SearchHit> hits, IKnowledgeSearch search)
    {
        var snippets = hits.Select(h => Build(h.Section.Text, inquiry, search.GetSnippetChunks(h.Section))).ToArray();
        var offers = hits.Select((h, i) => new TwoCallCandidate($"c{i + 1}", h.Section.Title,
            h.Section.Heading, snippets[i].Text, null, h.Section.Aliases)).ToArray();
        return (Project(inquiry, offers), snippets);
    }

    public static string Excerpt(string text, string inquiry) => Build(text, inquiry).Text;

    public static IReadOnlyList<SnippetSpan> Chunks(string text)
    {
        var groups = new List<SnippetSpan>();
        for (var start = 0; start < text.Length;)
        {
            var end = Math.Min(start + 100, text.Length);
            if (end < text.Length && char.IsHighSurrogate(text[end - 1]) && char.IsLowSurrogate(text[end])) end--;
            var sentenceEnd = -1;
            for (var i = start; i < end; i++)
                if ((text[i] is '.' or '!' or '?' or '\n') && (i + 1 == text.Length || char.IsWhiteSpace(text[i + 1])))
                    sentenceEnd = i + 1;
            if (sentenceEnd > start) end = sentenceEnd;
            else if (end < text.Length)
            {
                var space = text.LastIndexOf(' ', end - 1, end - start);
                if (space > start + 50) end = space + 1;
            }
            groups.Add(new(start, end));
            start = end;
        }
        return groups;
    }

    private static IEnumerable<string> Tokens(string text) =>
        Regex.Matches(text.Normalize(NormalizationForm.FormKC), @"[\p{L}\p{M}\p{N}]+")
            .Select(m => m.Value.ToLowerInvariant());

    public static SnippetResult Build(string text, string inquiry, IReadOnlyList<SnippetSpan>? chunks = null)
    {
        var terms = Tokens(inquiry).Where(s => s.Length is > 1 and <= 64 && !Stopwords.Contains(s))
            .Distinct(StringComparer.Ordinal).Take(32).ToArray();
        var termSet = terms.ToHashSet(StringComparer.Ordinal);
        var groups = chunks ?? Chunks(text);
        var ranked = groups.Select(g => {
            var found = Tokens(text[g.Start..g.End]).Where(termSet.Contains).ToArray();
            return (Group: g, Terms: found.Distinct(StringComparer.Ordinal).ToArray(), Count: found.Length);
        }).Where(g => g.Count > 0).OrderByDescending(g => g.Terms.Length)
            .ThenByDescending(g => g.Count).ThenBy(g => g.Group.Start).ToArray();
        if (ranked.Length == 0)
        {
            var prefixChunks = groups.Take(3).ToArray();
            var end = prefixChunks.Length == 0 ? 0 : prefixChunks[^1].End;
            return new(text[..end] + (end < text.Length ? Omitted : ""), true, prefixChunks, []);
        }
        var selected = new List<SnippetSpan>();
        foreach (var match in ranked)
        {
            var proposed = selected.Append(match.Group).OrderBy(g => g.Start).ToArray();
            var length = proposed.Sum(g => g.End - g.Start) +
                Omitted.Length * ((proposed[0].Start > 0 ? 1 : 0) +
                (proposed[^1].End < text.Length ? 1 : 0) +
                Enumerable.Range(1, proposed.Length - 1).Count(i => proposed[i - 1].End < proposed[i].Start));
            if (length <= TwoCall.ExcerptLimit) selected.Add(match.Group);
            if (selected.Count == 3) break;
        }
        var matches = selected.OrderBy(g => g.Start).ToArray();
        var result = "";
        var position = 0;
        foreach (var group in matches)
        {
            if (group.Start > position) result += Omitted;
            result += text[group.Start..group.End];
            position = group.End;
        }
        if (position < text.Length) result += Omitted;
        var matchedTerms = matches.SelectMany(g => Tokens(text[g.Start..g.End]))
            .Where(termSet.Contains).Distinct(StringComparer.Ordinal).ToArray();
        return new(result, false, matches.Select(g => new SnippetSpan(g.Start, g.End)).ToArray(), matchedTerms);
    }
}
