using System.Collections.Immutable;

namespace Scryer.Editorial;

internal static class EditorialGraphs
{
    internal static SourceKey Article(SourceKey key) => key with { Section = null };

    internal static void Validate(SourceGraph graph, string package)
    {
        if (graph.Nodes.IsDefault || graph.Edges.IsDefault) throw new EditorialException(EditorialFailure.MissingSource);
        var nodes = graph.Nodes.ToDictionary(n => n.Key); // Duplicate identities are never resolved by labels.
        if (graph.Edges.Select(e => e.Identity).Distinct(StringComparer.Ordinal).Count() != graph.Edges.Length ||
            nodes.Keys.Any(k => k.Package != package || string.IsNullOrWhiteSpace(k.Article) || k.Section < 1))
            throw new EditorialException(EditorialFailure.MissingSource);
        foreach (var n in graph.Nodes)
        {
            if (!EditorialText.Safe(n.Title, 256) || (n.Heading.Length > 0 && !EditorialText.Safe(n.Heading, 256)) ||
                !Enum.IsDefined(n.Apocrypha) || !nodes.ContainsKey(Article(n.Key)) ||
                nodes[Article(n.Key)].Apocrypha != n.Apocrypha ||
                (n.Key.Section is not null && !graph.Edges.Any(e => e.Membership &&
                    e.Subject == Article(n.Key) && e.Object == n.Key)))
                throw new EditorialException(EditorialFailure.MissingSource);
        }
        foreach (var e in graph.Edges)
        {
            if (e.Sources.IsDefault || !nodes.ContainsKey(e.Subject) || !nodes.ContainsKey(e.Object) ||
                e.Sources.Any(k => !nodes.ContainsKey(k)) ||
                (e.Membership ? e.Subject.Section is not null || e.Object.Section is null || Article(e.Object) != e.Subject
                    : e.Subject.Section is not null || e.Object.Section is not null))
                throw new EditorialException(EditorialFailure.MissingSource);
        }
    }

    internal static HashSet<SourceKey> Neighbors(SourceGraph graph, HashSet<SourceKey> cores)
    {
        var result = new HashSet<SourceKey>();
        foreach (var e in graph.Edges.Where(e => !e.Membership))
        {
            if (cores.Contains(e.Subject) && !cores.Contains(e.Object)) result.Add(e.Object);
            if (cores.Contains(e.Object) && !cores.Contains(e.Subject)) result.Add(e.Subject);
        }
        return result;
    }

    internal static (SourceGraph Direct, SourceGraph Adjacent) Select(SourceGraph graph, ImmutableArray<SourceKey> selected)
    {
        // Membership identifies selected sections' articles; semantic edges
        // connect articles, not every pair of their sections.
        var cores = selected.Select(Article).ToHashSet();
        var direct = selected.Concat(cores).ToHashSet();
        var neighbors = Neighbors(graph, cores);
        return (graph.Filter(n => direct.Contains(n.Key)),
            graph.Filter(n => cores.Contains(n.Key) || neighbors.Contains(Article(n.Key))));
    }

    internal static EditorialResearch Research(ImmutableArray<EditorialPacket> packets)
    {
        var nodes = new Dictionary<SourceKey, SourceNode>();
        var edges = new Dictionary<string, SourceEdge>(StringComparer.Ordinal);
        var roles = new Dictionary<SourceKey, HashSet<ResearchContribution>>();
        var edgeRoles = new Dictionary<string, HashSet<ResearchContribution>>(StringComparer.Ordinal);
        var direct = new HashSet<SourceKey>();
        foreach (var p in packets)
        foreach (var (role, graph) in new[] { ("direct", p.Direct), ("adjacent", p.Adjacent) })
        {
            foreach (var n in graph.Nodes)
            {
                nodes[n.Key] = n;
                if (!roles.TryGetValue(n.Key, out var contributions)) roles[n.Key] = contributions = [];
                contributions.Add(new(p.Turn, role));
                // Adjacent sections remain navigation context, never direct
                // research solely because another turn found a relationship.
                if (role == "direct" && n.Key.Section is not null) direct.Add(n.Key);
            }
            foreach (var e in graph.Edges)
            {
                edges[e.Identity] = e;
                if (!edgeRoles.TryGetValue(e.Identity, out var contributions)) edgeRoles[e.Identity] = contributions = [];
                contributions.Add(new(p.Turn, role));
            }
        }
        var orderedNodes = nodes.Values.OrderBy(n => n.Key.Article, StringComparer.Ordinal).ThenBy(n => n.Key.Section).ToImmutableArray();
        var orderedEdges = edges.Values.OrderBy(e => e.Identity, StringComparer.Ordinal).ToImmutableArray();
        ImmutableArray<ResearchContribution> Sorted(IEnumerable<ResearchContribution> c) =>
            c.OrderBy(x => x.Turn).ThenBy(x => x.Role, StringComparer.Ordinal).ToImmutableArray();
        return new(new(orderedNodes, orderedEdges),
            orderedNodes.Select(n => new NodeProvenance(n.Key, Sorted(roles[n.Key]))).ToImmutableArray(),
            orderedEdges.Select(e => new EdgeProvenance(e.Identity, Sorted(edgeRoles[e.Identity]))).ToImmutableArray(),
            direct.OrderBy(k => k.Article, StringComparer.Ordinal).ThenBy(k => k.Section).ToImmutableArray());
    }
}
