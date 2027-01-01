using System.Collections.Immutable;

namespace Scryer.Editorial;

// Session-owned identifiers never expose package keys. Only displayed article
// endpoints are eligible for relationship projection.
internal sealed class EditorialResearchGraphProjection
{
    internal const int MaxNodes = 200;
    internal const int MaxEdges = 500;
    private readonly Dictionary<SourceKey, EditorialResearchNodeId> nodeIds = [];
    private readonly Dictionary<string, EditorialResearchEdgeId> edgeIds = new(StringComparer.Ordinal);
    private readonly object idGate = new();

    internal EditorialResearchNodeId? ArticleId(SourceGraph graph, SourceKey source)
    {
        if (graph.Nodes.Count(n => n.Key == source) != 1) return null;
        var article = EditorialGraphs.Article(source);
        if (graph.Nodes.Count(n => n.Key == article) != 1) return null;
        return Id(article);
    }

    private EditorialResearchNodeId Id(SourceKey key)
    {
        lock (idGate)
        {
            if (!nodeIds.TryGetValue(key, out var id)) nodeIds[key] = id = new(Guid.NewGuid());
            return id;
        }
    }

    internal EditorialResearchGraphSnapshot Build(EditorialRunner runner,
        ImmutableArray<(SourceKey Article, EditorialOffer Offer)> offers)
    {
        var graph = runner.SourceGraph;
        var articles = graph.Nodes.Where(n => n.Key.Section is null).ToDictionary(n => n.Key);
        var knownSources = graph.Nodes.Select(n => n.Key).ToHashSet();
        var cited = new HashSet<SourceKey>();
        var opening = new HashSet<SourceKey>();
        var references = new Dictionary<EditorialResearchNodeId, List<EditorialResearchCitationReference>>();
        var resolved = new Dictionary<EditorialResearchNodeId, List<EditorialCitation>>();
        // Capture once: history, window and recency must describe the same packet revision.
        var packets = runner.Packets;
        var recency = new Dictionary<EditorialResearchNodeId, int>();
        var runnerCount = 0;
        var lastUnresolvedCitation = 0;
        foreach (var packet in packets)
        {
            if (packet.IsStaticOpening) continue;
            runnerCount++;
            foreach (var response in packet.Responses.Where(r => r.Origin != EditorialResponseOrigin.NullReading))
                foreach (var citation in EditorialTopicDisplay.StructuredCitations(graph, packet, response, this))
                    if (citation.ArticleId is { } id) recency[id] = runnerCount;
                    else lastUnresolvedCitation = runnerCount;
        }
        foreach (var packet in packets.TakeLast(runner.RecentPacketLimit))
        {
            foreach (var response in packet.Responses)
            {
                var citations = EditorialTopicDisplay.StructuredCitations(graph, packet, response, this);
                for (var i = 0; i < citations.Length; i++)
                {
                    if (citations[i].ArticleId is not { } id) continue;
                    if (!references.TryGetValue(id, out var list)) references[id] = list = [];
                    list.Add(new(packet.Turn, Enum.Parse<EditorialResponseMode>(response.Mode.ToString()), i));
                    if (!resolved.TryGetValue(id, out var displays)) resolved[id] = displays = [];
                    displays.Add(citations[i]);
                }
            }
            if (packet.IsStaticOpening)
            {
                foreach (var key in packet.Selected) opening.Add(EditorialGraphs.Article(key));
                continue;
            }
            foreach (var response in packet.Responses.Where(r => r.Origin != EditorialResponseOrigin.NullReading))
            {
                var projections = packet.Projections.Where(p => p.Stage == response.Mode).Take(2).ToArray();
                if (projections.Length != 1) continue;
                foreach (var handle in response.Citations)
                {
                    var sources = projections[0].Sources.Where(s => s.Handle == handle).Take(2).ToArray();
                    if (sources.Length == 1 && knownSources.Contains(sources[0].Source))
                        cited.Add(EditorialGraphs.Article(sources[0].Source));
                }
            }
        }
        var offerGroups = offers.GroupBy(x => EditorialGraphs.Article(x.Article))
            .ToDictionary(g => g.Key, g => g.Select(x => x.Offer.Id).ToImmutableArray());
        var keys = cited.Concat(opening).Concat(offerGroups.Keys).Distinct()
            .Where(articles.ContainsKey)
            .OrderBy(k => k.Package, StringComparer.Ordinal).ThenBy(k => k.Article, StringComparer.Ordinal)
            .ToArray();
        var selected = keys.Take(MaxNodes).ToArray();
        var nodes = selected.Select(key =>
        {
            var title = articles[key].Title.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
            return new EditorialResearchGraphNode(Id(key), title, cited.Contains(key), opening.Contains(key),
                offerGroups.ContainsKey(key), offerGroups.GetValueOrDefault(key, []))
                {
                    Citations = references.TryGetValue(Id(key), out var refs) ? refs.ToImmutableArray() : [],
                    ResolvedCitations = resolved.TryGetValue(Id(key), out var displays) ? displays.ToImmutableArray() : [],
                    CitationRecencyPackets = recency.TryGetValue(Id(key), out var last) &&
                        lastUnresolvedCitation <= last ? runnerCount - last : null
                };
        }).ToImmutableArray();
        var included = selected.ToHashSet();
        var edges = graph.Edges.Where(e => !e.Membership && included.Contains(e.Subject) && included.Contains(e.Object))
            .OrderBy(e => e.Identity, StringComparer.Ordinal).ToArray();
        var projected = edges.Take(MaxEdges).Select(e =>
        {
            if (!edgeIds.TryGetValue(e.Identity, out var id)) edgeIds[e.Identity] = id = new(Guid.NewGuid());
            // Unsafe or multiline labels are omitted, not repaired into new meanings.
            var kind = EditorialText.Safe(e.Kind, 128) &&
                System.Text.RegularExpressions.Regex.IsMatch(e.Kind, @"\A[a-z]+(?:_[a-z]+)*\z")
                ? e.Kind : null;
            return new EditorialResearchGraphEdge(id, Id(e.Subject), Id(e.Object), kind);
        }).ToImmutableArray();
        return new(nodes, projected, keys.Length > MaxNodes || edges.Length > MaxEdges);
    }
}
