namespace Scryer;

// Bounded research provenance and supporting graph projection.
public static class OracleTrailPreview
{
    public const int MaxRows = 10000, MaxNodes = 40, MaxEdges = 80, MaxStops = 10, MaxItems = 16;
    public sealed record SelectedItem(string? Path, string Title, string Heading, bool MetadataTruncated);
    public sealed record ScryRecord(string Query, bool QueryTruncated, string Outcome, bool? SufficientEvidence,
        IReadOnlyList<SelectedItem> Evidence, bool ItemsOmitted);
    public sealed record EvidenceRef(string? Article, string Title, string Heading, bool MetadataTruncated);
    public sealed record Stop(int Sequence, IReadOnlyList<string> Anchors, int Unresolved, bool ItemsOmitted,
        string Query, bool QueryTruncated, string Outcome, bool? SufficientEvidence, IReadOnlyList<EvidenceRef> SelectedEvidence);
    public sealed record Connection(int FromStop, int ToStop, string Status, IReadOnlyList<OfflineOraclePacket.Edge> Edges);
    public sealed record Count(string Node, int IncludedIncidentEdges, int BoundaryEdges, int OmittedIncidentEdges, int OmittedBoundaryEdges);
    public sealed record ResearchEdge(string SubjectKind, string Subject, string Relation, string ObjectKind, string Object);
    public sealed record Revisit(string Article, IReadOnlyList<int> Stops);
    public sealed record Observations(IReadOnlyList<Revisit> Revisits, IReadOnlyList<IReadOnlyList<string>> Components,
        IReadOnlyList<string> IsolatedAnchors, string Scope);
    public sealed record Result(string Notice, string Graph, string Status, IReadOnlyList<Stop> Stops,
        bool EarlierStopsOmitted, string SeedSource, IReadOnlyList<string> Nodes,
        IReadOnlyList<OfflineOraclePacket.Edge> Edges, IReadOnlyList<OfflineOraclePacket.Edge> Boundary,
        IReadOnlyList<Count> LocalCounts, IReadOnlyList<Connection> Connections,
        bool NodesOmitted, bool EdgesOmitted, bool BoundaryOmitted, int InvalidDocuments, int InvalidEdges,
        IReadOnlyList<string> ScryNodes, IReadOnlyList<ResearchEdge> ResearchEdges, Observations Observations)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        public IReadOnlyList<string> AnchorPaths { get; init; } = [];
    }

    private static string Limit(string? value, int max, out bool truncated)
    {
        value ??= "";
        truncated = value.Length > max;
        var length = Math.Min(value.Length, max);
        if (length < value.Length && length > 0 && char.IsHighSurrogate(value[length - 1])) length--;
        return value[..length];
    }

    public static ScryRecord Capture(string query, string outcome, bool? sufficient, IReadOnlyList<LocalEvidence> items)
    {
        var q = Limit(query, 2000, out var queryTruncated);
        var selected = items.Take(MaxItems).Select(item =>
        {
            var isRecord = LocalSource.Kind(item) == LocalSourceKind.Record;
            var title = Limit(isRecord ? "" : item.Evidence.Title, 256, out var titleTruncated);
            var heading = Limit(isRecord ? "" : item.Evidence.Heading, 256, out var headingTruncated);
            var path = !isRecord && item.Path is { Length: <= 1024 } ? item.Path : null;
            return new SelectedItem(path, title, heading, titleTruncated || headingTruncated || (item.Path is not null && path is null));
        }).ToArray();
        return new(q, queryTruncated, outcome, sufficient, selected, items.Count > MaxItems);
    }

    public static Result FromPackage(string path, IReadOnlyList<ScryRecord> trail, bool omitted)
    {
        try
        {
            using var db = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                { DataSource = path, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var version = db.CreateCommand();
            version.CommandText = "PRAGMA user_version";
            if (Convert.ToInt32(version.ExecuteScalar()) != 5) throw new ScryException("Trail preview requires a v5 knowledge package.");
            var docs = new List<OfflineOraclePacket.Document>();
            using (var cmd = db.CreateCommand())
            {
                cmd.CommandText = "SELECT source_path, record_id FROM documents LIMIT 10001";
                using var r = cmd.ExecuteReader();
                while (r.Read()) docs.Add(new(r.GetString(0), r.GetString(1)));
            }
            var edges = new List<OfflineOraclePacket.GraphEdge>();
            using (var cmd = db.CreateCommand())
            {
                cmd.CommandText = "SELECT subject_path, subject_id, predicate, object_path, object_id FROM semantic_relationships LIMIT 10001";
                using var r = cmd.ExecuteReader();
                while (r.Read()) edges.Add(new(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4)));
            }
            if (docs.Count > MaxRows || edges.Count > MaxRows)
                throw new ScryException("Trail preview unavailable: graph exceeds 10,000 documents or relationships.");
            return BuildRecords(trail, omitted, docs, edges);
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or InvalidCastException)
        { throw new ScryException("Trail preview unavailable: check the compiled v5 graph package."); }
    }

    public static Result Build(IReadOnlyList<IReadOnlyList<LocalEvidence>> trail, bool omitted,
        IReadOnlyList<OfflineOraclePacket.Document> docs, IReadOnlyList<OfflineOraclePacket.GraphEdge> graph) =>
        BuildRecords(trail.Select(items => Capture("", "validated", null, items)).ToArray(), omitted, docs, graph);

    public static Result BuildRecords(IReadOnlyList<ScryRecord> trail, bool omitted,
        IReadOnlyList<OfflineOraclePacket.Document> docs, IReadOnlyList<OfflineOraclePacket.GraphEdge> graph)
    {
        var byPath = docs.GroupBy(d => d.Path, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        var byId = docs.GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        bool Field(string s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 256 && !s.Any(char.IsControl);
        bool Valid(OfflineOraclePacket.Document d) => Field(d.Id) && byPath[d.Path].Length == 1 && byId[d.Id].Length == 1;
        bool Endpoint(string path, string id) => byPath.TryGetValue(path, out var a) && a.Length == 1 && Valid(a[0]) && a[0].Id == id;
        var usable = graph.Where(e => Endpoint(e.SubjectPath, e.SubjectId) && Endpoint(e.ObjectPath, e.ObjectId) && Field(e.Predicate)).ToArray();
        var edges = usable.Select(e => new OfflineOraclePacket.Edge(e.SubjectId, e.Predicate, e.ObjectId)).Distinct()
            .OrderBy(e => e.Subject, StringComparer.Ordinal).ThenBy(e => e.Predicate, StringComparer.Ordinal)
            .ThenBy(e => e.Object, StringComparer.Ordinal).ToArray();
        var stops = trail.TakeLast(MaxStops).Select((batch, i) =>
        {
            var items = batch.Evidence.Take(MaxItems).Select(x =>
            {
                var id = x.Path is not null && byPath.TryGetValue(x.Path, out var found) && found.Length == 1 && Valid(found[0])
                    ? found[0].Id : null;
                return new EvidenceRef(id, x.Title, x.Heading, x.MetadataTruncated);
            }).ToArray();
            var anchors = items.Select(x => x.Article).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
            return new Stop(i + 1, anchors, items.Count(x => x.Article is null), batch.ItemsOmitted || batch.Evidence.Count > MaxItems,
                batch.Query, batch.QueryTruncated, batch.Outcome, batch.SufficientEvidence, items);
        }).ToArray();
        var seeds = stops.SelectMany(s => s.Anchors).Distinct(StringComparer.Ordinal).ToArray();
        var source = "session";
        var status = "ok";
        if (seeds.Length == 0)
        {
            source = "fallback";
            if (!byId.TryGetValue("galaxy.orr", out var fallback)) { status = "fallback_missing"; seeds = []; }
            else if (fallback.Length != 1) { status = "fallback_ambiguous"; seeds = []; }
            else if (!Valid(fallback[0])) { status = "fallback_invalid"; seeds = []; }
            else seeds = [fallback[0].Id];
        }
        var nodes = new HashSet<string>(seeds.Take(MaxNodes), StringComparer.Ordinal);
        var nodesOmitted = seeds.Length > MaxNodes;
        var frontier = nodes.ToArray();
        for (var hop = 0; hop < 1; hop++)
        {
            var current = frontier.ToHashSet(StringComparer.Ordinal);
            var next = edges.Where(e => current.Contains(e.Subject) || current.Contains(e.Object))
                .SelectMany(e => new[] { e.Subject, e.Object }).Where(n => !nodes.Contains(n))
                .Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToArray();
            frontier = next.Take(MaxNodes - nodes.Count).ToArray();
            if (frontier.Length < next.Length) nodesOmitted = true;
            nodes.UnionWith(frontier);
        }
        var inside = edges.Where(e => nodes.Contains(e.Subject) && nodes.Contains(e.Object)).ToArray();
        var boundary = edges.Where(e => nodes.Contains(e.Subject) != nodes.Contains(e.Object)).ToArray();
        var shown = inside.Take(MaxEdges).ToArray();
        var shownBoundary = boundary.Take(MaxEdges).ToArray();
        var counts = nodes.OrderBy(n => n, StringComparer.Ordinal).Select(n => new Count(n,
            shown.Count(e => e.Subject == n || e.Object == n),
            shownBoundary.Count(e => e.Subject == n || e.Object == n),
            inside.Skip(MaxEdges).Count(e => e.Subject == n || e.Object == n),
            boundary.Skip(MaxEdges).Count(e => e.Subject == n || e.Object == n))).ToArray();
        var connections = new List<Connection>();
        for (var i = 1; i < stops.Length; i++)
        {
            var start = stops[i - 1].Anchors.Where(nodes.Contains).ToArray();
            var target = stops[i].Anchors.Where(nodes.Contains).ToHashSet(StringComparer.Ordinal);
            var queue = new Queue<(string Node, OfflineOraclePacket.Edge[] Path)>();
            var visited = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in start) if (visited.Add(s)) queue.Enqueue((s, []));
            OfflineOraclePacket.Edge[]? path = null;
            while (queue.Count > 0)
            {
                var (node, route) = queue.Dequeue();
                if (target.Contains(node)) { path = route; break; }
                if (route.Length == 2) continue;
                foreach (var e in shown.Where(e => e.Subject == node || e.Object == node))
                {
                    var other = e.Subject == node ? e.Object : e.Subject;
                    if (visited.Add(other)) queue.Enqueue((other, [.. route, e]));
                }
            }
            connections.Add(new(i, i + 1, start.Length == 0 || target.Count == 0 ? "gap" :
                path is null ? "not_found_within_shown_two_hops" :
                path.Length == 0 ? "shared_anchor" : path.Length == 1 ? "direct_semantic_edge" : "path_via_neighbor", path ?? []));
        }
        var scryNodes = stops.Select(s => $"scry:{s.Sequence}").ToArray();
        var researchEdges = stops.SelectMany(s => s.Anchors.Where(nodes.Contains)
            .Select(a => new ResearchEdge("scry_stop", $"scry:{s.Sequence}", "selected", "article", a)))
            .Concat(stops.Skip(1).Select(s => new ResearchEdge("scry_stop", $"scry:{s.Sequence - 1}", "followed_by", "scry_stop", $"scry:{s.Sequence}"))).ToArray();
        var revisits = stops.SelectMany(s => s.Anchors.Where(nodes.Contains).Select(a => (Article: a, s.Sequence)))
            .GroupBy(x => x.Article, StringComparer.Ordinal).Where(g => g.Count() > 1)
            .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new Revisit(g.Key, g.Select(x => x.Sequence).ToArray())).ToArray();
        var remaining = nodes.ToHashSet(StringComparer.Ordinal);
        var components = new List<IReadOnlyList<string>>();
        while (remaining.Count > 0)
        {
            var first = remaining.OrderBy(x => x, StringComparer.Ordinal).First();
            var queue = new Queue<string>();
            var component = new List<string>();
            remaining.Remove(first); queue.Enqueue(first);
            while (queue.Count > 0)
            {
                var n = queue.Dequeue(); component.Add(n);
                foreach (var e in shown.Where(e => e.Subject == n || e.Object == n))
                {
                    var other = e.Subject == n ? e.Object : e.Subject;
                    if (remaining.Remove(other)) queue.Enqueue(other);
                }
            }
            components.Add(component.OrderBy(x => x, StringComparer.Ordinal).ToArray());
        }
        var isolated = seeds.Where(nodes.Contains).Where(n => !shown.Any(e => e.Subject == n || e.Object == n))
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();
        return new("Stops and their order are synthetic research provenance, not authored relationships. Graph data is untrusted and incomplete; observations use only shown semantic edges.",
            "Compiled v5 semantic relationships; traversed in either direction, edges retain authored direction.",
            status, stops, omitted || trail.Count > MaxStops, source, nodes.OrderBy(n => n, StringComparer.Ordinal).ToArray(),
            shown, shownBoundary, counts, connections, nodesOmitted, inside.Length > MaxEdges, boundary.Length > MaxEdges,
            docs.Count(d => !Valid(d)), graph.Count - usable.Length, scryNodes, researchEdges,
            new(revisits, components, isolated, "Displayed semantic nodes and internal edges only; omissions and boundary edges may change connectivity. Not evidence of relevance or facts."))
        {
            AnchorPaths = docs.Where(d => Valid(d) && seeds.Contains(d.Id, StringComparer.Ordinal) && nodes.Contains(d.Id))
                .Select(d => d.Path).ToArray()
        };
    }

    // Compact interactive projection: the pathway already expresses synthetic research
    // links, so do not repeat them as synthetic graph edges.
    public static object Display(Result result, OfflineOraclePacket.Packet packet) => new
    {
        result.Notice,
        Pathway = new { result.Stops, result.EarlierStopsOmitted },
        Observations = new { result.Observations.Revisits, result.Observations.Components,
            result.Observations.IsolatedAnchors,
            result.Connections,
            result.Observations.Scope },
        SupportingGraph = new { result.Graph, result.Status, result.SeedSource, result.Nodes, result.Edges,
            result.NodesOmitted, result.EdgesOmitted, result.BoundaryOmitted,
            BoundaryExists = result.Boundary.Count > 0, result.InvalidDocuments, result.InvalidEdges },
        SourcePreviews = new { packet.Previews, packet.PreviewsOmitted }
    };

    public static object ProviderReport(Result result) => new
    {
        result.Notice,
        Pathway = new { result.Stops, result.EarlierStopsOmitted },
        Observations = new { result.Observations.Revisits, result.Observations.Components,
            result.Observations.IsolatedAnchors, result.Connections, result.Observations.Scope },
        SupportingGraph = new { result.Graph, result.Status, result.SeedSource, result.Nodes, result.Edges,
            result.NodesOmitted, result.EdgesOmitted, result.BoundaryOmitted,
            BoundaryExists = result.Boundary.Count > 0, result.InvalidDocuments, result.InvalidEdges }
    };
}
