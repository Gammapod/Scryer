namespace Scryer;

// The selector sees only untrusted search-result labels, never paths or bodies.
public sealed record StartCandidate(string Handle, string Title, string Heading);
public sealed record StartSelectionRequest(string Inquiry, IReadOnlyList<StartCandidate> Candidates);
public interface IStartSelector
{
    IReadOnlyList<string> Select(StartSelectionRequest request);
}

public interface IStartSelectionLookup
{
    string LookupSelectedEdgeWalk(string inquiry, bool deep, Action<string> trace,
        Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace);
}

public static class StartSelection
{
    public const int CandidateLimit = 20;

    public static SearchHit[] Choose(string inquiry, IReadOnlyList<SearchHit> hits, IStartSelector selector,
        Action<string>? trace = null)
    {
        if (inquiry.Length > EdgeWalk.MaxInquiry)
            throw new ScryException("Starting selection inquiry exceeds the 2,000 character limit.");
        var candidates = hits.Take(CandidateLimit).ToArray();
        var offers = candidates.Select((hit, index) => new StartCandidate($"s{index + 1}",
            hit.Section.Title, hit.Section.Heading)).ToArray();
        if (offers.Any(o => o.Title.Length > EdgeWalk.MaxField || o.Heading.Length > EdgeWalk.MaxField))
            throw new ScryException("Starting selection candidate field exceeds the limit.");
        if (trace is not null)
            foreach (var offer in offers)
                trace($"research start-offer={offer.Handle} title={System.Text.Json.JsonSerializer.Serialize(offer.Title)} heading={System.Text.Json.JsonSerializer.Serialize(offer.Heading)}");
        var choices = selector.Select(new(inquiry, offers));
        if (choices is null || choices.Count > ScryWorkflow.EvidenceLimit ||
            choices.Any(choice => choice is null || !offers.Any(offer => offer.Handle == choice)) ||
            choices.Distinct(StringComparer.Ordinal).Count() != choices.Count)
            throw new ScryException("Starting selection returned unavailable or duplicate handles.");
        if (trace is not null)
            foreach (var choice in choices) trace($"research start-selected={choice}");
        return choices.Select(choice => candidates[Array.FindIndex(offers, offer => offer.Handle == choice)]).ToArray();
    }
}
