using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace Scryer;

public sealed record TopicEdge(string SourcePath, string SourceHeading, string AuthoredLink, string TargetPath, string? TargetHeading);
public sealed record TopicGraph(IReadOnlyList<string> Topics, IReadOnlyList<TopicEdge> Edges);
public sealed record InquiryArticle(string Path, string Heading, double Score, int Incoming, int Outgoing, string? Salience, bool InvalidSalience);
public sealed record InspectionSource(string Id, string Path, string? Heading);
public sealed record InspectionRelationship(string SubjectId, string SubjectPath, string Predicate, string ObjectId, string ObjectPath, string? Time, string Sidecar, int Entry, IReadOnlyList<InspectionSource> Sources);
public sealed record RelationshipSearchResult(string RecordId, string Heading, string Path, double Rank, IReadOnlyList<InspectionRelationship> Relationships);

// Experimental development package. It is not an access-control boundary.
public static class SqliteKnowledgePackage
{
    // Optional in v5: unversioned or invalid metadata falls back to runtime chunking.
    public static IReadOnlyList<SnippetSpan> PreviewChunks(string path, KnowledgeSection section)
    {
        IReadOnlyList<SnippetSpan> Fallback() => SnippetPreview.Chunks(section.Text);
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var version = db.CreateCommand();
            version.CommandText = "SELECT version FROM preview_chunk_format";
            using (var versions = version.ExecuteReader())
            {
                if (!versions.Read() || versions.GetValue(0) is not long value || value != 1 || versions.Read())
                    return Fallback();
            }
            using var command = db.CreateCommand();
            command.CommandText = """
                SELECT c.chunk_order, c.start_offset, c.end_offset FROM preview_chunks c
                WHERE c.section_id = (SELECT id FROM sections WHERE source_path=$path AND heading=$heading AND body=$body ORDER BY id LIMIT 1)
                ORDER BY c.chunk_order
                """;
            command.Parameters.AddWithValue("$path", section.Path);
            command.Parameters.AddWithValue("$heading", section.Heading);
            command.Parameters.AddWithValue("$body", section.Text);
            using var reader = command.ExecuteReader();
            var index = 0;
            var stored = new List<SnippetSpan>();
            var maxRows = Math.Min((long)section.Text.Length, 100L + 10L * ((section.Text.Length + 99L) / 100L));
            while (reader.Read())
            {
                if (index >= maxRows || reader.GetValue(0) is not long order ||
                    reader.GetValue(1) is not long start || reader.GetValue(2) is not long end ||
                    order != index || start != (stored.Count == 0 ? 0 : stored[^1].End) ||
                    end <= start || end > section.Text.Length || end - start > 100 ||
                    (end < section.Text.Length && char.IsHighSurrogate(section.Text[(int)end - 1]) &&
                     char.IsLowSurrogate(section.Text[(int)end])))
                    return Fallback();
                stored.Add(new((int)start, (int)end));
                index++;
            }
            return (stored.Count == 0 ? 0 : stored[^1].End) == section.Text.Length ? stored : Fallback();
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException or OverflowException)
        { return Fallback(); }
    }
    public static (IReadOnlyList<RelationshipSearchResult> Hits, NavigationResult? Result) NavigateScripted(string path, string query)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using (var version = db.CreateCommand())
            {
                version.CommandText = "PRAGMA user_version";
                if (Convert.ToInt32(version.ExecuteScalar()) != 5)
                    throw new ScryException("Package navigation requires a v5 knowledge package. Rebuild the package.");
            }
            using (var validate = db.CreateCommand())
            {
                validate.CommandText = "SELECT r.id, r.subject_id, r.subject_path, r.predicate, r.object_id, r.object_path, r.time, r.sidecar_path, r.entry_index, s.relationship_id, s.source_order, s.article_id, s.article_path, s.heading FROM semantic_relationships r LEFT JOIN semantic_relationship_sources s ON s.relationship_id = r.id LIMIT 0";
                using var ignored = validate.ExecuteReader();
            }
            var hits = Search(path, query).Select(hit =>
                new RelationshipSearchResult(hit.RecordId, hit.Heading, hit.Path, hit.Rank, [])).ToArray();
            if (hits.Length == 0) return (hits, null);
            VaultDocument? Document(string documentPath)
            {
                using var command = db.CreateCommand();
                command.CommandText = "SELECT record_id, markdown FROM documents WHERE source_path = $path";
                command.Parameters.AddWithValue("$path", documentPath);
                using var reader = command.ExecuteReader();
                return reader.Read() ? new VaultDocument(documentPath, reader.GetString(0), reader.GetString(1)) : null;
            }
            IReadOnlyList<SemanticRelationship> Relationships(string documentPath)
            {
                using var command = db.CreateCommand();
                command.CommandText = """
                    SELECT id, subject_id, subject_path, predicate, object_id, object_path, time, sidecar_path, entry_index
                    FROM semantic_relationships WHERE subject_path = $path OR object_path = $path ORDER BY id LIMIT 17
                    """;
                command.Parameters.AddWithValue("$path", documentPath);
                using var reader = command.ExecuteReader();
                var edges = new List<SemanticRelationship>();
                while (reader.Read())
                {
                    using var sourceCommand = db.CreateCommand();
                    sourceCommand.CommandText = """
                        SELECT article_id, article_path, heading FROM semantic_relationship_sources
                        WHERE relationship_id = $id ORDER BY source_order
                        """;
                    sourceCommand.Parameters.AddWithValue("$id", reader.GetInt64(0));
                    using var sourceReader = sourceCommand.ExecuteReader();
                    var sources = new List<RelationshipSource>();
                    while (sourceReader.Read())
                        sources.Add(new(sourceReader.GetString(0), sourceReader.GetString(1),
                            sourceReader.IsDBNull(2) ? null : sourceReader.GetString(2)));
                    edges.Add(new(reader.GetString(1), reader.GetString(2), reader.GetString(3),
                        reader.GetString(4), reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6),
                        reader.GetString(7), reader.GetInt32(8), sources));
                }
                return edges;
            }
            var result = OfflineNavigation.Run(hits[0].Path, Document, Relationships,
                request => request.Offers.FirstOrDefault()?.Handle, traceSelectedMetadata: true,
                finishedReason: "script finished (no offers)");
            return (hits, result);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
        {
            throw new ScryException("Package navigation unavailable. Rebuild or check the v5 knowledge package.");
        }
    }

    public static IReadOnlyList<RelationshipSearchResult> InspectRelationships(string path, string query)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var version = db.CreateCommand();
            version.CommandText = "PRAGMA user_version";
            if (Convert.ToInt32(version.ExecuteScalar()) != 5)
                throw new ScryException("Relationship inspection requires a v5 knowledge package. Rebuild the package.");
            using var edges = db.CreateCommand();
            edges.CommandText = """
                SELECT id, subject_id, subject_path, predicate, object_id, object_path, time, sidecar_path, entry_index
                FROM semantic_relationships WHERE subject_path = $path OR object_path = $path ORDER BY id
                """;
            var parameter = edges.Parameters.Add("$path", SqliteType.Text);
            using var sources = db.CreateCommand();
            sources.CommandText = """
                SELECT article_id, article_path, heading FROM semantic_relationship_sources
                WHERE relationship_id = $id ORDER BY source_order
                """;
            var sourceId = sources.Parameters.Add("$id", SqliteType.Integer);
            // Validate both relationship tables even for a query with no matches.
            using (var validate = db.CreateCommand())
            {
                validate.CommandText = "SELECT r.id, r.subject_id, r.subject_path, r.predicate, r.object_id, r.object_path, r.time, r.sidecar_path, r.entry_index, s.relationship_id, s.source_order, s.article_id, s.article_path, s.heading FROM semantic_relationships r LEFT JOIN semantic_relationship_sources s ON s.relationship_id = r.id LIMIT 0";
                using var ignored = validate.ExecuteReader();
            }
            var results = new List<RelationshipSearchResult>();
            foreach (var hit in Search(path, query))
            {
                parameter.Value = hit.Path;
                var relationships = new List<InspectionRelationship>();
                using var reader = edges.ExecuteReader();
                while (reader.Read())
                {
                    sourceId.Value = reader.GetInt64(0);
                    var relationshipSources = new List<InspectionSource>();
                    using (var sourceReader = sources.ExecuteReader())
                        while (sourceReader.Read())
                            relationshipSources.Add(new(sourceReader.GetString(0), sourceReader.GetString(1), sourceReader.IsDBNull(2) ? null : sourceReader.GetString(2)));
                    relationships.Add(new(reader.GetString(1), reader.GetString(2), reader.GetString(3),
                        reader.GetString(4), reader.GetString(5), reader.IsDBNull(6) ? null : reader.GetString(6),
                        reader.GetString(7), reader.GetInt32(8), relationshipSources));
                }
                results.Add(new(hit.RecordId, hit.Heading, hit.Path, hit.Rank, relationships));
            }
            return results;
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new ScryException("Relationship inspection unavailable. Rebuild or check the v5 knowledge package.");
        }
    }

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
                PRAGMA user_version = 5;
                CREATE TABLE documents (
                    source_path TEXT PRIMARY KEY, record_id TEXT NOT NULL, markdown TEXT NOT NULL,
                    salience TEXT, invalid_salience INTEGER NOT NULL
                );
                CREATE TABLE sections (
                    id INTEGER PRIMARY KEY, record_id TEXT NOT NULL, title TEXT NOT NULL,
                    heading TEXT NOT NULL, body TEXT NOT NULL, source_path TEXT NOT NULL,
                    aliases_json TEXT NOT NULL, links_json TEXT NOT NULL
                );
                CREATE TABLE preview_chunks (
                    section_id INTEGER NOT NULL REFERENCES sections(id),
                    chunk_order INTEGER NOT NULL, start_offset INTEGER NOT NULL, end_offset INTEGER NOT NULL,
                    PRIMARY KEY (section_id, chunk_order)
                );
                CREATE TABLE preview_chunk_format (version INTEGER NOT NULL);
                INSERT INTO preview_chunk_format VALUES (1);
                CREATE TABLE topic_links (
                    source_section_id INTEGER NOT NULL REFERENCES sections(id),
                    authored_link TEXT NOT NULL,
                    target_path TEXT NOT NULL REFERENCES documents(source_path),
                    target_section_id INTEGER REFERENCES sections(id)
                );
                CREATE INDEX topic_links_source ON topic_links(source_section_id);
                CREATE INDEX topic_links_target ON topic_links(target_path);
                CREATE TABLE semantic_relationships (
                    id INTEGER PRIMARY KEY, subject_id TEXT NOT NULL, subject_path TEXT NOT NULL REFERENCES documents(source_path),
                    predicate TEXT NOT NULL,
                    object_id TEXT NOT NULL, object_path TEXT NOT NULL REFERENCES documents(source_path),
                    time TEXT, sidecar_path TEXT NOT NULL, entry_index INTEGER NOT NULL
                );
                CREATE TABLE semantic_relationship_sources (
                    relationship_id INTEGER NOT NULL REFERENCES semantic_relationships(id),
                    source_order INTEGER NOT NULL, article_id TEXT NOT NULL,
                    article_path TEXT NOT NULL REFERENCES documents(source_path), heading TEXT
                );
                CREATE VIRTUAL TABLE section_search USING fts5(title, heading, aliases, body, frontmatter, tokenize='porter unicode61');
                """;
            schema.ExecuteNonQuery();
            foreach (var document in corpus.Documents)
            {
                using var insertDocument = db.CreateCommand();
                insertDocument.CommandText = "INSERT INTO documents (source_path, record_id, markdown, salience, invalid_salience) VALUES ($path, $record, $markdown, $salience, $invalid)";
                insertDocument.Parameters.AddWithValue("$path", document.Path);
                insertDocument.Parameters.AddWithValue("$record", document.RecordId);
                insertDocument.Parameters.AddWithValue("$markdown", document.Markdown);
                insertDocument.Parameters.AddWithValue("$salience", (object?)document.Salience ?? DBNull.Value);
                insertDocument.Parameters.AddWithValue("$invalid", document.InvalidSalience ? 1 : 0);
                insertDocument.ExecuteNonQuery();
            }
            for (var index = 0; index < corpus.Sections.Count; index++)
            {
                var section = corpus.Sections[index];
                using var insert = db.CreateCommand();
                insert.CommandText = """
                    INSERT INTO sections (id, record_id, title, heading, body, source_path, aliases_json, links_json)
                    VALUES ($id, $record, $title, $heading, $body, $path, $aliases, $links);
                    INSERT INTO section_search (rowid, title, heading, aliases, body, frontmatter)
                    VALUES (last_insert_rowid(), $title, $heading, $searchAliases, $body, $frontmatter);
                    """;
                insert.Parameters.AddWithValue("$record", section.RecordId);
                insert.Parameters.AddWithValue("$id", index + 1);
                insert.Parameters.AddWithValue("$title", section.Title);
                insert.Parameters.AddWithValue("$heading", section.Heading);
                insert.Parameters.AddWithValue("$body", section.Text);
                insert.Parameters.AddWithValue("$path", section.Path);
                insert.Parameters.AddWithValue("$aliases", JsonSerializer.Serialize(section.Aliases));
                insert.Parameters.AddWithValue("$links", JsonSerializer.Serialize(section.Links));
                insert.Parameters.AddWithValue("$searchAliases", string.Join(" ", section.Aliases));
                insert.Parameters.AddWithValue("$frontmatter", section.Frontmatter);
                insert.ExecuteNonQuery();
                var chunks = SnippetPreview.Chunks(section.Text);
                for (var chunkIndex = 0; chunkIndex < chunks.Count; chunkIndex++)
                {
                    using var chunk = db.CreateCommand();
                    chunk.CommandText = "INSERT INTO preview_chunks VALUES ($section, $order, $start, $end)";
                    chunk.Parameters.AddWithValue("$section", index + 1);
                    chunk.Parameters.AddWithValue("$order", chunkIndex);
                    chunk.Parameters.AddWithValue("$start", chunks[chunkIndex].Start);
                    chunk.Parameters.AddWithValue("$end", chunks[chunkIndex].End);
                    chunk.ExecuteNonQuery();
                }
            }
            foreach (var link in corpus.Links ?? [])
            {
                using var insert = db.CreateCommand();
                insert.CommandText = "INSERT INTO topic_links (source_section_id, authored_link, target_path, target_section_id) VALUES ($source, $authored, $target, $section)";
                insert.Parameters.AddWithValue("$source", link.SourceSectionIndex + 1);
                insert.Parameters.AddWithValue("$authored", link.AuthoredLink);
                insert.Parameters.AddWithValue("$target", link.TargetPath);
                insert.Parameters.AddWithValue("$section", link.TargetSectionIndex is int target ? target + 1 : DBNull.Value);
                insert.ExecuteNonQuery();
            }
            var relationshipId = 0;
            foreach (var edge in corpus.Relationships ?? [])
            {
                relationshipId++;
                using var insert = db.CreateCommand();
                insert.CommandText = """
                    INSERT INTO semantic_relationships VALUES ($id, $subject, $subjectPath, $predicate,
                        $object, $objectPath, $time, $file, $entry)
                    """;
                insert.Parameters.AddWithValue("$id", relationshipId);
                insert.Parameters.AddWithValue("$subject", edge.SubjectId);
                insert.Parameters.AddWithValue("$subjectPath", edge.SubjectPath);
                insert.Parameters.AddWithValue("$predicate", edge.Predicate);
                insert.Parameters.AddWithValue("$object", edge.ObjectId);
                insert.Parameters.AddWithValue("$objectPath", edge.ObjectPath);
                insert.Parameters.AddWithValue("$time", (object?)edge.Time ?? DBNull.Value);
                insert.Parameters.AddWithValue("$file", edge.File);
                insert.Parameters.AddWithValue("$entry", edge.Index);
                insert.ExecuteNonQuery();
                for (var i = 0; i < edge.Sources.Count; i++)
                {
                    var source = edge.Sources[i];
                    using var sourceInsert = db.CreateCommand();
                    sourceInsert.CommandText = "INSERT INTO semantic_relationship_sources VALUES ($id, $order, $article, $path, $heading)";
                    sourceInsert.Parameters.AddWithValue("$id", relationshipId);
                    sourceInsert.Parameters.AddWithValue("$order", i);
                    sourceInsert.Parameters.AddWithValue("$article", source.ArticleId);
                    sourceInsert.Parameters.AddWithValue("$path", source.ArticlePath);
                    sourceInsert.Parameters.AddWithValue("$heading", (object?)source.Heading ?? DBNull.Value);
                    sourceInsert.ExecuteNonQuery();
                }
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

    public static TopicGraph ReadGraph(string path)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var version = db.CreateCommand();
            version.CommandText = "PRAGMA user_version";
            if (Convert.ToInt32(version.ExecuteScalar()) is not (3 or 4 or 5))
                throw new InvalidOperationException("Package has no topic graph.");
            using var topicsCommand = db.CreateCommand();
            topicsCommand.CommandText = "SELECT source_path FROM documents ORDER BY source_path";
            using var topicsReader = topicsCommand.ExecuteReader();
            var topics = new List<string>();
            while (topicsReader.Read()) topics.Add(topicsReader.GetString(0));
            topicsReader.Close();
            using var edgesCommand = db.CreateCommand();
            edgesCommand.CommandText = """
                SELECT s.source_path, s.heading, l.authored_link, l.target_path, target.heading
                FROM topic_links l JOIN sections s ON s.id = l.source_section_id
                LEFT JOIN sections target ON target.id = l.target_section_id
                ORDER BY s.source_path, s.id, l.rowid
                """;
            using var reader = edgesCommand.ExecuteReader();
            var edges = new List<TopicEdge>();
            while (reader.Read())
                edges.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2),
                    reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4)));
            return new(topics, edges);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new ScryException("Topic graph is unavailable. Rebuild or check the knowledge package.");
        }
    }

    public static IReadOnlyList<InquiryArticle> InspectInquiry(string path, string query)
        => InspectInquiry(path, query, out _);

    public static IReadOnlyList<InquiryArticle> InspectInquiry(string path, string query, out IReadOnlyList<InquirySection> topSections)
    {
        topSections = [];
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var version = db.CreateCommand();
            version.CommandText = "PRAGMA user_version";
            if (Convert.ToInt32(version.ExecuteScalar()) is not (4 or 5))
                throw new InvalidOperationException();
            var hits = SearchEvidence(path, query);
            using var command = db.CreateCommand();
            command.CommandText = """
                SELECT d.salience, d.invalid_salience,
                  (SELECT COUNT(DISTINCT source.source_path)
                   FROM topic_links l JOIN sections source ON source.id = l.source_section_id
                   WHERE l.target_path = d.source_path AND source.source_path <> d.source_path),
                  (SELECT COUNT(DISTINCT l.target_path)
                   FROM topic_links l JOIN sections source ON source.id = l.source_section_id
                   WHERE source.source_path = d.source_path AND l.target_path <> d.source_path)
                FROM documents d WHERE d.source_path = $path
                """;
            var parameter = command.Parameters.Add("$path", SqliteType.Text);
            var articles = new List<InquiryArticle>();
            foreach (var hit in hits.GroupBy(h => h.Section.Path, StringComparer.Ordinal).Select(group => group.First()))
            {
                parameter.Value = hit.Section.Path;
                using var reader = command.ExecuteReader();
                if (!reader.Read()) throw new InvalidOperationException();
                articles.Add(new(hit.Section.Path, hit.Section.Heading, hit.Score, reader.GetInt32(2), reader.GetInt32(3),
                    reader.IsDBNull(0) ? null : reader.GetString(0), reader.GetInt32(1) != 0));
            }
            var byPath = articles.ToDictionary(a => a.Path, StringComparer.Ordinal);
            topSections = hits.Take(ScryWorkflow.EvidenceLimit).Select(hit =>
            {
                var article = byPath[hit.Section.Path];
                return new InquirySection(hit.Section.Path, hit.Section.Heading, hit.Score, article.Salience, article.InvalidSalience);
            }).ToArray();
            return articles;
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException or ScryException)
        {
            throw new ScryException("Inquiry report unavailable. Rebuild or check the knowledge package.");
        }
    }

    public static IReadOnlyList<SearchHit> SearchEvidence(string path, string query)
    {
        try { return SearchEvidenceCore(path, query); }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
        {
            throw new ScryException("Knowledge package is missing, incompatible, or unreadable. Rebuild or check the package.");
        }
    }

    public static string[] ReadAliases(string path, string sourcePath)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT aliases_json FROM sections WHERE source_path = $path LIMIT 1";
            command.Parameters.AddWithValue("$path", sourcePath);
            return command.ExecuteScalar() is string json ? JsonSerializer.Deserialize<string[]>(json) ?? [] : [];
        }
        catch (Exception e) when (e is SqliteException or JsonException or InvalidOperationException or IOException or UnauthorizedAccessException)
        { throw new ScryException("Could not read article aliases from the knowledge package."); }
    }

    public static CompositionEvidence? ReadArticleContext(string path, KnowledgeSection selected)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT heading,body FROM sections WHERE source_path=$path ORDER BY id";
            command.Parameters.AddWithValue("$path", selected.Path);
            using var reader = command.ExecuteReader();
            var sections = new List<(string Heading, string Body)>();
            while (reader.Read()) sections.Add((reader.GetString(0), reader.GetString(1)));
            var matches = sections.Select((section, index) => (section, index))
                .Where(x => x.section.Heading == selected.Heading && x.section.Body == selected.Text).ToArray();
            if (matches.Length != 1) throw new ScryException("Selected section context is missing or ambiguous.");
            if (Markdig.Markdown.Parse(selected.Text).FirstOrDefault() is Markdig.Syntax.HeadingBlock { Level: 1 }) return null;
            for (var i = matches[0].index - 1; i >= 0; i--)
            {
                var blocks = Markdig.Markdown.Parse(sections[i].Body).ToArray();
                if (blocks.FirstOrDefault() is not Markdig.Syntax.HeadingBlock { Level: 1 }) continue;
                if (!blocks.Skip(1).Any(b => b is not Markdig.Syntax.ThematicBreakBlock)) return null;
                return new(selected.Title, sections[i].Heading, sections[i].Body, selected.Aliases);
            }
            return null;
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException)
        { throw new ScryException("Article context is unavailable. Rebuild or check the knowledge package."); }
    }

    public static CompositionEvidence ReadArticleBody(string path, string sourcePath)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT markdown FROM documents WHERE source_path = $path";
            command.Parameters.AddWithValue("$path", sourcePath);
            var markdown = command.ExecuteScalar() as string ?? throw new InvalidOperationException();
            var body = VaultCompiler.ArticleBody(markdown);
            if (body.Length > ScryWorkflow.ArticleCharacterLimit)
                throw new ScryException($"The selected article is too large for a full-article scry (limit {ScryWorkflow.ArticleCharacterLimit} characters).");
            return new(Path.GetFileNameWithoutExtension(sourcePath), "(full article)", body);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            throw new ScryException("Selected article is unavailable. Rebuild or check the knowledge package.");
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
        if (schemaVersion is not (1 or 2 or 3 or 4 or 5)) throw new InvalidOperationException("Unsupported package schema.");
        // Validate the expected tables even if there are no searchable terms.
        using var validate = db.CreateCommand();
        validate.CommandText = "SELECT s.record_id, s.title, s.heading, s.body, s.source_path, s.aliases_json, s.links_json FROM section_search JOIN sections s ON s.id = section_search.rowid LIMIT 0";
        using (validate.ExecuteReader()) { }
        if (terms.Length == 0) return [];
        var expression = string.Join(" OR ", terms.Select(term => $"\"{term}\""));
        var hits = RunSearch(db, $"{{title heading aliases body}} : ({expression})", schemaVersion, limit: false);
        if (hits.Count != 0)
        {
            // Titles and aliases are repeated for every section. If this note
            // has section-level matches, suppress its title/alias-only sections.
            var direct = RunSearch(db, $"{{heading body}} : ({expression})", schemaVersion, limit: false);
            var directPaths = direct.Select(hit => hit.Section.Path).ToHashSet(StringComparer.Ordinal);
            var directSections = direct.Select(hit => (hit.Section.Path, hit.Section.Heading, hit.Section.Text)).ToHashSet();
            return hits.Where(hit => !directPaths.Contains(hit.Section.Path) ||
                directSections.Contains((hit.Section.Path, hit.Section.Heading, hit.Section.Text))).Take(50).ToArray();
        }
        // Metadata-only matches are useful for discovery, but should not crowd
        // out sections whose actual content matches the inquiry.
        return schemaVersion == 1 ? hits : RunSearch(db, expression, schemaVersion);
    }

    private static IReadOnlyList<SearchHit> RunSearch(SqliteConnection db, string expression, int schemaVersion, bool limit = true)
    {
        using var command = db.CreateCommand();
        command.CommandText = """
            SELECT s.record_id, s.title, s.heading, s.body, s.source_path, s.aliases_json, s.links_json,
                   bm25(section_search, 0.5, 8.0, 0.5, 3.0, 0.1) AS rank,
            """ + (schemaVersion >= 4 ? "d.salience, COALESCE(d.invalid_salience, 0)" : "NULL, 0") + """

            FROM section_search JOIN sections s ON s.id = section_search.rowid
            LEFT JOIN documents d ON d.source_path = s.source_path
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
            hits.Add(new(section, -reader.GetDouble(7), ["SQLite full-text rank"],
                reader.IsDBNull(8) ? null : reader.GetString(8), reader.GetInt32(9) != 0));
        }
        return hits;
    }

    private static readonly HashSet<string> StopWords = new(
        ["what", "who", "where", "why", "how", "when", "the", "are", "does", "do", "is", "a", "an", "of", "and", "tell", "me", "about", "they", "their", "them"],
        StringComparer.OrdinalIgnoreCase);
}
