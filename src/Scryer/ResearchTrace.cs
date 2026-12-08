using System.Globalization;
using System.Text.Json;

namespace Scryer;

// Development-only observation of the production edge-walk loop with a scripted decision.
public static class ResearchTrace
{
    public static void Run(string package, string inquiry, TextWriter output)
    {
        var search = new SqliteKnowledgeSearch(package);
        // Validate v5 relationship tables even when the search produces no matches.
        _ = search.GetEdges("");
        var selected = search.Search(inquiry).Take(ScryWorkflow.EvidenceLimit).ToArray();
        output.WriteLine("OFFLINE SCRIPTED RESEARCH: production edge walk, first offered handle; no model, provider or answer.");
        output.WriteLine($"BUDGET: {EdgeWalk.MaxHops} hops, {EdgeWalk.MaxCalls} decisions, {EdgeWalk.MaxOffers} offers per decision.");
        if (selected.Length == 0)
        {
            output.WriteLine("STOP: no matching sections");
            return;
        }
        for (var i = 0; i < selected.Length; i++)
        {
            var hit = selected[i];
            output.WriteLine($"START {i + 1}: path={JsonSerializer.Serialize(hit.Section.Path)} heading={JsonSerializer.Serialize(hit.Section.Heading)} score={hit.Score.ToString("G6", CultureInfo.InvariantCulture)}");
        }

        var calls = 0;
        var hops = 0;
        var initial = selected.Select(hit => new CompositionEvidence(hit.Section.Title, hit.Section.Heading, hit.Section.Text)).ToArray();
        var paths = selected.Select(hit => hit.Section.Path).Distinct(StringComparer.Ordinal).ToArray();
        EdgeWalk.Run(inquiry, initial, paths, search.GetArticle, search.GetEdges, request =>
        {
            calls++;
            output.WriteLine($"DECISION {calls}: hops={hops}/{EdgeWalk.MaxHops} evidence={request.Evidence.Count} offers={request.Offers.Count}");
            foreach (var offer in request.Offers)
                output.WriteLine($"  OFFER: {offer.Handle} subject={JsonSerializer.Serialize(offer.Subject)} predicate={JsonSerializer.Serialize(offer.Predicate)} object={JsonSerializer.Serialize(offer.Object)} time={JsonSerializer.Serialize(offer.Time)}");
            if (request.Offers.Count == 0)
            {
                output.WriteLine(calls > EdgeWalk.MaxHops ? "STOP: hop budget" : "STOP: no available offers");
                return new(null, "Scripted completion.", [], false);
            }
            var handle = request.Offers[0].Handle;
            output.WriteLine($"REQUEST: {handle} (scripted first offer)");
            return new(handle, null, [], null);
        }, message =>
        {
            hops++;
            output.WriteLine($"FOLLOWED: {message} | hops={hops}/{EdgeWalk.MaxHops}");
        }, search.GetArticleId);
    }
}
