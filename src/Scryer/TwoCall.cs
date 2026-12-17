using System.Text.Json;
using System.Text.RegularExpressions;

namespace Scryer;

public sealed record TwoCallCandidate(string Handle, string Title, string Heading, string Excerpt, string? Context, string[] Aliases)
{
    public string Origin { get; init; } = "search";
    public bool IsPrimaryRecord { get; init; }
}
public sealed record SelectorQuery(string Kind, string Query, string? Response = null);
public sealed record TwoCallRequest(string Inquiry, IReadOnlyList<TwoCallCandidate> Candidates, IReadOnlyList<SelectorQuery>? RecentQueries = null);
public interface ITwoCallSelector
{
    IReadOnlyList<string> SelectTwoCall(TwoCallRequest request);
}

internal sealed record TwoCallAugury(SearchHit[] Candidates, CompositionEvidence?[] Contexts, LocalEvidence[] Historical,
    TwoCallCandidate[] OriginalOffers, TwoCallRequest? Request, TwoCallCandidate[] Offers)
{
    public static TwoCallAugury Prepare(string inquiry, IReadOnlyList<SearchHit> ranked, IKnowledgeSearch search,
        bool snippets, IReadOnlyList<SessionExchange> history, IReadOnlyList<LocalEvidence> pastEvidence, Action<string> trace, Action<object>? researchTrace)
    {
        var candidates = new List<SearchHit>();
        foreach (var hit in TwoCall.Candidates(inquiry, ranked, researchTrace is null ? null : (rank, hit, kind, matched) =>
            researchTrace(new { @event = "promotion", rank, path = hit.Section.Path, kind, matched })))
            if (!candidates.Any(existing => existing.Section.Path == hit.Section.Path &&
                existing.Section.IsPrimaryRecord == hit.Section.IsPrimaryRecord &&
                existing.Section.RecordId == hit.Section.RecordId && existing.Section.Frontmatter == hit.Section.Frontmatter &&
                existing.Section.Title == hit.Section.Title && existing.Section.Heading == hit.Section.Heading &&
                existing.Section.Text == hit.Section.Text && existing.Section.Aliases.SequenceEqual(hit.Section.Aliases) &&
                existing.Section.Links.SequenceEqual(hit.Section.Links)))
                candidates.Add(hit);
        var fresh = candidates.ToArray();
        // Exact duplicates only: provenance, record status and aliases all participate.
        var historical = new List<LocalEvidence>();
        foreach (var item in pastEvidence)
            if (!(item.Path is not null && fresh.Any(h => h.Section.Path == item.Path &&
                h.Section.IsPrimaryRecord == item.IsPrimaryRecord &&
                h.Section.Title == item.Evidence.Title && h.Section.Heading == item.Evidence.Heading &&
                h.Section.Text == item.Evidence.Text && item.Evidence.Aliases is not null &&
                h.Section.Aliases.SequenceEqual(item.Evidence.Aliases))) &&
                !historical.Any(e => e.Path == item.Path && e.IsPrimaryRecord == item.IsPrimaryRecord &&
                e.Evidence.Title == item.Evidence.Title && e.Evidence.Heading == item.Evidence.Heading &&
                e.Evidence.Text == item.Evidence.Text &&
                (e.Evidence.Aliases is null ? item.Evidence.Aliases is null :
                    item.Evidence.Aliases is not null && e.Evidence.Aliases.SequenceEqual(item.Evidence.Aliases))))
                historical.Add(item);
        trace($"state=assess candidates={fresh.Length + historical.Count}");
        trace($"candidates search={fresh.Length} recent={historical.Count}");
        if (fresh.Length + historical.Count == 0) return new(fresh, [], [], [], null, []);
        var contexts = fresh.Select(h => search.GetArticleContext(h.Section)).ToArray();
        var offers = fresh.Select((h, i) => {
            var introduction = contexts[i];
            return new TwoCallCandidate($"c{i + 1}", h.Section.Title,
                h.Section.Heading, h.Section.Text, introduction?.Text, h.Section.Aliases) { IsPrimaryRecord = h.Section.IsPrimaryRecord };
        }).ToArray();
        var originalOffers = offers;
        if (snippets)
        {
            var prepared = SnippetPreview.Prepare(inquiry, fresh);
            originalOffers = originalOffers.Select((offer, i) => offer with { Excerpt = prepared.Snippets[i].Text, Context = null }).ToArray();
        }
        originalOffers = originalOffers.Concat(historical.Select((item, i) => new TwoCallCandidate(
            $"c{fresh.Length + i + 1}", item.Evidence.Title, item.Evidence.Heading,
            snippets ? SnippetPreview.Excerpt(item.Evidence.Text, inquiry) : item.Evidence.Text,
            null, item.Evidence.Aliases ?? []) { Origin = "recent", IsPrimaryRecord = item.IsPrimaryRecord })).ToArray();
        var request = TwoCall.Project(inquiry, originalOffers, history.Count == 0 ? null : history);
        return new(fresh, contexts, historical.ToArray(), originalOffers, request, request.Candidates.ToArray());
    }

    public void ValidateSelection(IReadOnlyList<string> selected)
    {
        if (selected is null || selected.Count > ScryWorkflow.EvidenceLimit ||
            selected.Any(choice => choice is null || !Offers.Any(o => o.Handle == choice)) ||
            selected.Distinct(StringComparer.Ordinal).Count() != selected.Count)
            throw new ScryException("Two-call selection returned unavailable or duplicate handles.");
    }

    public int[] SelectedIndexes(IReadOnlyList<string> selected) =>
        selected.Select(choice => Array.FindIndex(Offers, o => o.Handle == choice)).ToArray();
}

public static class TwoCall
{
    public const int CandidateLimit = 20, ExcerptLimit = 500, ContextLimit = 4000;
    public static string Instructions => PromptFiles.Read("scry-selection.md").TrimEnd('\r', '\n');
    public static object Schema => StartSelectionProtocol.Schema;
    public static TwoCallRequest Project(string inquiry, TwoCallCandidate[] candidates, IReadOnlyList<SessionExchange>? history = null)
    {
        static string Limit(string value, int max)
        {
            const string marker = "[truncated]";
            if (value.Length <= max) return value;
            var length = max - marker.Length;
            if (length > 0 && char.IsHighSurrogate(value[length - 1]) && char.IsLowSurrogate(value[length])) length--;
            return value[..length] + marker;
        }
        var limited = history?.Select(e => new SessionExchange(Limit(e.Kind, 32), Limit(e.Query, 2000),
            e.Kind == "scry" ? Limit(e.Response, 3000) : "")).ToArray();
        var fitted = limited is null ? null : ScryContext.History(limited, Math.Min(60000, EdgeWalk.MaxContext - inquiry.Length));
        var recent = fitted?.Select((e, i) => new SelectorQuery(e.Kind, e.Query,
            history![i].Kind == "scry" ? e.Response : null)).ToArray();
        var remaining = EdgeWalk.MaxContext - inquiry.Length - (recent?.Sum(e => e.Kind.Length + e.Query.Length + (e.Response?.Length ?? 0)) ?? 0);
        return new(inquiry, ScryContext.Candidates(candidates, remaining), recent);
    }
    public static string Input(TwoCallRequest request) => request.RecentQueries is null ? JsonSerializer.Serialize(new {
        inquiry = request.Inquiry,
        interface_context = InterfaceContext.GreetingContext,
        knowledge_candidates = ProjectCandidates(request.Candidates, false),
        record_candidates = ProjectCandidates(request.Candidates, true)
    }) : JsonSerializer.Serialize(new {
        inquiry = request.Inquiry,
        interface_context = InterfaceContext.GreetingContext,
        recent_queries = request.RecentQueries.Select(e => e.Response is null
            ? (object)new { kind = e.Kind, query = e.Query }
            : new { kind = e.Kind, query = e.Query, response = e.Response }),
        knowledge_candidates = ProjectCandidates(request.Candidates, false),
        record_candidates = ProjectCandidates(request.Candidates, true)
    });
    private static object[] ProjectCandidates(IReadOnlyList<TwoCallCandidate> candidates, bool records) =>
        candidates.Where(c => c.IsPrimaryRecord == records).Select(c => (object)new {
            handle = c.Handle, origin = c.Origin, title = c.Title, heading = c.Heading, excerpt = c.Excerpt,
            article_introduction = c.Context, aliases = c.Aliases
        }).ToArray();
    public static IReadOnlyList<string> Parse(string content) => StartSelectionProtocol.Parse(content);
    public static IReadOnlyList<SearchHit> Candidates(string inquiry, IReadOnlyList<SearchHit> hits,
        Action<int, SearchHit, string, string>? promotion = null)
    {
        var ranked = hits.Take(50).ToArray();
        var result = ranked.Take(12).ToList();
        var paths = result.Select(h => h.Section.Path).ToHashSet(StringComparer.Ordinal);
        var words = Regex.Matches(inquiry, @"[\p{L}\p{N}]+").Select(m => m.Value).ToArray();
        bool Matches(string name)
        {
            var subject = Regex.Matches(name, @"[\p{L}\p{N}]+").Select(m => m.Value).ToArray();
            return subject.Length > 0 && subject.Any(w => w.Length > 1) &&
                Enumerable.Range(0, Math.Max(0, words.Length - subject.Length + 1))
                    .Any(i => subject.Select((w, j) => string.Equals(w, words[i + j], StringComparison.OrdinalIgnoreCase)).All(x => x));
        }
        var promoted = 0;
        foreach (var (hit, index) in ranked.Select((hit, index) => (hit, index)).Skip(12))
        {
            if (promoted == 4) break;
            if (paths.Contains(hit.Section.Path)) continue;
            var titleMatch = Matches(hit.Section.Title);
            var alias = titleMatch ? null : hit.Section.Aliases.FirstOrDefault(Matches);
            if (titleMatch || alias is not null)
            {
                result.Add(hit);
                paths.Add(hit.Section.Path);
                promoted++;
                promotion?.Invoke(index + 1, hit, titleMatch ? "title" : "alias", titleMatch ? hit.Section.Title : alias!);
            }
        }
        foreach (var hit in ranked.Skip(12))
        {
            if (result.Count == CandidateLimit) break;
            if (!result.Contains(hit)) result.Add(hit);
        }
        return result;
    }
    public static string Excerpt(string text)
    {
        if (text.Length <= ExcerptLimit) return text;
        var length = ExcerptLimit;
        if (char.IsHighSurrogate(text[length - 1]) && char.IsLowSurrogate(text[length])) length--;
        return text[..length];
    }
}
