using Microsoft.Data.Sqlite;
using System.Text.RegularExpressions;

namespace Scryer;

// Independent versioned extension. No existing knowledge reader consults these tables.
public static class UnifiedGraphPackage
{
    internal static void Write(SqliteConnection db, UnifiedGraph? graph)
    {
        if (graph is null) return;
        Validate(graph);
        using (var schema = db.CreateCommand())
        {
            schema.CommandText = """
                CREATE TABLE scryer_unified_graph (version INTEGER NOT NULL CHECK(version = 1));
                INSERT INTO scryer_unified_graph VALUES (1);
                CREATE TABLE scryer_unified_nodes (
                    path TEXT PRIMARY KEY, id TEXT NOT NULL COLLATE NOCASE UNIQUE,
                    kind TEXT NOT NULL CHECK(kind IN ('knowledge', 'record')), record_type TEXT
                );
                CREATE TABLE scryer_unified_edges (
                    id INTEGER PRIMARY KEY, subject_path TEXT NOT NULL REFERENCES scryer_unified_nodes(path),
                    predicate TEXT NOT NULL, object_path TEXT NOT NULL REFERENCES scryer_unified_nodes(path),
                    time TEXT, sidecar_path TEXT, entry_index INTEGER
                );
                CREATE TABLE scryer_unified_sources (
                    edge_id INTEGER NOT NULL REFERENCES scryer_unified_edges(id),
                    source_order INTEGER NOT NULL, node_path TEXT NOT NULL REFERENCES scryer_unified_nodes(path),
                    heading TEXT, PRIMARY KEY(edge_id, source_order)
                );
                """;
            schema.ExecuteNonQuery();
        }
        void Insert(string sql, params (string, object?)[] values)
        {
            using var command = db.CreateCommand();
            command.CommandText = sql;
            foreach (var (key, value) in values) command.Parameters.AddWithValue(key, value ?? DBNull.Value);
            command.ExecuteNonQuery();
        }
        foreach (var node in graph.Nodes)
            Insert("INSERT INTO scryer_unified_nodes VALUES ($path,$id,$kind,$type)",
                ("$path", node.Path), ("$id", node.Id),
                ("$kind", node.Kind == UnifiedNodeKind.Knowledge ? "knowledge" : "record"), ("$type", node.RecordType));
        for (var i = 0; i < graph.Edges.Count; i++)
        {
            var edge = graph.Edges[i];
            Insert("INSERT INTO scryer_unified_edges VALUES ($id,$subject,$predicate,$object,$time,$sidecar,$entry)",
                ("$id", i + 1), ("$subject", edge.Subject.Path), ("$predicate", edge.Predicate),
                ("$object", edge.Object.Path), ("$time", edge.Time), ("$sidecar", edge.Sidecar), ("$entry", edge.Entry));
            for (var j = 0; j < edge.Sources.Count; j++)
                Insert("INSERT INTO scryer_unified_sources VALUES ($id,$order,$path,$heading)",
                    ("$id", i + 1), ("$order", j), ("$path", edge.Sources[j].Node.Path), ("$heading", edge.Sources[j].Heading));
        }
    }

    public static UnifiedGraph? Load(string path)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            var version = Convert.ToInt32(command.ExecuteScalar());
            if (version is >= 1 and <= 4) return null;
            if (version != 5) throw new InvalidDataException();
            command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name IN ('scryer_unified_graph','scryer_unified_nodes','scryer_unified_edges','scryer_unified_sources')";
            var names = new HashSet<string>();
            using (var r = command.ExecuteReader()) while (r.Read()) names.Add(r.GetString(0));
            if (names.Count == 0) return null;
            if (names.Count != 4) throw new InvalidDataException();
            command.CommandText = "SELECT version FROM scryer_unified_graph";
            using (var r = command.ExecuteReader())
                if (!r.Read() || r.GetInt64(0) != 1 || r.Read()) throw new InvalidDataException();
            var nodes = new List<UnifiedNode>();
            command.CommandText = "SELECT id,path,kind,record_type FROM scryer_unified_nodes ORDER BY path";
            using (var r = command.ExecuteReader())
                while (r.Read()) nodes.Add(new(r.GetString(0), r.GetString(1), r.GetString(2) switch
                { "knowledge" => UnifiedNodeKind.Knowledge, "record" => UnifiedNodeKind.Record, _ => throw new InvalidDataException() },
                    r.IsDBNull(3) ? null : r.GetString(3)));
            var byPath = nodes.ToDictionary(n => n.Path, StringComparer.Ordinal);
            var sources = new Dictionary<long, List<(int Order, UnifiedSource Source)>>();
            command.CommandText = "SELECT edge_id,source_order,node_path,heading FROM scryer_unified_sources ORDER BY edge_id,source_order";
            using (var r = command.ExecuteReader())
                while (r.Read())
                {
                    var id = r.GetInt64(0);
                    if (!sources.TryGetValue(id, out var list)) sources[id] = list = [];
                    list.Add((r.GetInt32(1), new(byPath[r.GetString(2)], r.IsDBNull(3) ? null : r.GetString(3))));
                }
            var edges = new List<UnifiedEdge>();
            command.CommandText = "SELECT id,subject_path,predicate,object_path,time,sidecar_path,entry_index FROM scryer_unified_edges ORDER BY id";
            using (var r = command.ExecuteReader())
                while (r.Read())
                {
                    var id = r.GetInt64(0);
                    sources.Remove(id, out var list);
                    if (list is not null && list.Where((s, i) => s.Order != i).Any()) throw new InvalidDataException();
                    edges.Add(new(byPath[r.GetString(1)], r.GetString(2), byPath[r.GetString(3)],
                        r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5),
                        r.IsDBNull(6) ? null : r.GetInt32(6), list?.Select(s => s.Source).ToArray() ?? []));
                }
            if (sources.Count != 0) throw new InvalidDataException();
            var graph = new UnifiedGraph(nodes, edges);
            Validate(graph);
            // Check identities against the separately stored catalogs, not merely
            // against internally consistent but corrupted graph references.
            foreach (var node in nodes)
            {
                command.Parameters.Clear();
                command.CommandText = node.Kind == UnifiedNodeKind.Knowledge
                    ? "SELECT record_id FROM documents WHERE source_path=$path"
                    : "SELECT id,type FROM scryer_records WHERE id=$id";
                command.Parameters.AddWithValue(node.Kind == UnifiedNodeKind.Knowledge ? "$path" : "$id",
                    node.Kind == UnifiedNodeKind.Knowledge ? node.Path : node.Id);
                using var r = command.ExecuteReader();
                if (!r.Read() || r.GetString(0) != node.Id ||
                    (node.Kind == UnifiedNodeKind.Record && r.GetString(1) != node.RecordType) || r.Read())
                    throw new InvalidDataException();
            }
            return graph;
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or
            InvalidOperationException or InvalidDataException or ArgumentException or KeyNotFoundException or
            InvalidCastException or FormatException or OverflowException)
        { throw new ScryException("Unified graph is incomplete or invalid."); }
    }

    private static void Validate(UnifiedGraph graph)
    {
        if (graph.Nodes.Any(n => string.IsNullOrWhiteSpace(n.Id) || string.IsNullOrWhiteSpace(n.Path) ||
                n.Kind is not (UnifiedNodeKind.Knowledge or UnifiedNodeKind.Record) ||
                (n.Kind == UnifiedNodeKind.Record ? string.IsNullOrWhiteSpace(n.RecordType) : n.RecordType is not null)) ||
            graph.Nodes.Select(n => n.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != graph.Nodes.Count ||
            graph.Nodes.Select(n => n.Path).Distinct(StringComparer.Ordinal).Count() != graph.Nodes.Count)
            throw new InvalidDataException();
        var byPath = graph.Nodes.ToDictionary(n => n.Path, StringComparer.Ordinal);
        bool Known(UnifiedNode n) => byPath.TryGetValue(n.Path, out var actual) && actual == n;
        foreach (var e in graph.Edges)
            if (!Known(e.Subject) || !Known(e.Object) || !Regex.IsMatch(e.Predicate, @"\A[a-z]+(?:_[a-z]+)*\z") ||
                (e.Sidecar is null) != (e.Entry is null) || (e.Entry is not null && e.Entry <= 0) ||
                (e.Sidecar is not null && string.IsNullOrWhiteSpace(e.Sidecar)) ||
                e.Sources.Any(s => !Known(s.Node) || (s.Heading is not null && string.IsNullOrWhiteSpace(s.Heading))))
                throw new InvalidDataException();
    }
}
