using System.Text;
using System.Globalization;

namespace Scryer;

// Provider-facing graph only. Provenance and unopened record identities never enter this projection.
public static class OracleGraphProjection
{
    public sealed record OpenRecord(string Id, string Name, string Type, string? Sender);
    public sealed record Node(string Id, string Kind, string? Type, string? Name = null,
        string? Sender = null, string? RecordId = null);
    public sealed record Projection(IReadOnlyList<Node> Nodes, IReadOnlyList<string> Anchors,
        IReadOnlyList<OfflineOraclePacket.Edge> Relationships, bool AnchorsOmitted, bool RelationshipsOmitted);

    public static OfflineOraclePacket.Packet FromPackage(string path, string query,
        IReadOnlyList<LocalEvidence> evidence, IReadOnlyList<OpenRecord> opened)
    {
        if (query.Length > OfflineOraclePacket.MaxQuery) throw new ScryException("Oracle query exceeds 2,000 characters.");
        var graph = UnifiedGraphPackage.Load(path);
        if (graph is null)
        {
            // Old packages contain no trustworthy record graph. Never infer record nodes.
            return OfflineOraclePacket.FromPackage(path, query, evidence
                .Where(e => !e.IsPrimaryRecord && !e.Evidence.IsPrimaryRecord)
                .Select(e => e.Path).OfType<string>().ToArray(), includePreviews: false);
        }
        if (graph.Nodes.Count > OracleTrailPreview.MaxRows || graph.Edges.Count > OracleTrailPreview.MaxRows)
            throw new ScryException("Oracle graph unavailable: graph exceeds 10,000 nodes or relationships.");
        bool Field(string s)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Length > OfflineOraclePacket.MaxField) return false;
            try { _ = new UTF8Encoding(false, true).GetByteCount(s); }
            catch (EncoderFallbackException) { return false; }
            return !s.EnumerateRunes().Any(r => Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or
                UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate);
        }
        if (graph.Nodes.Any(n => !Field(n.Id) || string.IsNullOrWhiteSpace(n.Path) ||
            n.Path.Length > 1024 || n.Path.Any(char.IsControl) ||
            (n.RecordType is not null && !Field(n.RecordType))) ||
            graph.Edges.Any(e => !Field(e.Predicate)))
            throw new ScryException("Oracle graph is incomplete or invalid.");
        var records = graph.Nodes.Where(n => n.Kind == UnifiedNodeKind.Record)
            .OrderBy(n => n.Path, StringComparer.Ordinal).ToArray();
        var byPath = graph.Nodes.ToDictionary(n => n.Path, StringComparer.Ordinal);
        var byId = records.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var openedIds = opened.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var candidates = new List<UnifiedNode>();
        foreach (var item in evidence)
        {
            if (item.Path is null) continue;
            UnifiedNode? node = null;
            if (item.IsPrimaryRecord || item.Evidence.IsPrimaryRecord)
            {
                if (item.Path.StartsWith("\0record:", StringComparison.Ordinal) &&
                    openedIds.Contains(item.Path[8..]))
                    byId.TryGetValue(item.Path[8..], out node);
            }
            else if (byPath.TryGetValue(item.Path, out var knowledge) && knowledge.Kind == UnifiedNodeKind.Knowledge)
                node = knowledge;
            if (node is not null && !candidates.Contains(node)) candidates.Add(node);
        }
        var source = "session";
        if (candidates.Count == 0)
        {
            source = "fallback";
            var fallback = graph.Nodes.Where(n => n.Kind == UnifiedNodeKind.Knowledge &&
                n.Id.Equals("galaxy.orr", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (fallback.Length != 1)
                return new(query, source, fallback.Length == 0 ? "fallback_missing" : "fallback_ambiguous", [], [], false, false);
            candidates.Add(fallback[0]);
        }
        var anchors = candidates.Take(40).ToArray();
        var paths = anchors.Select(n => n.Path).ToHashSet(StringComparer.Ordinal);
        var edges = graph.Edges.Where(e => paths.Contains(e.Subject.Path) || paths.Contains(e.Object.Path))
            .Select(e => (Subject: e.Subject.Path, e.Predicate, Object: e.Object.Path))
            .Distinct().OrderBy(e => e.Subject, StringComparer.Ordinal).ThenBy(e => e.Predicate, StringComparer.Ordinal)
            .ThenBy(e => e.Object, StringComparer.Ordinal).ToArray();
        var selectedEdgesList = new List<(string Subject, string Predicate, string Object)>();
        var selectedPaths = anchors.Select(n => n.Path).ToHashSet(StringComparer.Ordinal);
        foreach (var edge in edges)
        {
            var extra = new[] { edge.Subject, edge.Object }.Distinct(StringComparer.Ordinal)
                .Count(label => !selectedPaths.Contains(label));
            if (selectedEdgesList.Count == 80 || selectedPaths.Count + extra > 40) continue;
            selectedEdgesList.Add(edge);
            selectedPaths.Add(edge.Subject);
            selectedPaths.Add(edge.Object);
        }
        var handles = records.Where(n => selectedPaths.Contains(n.Path))
            .Select((n, i) => (n.Path, Handle: $"record:{i + 1}"))
            .ToDictionary(x => x.Path, x => x.Handle, StringComparer.Ordinal);
        string Label(UnifiedNode n) => n.Kind == UnifiedNodeKind.Record ? handles[n.Path] : "knowledge:" + n.Id;
        var selectedEdges = selectedEdgesList.Select(e => new OfflineOraclePacket.Edge(
            Label(byPath[e.Subject]), e.Predicate, Label(byPath[e.Object]))).ToArray();
        var openedById = opened.GroupBy(r => r.Id, StringComparer.Ordinal)
            .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single(), StringComparer.Ordinal);
        var nodes = graph.Nodes.Where(n => selectedPaths.Contains(n.Path)).OrderBy(Label, StringComparer.Ordinal)
            .Select(n =>
            {
                openedById.TryGetValue(n.Id, out var access);
                if (n.Kind != UnifiedNodeKind.Record) access = null;
                if (access is not null && (!Field(access.Id) || !Field(access.Name) ||
                    !Field(access.Type) || (access.Sender is not null && !Field(access.Sender))))
                    throw new ScryException("Oracle graph contains invalid opened record metadata.");
                return new Node(Label(n), n.Kind == UnifiedNodeKind.Record ? "record" : "knowledge", n.RecordType,
                    access?.Name, access?.Sender, access?.Id);
            }).ToArray();
        var anchorLabels = anchors.Select(Label).ToArray();
        var anchorOmitted = candidates.Count > anchors.Length;
        var edgesOmitted = edges.Length > selectedEdges.Length;
        return new(query, source, "ok", anchorLabels, selectedEdges, anchorOmitted, edgesOmitted)
        {
            GraphOnly = new Projection(nodes, anchorLabels, selectedEdges, anchorOmitted, edgesOmitted),
            AnchorPaths = anchors.Where(n => n.Kind == UnifiedNodeKind.Knowledge)
                .ToDictionary(n => n.Path, Label, StringComparer.Ordinal)
        };
    }
}
