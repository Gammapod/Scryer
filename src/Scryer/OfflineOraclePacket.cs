namespace Scryer;

// Bounded graph packet shared by the offline preview and explicit oracle.
public static class OfflineOraclePacket
{
    public const int MaxAnchors = 3;
    public const int MaxRelationships = 4;
    public const int MaxField = 256;
    public const int MaxQuery = 2000;
    public const int MaxPreview = 600;
    public const int MaxPreviewTotal = 1800;
    private const string FallbackId = "galaxy.orr";
    public sealed record Article(string Id);
    public sealed record Edge(string Subject, string Predicate, string Object);
    public sealed record Preview(string Anchor, string Heading, string Text, string Source, bool Truncated);
    public sealed record Packet(string Query, string AnchorSource, string Status,
        IReadOnlyList<string> Anchors, IReadOnlyList<Edge> Relationships, bool AnchorsOmitted, bool RelationshipsOmitted)
    {
        public IReadOnlyList<Preview> Previews { get; init; } = [];
        public bool PreviewsOmitted { get; init; }
        [System.Text.Json.Serialization.JsonIgnore]
        public OracleTrailPreview.Result? TrailReport { get; init; }
        [System.Text.Json.Serialization.JsonIgnore]
        public IReadOnlyDictionary<string, string> AnchorPaths { get; init; } = new Dictionary<string, string>();
    }

    public sealed record Document(string Path, string Id);
    public sealed record GraphEdge(string SubjectPath, string SubjectId, string Predicate, string ObjectPath, string ObjectId);

    public static Packet FromGraph(string query, IReadOnlyList<string> paths,
        IReadOnlyList<Document> documents, IReadOnlyList<GraphEdge> graph)
    {
        if (query.Length > MaxQuery) throw new ScryException("Oracle preview query exceeds 2,000 characters.");
        var byPath = documents.GroupBy(d => d.Path, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);
        var byId = documents.GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        bool Valid(Document d) => !string.IsNullOrWhiteSpace(d.Id) && d.Id.Length <= MaxField &&
            !d.Id.Any(char.IsControl) && byId[d.Id].Length == 1 && byPath[d.Path].Length == 1;
        var valid = documents.Where(Valid).ToArray();
        var anchors = paths.Where(byPath.ContainsKey).SelectMany(p => byPath[p])
            .Where(Valid).Select(d => d.Id).ToArray();
        var fallback = documents.Where(d => d.Id.Equals(FallbackId, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (anchors.Length == 0 && fallback.Length != 1)
            return new(query, "fallback", fallback.Length == 0 ? "fallback_missing" : "fallback_ambiguous", [], [], false, false);
        if (anchors.Length == 0 && !Valid(fallback[0]))
            throw new ScryException("Oracle preview fallback has an invalid identity.");
        bool Endpoint(string path, string id) => byPath.TryGetValue(path, out var found) && found.Length == 1 &&
            Valid(found[0]) && string.Equals(found[0].Id, id, StringComparison.Ordinal);
        var edges = graph.Where(e => Endpoint(e.SubjectPath, e.SubjectId) && Endpoint(e.ObjectPath, e.ObjectId) &&
                !string.IsNullOrWhiteSpace(e.Predicate) && e.Predicate.Length <= MaxField && !e.Predicate.Any(char.IsControl))
            .Select(e => new Edge(e.SubjectId, e.Predicate, e.ObjectId)).ToArray();
        var packet = Build(query, anchors, valid.Select(d => new Article(d.Id)).ToArray(), edges,
            fallback.Length == 1 ? fallback[0].Id : "");
        return packet with { AnchorPaths = valid.Where(d => packet.Anchors.Contains(d.Id, StringComparer.Ordinal))
            .ToDictionary(d => d.Path, d => d.Id, StringComparer.Ordinal) };
    }

    public static Packet FromPackage(string packagePath, string query, IReadOnlyList<string> paths)
    {
        try
        {
            using var db = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                { DataSource = packagePath, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var version = db.CreateCommand();
            version.CommandText = "PRAGMA user_version";
            if (Convert.ToInt32(version.ExecuteScalar()) != 5) throw new ScryException("Oracle preview requires a v5 knowledge package.");
            var documents = new List<Document>();
            using (var command = db.CreateCommand())
            {
                command.CommandText = "SELECT source_path, record_id FROM documents LIMIT 10001";
                using var reader = command.ExecuteReader();
                while (reader.Read()) documents.Add(new(reader.GetString(0), reader.GetString(1)));
            }
            var edges = new List<GraphEdge>();
            using (var command = db.CreateCommand())
            {
                command.CommandText = "SELECT subject_path, subject_id, predicate, object_path, object_id FROM semantic_relationships LIMIT 10001";
                using var reader = command.ExecuteReader();
                while (reader.Read()) edges.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
            }
            if (documents.Count > OracleTrailPreview.MaxRows || edges.Count > OracleTrailPreview.MaxRows)
                throw new ScryException("Oracle preview unavailable: graph exceeds 10,000 documents or relationships.");
            var packet = FromGraph(query, paths, documents, edges);
            if (packet.Status == "ok" && packet.AnchorSource == "fallback")
            {
                var path = packet.AnchorPaths.Single().Key;
                if (IsUnlisted(db, path)) return packet with { Previews = [], PreviewsOmitted = true };
                using var command = db.CreateCommand();
                command.CommandText = "SELECT heading, body FROM sections WHERE source_path=$path ORDER BY id";
                command.Parameters.AddWithValue("$path", path);
                using var reader = command.ExecuteReader();
                while (reader.Read())
                    if (!reader.IsDBNull(0) && !reader.IsDBNull(1) && Substantive(reader.GetString(1)))
                        return AddPreviews(packet, [new LocalEvidence(new("", reader.GetString(0), reader.GetString(1)), path)], "compiled article");
                return packet with { PreviewsOmitted = true };
            }
            return packet;
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or InvalidCastException)
        { throw new ScryException("Oracle preview unavailable. Rebuild or check the v5 knowledge package."); }
    }

    public static Packet AddPreviews(Packet packet, IReadOnlyList<LocalEvidence> evidence, string source = "validated scry")
    {
        if (packet.AnchorSource != (source == "validated scry" ? "session" : "fallback")) return packet;
        var result = new List<Preview>();
        var remaining = MaxPreviewTotal;
        var omitted = false;
        foreach (var anchor in packet.Anchors)
        {
            var matches = evidence.Where(e => e.Path is not null &&
                packet.AnchorPaths.TryGetValue(e.Path, out var id) && id == anchor && !string.IsNullOrWhiteSpace(e.Evidence.Text)).ToArray();
            var item = matches.FirstOrDefault(e => Substantive(e.Evidence.Text)) ?? matches.FirstOrDefault();
            if (item is null || remaining == 0) { omitted = true; continue; }
            var heading = item.Evidence.Heading ?? "";
            if (heading.Length > MaxField) heading = heading[..MaxField];
            var text = item.Evidence.Text;
            var length = Math.Min(text.Length, Math.Min(MaxPreview, remaining));
            if (length < text.Length && length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
            if (length == 0) { omitted = true; continue; }
            result.Add(new(anchor, heading, text[..length], source, length < text.Length));
            remaining -= length;
        }
        return packet with { Previews = result, PreviewsOmitted = omitted };
    }

    private static bool Substantive(string text) => text.Split('\n').Any(line =>
    {
        var trimmed = line.Trim();
        return trimmed.Length > 0 && !trimmed.StartsWith('#');
    });

    private static bool IsUnlisted(Microsoft.Data.Sqlite.SqliteConnection db, string path)
    {
        using var exists = db.CreateCommand();
        exists.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name='unlisted_documents'";
        if (Convert.ToInt32(exists.ExecuteScalar()) == 0) return false;
        using var query = db.CreateCommand();
        query.CommandText = "SELECT count(*) FROM unlisted_documents WHERE source_path=$path";
        query.Parameters.AddWithValue("$path", path);
        return Convert.ToInt32(query.ExecuteScalar()) != 0;
    }

    // Deliberately separate from FromPackage: changing the provider's input is not
    // part of the interactive preview experiment.
    public static Packet ImprovePreviewFallback(string packagePath, Packet packet)
    {
        if (packet.Status != "ok" || packet.AnchorSource != "fallback") return packet;
        try
        {
            var path = packet.AnchorPaths.Single().Key;
            using var db = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
                { DataSource = packagePath, Mode = Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            if (IsUnlisted(db, path)) return packet with { Previews = [], PreviewsOmitted = true };
            using var command = db.CreateCommand();
            command.CommandText = "SELECT heading, body FROM sections WHERE source_path=$path ORDER BY id";
            command.Parameters.AddWithValue("$path", path);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (reader.IsDBNull(0) || reader.IsDBNull(1)) continue;
                var body = reader.GetString(1);
                if (!Substantive(body)) continue;
                return AddPreviews(packet with { Previews = [], PreviewsOmitted = false },
                    [new LocalEvidence(new("", reader.GetString(0), body), path)], "compiled article");
            }
            return packet with { Previews = [], PreviewsOmitted = true };
        }
        catch (Exception e) when (e is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or InvalidCastException)
        { throw new ScryException("Oracle preview unavailable. Rebuild or check the v5 knowledge package."); }
    }

    public static Packet Build(string query, IReadOnlyList<string> sessionAnchors,
        IReadOnlyList<Article> articles, IReadOnlyList<Edge> edges, string fallback)
    {
        var ids = articles.GroupBy(a => a.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        bool Unique(string id) => ids.TryGetValue(id, out var count) && count == 1;
        var usable = sessionAnchors.Where(Unique).Distinct(StringComparer.Ordinal).ToArray();
        var source = "session";
        if (usable.Length == 0)
        {
            source = "fallback";
            if (!ids.TryGetValue(fallback, out var count))
                return new(query, source, "fallback_missing", [], [], false, false);
            if (count != 1)
                return new(query, source, "fallback_ambiguous", [], [], false, false);
            usable = [fallback];
        }
        var anchors = usable.Take(MaxAnchors).ToArray();
        var selected = anchors.ToHashSet(StringComparer.Ordinal);
        var direct = edges.Where(e => Unique(e.Subject) && Unique(e.Object) &&
                (selected.Contains(e.Subject) || selected.Contains(e.Object)))
            .Distinct().OrderBy(e => e.Subject, StringComparer.Ordinal)
            .ThenBy(e => e.Predicate, StringComparer.Ordinal)
            .ThenBy(e => e.Object, StringComparer.Ordinal).ToArray();
        return new(query, source, "ok", anchors, direct.Take(MaxRelationships).ToArray(),
            usable.Length > MaxAnchors, direct.Length > MaxRelationships);
    }

    public static Packet Scenario(string name)
    {
        Article[] articles = [new(FallbackId), new("beacon"), new("harbor"), new("island"), new("isolated")];
        Edge[] edges = [new(FallbackId, "relates_to", "beacon"), new("harbor", "relates_to", FallbackId),
            new("beacon", "relates_to", "island")];
        string[] anchors = name switch
        {
            "session" => ["beacon", "harbor", "beacon"],
            "fallback" or "missing" or "ambiguous" => ["unknown"],
            "empty" => ["isolated"],
            _ => throw new ArgumentException("Unknown scenario.")
        };
        if (name == "missing") articles = articles.Where(a => a.Id != FallbackId).ToArray();
        if (name == "ambiguous") articles = [.. articles, new(FallbackId)];
        return Build("Illustrative synthetic query", anchors, articles, edges, FallbackId);
    }
}
