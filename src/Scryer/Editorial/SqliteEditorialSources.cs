using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using Markdig;
using Markdig.Syntax;

namespace Scryer.Editorial;

/// <summary>
/// Caller-owned v5 knowledge snapshot. One read-only connection and deferred read
/// transaction cover every read; ordinary SQLite writers cannot change this view.
/// Dispose promptly: rollback-journal writers may be blocked and WAL files may grow.
/// This is not protection against hostile file replacement or writes bypassing SQLite.
/// </summary>
public sealed class SqliteEditorialSources : IEditorialSources, IEditorialStartingResearch, IEditorialSectionContext, IEditorialAliases, IDisposable
{
    private readonly object gate = new();
    private readonly SqliteConnection db;
    private readonly SqliteTransaction transaction;
    private readonly Dictionary<string, SourceNode> articles = new(StringComparer.Ordinal);
    private readonly Dictionary<long, SourceNode> sections = [];
    private readonly Dictionary<SourceKey, ImmutableArray<SourceKey>> sectionContext = [];
    private readonly Dictionary<string, double> weights = new(StringComparer.Ordinal);
    private readonly HashSet<string> startingResearch = new(StringComparer.Ordinal);
    private readonly SourceGraph graph;
    private bool disposed;

    public string PackageId { get; } = Guid.NewGuid().ToString("N");
    public ImmutableArray<SourceKey> StartingResearch
    {
        get { lock (gate) { ThrowIfDisposed(); return startingResearch.OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => articles[p].Key).ToImmutableArray(); } }
    }
    public SourceGraph Graph
    {
        get { lock (gate) { ThrowIfDisposed(); return graph; } }
    }

    public SqliteEditorialSources(string path)
    {
        db = new(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false,
            Cache = SqliteCacheMode.Private
        }.ToString());
        try
        {
            db.Open();
            transaction = db.BeginTransaction(deferred: true);
            using (var version = Command("PRAGMA user_version"))
                if (Convert.ToInt32(version.ExecuteScalar()) != 5) throw Invalid();
            // The compiler creates UTF-8 packages; bounded blob decoding below
            // must not silently reinterpret a manually constructed UTF-16 database.
            using (var encoding = Command("PRAGMA encoding"))
                if (!Equals(encoding.ExecuteScalar(), "UTF-8")) throw Invalid();
            // This read also establishes the snapshot before metadata or graph loading.
            graph = LoadGraph();
            using var validate = Command("""
                SELECT s.id FROM section_search JOIN sections s ON s.id=section_search.rowid LIMIT 0
                """);
            using var ignored = validate.ExecuteReader();
        }
        catch
        {
            db.Dispose();
            throw Invalid();
        }
    }

    private SqliteCommand Command(string sql)
    {
        var command = db.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        return command;
    }

    private static EditorialException Invalid() => new(EditorialFailure.Adapter);

    public ImmutableArray<string> AliasesFor(SourceKey section)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            if (section.Package != PackageId || section.Section is not long id ||
                !sections.TryGetValue(id, out var node) || node.Key != section) throw Invalid();
            using var command = Command("SELECT aliases_json FROM sections WHERE id=$id");
            command.Parameters.AddWithValue("$id", id);
            try
            {
                var json = command.ExecuteScalar() as string ?? throw Invalid();
                return (JsonSerializer.Deserialize<string[]>(json) ?? []).Where(a => EditorialText.Safe(a, 256))
                    .Distinct(StringComparer.Ordinal).Take(16).ToImmutableArray();
            }
            catch (JsonException) { throw Invalid(); }
        }
    }

    private SourceGraph LoadGraph()
    {
        // Deliberate first-slice limitation: the complete knowledge graph is loaded,
        // and the existing permission/discoverability parsers read full Markdown.
        // Bodies are not retained here or expanded into later section resolutions.
        using (var command = Command("SELECT source_path,record_id,markdown FROM documents ORDER BY source_path COLLATE BINARY"))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var path = reader.GetString(0);
                var id = reader.GetString(1);
                if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(id)) throw Invalid();
                var markdown = reader.GetString(2);
                var key = new SourceKey(PackageId, path);
                if (!articles.TryAdd(path, new(key, id, Path.GetFileNameWithoutExtension(path), "",
                        VaultCompiler.ReadApocryphaPermission(markdown)))) throw Invalid();
                weights.Add(path, 0.5 + VaultCompiler.Discoverability(markdown) / 6.0);
                if (VaultCompiler.ReadStartingResearch(markdown)) startingResearch.Add(path);
            }
        var edges = ImmutableArray.CreateBuilder<SourceEdge>();
        var stacks = new Dictionary<string, List<(int Level, SourceKey Key)>>(StringComparer.Ordinal);
        var preambles = new Dictionary<string, SourceKey>(StringComparer.Ordinal);
        using (var command = Command("SELECT id,source_path,record_id,title,heading,body FROM sections ORDER BY id"))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var id = reader.GetInt64(0);
                var path = reader.GetString(1);
                if (id <= 0 || !articles.TryGetValue(path, out var article) ||
                    article.RecordId != reader.GetString(2)) throw Invalid();
                var key = new SourceKey(PackageId, path, id);
                if (!sections.TryAdd(id, new(key, article.RecordId, reader.GetString(3),
                        reader.GetString(4), article.Apocrypha))) throw Invalid();
                var body = reader.GetString(5);
                var first = Markdown.Parse(body).FirstOrDefault();
                if (!stacks.TryGetValue(path, out var stack)) stacks[path] = stack = [];
                if (first is HeadingBlock heading && heading.Span.Start == 0)
                {
                    while (stack.Count > 0 && stack[^1].Level >= heading.Level) stack.RemoveAt(stack.Count - 1);
                    sectionContext[key] = (preambles.TryGetValue(path, out var preamble) ? new[] { preamble } : [])
                        .Concat(stack.Select(item => item.Key)).ToImmutableArray();
                    stack.Add((heading.Level, key));
                }
                else
                {
                    sectionContext[key] = [];
                    if (!string.IsNullOrWhiteSpace(body) && stack.Count == 0 && !preambles.ContainsKey(path))
                        preambles.Add(path, key);
                }
                edges.Add(new($"{PackageId}:membership:{id}", article.Key, key,
                    "contains", "sections", [], Membership: true));
            }

        // v5 knowledge-only semantic graph, including compiler-retained wiki edges.
        // The separate unified record extension and raw topic links are not merged.
        // Sidecar IDs are case-insensitive in the compiler; paths remain ordinal.
        var uniqueIds = articles.Values.GroupBy(a => a.RecordId, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() == 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        SourceNode Article(string path, string id)
        {
            if (!articles.TryGetValue(path, out var node) ||
                !StringComparer.OrdinalIgnoreCase.Equals(node.RecordId, id) ||
                !uniqueIds.Contains(node.RecordId)) throw Invalid();
            return node;
        }
        var sources = new Dictionary<long, List<SourceKey>>();
        using (var command = Command("""
            SELECT relationship_id,source_order,article_path,article_id,heading
            FROM semantic_relationship_sources ORDER BY relationship_id,source_order
            """))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var id = reader.GetInt64(0);
                if (!sources.TryGetValue(id, out var list)) sources.Add(id, list = []);
                if (reader.GetInt64(1) != list.Count) throw Invalid();
                var article = Article(reader.GetString(2), reader.GetString(3));
                var key = article.Key;
                if (!reader.IsDBNull(4))
                {
                    var heading = reader.GetString(4);
                    var matches = sections.Values.Where(s => s.Key.Article == key.Article && s.Heading == heading).ToArray();
                    if (string.IsNullOrWhiteSpace(heading) || heading == "(preamble)" || matches.Length != 1) throw Invalid();
                    key = matches[0].Key;
                }
                list.Add(key);
            }
        var identities = new HashSet<long>();
        using (var command = Command("""
            SELECT id,subject_path,subject_id,predicate,object_path,object_id,time,sidecar_path,entry_index
            FROM semantic_relationships ORDER BY id
            """))
        using (var reader = command.ExecuteReader())
            while (reader.Read())
            {
                var id = reader.GetInt64(0);
                var subject = Article(reader.GetString(1), reader.GetString(2));
                var predicate = reader.GetString(3);
                var obj = Article(reader.GetString(4), reader.GetString(5));
                var time = reader.IsDBNull(6) ? null : reader.GetString(6);
                var sidecar = reader.IsDBNull(7) ? null : reader.GetString(7);
                long? entry = reader.IsDBNull(8) ? null : reader.GetInt64(8);
                if (id <= 0 || !identities.Add(id) || !Regex.IsMatch(predicate, @"\A[a-z]+(?:_[a-z]+)*\z") ||
                    (sidecar is null) != (entry is null) || entry <= 0 ||
                    (sidecar is not null && string.IsNullOrWhiteSpace(sidecar))) throw Invalid();
                sources.Remove(id, out var list);
                // Origin is local structured provenance, never a model-facing field.
                var origin = JsonSerializer.Serialize(new { Table = "semantic_relationships", Id = id, Time = time, Sidecar = sidecar, Entry = entry });
                edges.Add(new($"{PackageId}:semantic:{id}", subject.Key, obj.Key, predicate,
                    origin, list?.ToImmutableArray() ?? []));
            }
        if (sources.Count != 0) throw Invalid();
        return new(articles.Values.Concat(sections.Values).ToImmutableArray(), edges.ToImmutable());
    }

    public ImmutableArray<SourceKey> ContextFor(SourceKey section)
    {
        lock (gate)
        {
            ThrowIfDisposed();
            if (!sectionContext.TryGetValue(section, out var context))
                throw new EditorialException(EditorialFailure.MissingSource);
            return context;
        }
    }

    public ImmutableArray<SourceKey> Search(string query, int limit)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        lock (gate)
        {
            ThrowIfDisposed();
            if (limit == 0) return [];
            try
            {
                // Same literal terms, BM25, discoverability and content-first policy as
                // SqliteKnowledgePackage.SearchEvidence; use this transaction, not its
                // path-based API. Actual IDs distinguish even identical section bodies.
                var terms = Regex.Matches(query, @"[\p{L}\p{N}]+").Select(m => m.Value)
                    .Where(w => !StopWords.Contains(w)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (terms.Length > 1) terms = terms.Where(w => !w.Equals("like", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (terms.Length == 0) return [];
                var expression = string.Join(" OR ", terms.Select(t => $"\"{t}\""));
                var hits = Ranked($"{{title heading aliases body}} : ({expression})");
                if (hits.Count == 0) hits = Ranked(expression);
                else
                {
                    var direct = Ranked($"{{heading body}} : ({expression})");
                    var paths = direct.Select(h => h.Key.Article).ToHashSet(StringComparer.Ordinal);
                    var keys = direct.Select(h => h.Key).ToHashSet();
                    hits = hits.Where(h => !paths.Contains(h.Key.Article) || keys.Contains(h.Key)).ToList();
                }
                return hits.Take(limit).Select(h => h.Key).ToImmutableArray();
            }
            catch (Exception e) when (e is SqliteException or InvalidOperationException or KeyNotFoundException)
            { throw Invalid(); }
        }
    }

    private List<(SourceKey Key, double Score)> Ranked(string expression)
    {
        using var command = Command("""
            SELECT s.id,s.source_path,bm25(section_search,0.5,8.0,0.5,3.0,0.1) AS rank
            FROM section_search JOIN sections s ON s.id=section_search.rowid
            WHERE section_search MATCH $query
            ORDER BY rank,s.record_id COLLATE BINARY,s.heading COLLATE BINARY,s.id
            """);
        command.Parameters.AddWithValue("$query", expression);
        using var reader = command.ExecuteReader();
        var hits = new List<(SourceKey Key, double Score)>();
        while (reader.Read())
        {
            var node = sections[reader.GetInt64(0)];
            if (node.Key.Article != reader.GetString(1)) throw Invalid();
            hits.Add((node.Key, -reader.GetDouble(2) * weights[node.Key.Article]));
        }
        return hits.OrderByDescending(h => h.Score).ToList();
    }

    public ResolvedSource Resolve(SourceKey section, int maxCharacters)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentOutOfRangeException.ThrowIfNegative(maxCharacters);
        lock (gate)
        {
            ThrowIfDisposed();
            if (section.Package != PackageId || section.Section is not long id ||
                !sections.TryGetValue(id, out var node) || node.Key != section)
                throw new EditorialException(EditorialFailure.MissingSource);
            try
            {
                // A byte prefix avoids SQLite's text-substr termination at embedded
                // NUL. Four UTF-8 bytes per requested character plus one lookahead
                // suffice; a decoder leaves any partial trailing scalar unconsumed.
                // The returned string is bounded in .NET UTF-16 characters.
                using var command = Command("SELECT substr(CAST(body AS BLOB),1,$count) FROM sections WHERE id=$id AND source_path=$path");
                command.Parameters.AddWithValue("$count", 4L * ((long)maxCharacters + 1));
                command.Parameters.AddWithValue("$id", id);
                command.Parameters.AddWithValue("$path", section.Article);
                if (command.ExecuteScalar() is not byte[] bytes) throw Invalid();
                var chars = new char[bytes.Length];
                new UTF8Encoding(false, true).GetDecoder().Convert(bytes, chars, flush: false,
                    out _, out var written, out _);
                var text = new string(chars, 0, written);
                if (text.Length <= maxCharacters) return new(text, false);
                var length = maxCharacters;
                if (length > 0 && char.IsHighSurrogate(text[length - 1])) length--;
                return new(text[..length], true);
            }
            catch (Exception e) when (e is SqliteException or InvalidOperationException or DecoderFallbackException) { throw Invalid(); }
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            try { transaction.Dispose(); }
            finally { db.Dispose(); }
        }
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(disposed, this);
    private static readonly HashSet<string> StopWords = new(
        ["what", "who", "where", "why", "how", "when", "the", "are", "does", "do", "is", "a", "an", "of", "and", "tell", "me", "about", "they", "their", "them"],
        StringComparer.OrdinalIgnoreCase);
}
