using Microsoft.Data.Sqlite;
using Scryer;

var root = Path.Combine(Path.GetTempPath(), "scryer-unified-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    void Write(string name, string text) => File.WriteAllText(Path.Combine(root, name), text);
    void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    Write("k.md", "---\nid: K\n---\n# Knowledge\n[[k2]]\n");
    Write("k2.md", "---\nid: K2\n---\n# Other\n");
    Write("k3.md", "---\nid: K3\n---\n# Third\n[[k2]] [[r]]\n");
    Write("r.md", "---\nid: R\nscryer_kind: record\nname: Note\ntype: letter\nsender: A\n---\n# Record\nSecret\n");
    Write("r2.md", "---\nid: R2\nscryer_kind: record\nname: Note two\ntype: letter\nsender: A\n---\nUnheaded.\n");
    Write("bad.md", "---\nid: BAD\nscryer_kind: record\nname: Bad\ntype: letter\nsender: A\nlocked: false\n---\nSecret\n");
    Write("invalid.md", "---\nid: INVALID\nscryer_kind: record\nname: Missing sender\ntype: letter\n---\nSecret\n");
    Write("x.relationships.yaml", """
        version: 1
        relationships:
          - {subject: k, predicate: knows, object: K2, sources: []}
          - {subject: K, predicate: refers_to, object: r, sources: [{article: R, heading: Record}]}
          - {subject: R, predicate: refers_to, object: K, sources: [{article: R2}]}
          - {subject: R, predicate: refers_to, object: R2, sources: []}
          - {subject: K2, predicate: refers_to, object: K, sources: [{article: R2}]}
          - {subject: K, predicate: refers_to, object: BAD, sources: []}
          - {subject: K, predicate: refers_to, object: INVALID, sources: []}
          - {subject: K, predicate: refers_to, object: R, sources: [{article: BAD}]}
          - {subject: K, predicate: refers_to, object: R, sources: [{article: R2, heading: Missing}]}
        """);
    var corpus = VaultCompiler.Compile(root);
    var graph = corpus.UnifiedGraph!;
    Check(graph.Nodes.Count == 5 && graph.Edges.Count == 6, "mixed nodes and all endpoint combinations");
    Check(graph.Edges.Any(e => e.Subject.Id == "K3" && e.Object.Id == "K2" && e.Predicate == "linked_to" && e.Sidecar is null), "knowledge wiki preserved");
    Check(!graph.Edges.Any(e => e.Subject.Id == "K3" && e.Object.Id == "R"), "no record wiki association");
    Check(graph.Edges.Count(e => e.Subject.Id == "K" && e.Object.Id == "K2") == 1, "sidecar deduplication");
    Check(graph.Edges.Any(e => e.Sources.Any(s => s.Node.Id == "R2" && s.Heading is null)), "unheaded source");
    Check(graph.Edges.Any(e => e.Sources.Any(s => s.Node.Id == "R" && s.Heading == "Record")), "headed source");
    Check(corpus.Relationships!.Count == 2 && corpus.Relationships.All(e => e.Sources.Count == 0), "legacy graph excludes record source and endpoints");
    foreach (var index in new[] { 2, 3, 4, 5 })
        Check(!corpus.Warnings.Any(w => w.Contains($"x.relationships.yaml: relationship {index} ")),
            $"valid mixed entry {index} must not warn");
    foreach (var index in new[] { 6, 7, 8, 9 })
        Check(corpus.Warnings.Any(w => w.Contains($"x.relationships.yaml: relationship {index} ")),
            $"invalid mixed entry {index} must warn");
    Write("diagnostics.relationships.yaml", """
        version: 1
        relationships:
          - {subject: K, predicate: refers_to, object: K2, sources: [{article: R2}]}
          - {subject: K, predicate: refers_to, object: K2, sources: [{article: R, heading: Record}]}
          - {subject: K, predicate: refers_to, object: K2, sources: [{article: R, heading: Missing}]}
          - {subject: K, predicate: refers_to, object: K2, sources: [{article: R2, heading: Missing}]}
          - {subject: K, predicate: refers_to, object: K2, sources: [{article: missing}]}
        """);
    var diagnosed = VaultCompiler.Compile(root);
    foreach (var index in new[] { 1, 2 })
        Check(!diagnosed.Warnings.Any(w => w.Contains($"diagnostics.relationships.yaml: relationship {index} ")),
            $"valid record source {index} must not warn");
    foreach (var index in new[] { 3, 4, 5 })
        Check(diagnosed.Warnings.Any(w => w.Contains($"diagnostics.relationships.yaml: relationship {index} ")),
            $"bad source {index} must warn even when another sidecar has a valid same-numbered entry");
    Check(diagnosed.Relationships!.All(e => e.File != "diagnostics.relationships.yaml"),
        "record-source-only entries excluded from legacy graph");
    Check(diagnosed.UnifiedGraph!.Edges.Count(e => e.Sidecar == "diagnostics.relationships.yaml") == 2,
        "only valid record-source-only entries compiled");
    File.Delete(Path.Combine(root, "diagnostics.relationships.yaml"));
    Write("suppression.relationships.yaml", """
        version: 1
        relationships:
          - {subject: K3, predicate: refers_to, object: K2, sources: [{article: R2}]}
        """);
    var suppression = VaultCompiler.Compile(root);
    Check(suppression.Relationships!.Any(e => e.SubjectId == "K3" && e.ObjectId == "K2" && e.Predicate == "linked_to") &&
        suppression.UnifiedGraph!.Edges.Count(e => e.Subject.Id == "K3" && e.Object.Id == "K2") == 1 &&
        suppression.UnifiedGraph.Edges.Any(e => e.Subject.Id == "K3" && e.Object.Id == "K2" && e.Predicate == "refers_to"),
        "mixed authored edge suppresses generic wiki edge only in unified graph");
    File.Delete(Path.Combine(root, "suppression.relationships.yaml"));
    var package = Path.Combine(root, "package.sqlite");
    SqliteKnowledgePackage.Create(package, corpus);
    var loaded = UnifiedGraphPackage.Load(package)!;
    Check(loaded.Nodes.Single(n => n.Id == "R").RecordType == "letter" && loaded.Edges.Count == 6, "package roundtrip");
    var graphJson = System.Text.Json.JsonSerializer.Serialize(loaded);
    Check(!graphJson.Contains("Secret", StringComparison.Ordinal) &&
        !graphJson.Contains("Note two", StringComparison.Ordinal),
        "mixed graph excludes record payload and display names");
    Check(SqliteKnowledgePackage.ReadGraph(package).Topics.All(p => !p.StartsWith("r")), "old topic graph isolation");
    var knowledgeEvidence = new LocalEvidence(new("title", "heading", "BODY-SECRET"), "k.md");
    var readEvidence = RecordKnowledgeSearch.Evidence(new("R", "Note", "letter", "BODY-SECRET"));
    var opened = new[] { new OracleGraphProjection.OpenRecord("R", "Note", "letter", "A") };
    var projected = OracleGraphProjection.FromPackage(package, "unchanged query", [knowledgeEvidence, readEvidence], opened);
    var provider = System.Text.Json.JsonSerializer.Serialize(OracleInput.Evidence(projected));
    Check(projected.Query == "unchanged query" && projected.Anchors.Count == 2, "mixed anchors and query");
    Check(provider.Contains("record:1") && provider.Contains("Note") && provider.Contains("letter"), "opened metadata and opaque handle");
    Check(!provider.Contains("BODY-SECRET") && !provider.Contains("Note two") && !provider.Contains("r2.md") &&
        !provider.Contains("x.relationships.yaml") && !provider.Contains("RecordId\\\":\\\"R2") &&
        !provider.Contains("x.relationships") && !provider.Contains("Sidecar"), "unopened and provenance redacted");
    var onlyRead = OracleGraphProjection.FromPackage(package, "q", [readEvidence], opened);
    Check(onlyRead.Status == "ok" && onlyRead.Anchors.Single() == "record:1", "read-only anchor");
    var stale = OracleGraphProjection.FromPackage(package, "q", [readEvidence], []);
    Check(stale.Status == "fallback_missing", "stale unopened marker cannot anchor");
    var forged = OracleGraphProjection.FromPackage(package, "q",
        [new LocalEvidence(new("", "", ""), "r.md")], opened);
    Check(forged.Status == "fallback_missing", "record path cannot masquerade as knowledge");
    Check(System.Text.Json.JsonSerializer.Serialize(OracleInput.Evidence(onlyRead)) ==
        System.Text.Json.JsonSerializer.Serialize(OracleInput.Evidence(OracleGraphProjection.FromPackage(package, "q", [readEvidence], opened))),
        "deterministic handles");
    Write("aaa.md", "---\nid: DISCONNECTED\nscryer_kind: record\nname: Unrelated\ntype: letter\nsender: A\n---\nNothing\n");
    var extraPackage = Path.Combine(root, "extra.sqlite");
    SqliteKnowledgePackage.Create(extraPackage, VaultCompiler.Compile(root));
    var extra = OracleGraphProjection.FromPackage(extraPackage, "q", [readEvidence], opened);
    Check(System.Text.Json.JsonSerializer.Serialize(onlyRead.GraphOnly) ==
        System.Text.Json.JsonSerializer.Serialize(extra.GraphOnly), "disconnected record cannot alter handles");
    File.Delete(Path.Combine(root, "aaa.md"));
    try
    {
        OracleGraphProjection.FromPackage(package, "q", [readEvidence],
            [opened[0] with { Name = new string('x', 257) }]);
        throw new Exception("oversized metadata accepted");
    }
    catch (ScryException) { }
    var longId = new string('z', 257);
    var unknownLongId = OracleGraphProjection.FromPackage(package, "q", [readEvidence],
        [new(longId, "name", "letter", "sender")]);
    Check(unknownLongId.Status == "fallback_missing", "oversized unknown identity is not guessed or projected");
    try
    {
        OracleGraphProjection.FromPackage(package, "q", [readEvidence],
            [opened[0] with { Sender = "A\u202eB" }]);
        throw new Exception("unsafe metadata accepted");
    }
    catch (ScryException) { }
    var openHttp = new GraphHttp(false);
    var chatHttp = new GraphHttp(true);
    new OpenRouterComposer("key", new HttpClient(openHttp)).Oracle(projected);
    new ChatGptComposer("token", "model", new HttpClient(chatHttp)).Oracle(projected);
    foreach (var http in new[] { openHttp, chatHttp })
        Check(http.Body.Contains("record:1") && http.Body.Contains("Note") && http.Body.Contains("unchanged query") &&
            !http.Body.Contains("Note two") && !http.Body.Contains("BODY-SECRET") &&
            !http.Body.Contains("r2.md") && !http.Body.Contains("x.relationships.yaml") &&
            !http.Body.Contains("R2"), "mixed projection reaches mocked HTTP without unopened or provenance data");
    foreach (var chat in new[] { false, true })
    {
        var http = new GraphHttp(chat);
        IOracleComposer composer = chat ? new ChatGptComposer("token", "model", new HttpClient(http)) :
            new OpenRouterComposer("key", new HttpClient(http));
        var endToEnd = new Shell(new StringWriter(), null, new MixedOutcome(knowledgeEvidence),
            colorRoll: () => 99, oraclePreview: (q, p) => poisonedFallback(q), oracle: composer,
            oracleGraph: (q, e) => OracleGraphProjection.FromPackage(package, q, e, opened));
        endToEnd.Execute("scry selected");
        endToEnd.Execute("oracle explicit-trigger");
        Check(http.Calls == 1 && http.Body.Contains("explicit-trigger") && http.Body.Contains("record:1") &&
            !http.Body.Contains("BODY-SECRET") && !http.Body.Contains("Note two") &&
            !http.Body.Contains("x.relationships.yaml"), "explicit mixed graph reaches mocked HTTP safely");
        endToEnd.Execute("scry automatic-trigger");
        Check(http.Calls == 2 && http.Body.Contains("automatic-trigger") && http.Body.Contains("record:1") &&
            !http.Body.Contains("BODY-SECRET") && !http.Body.Contains("Note two") &&
            !http.Body.Contains("x.relationships.yaml"), "automatic mixed graph reaches mocked HTTP safely");
    }
    static OfflineOraclePacket.Packet poisonedFallback(string q) =>
        OfflineOraclePacket.Scenario("fallback") with { Query = q };
    var adapter = new CaptureOracle();
    var interactiveOutput = new StringWriter();
    var poisoned = projected with {
        Previews = [new("K", "PRIVATE-HEADING", "PRIVATE-BODY", "PRIVATE-SOURCE", false)],
        TrailReport = OracleTrailPreview.Build([], false, [new("k.md", "K")], [])
    };
    var interactive = new Shell(interactiveOutput, null, new StubLookup(),
        oraclePreview: (q, p) => poisoned, oracle: adapter,
        oracleGraph: (q, e) => poisoned);
    interactive.Execute("preview-oracle");
    Check(!interactiveOutput.ToString().Contains("PRIVATE") && adapter.Calls == 0 &&
        interactiveOutput.ToString().Contains("record:1") &&
        interactiveOutput.ToString().Contains("\"Status\": \"ok\"") &&
        interactiveOutput.ToString().Contains("\"AnchorSource\": \"session\""),
        "interactive preview is graph-only and offline with status and anchor source");
    interactive.Execute("oracle");
    Check(adapter.Packet is { Previews.Count: 0, TrailReport: null }, "custom adapter receives sanitized packet");
    var legacyAdapter = new CaptureOracle();
    new Shell(new StringWriter(), null, new StubLookup(), oraclePreview: (q, p) => poisoned,
        oracle: legacyAdapter).Execute("oracle");
    Check(legacyAdapter.Packet is { Previews.Count: 0, TrailReport: null },
        "legacy callback cannot pass previews or trail to custom adapter");
    var graphOnlyAdapter = new CaptureOracle();
    var graphOnlyShell = new Shell(new StringWriter(), null, new StubLookup(),
        oracle: graphOnlyAdapter, oracleGraph: (q, e) => poisoned with { Query = q });
    graphOnlyShell.Execute("oracle graph-only");
    Check(graphOnlyAdapter.Calls == 1 && graphOnlyAdapter.Packet?.Query == "graph-only" &&
        graphOnlyAdapter.Packet.Previews.Count == 0 && graphOnlyAdapter.Packet.TrailReport is null,
        "oracle accepts graph callback without legacy preview callback");
    using (var db = new SqliteConnection($"Data Source={package};Pooling=False"))
    {
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN ('scryer_unified_graph','scryer_unified_nodes','scryer_unified_edges','scryer_unified_sources')";
        Check(Convert.ToInt32(cmd.ExecuteScalar()) == 4, "versioned schema tables");
        cmd.CommandText = "UPDATE scryer_unified_nodes SET record_type='spoof' WHERE id='R'";
        cmd.ExecuteNonQuery();
    }
    try { UnifiedGraphPackage.Load(package); throw new Exception("corruption accepted"); }
    catch (ScryException) { }
    var priorCalls = openHttp.Calls;
    var corruptShell = new Shell(new StringWriter(), null, new StubLookup(),
        oraclePreview: (q, p) => poisoned,
        oracle: new OpenRouterComposer("key", new HttpClient(openHttp)),
        oracleGraph: (q, e) => OracleGraphProjection.FromPackage(package, q, e, opened));
    corruptShell.Execute("oracle");
    Check(openHttp.Calls == priorCalls, "corrupt graph stops before HTTP");
    using (var db = new SqliteConnection($"Data Source={package};Pooling=False"))
    {
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "DROP TABLE scryer_unified_sources";
        cmd.ExecuteNonQuery();
    }
    try { UnifiedGraphPackage.Load(package); throw new Exception("partial extension accepted"); }
    catch (ScryException) { }
    using (var db = new SqliteConnection($"Data Source={package};Pooling=False"))
    {
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "DROP TABLE scryer_unified_edges; DROP TABLE scryer_unified_nodes; DROP TABLE scryer_unified_graph";
        cmd.ExecuteNonQuery();
    }
    Check(UnifiedGraphPackage.Load(package) is null, "legacy v5 has no inferred mixed graph");
    var legacy = OracleGraphProjection.FromPackage(package, "q", [knowledgeEvidence, readEvidence], opened);
    var legacyInput = System.Text.Json.JsonSerializer.Serialize(OracleInput.Evidence(legacy));
    Check(legacy.Status == "ok" && !legacyInput.Contains("BODY-SECRET") && !legacyInput.Contains("Note") &&
        !legacyInput.Contains("record:"), "legacy graph-only fallback");
    Check(SqliteKnowledgePackage.ReadGraph(package).Topics.Count == 3, "legacy knowledge graph still works");
    Write("collision.md", "---\nid: r\n---\n# Collision\n");
    try { VaultCompiler.Compile(root); throw new Exception("collision accepted"); }
    catch (ScryException) { }
    File.Delete(Path.Combine(root, "collision.md"));
    Write("collision.md", "---\nid: k\n---\n# Duplicate knowledge\n");
    var ambiguous = VaultCompiler.Compile(root).UnifiedGraph!;
    Check(ambiguous.Nodes.All(n => !n.Id.Equals("k", StringComparison.OrdinalIgnoreCase)) &&
        ambiguous.Edges.All(e => e.Subject.Id != "K" && e.Object.Id != "K" && e.Sources.All(s => s.Node.Id != "K")),
        "ambiguous knowledge identity excluded");
    Console.WriteLine("PASS unified graph compilation, isolation, package and corruption");
}
finally { Directory.Delete(root, true); }

sealed class CaptureOracle : IOracleComposer
{
    public int Calls { get; private set; }
    public OfflineOraclePacket.Packet? Packet { get; private set; }
    public IReadOnlyList<SessionExchange> History { get; private set; } = [];
    public string Oracle(OfflineOraclePacket.Packet packet) { Calls++; Packet = packet; return "answer"; }
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history)
    { History = history; return Oracle(packet); }
}

sealed class MixedOutcome(LocalEvidence evidence) : IScryOutcomeLookup
{
    public string Lookup(string inquiry) => "";
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null) =>
        inquiry == "selected" ? new("selected", true, true, false, [evidence]) :
        new("no match", false, null, true, []);
}

sealed class GraphHttp(bool chat) : HttpMessageHandler
{
    public string Body { get; private set; } = "";
    public int Calls { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Calls++;
        Body = await request.Content!.ReadAsStringAsync(token);
        var response = chat
            ? "data: " + System.Text.Json.JsonSerializer.Serialize(new { type = "response.output_text.delta", delta = "{\"entry\":\"answer\",\"evidence_ids\":[1]}" }) + "\n\ndata: {\"type\":\"response.completed\"}\n\n"
            : """{"choices":[{"message":{"content":"{\"entry\":\"answer\",\"evidence_ids\":[1]}"}}]}""";
        return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(response) };
    }
}
