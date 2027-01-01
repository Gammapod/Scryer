using Scryer;

namespace Scryer.Desktop.View;

/// <summary>
/// Pure membership and initial-placement calculations for the research diagram.
/// They do not determine which offers are current or perform any UI operations.
/// </summary>
public static class ResearchDiagramSnapshotDiff
{
    public readonly record struct Position(double X, double Y);

    public sealed record Changes(
        EditorialResearchEdgeId[] RemoveEdges,
        EditorialResearchNodeId[] RemoveNodes,
        EditorialResearchGraphNode[] AddNodes,
        EditorialResearchGraphEdge[] AddEdges);

    public sealed record Plan(Changes Membership, bool TopologyChanged, bool SizeChanged, bool VisualChanged);

    /// <summary>
    /// Plans changes without mutating controls. Current nodes reflect what the
    /// renderer actually holds; even a nonvisual update must refresh their data.
    /// </summary>
    public static Plan Reconcile(EditorialResearchGraphSnapshot previous, EditorialResearchGraphSnapshot next,
        IReadOnlyDictionary<EditorialResearchNodeId, EditorialResearchGraphNode> currentNodes, bool themeChanged)
    {
        var changes = Compare(previous, next);
        var topology = changes.RemoveEdges.Length != 0 || changes.RemoveNodes.Length != 0 ||
            changes.AddEdges.Length != 0 || changes.AddNodes.Length != 0;
        var size = next.Nodes.Any(item =>
            currentNodes.TryGetValue(item.Id, out var old) && old.Title != item.Title);
        var visual = topology || themeChanged || next.Nodes.Any(item =>
        {
            if (!currentNodes.TryGetValue(item.Id, out var old)) return true;
            return old.Title != item.Title || old.StartingResearch != item.StartingResearch ||
                old.Suggested != item.Suggested || old.Cited != item.Cited ||
                old.CitationRecencyPackets != item.CitationRecencyPackets;
        });
        return new(changes, topology, size, visual);
    }

    /// <summary>
    /// Edges with retained identities but changed endpoints are removed and
    /// re-added. Changes to node presentation or edge kind are not membership
    /// changes; callers must reconcile those from the new snapshot separately.
    /// Both snapshots must have unique node and edge identities.
    /// </summary>
    public static Changes Compare(EditorialResearchGraphSnapshot? previous, EditorialResearchGraphSnapshot? next)
    {
        var oldNodes = previous?.Nodes.ToDictionary(n => n.Id) ?? [];
        var newNodes = next?.Nodes.ToDictionary(n => n.Id) ?? [];
        var oldEdges = previous?.Edges.ToDictionary(e => e.Id) ?? [];
        var newEdges = next?.Edges.ToDictionary(e => e.Id) ?? [];

        static bool SameEndpoints(EditorialResearchGraphEdge a, EditorialResearchGraphEdge b) =>
            a.From == b.From && a.To == b.To;

        return new Changes(
            oldEdges.Values.Where(e => !newEdges.TryGetValue(e.Id, out var current) || !SameEndpoints(e, current))
                .Select(e => e.Id).ToArray(),
            oldNodes.Keys.Where(id => !newNodes.ContainsKey(id)).ToArray(),
            newNodes.Values.Where(n => !oldNodes.ContainsKey(n.Id)).ToArray(),
            newEdges.Values.Where(e => !oldEdges.TryGetValue(e.Id, out var old) || !SameEndpoints(old, e)).ToArray());
    }

    /// <summary>
    /// Seeds incoming nodes near their retained neighbors. Coordinates are
    /// top-left positions; spacing is deterministic but not size-aware.
    /// Invalid or extreme retained coordinates are ignored.
    /// </summary>
    public static Dictionary<EditorialResearchNodeId, Position> Seed(
        EditorialResearchGraphSnapshot snapshot,
        IEnumerable<EditorialResearchNodeId> incoming,
        IReadOnlyDictionary<EditorialResearchNodeId, Position> retained)
    {
        var result = new Dictionary<EditorialResearchNodeId, Position>();
        const double coordinateLimit = 1_000_000_000;
        var validRetained = retained.Where(p => double.IsFinite(p.Value.X) && double.IsFinite(p.Value.Y) &&
                Math.Abs(p.Value.X) <= coordinateLimit && Math.Abs(p.Value.Y) <= coordinateLimit)
            .ToDictionary(p => p.Key, p => p.Value);
        var occupied = validRetained.Values.ToList();
        int[] dx = [1, 1, 0, -1, -1, -1, 0, 1];
        int[] dy = [0, 1, 1, 1, 0, -1, -1, -1];
        foreach (var id in incoming.OrderBy(id => id.Value))
        {
            var neighbors = snapshot.Edges.Where(e => e.From == id || e.To == id)
                .Select(e => e.From == id ? e.To : e.From)
                .Distinct().Where(validRetained.ContainsKey).OrderBy(n => n.Value).ToArray();
            var anchor = neighbors.Length == 0 ? new Position(180, 180) :
                new Position(neighbors.Average(n => validRetained[n].X), neighbors.Average(n => validRetained[n].Y));
            var placed = false;
            for (var i = 0; i < 8192; i++)
            {
                var ring = 1 + i / 8;
                var slot = i % 8;
                var candidate = new Position(anchor.X + dx[slot] * ring * 130, anchor.Y + dy[slot] * ring * 80);
                if (!occupied.All(p => Math.Abs(candidate.X - p.X) >= 120 || Math.Abs(candidate.Y - p.Y) >= 70))
                    continue;
                result.Add(id, candidate);
                occupied.Add(candidate);
                placed = true;
                break;
            }
            if (!placed) throw new InvalidOperationException("No safe position available for an incoming research node.");
        }
        return result;
    }
}
