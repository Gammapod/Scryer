using System.Text.Json;
using System.Collections.Immutable;
using Microsoft.Data.Sqlite;
using Scryer;
using Scryer.Editorial;

var root = Path.Combine(Path.GetTempPath(), "scryer-editorial-package-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var passed = 0;
try
{
    Run("PACKAGE compiler permissions and article scope", Permissions);
    Run("PACKAGE starting research explicit article boolean", StartingResearch);
    Run("PACKAGE integer IDs distinguish duplicate headings and bodies", Identities);
    Run("PACKAGE search matches existing ranking and deterministic limits", Search);
    Run("PACKAGE directed semantic edges membership and source provenance", Graph);
    Run("PACKAGE bounded resolution exact truncation and stale keys", Resolve);
    Run("PACKAGE bounded Unicode and embedded NUL section text", Unicode);
    Run("PACKAGE missing unsupported incomplete fail closed", Unavailable);
    Run("PACKAGE readonly file unchanged and caller disposal", ReadOnly);
    Run("PACKAGE WAL writer cannot mix snapshot metadata graph search bodies", Snapshot);
    Run("PACKAGE invalid endpoint and section identities rejected", InvalidIdentities);
    Run("PACKAGE orphan ambiguous and unordered provenance rejected", InvalidSources);
    Run("PACKAGE multi-turn runner permission-gated apocrypha and direct research", Runner);
    Run("PACKAGE packet graph filtering preserves direction and turn provenance", PacketGraphs);
    Run("PACKAGE heading context is separate citable direct evidence", HeadingContext);
    Run("PACKAGE Augury receives article aliases from fresh and prior sections", AuguryAliases);
    Run("PACKAGE Augury aliases filter unsafe values and respect limits", AuguryAliasLimits);
    Console.WriteLine($"{passed} editorial package checks passed.");
}
finally { Directory.Delete(root, true); }

void Run(string name, Action action) { action(); passed++; Console.WriteLine("PASS: " + name); }
void Check(bool value, string message = "Assertion failed") { if (!value) throw new Exception(message); }
void Fails(Action action, EditorialFailure failure = EditorialFailure.Adapter)
{
    try { action(); }
    catch (EditorialException e) when (e.Failure == failure) { return; }
    throw new Exception("Expected " + failure);
}
string Fixture(bool eligibleNeighbor = false)
{
    var vault = Path.Combine(root, Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(vault);
    File.WriteAllText(Path.Combine(vault, "a.md"), """
        ---
        id: A
        apocrypha_allowed: true
        starting_research: true
        discoverability: 5
        aliases: [lighthouse]
        ---
        # Alpha
        Beacon first paragraph.
        ## Duplicate
        Beacon identical paragraph.
        ## Duplicate
        Beacon identical paragraph.
        ## Unique
        A unique provenance paragraph. [[c]]
        """);
    File.WriteAllText(Path.Combine(vault, "b.md"), "---\nid: B\napocrypha_allowed: false\nstarting_research: \"true\"\n---\n# Beta\nBeacon second paragraph.\n");
    File.WriteAllText(Path.Combine(vault, "c.md"), "---\nid: C\n" +
        (eligibleNeighbor ? "apocrypha_allowed: true\n" : "") + "---\n# Gamma\nBeacon third paragraph.\n");
    File.WriteAllText(Path.Combine(vault, "d.md"), "---\nid: D\napocrypha_allowed: \"true\"\n---\n# Delta\nBeacon fourth paragraph.\n");
    File.WriteAllText(Path.Combine(vault, "edges.relationships.yaml"), """
        version: 1
        relationships:
          - subject: a
            predicate: knows
            object: B
            time: synthetic-time
            sources: [{article: a, heading: Unique}, {article: C}]
          - subject: B
            predicate: contradicts
            object: A
            sources: []
        """);
    var package = Path.Combine(root, Guid.NewGuid() + ".sqlite");
    SqliteKnowledgePackage.Create(package, VaultCompiler.Compile(vault));
    return package;
}
void Sql(string path, string sql)
{
    using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false, ForeignKeys = false }.ToString());
    db.Open();
    using var command = db.CreateCommand();
    command.CommandText = sql;
    command.ExecuteNonQuery();
}
void Permissions()
{
    var path = Fixture();
    var expected = SqliteKnowledgePackage.ReadEditorialMetadata(path).ToDictionary(x => x.Path);
    using var source = new SqliteEditorialSources(path);
    Check(expected.Values.Select(x => x.Apocrypha).ToHashSet().SetEquals(Enum.GetValues<ApocryphaPermission>()));
    foreach (var node in source.Graph.Nodes)
        Check(node.Apocrypha == expected[node.Key.Article].Apocrypha);
    Check(source.Search("beacon", 100).Select(k => k.Article).Distinct().Count() == 4);
}
void StartingResearch()
{
    var path = Fixture();
    var metadata = SqliteKnowledgePackage.ReadEditorialMetadata(path);
    using var source = new SqliteEditorialSources(path);
    var expected = metadata.Where(m => m.StartingResearch).Select(m => m.Path).ToArray();
    Check(expected.Length == 1 && expected[0].EndsWith("a.md"));
    Check(source.StartingResearch.Select(k => k.Article).SequenceEqual(expected));
    Check(!VaultCompiler.ReadStartingResearch("---\nstarting_research: false\n---\nstarting_research: true"));
    Check(!VaultCompiler.ReadStartingResearch("---\nstarting_research: [true]\n---\nbody"));
    Check(!VaultCompiler.ReadStartingResearch("starting_research: true"));
}
void Identities()
{
    var path = Fixture();
    using var source = new SqliteEditorialSources(path);
    var duplicates = source.Graph.Nodes.Where(n => n.Heading == "Duplicate").ToArray();
    Check(duplicates.Length == 2 && duplicates[0].Key != duplicates[1].Key);
    using var db = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
    db.Open();
    using var command = db.CreateCommand();
    command.CommandText = "SELECT id FROM sections WHERE heading='Duplicate' ORDER BY id";
    using var reader = command.ExecuteReader();
    var ids = new List<long>();
    while (reader.Read()) ids.Add(reader.GetInt64(0));
    Check(duplicates.Select(n => n.Key.Section!.Value).SequenceEqual(ids));
    var hits = source.Search("identical", 20);
    Check(hits.SequenceEqual(duplicates.Select(n => n.Key)));
    Check(source.Resolve(hits[0], 1000) == source.Resolve(hits[1], 1000));
}
void Search()
{
    var path = Fixture();
    using var source = new SqliteEditorialSources(path);
    foreach (var query in new[] { "beacon", "lighthouse", "unique", "the and", "\" OR *", "synthetic-time" })
    {
        var actual = source.Search(query, 50);
        Check(actual.SequenceEqual(source.Search(query, 50)), query);
        Check(actual.Select(k => (k.Article, source.Graph.Nodes.Single(n => n.Key == k).Heading))
            .SequenceEqual(SqliteKnowledgePackage.Search(path, query).Select(h => (h.Path, h.Heading))), query);
        Check(source.Search(query, 1).SequenceEqual(actual.Take(1)));
    }
    Check(source.Search("beacon", 0).IsEmpty);
}
void Graph()
{
    using var source = new SqliteEditorialSources(Fixture());
    var graph = source.Graph;
    var semantic = graph.Edges.Where(e => !e.Membership).ToArray();
    Check(semantic.Length == 3);
    Check(semantic.All(e => e.Subject.Section is null && e.Object.Section is null));
    Check(graph.Edges.Count(e => e.Membership) == graph.Nodes.Count(n => n.Key.Section is not null));
    Check(graph.Edges.Where(e => e.Membership).All(e => e.Subject.Section is null &&
        e.Object.Section is not null && e.Subject.Article == e.Object.Article && e.Sources.IsEmpty));
    var knows = semantic.Single(e => e.Kind == "knows");
    Check(knows.Subject.Article == "a.md" && knows.Object.Article == "b.md");
    Check(knows.Sources.Length == 2 && knows.Sources[0] == graph.Nodes.Single(n => n.Heading == "Unique").Key &&
        knows.Sources[1] == graph.Nodes.Single(n => n.Key.Article == "c.md" && n.Key.Section is null).Key);
    using var provenance = JsonDocument.Parse(knows.Origin);
    Check(provenance.RootElement.GetProperty("Sidecar").GetString() == "edges.relationships.yaml");
    Check(provenance.RootElement.GetProperty("Entry").GetInt32() == 1);
    Check(provenance.RootElement.GetProperty("Time").GetString() == "synthetic-time");
    Check(semantic.Single(e => e.Kind == "contradicts").Subject.Article == "b.md");
    Check(semantic.Single(e => e.Kind == "linked_to").Object.Article == "c.md");
    Check(graph.Edges.Select(e => e.Identity).Distinct().Count() == graph.Edges.Length);
}
void Resolve()
{
    var path = Fixture();
    using var source = new SqliteEditorialSources(path);
    using var other = new SqliteEditorialSources(path);
    Check(source.PackageId != other.PackageId);
    var key = source.Search("first", 1).Single();
    var full = source.Resolve(key, 1000);
    Check(!full.Truncated && full.Text.Contains("first paragraph") && !full.Text.Contains("identical"));
    foreach (var limit in new[] { 0, 1, 8, full.Text.Length - 1, full.Text.Length, full.Text.Length + 1 })
    {
        var actual = source.Resolve(key, limit);
        Check(actual.Text == full.Text[..Math.Min(limit, full.Text.Length)] && actual.Truncated == (limit < full.Text.Length));
    }
    Fails(() => other.Resolve(key, 10), EditorialFailure.MissingSource);
    Fails(() => source.Resolve(key with { Article = "b.md" }, 10), EditorialFailure.MissingSource);
    Fails(() => source.Resolve(key with { Section = 9999 }, 10), EditorialFailure.MissingSource);
    Fails(() => source.Resolve(key with { Section = null }, 10), EditorialFailure.MissingSource);
}
void Unavailable()
{
    var missing = Path.Combine(root, "missing.sqlite");
    Fails(() => new SqliteEditorialSources(missing));
    Check(!File.Exists(missing));
    foreach (var version in new[] { 0, 4, 6 })
    {
        var path = Fixture();
        Sql(path, $"PRAGMA user_version={version}");
        Fails(() => new SqliteEditorialSources(path));
    }
    var broken = Fixture();
    Sql(broken, "DROP TABLE semantic_relationship_sources");
    Fails(() => new SqliteEditorialSources(broken));
    using var exclusive = new FileStream(broken, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    Check(exclusive.Length > 0, "Failed construction must release its package handle.");
}
void Unicode()
{
    var vault = Path.Combine(root, Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(vault);
    File.WriteAllText(Path.Combine(vault, "unicode.md"), "---\nid: Unicode\n---\n# Unicode\n😀 café\0still present 🌟 end.\n");
    var corpus = VaultCompiler.Compile(vault);
    var expected = corpus.Sections.Single().Text;
    Check(expected.Contains('\0') && expected.Contains("😀"));
    var path = Path.Combine(root, Guid.NewGuid() + ".sqlite");
    SqliteKnowledgePackage.Create(path, corpus);
    using var source = new SqliteEditorialSources(path);
    var key = source.Graph.Nodes.Single(n => n.Key.Section is not null).Key;
    Check(source.Resolve(key, 1000) == new ResolvedSource(expected, false));
    for (var bound = 0; bound <= expected.Length + 1; bound++)
    {
        var actual = source.Resolve(key, bound);
        var count = Math.Min(bound, expected.Length);
        if (count > 0 && char.IsHighSurrogate(expected[count - 1])) count--;
        Check(actual.Text == expected[..count] && actual.Truncated == (bound < expected.Length));
    }
}
void ReadOnly()
{
    var path = Fixture();
    var before = File.ReadAllBytes(path);
    File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
    try
    {
        var source = new SqliteEditorialSources(path);
        var key = source.Search("beacon", 1).Single();
        Check(source.Resolve(key, 10).Text.Length == 10);
        source.Dispose();
        source.Dispose();
        try { source.Search("beacon", 1); throw new Exception("Disposed search accepted"); }
        catch (ObjectDisposedException) { }
        try { source.Resolve(key, 10); throw new Exception("Disposed resolution accepted"); }
        catch (ObjectDisposedException) { }
        try { _ = source.Graph; throw new Exception("Disposed graph access accepted"); }
        catch (ObjectDisposedException) { }
        Check(File.Exists(path), "The adapter must retain the caller-owned package.");
        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        Check(exclusive.Length == before.Length, "Disposal must release the package handle.");
        var after = new byte[before.Length];
        exclusive.ReadExactly(after);
        Check(before.SequenceEqual(after));
    }
    finally { File.SetAttributes(path, FileAttributes.Normal); }
}
void Snapshot()
{
    var path = Fixture();
    Sql(path, "PRAGMA journal_mode=WAL");
    using var source = new SqliteEditorialSources(path);
    var key = source.Search("first", 1).Single();
    var before = source.Resolve(key, 1000);
    var graph = source.Graph;
    Sql(path, """
        BEGIN;
        UPDATE documents SET markdown='# Changed' WHERE source_path='a.md';
        UPDATE sections SET body='replacementtoken' WHERE source_path='a.md';
        UPDATE section_search SET body='replacementtoken' WHERE rowid IN (SELECT id FROM sections WHERE source_path='a.md');
        DELETE FROM semantic_relationship_sources;
        DELETE FROM semantic_relationships;
        COMMIT;
        """);
    Check(source.Resolve(key, 1000) == before && source.Graph == graph);
    Check(source.Search("replacementtoken", 100).IsEmpty && source.Search("first", 1).Single() == key);
    using var fresh = new SqliteEditorialSources(path);
    Check(fresh.Search("replacementtoken", 100).Length > 0 && fresh.Graph.Edges.All(e => e.Membership));
    Check(fresh.Graph.Nodes.Where(n => n.Key.Article == "a.md").All(n => n.Apocrypha == ApocryphaPermission.Missing));
}
void InvalidIdentities()
{
    foreach (var sql in new[]
    {
        "UPDATE semantic_relationships SET subject_id='WRONG' WHERE id=1",
        "UPDATE semantic_relationships SET object_path='missing.md' WHERE id=1",
        "UPDATE sections SET record_id='WRONG' WHERE id=1",
        "UPDATE sections SET source_path='missing.md' WHERE id=1",
        "UPDATE semantic_relationships SET predicate='bad predicate' WHERE id=1",
        "UPDATE semantic_relationships SET entry_index=NULL WHERE id=1"
    })
    {
        var path = Fixture();
        Sql(path, sql);
        Fails(() => new SqliteEditorialSources(path));
    }
}
void InvalidSources()
{
    foreach (var sql in new[]
    {
        "UPDATE semantic_relationship_sources SET article_id='WRONG' WHERE source_order=0",
        "UPDATE semantic_relationship_sources SET heading='Missing' WHERE source_order=0",
        "UPDATE semantic_relationship_sources SET heading='Duplicate' WHERE source_order=0",
        "UPDATE semantic_relationship_sources SET relationship_id=999",
        "UPDATE semantic_relationship_sources SET source_order=8 WHERE source_order=0",
        "UPDATE semantic_relationship_sources SET article_path='missing.md' WHERE source_order=0"
    })
    {
        var path = Fixture();
        Sql(path, sql);
        Fails(() => new SqliteEditorialSources(path));
    }
}

void Runner()
{
    // Compile a second explicit-true article for a real eligible neighbor.
    var path = Fixture(eligibleNeighbor: true);
    using var source = new SqliteEditorialSources(path);
    var generation = new ScriptedGeneration();
    var runner = new EditorialRunner(source, generation);
    var first = runner.RunAsync("first").GetAwaiter().GetResult();
    Check(first.Status == TurnStatus.Completed, JsonSerializer.Serialize(first.Stages));
    Check(first.Stages.Single(s => s.Stage == EditorialStage.Apocrypha).Status == StageStatus.Succeeded);
    var apocrypha = first.Projections.Single(p => p.Stage == EditorialStage.Apocrypha);
    Check(apocrypha.Sources.Select(s => s.Source.Article).ToHashSet().SetEquals(["a.md", "c.md"]));
    Check(apocrypha.Sources.All(s => s.Source.Section is not null &&
        source.Graph.Nodes.Single(n => n.Key == s.Source).Apocrypha == ApocryphaPermission.Allowed &&
        s.Text == source.Resolve(s.Source, 10000).Text));
    Check(apocrypha.Sources.All(s => !s.Text.Contains("identical paragraph")));
    var second = runner.RunAsync("second").GetAwaiter().GetResult();
    Check(second.Status == TurnStatus.Completed, JsonSerializer.Serialize(second.Stages));
    Check(second.Stages.Single(s => s.Stage == EditorialStage.Speculate).Status == StageStatus.Succeeded);
    var speculate = second.Projections.Single(p => p.Stage == EditorialStage.Speculate);
    Check(speculate.Sources.Select(s => s.Source).ToHashSet().SetEquals(second.DirectEvidence));
    Check(speculate.Sources.All(s => s.Source.Article != "c.md"));
    Check(speculate.Request.History.Length == 1 && speculate.Request.History[0].Responses.Any(r => r.Mode == EditorialStage.Apocrypha));
    Check(speculate.Request.ResponsePrefix.Any(r => r.Mode == EditorialStage.Scry));
    Check(generation.Requests.Any(r => r.Stage == EditorialStage.Apocrypha && r.Request == apocrypha.Request));
    Check(generation.Requests.Any(r => r.Stage == EditorialStage.Speculate && r.Request == speculate.Request));
    Check(runner.Packets.Length == 2);
}

void AuguryAliases()
{
    using var source = new SqliteEditorialSources(Fixture());
    var generation = new ScriptedGeneration();
    var runner = new EditorialRunner(source, generation);
    var first = runner.RunAsync("beacon").GetAwaiter().GetResult();
    Check(first.Status == TurnStatus.Completed);
    var firstAugury = generation.Requests.First(r => r.Stage == EditorialStage.Augury).Request;
    Check(firstAugury.Evidence.Any(e => e.Aliases.Contains("lighthouse")));
    Check(firstAugury.Evidence.Any(e => e.Aliases.IsEmpty));
    var second = runner.RunAsync("unmatchedsyntheticquery").GetAwaiter().GetResult();
    Check(second.Status == TurnStatus.Completed);
    var prior = generation.Requests.Last(r => r.Stage == EditorialStage.Augury).Request;
    Check(prior.Evidence.Any(e => e.Text == "" && e.Aliases.Contains("lighthouse")));
    Check(generation.Requests.Where(r => r.Stage != EditorialStage.Augury)
        .SelectMany(r => r.Request.Evidence).All(e => e.Aliases.IsEmpty));
}

void AuguryAliasLimits()
{
    var path = Fixture();
    var aliases = new[] { "valid", "bad\u001bname", new string('x', 257) }
        .Concat(Enumerable.Range(0, 20).Select(i => "name" + i)).ToArray();
    Sql(path, "UPDATE sections SET aliases_json = '" + JsonSerializer.Serialize(aliases) + "' WHERE source_path='a.md'");
    using var source = new SqliteEditorialSources(path);
    var key = source.Search("beacon", 20).First(k => k.Article == "a.md");
    var available = source.AliasesFor(key);
    Check(available.Length == 16 && available[0] == "valid");
    Check(!available.Contains("bad\u001bname") && available.All(a => a.Length <= 256));
    var generation = new ScriptedGeneration();
    var runner = new EditorialRunner(source, generation, new EditorialPolicy { MaxContext = 150, MaxBody = 30 });
    runner.RunAsync("beacon").GetAwaiter().GetResult();
    var request = generation.Requests.First(r => r.Stage == EditorialStage.Augury).Request;
    Check(request.Evidence.Any(e => !e.Aliases.IsEmpty));
    EditorialJsonProtocol.CreateRequest(EditorialStage.Augury, request, new EditorialPolicy { MaxContext = 150, MaxBody = 30 });
    Check(request.Evidence.Sum(e => e.Handle.Length + e.Title.Length + e.Heading.Length + e.Text.Length +
        e.Aliases.Sum(a => a.Length)) + request.Query.Length <= 150);
}

void PacketGraphs()
{
    // EDITORIAL-SYNTHETIC: packet graphs retain authored direction, remove
    // edges whose source provenance is outside the view, and union turn/role
    // provenance without promoting adjacent sections into direct research.
    using var source = new SqliteEditorialSources(Fixture());
    var runner = new EditorialRunner(source, new ScriptedGeneration());
    var first = runner.RunAsync("first").GetAwaiter().GetResult();
    var second = runner.RunAsync("second").GetAwaiter().GetResult();
    Check(first.Status == TurnStatus.Completed && second.Status == TurnStatus.Completed);
    var knows = source.Graph.Edges.Single(e => e.Kind == "knows");
    var contradicts = source.Graph.Edges.Single(e => e.Kind == "contradicts");
    Check(!first.Adjacent.Edges.Any(e => e.Identity == knows.Identity),
        "The core's unselected provenance section is outside the adjacent view.");
    Check(first.Adjacent.Edges.Contains(contradicts) && second.Adjacent.Edges.Contains(contradicts));
    Check(contradicts.Subject.Article == "b.md" && contradicts.Object.Article == "a.md",
        "Undirected neighbor discovery must not reverse the stored semantic edge.");
    var research = runner.Research;
    Check(research.Graph.Edges.All(e => source.Graph.Edges.Contains(e)));
    Check(research.Edges.Single(e => e.Identity == contradicts.Identity).Contributions
        .SequenceEqual(new[] { new ResearchContribution(1, "adjacent"), new ResearchContribution(2, "adjacent") }));
    Check(research.DirectSections.ToHashSet().SetEquals(first.Selected.Concat(second.Selected)));
    foreach (var packet in runner.Packets)
    foreach (var graph in new[] { packet.Direct, packet.Adjacent })
    {
        var keys = graph.Nodes.Select(n => n.Key).ToHashSet();
        Check(graph.Edges.All(e => keys.Contains(e.Subject) && keys.Contains(e.Object) && e.Sources.All(keys.Contains)));
    }
}

void HeadingContext()
{
    var vault = Path.Combine(root, Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(vault);
    File.WriteAllText(Path.Combine(vault, "a.md"), """
        ---
        id: A
        apocrypha_allowed: true
        ---
        Introductory material. [[b]]

        Parent
        ======
        Parent body.
        ## Branch
        Branch body.
        ### Duplicate
        needle one.
        ### Duplicate
        needle two.
        ## Other
        Other body.
        ### Leaf
        Another body.
        """);
    File.WriteAllText(Path.Combine(vault, "b.md"), "---\nid: B\napocrypha_allowed: true\n---\n# Neighbor\nNeighbor body.");
    var package = Path.Combine(root, Guid.NewGuid() + ".sqlite");
    SqliteKnowledgePackage.Create(package, VaultCompiler.Compile(vault));
    using var source = new SqliteEditorialSources(package);
    var duplicates = source.Graph.Nodes.Where(n => n.Heading == "Duplicate").ToArray();
    Check(duplicates.Length == 2);
    var context = source.ContextFor(duplicates[0].Key);
    Check(context.Select(k => source.Graph.Nodes.Single(n => n.Key == k).Heading.Replace("\r\n", "\n"))
        .SequenceEqual(new[] { "(preamble)", "Parent\n======", "Branch" }));
    Check(source.ContextFor(duplicates[1].Key).SequenceEqual(context));
    var leaf = source.Graph.Nodes.Single(n => n.Heading == "Leaf");
    Check(source.ContextFor(leaf.Key).Select(k => source.Graph.Nodes.Single(n => n.Key == k).Heading.Replace("\r\n", "\n"))
        .SequenceEqual(new[] { "(preamble)", "Parent\n======", "Other" }));
    var runner = new EditorialRunner(source, new ContextGeneration());
    var packet = runner.RunAsync("needle").GetAwaiter().GetResult();
    Check(packet.Status == TurnStatus.Completed, JsonSerializer.Serialize(packet.Stages));
    Check(packet.Selected.ToHashSet().SetEquals(duplicates.Select(n => n.Key)));
    Check(packet.DirectEvidence.Take(2).SequenceEqual(packet.Selected));
    Check(packet.DirectEvidence.Length == 5 && packet.DirectEvidence.Distinct().Count() == 5);
    Check(runner.Research.DirectSections.ToHashSet().SetEquals(packet.DirectEvidence));
    foreach (var stage in new[] { EditorialStage.Scry, EditorialStage.Apocrypha, EditorialStage.Speculate })
    {
        var projection = packet.Projections.Single(p => p.Stage == stage);
        Check(projection.Sources.Take(2).Select(s => s.Source).SequenceEqual(packet.Selected));
        Check(packet.DirectEvidence.All(k => projection.Sources.Any(s => s.Source == k)));
        Check(packet.Responses.Single(r => r.Mode == stage).Citations.Contains(
            projection.Sources.Single(s => s.Source == context[0]).Handle));
    }
    var constrained = new EditorialRunner(source, new ContextGeneration(), new EditorialPolicy { MaxItems = 2 });
    var limited = constrained.RunAsync("needle").GetAwaiter().GetResult();
    var scry = limited.Projections.Single(p => p.Stage == EditorialStage.Scry);
    Check(scry.Sources.Select(s => s.Source).SequenceEqual(limited.Selected));
    Check(scry.Omitted.ToHashSet().SetEquals(context));
}

sealed class ContextGeneration : IEditorialGeneration
{
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new SelectionProposal(request.Evidence.Take(2).Select(e => e.Handle).ToImmutableArray(),
            Judgment.True, Judgment.False) { QuestionType = EditorialQuestionType.Interpretive });
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new AnswerProposal("Synthetic response.", [request.Evidence.FirstOrDefault(e => e.Heading == "(preamble)")?.Handle ?? request.Evidence.Last().Handle],
            stage == EditorialStage.Scry ? Judgment.True : Judgment.Unknown, Judgment.False) { EvidenceState = stage == EditorialStage.Scry ? EditorialEvidenceState.Strong : EditorialEvidenceState.None });
}

sealed class ScriptedGeneration : IEditorialGeneration
{
    public List<(EditorialStage Stage, EditorialRequest Request)> Requests { get; } = [];
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken)
    {
        Requests.Add((EditorialStage.Augury, request));
        return Task.FromResult(new SelectionProposal([request.Evidence[0].Handle],
            request.Query == "second" ? Judgment.True : Judgment.False, Judgment.False) { QuestionType = EditorialQuestionType.Interpretive });
    }
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken cancellationToken)
    {
        Requests.Add((stage, request));
        return Task.FromResult(new AnswerProposal("Scripted synthetic response.", [request.Evidence[0].Handle],
            stage == EditorialStage.Scry ? request.Query == "first" ? Judgment.True : Judgment.False : Judgment.Unknown,
            stage == EditorialStage.Scry ? Judgment.True : Judgment.Unknown) { EvidenceState = stage == EditorialStage.Scry ? (request.Query == "first" ? EditorialEvidenceState.Strong : EditorialEvidenceState.Partial) : EditorialEvidenceState.None });
    }
}
