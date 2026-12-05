using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Scryer;

// Experimental development package. It is not an access-control boundary.
public static class SqliteKnowledgePackage
{
    public static void Create(string path, VaultCompilation corpus)
    {
        // Reserve the destination without overwriting an existing file.
        using (new FileStream(path, FileMode.CreateNew, FileAccess.Write)) { }
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
            db.Open();
            using var transaction = db.BeginTransaction();
            using var schema = db.CreateCommand();
            schema.CommandText = """
                PRAGMA user_version = 2;
                CREATE TABLE documents (
                    source_path TEXT PRIMARY KEY, record_id TEXT NOT NULL, markdown TEXT NOT NULL
                );
                CREATE TABLE sections (
                    id INTEGER PRIMARY KEY, record_id TEXT NOT NULL, title TEXT NOT NULL,
                    heading TEXT NOT NULL, body TEXT NOT NULL, source_path TEXT NOT NULL,
                    aliases_json TEXT NOT NULL, links_json TEXT NOT NULL
                );
                CREATE VIRTUAL TABLE section_search USING fts5(title, heading, aliases, body, frontmatter, tokenize='porter unicode61');
                """;
            schema.ExecuteNonQuery();
            foreach (var document in corpus.Documents)
            {
                using var insertDocument = db.CreateCommand();
                insertDocument.CommandText = "INSERT INTO documents (source_path, record_id, markdown) VALUES ($path, $record, $markdown)";
                insertDocument.Parameters.AddWithValue("$path", document.Path);
                insertDocument.Parameters.AddWithValue("$record", document.RecordId);
                insertDocument.Parameters.AddWithValue("$markdown", document.Markdown);
                insertDocument.ExecuteNonQuery();
            }
            foreach (var section in corpus.Sections)
            {
                using var insert = db.CreateCommand();
                insert.CommandText = """
                    INSERT INTO sections (record_id, title, heading, body, source_path, aliases_json, links_json)
                    VALUES ($record, $title, $heading, $body, $path, $aliases, $links);
                    INSERT INTO section_search (rowid, title, heading, aliases, body, frontmatter)
                    VALUES (last_insert_rowid(), $title, $heading, $searchAliases, $body, $frontmatter);
                    """;
                insert.Parameters.AddWithValue("$record", section.RecordId);
                insert.Parameters.AddWithValue("$title", section.Title);
                insert.Parameters.AddWithValue("$heading", section.Heading);
                insert.Parameters.AddWithValue("$body", section.Text);
                insert.Parameters.AddWithValue("$path", section.Path);
                insert.Parameters.AddWithValue("$aliases", JsonSerializer.Serialize(section.Aliases));
                insert.Parameters.AddWithValue("$links", JsonSerializer.Serialize(section.Links));
                insert.Parameters.AddWithValue("$searchAliases", string.Join(" ", section.Aliases));
                insert.Parameters.AddWithValue("$frontmatter", section.Frontmatter);
                insert.ExecuteNonQuery();
            }
            transaction.Commit();
        }
        catch
        {
            File.Delete(path);
            throw;
        }
    }

    public static IReadOnlyList<(string RecordId, string Heading, string Path, double Rank)> Search(string path, string query)
        => SearchEvidence(path, query).Select(hit =>
            (hit.Section.RecordId, hit.Section.Heading, hit.Section.Path, -hit.Score)).ToArray();

    public static IReadOnlyList<SearchHit> SearchEvidence(string path, string query)
    {
        try { return SearchEvidenceCore(path, query); }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
        {
            throw new ScryException("Knowledge package is missing, incompatible, or unreadable. Rebuild or check the package.");
        }
    }

    private static IReadOnlyList<SearchHit> SearchEvidenceCore(string path, string query)
    {
        // FTS syntax is not accepted from user input. Each word is a literal term.
        var terms = Regex.Matches(query, @"[\p{L}\p{N}]+").Select(m => m.Value)
            .Where(w => !StopWords.Contains(w)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        // "Like" may be a literal single-word search, but in multi-word
        // questions it often creates broad, unrelated matches.
        if (terms.Length > 1)
            terms = terms.Where(w => !w.Equals("like", StringComparison.OrdinalIgnoreCase)).ToArray();
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        db.Open();
        using var version = db.CreateCommand();
        version.CommandText = "PRAGMA user_version";
        var schemaVersion = Convert.ToInt32(version.ExecuteScalar());
        if (schemaVersion is not (1 or 2)) throw new InvalidOperationException("Unsupported package schema.");
        // Validate the expected tables even if there are no searchable terms.
        using var validate = db.CreateCommand();
        validate.CommandText = "SELECT s.record_id, s.title, s.heading, s.body, s.source_path, s.aliases_json, s.links_json FROM section_search JOIN sections s ON s.id = section_search.rowid LIMIT 0";
        using (validate.ExecuteReader()) { }
        if (terms.Length == 0) return [];
        var expression = string.Join(" OR ", terms.Select(term => $"\"{term}\""));
        var hits = RunSearch(db, $"{{title heading aliases body}} : ({expression})", limit: false);
        if (hits.Count != 0)
        {
            // Titles and aliases are repeated for every section. If this note
            // has section-level matches, suppress its title/alias-only sections.
            var direct = RunSearch(db, $"{{heading body}} : ({expression})", limit: false);
            var directPaths = direct.Select(hit => hit.Section.Path).ToHashSet(StringComparer.Ordinal);
            var directSections = direct.Select(hit => (hit.Section.Path, hit.Section.Heading, hit.Section.Text)).ToHashSet();
            return hits.Where(hit => !directPaths.Contains(hit.Section.Path) ||
                directSections.Contains((hit.Section.Path, hit.Section.Heading, hit.Section.Text))).Take(50).ToArray();
        }
        // Metadata-only matches are useful for discovery, but should not crowd
        // out sections whose actual content matches the inquiry.
        return schemaVersion == 1 ? hits : RunSearch(db, expression);
    }

    private static IReadOnlyList<SearchHit> RunSearch(SqliteConnection db, string expression, bool limit = true)
    {
        using var command = db.CreateCommand();
        command.CommandText = """
            SELECT s.record_id, s.title, s.heading, s.body, s.source_path, s.aliases_json, s.links_json,
                   bm25(section_search, 0.5, 8.0, 0.5, 3.0, 0.1) AS rank
            FROM section_search JOIN sections s ON s.id = section_search.rowid
            WHERE section_search MATCH $query ORDER BY rank, s.record_id, s.heading
            """ + (limit ? " LIMIT 50" : "");
        command.Parameters.AddWithValue("$query", expression);
        using var reader = command.ExecuteReader();
        var hits = new List<SearchHit>();
        while (reader.Read())
        {
            var section = new KnowledgeSection(reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetString(4),
                JsonSerializer.Deserialize<string[]>(reader.GetString(5)) ?? throw new JsonException(),
                JsonSerializer.Deserialize<string[]>(reader.GetString(6)) ?? throw new JsonException());
            hits.Add(new(section, -reader.GetDouble(7), ["SQLite full-text rank"]));
        }
        return hits;
    }

    private static readonly HashSet<string> StopWords = new(
        ["what", "who", "where", "why", "how", "when", "the", "are", "does", "do", "is", "a", "an", "of", "and", "tell", "me", "about", "they", "their", "them"],
        StringComparer.OrdinalIgnoreCase);
}
