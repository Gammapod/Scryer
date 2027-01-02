using Scryer;

// Named invariants: direct commands bypass parsing; inferred commands are traced;
// lookup receives only the task; failures return control; speculation needs a subject.
var checks = 0;
void Check(bool condition, string name)
{
    checks++;
    if (!condition) throw new Exception($"FAIL: {name}");
    Console.WriteLine($"PASS: {name}");
}

using (var conversationRed = System.Text.Json.JsonDocument.Parse(ChatGptCompositionRequest.Create(
    "model", "instructions", "current", [], [new SessionExchange("scry", "prior", "answer")])))
    Check(conversationRed.RootElement.GetProperty("input").GetArrayLength() == 3,
        "CONVERSATION creative request separates ordered exchanges from current task");
var conversationHistory = new[] {
    new SessionExchange("scry", "prior", "answer"),
    new SessionExchange("speculate", "prior", "UNIQUE_HYPOTHESIS_MARKER") { StartsTurn = false },
    new SessionExchange("apocrypha", "prior", "PRIOR_ANECDOTE") { StartsTurn = false },
    new SessionExchange("oracle", "other", "UNIQUE_DIRECTION_MARKER"),
    new SessionExchange("scry", "current", "CURRENT_PART") { CurrentTurn = true },
    new SessionExchange("speculate", "current", "CURRENT_SPECULATION") { StartsTurn = false, CurrentTurn = true }
};
var conversationRouterHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"entry\":\"new answer\",\"evidence_ids\":[],\"sufficient_evidence\":true}"}}]}""" };
var conversationChatHandler = new ChatGptHandler { Entry = """{"entry":"new answer","evidence_ids":[],"sufficient_evidence":true}""" };
var conversationRouter = new OpenRouterComposer("key", new HttpClient(conversationRouterHandler));
var conversationChat = new ChatGptComposer("token", "model", new HttpClient(conversationChatHandler));
bool CheckConversation(string body, bool chat)
{
    using var json = System.Text.Json.JsonDocument.Parse(body);
    var messages = json.RootElement.GetProperty(chat ? "input" : "messages");
    var offset = chat ? 0 : 1;
    var roles = messages.EnumerateArray().Skip(offset).Select(m => m.GetProperty("role").GetString()).ToArray();
    var content = messages.EnumerateArray().Skip(offset).Select(m => m.GetProperty("content").GetString()!).ToArray();
    return roles.SequenceEqual(["user", "assistant", "user", "assistant", "user"]) &&
        content[1].Contains("scry") && content[1].Contains("speculate") && content[1].Contains("apocrypha") && content[3].Contains("oracle") &&
        content[4].Contains("current") && content[4].Contains("response_so_far") &&
        content[4].Contains("CURRENT_PART") && content[4].Contains("CURRENT_SPECULATION") &&
        body.Contains("not source evidence");
}
using (var questionless = System.Text.Json.JsonDocument.Parse(ChatGptCompositionRequest.Create(
    "model", "instructions", "reused", [],
    [new SessionExchange("scry", "reused", "first"), new SessionExchange("speculate", "reused", "later")])))
{
    var turns = questionless.RootElement.GetProperty("input");
    Check(turns.GetArrayLength() == 5 && turns[2].GetProperty("role").GetString() == "user" &&
        turns[2].GetProperty("content").GetString()!.Contains("recorded_effective_inquiry") &&
        !turns[2].GetProperty("content").GetString()!.Contains("raw_command"),
        "CONVERSATION explicit questionless command is a distinct effective inquiry turn");
}
conversationRouter.ComposeScry("current", [], conversationHistory);
conversationChat.ComposeScry("current", [], conversationHistory);
Check(CheckConversation(conversationRouterHandler.Body, false) && CheckConversation(conversationChatHandler.Body, true),
    "CONVERSATION factual providers preserve ordered modes and automatic grouping");
conversationRouterHandler.Response = """{"choices":[{"message":{"content":"{\"entry\":\"new answer\",\"evidence_ids\":[]}"}}]}""";
conversationChatHandler.Entry = """{"entry":"new answer","evidence_ids":[]}""";
foreach (var mode in new[] { "speculate", "apocrypha" })
{
    if (mode == "speculate") { conversationRouter.Speculate("current", conversationHistory, []); conversationChat.Speculate("current", conversationHistory, []); }
    else { conversationRouter.Apocrypha("current", conversationHistory, []); conversationChat.Apocrypha("current", conversationHistory, []); }
    Check(CheckConversation(conversationRouterHandler.Body, false) && CheckConversation(conversationChatHandler.Body, true),
        $"CONVERSATION {mode} providers preserve ordered modes and automatic grouping");
}
using (var conversationOracleRequest = System.Text.Json.JsonDocument.Parse(ChatGptCompositionRequest.Create(
    "model", "oracle", "current", [], conversationHistory, includeGreeting: true)))
{
    var conversationOracleMessages = conversationOracleRequest.RootElement.GetProperty("input");
    Check(conversationOracleMessages.GetArrayLength() == 5 &&
        conversationOracleMessages[1].GetProperty("content").GetString()!.Contains("UNIQUE_HYPOTHESIS_MARKER") &&
        conversationOracleMessages[3].GetProperty("content").GetString()!.Contains("UNIQUE_DIRECTION_MARKER") &&
        conversationOracleMessages[4].GetProperty("content").GetString()!.Contains("CURRENT_PART") &&
        conversationOracleRequest.RootElement.GetProperty("instructions").GetString()!.Contains("not source evidence"),
        "CONVERSATION oracle request includes prior exchanges and current response as untrusted context");
}
foreach (var chat in new[] { false, true })
{
    var oracleConversationRouterHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"entry\":\"SYNTHETIC_PRIOR_ORACLE\",\"evidence_ids\":[]}"}}]}""" };
    var oracleConversationChatHandler = new ChatGptHandler { Entry = """{"entry":"SYNTHETIC_PRIOR_ORACLE","evidence_ids":[]}""" };
    IOracleComposer provider = chat
        ? new ChatGptComposer("token", "model", new HttpClient(oracleConversationChatHandler))
        : new OpenRouterComposer("key", new HttpClient(oracleConversationRouterHandler));
    var oracleConversationShell = new Shell(new StringWriter(), null, new StubLookup(),
        oraclePreview: (q, _) => OfflineOraclePacket.Scenario("fallback") with { Query = q }, oracle: provider);
    oracleConversationShell.Execute("oracle SYNTHETIC_PRIOR_QUERY");
    oracleConversationShell.Execute("oracle SYNTHETIC_CURRENT_QUERY");
    using var request = System.Text.Json.JsonDocument.Parse(chat ? oracleConversationChatHandler.Body : oracleConversationRouterHandler.Body);
    var messages = request.RootElement.GetProperty(chat ? "input" : "messages");
    var offset = chat ? 0 : 1;
    var instruction = chat ? request.RootElement.GetProperty("instructions").GetString()! : messages[0].GetProperty("content").GetString()!;
    Check(messages.GetArrayLength() == offset + 3 &&
        messages[offset].GetProperty("role").GetString() == "user" &&
        messages[offset].GetProperty("content").GetString()!.Contains("SYNTHETIC_PRIOR_QUERY") &&
        messages[offset + 1].GetProperty("role").GetString() == "assistant" &&
        messages[offset + 1].GetProperty("content").GetString()!.Contains("SYNTHETIC_PRIOR_ORACLE") &&
        messages[offset + 1].GetProperty("content").GetString()!.Contains("oracle") &&
        messages[offset + 2].GetProperty("role").GetString() == "user" &&
        messages[offset + 2].GetProperty("content").GetString()!.Contains("SYNTHETIC_CURRENT_QUERY") &&
        messages[offset + 2].GetProperty("content").GetString()!.Contains("Graph packet") &&
        instruction.Contains("not source evidence"),
        $"CONVERSATION oracle {(chat ? "ChatGPT" : "OpenRouter")} preserves prior turn and current graph task");
    provider.Oracle(OfflineOraclePacket.Scenario("fallback") with { Query = "CURRENT_AUTOMATIC" },
        [new SessionExchange("scry", "CURRENT_AUTOMATIC", "NO_MATCH_MARKER") { CurrentTurn = true }]);
    using var automaticRequest = System.Text.Json.JsonDocument.Parse(chat ? oracleConversationChatHandler.Body : oracleConversationRouterHandler.Body);
    var automaticMessages = automaticRequest.RootElement.GetProperty(chat ? "input" : "messages");
    using var automaticTask = System.Text.Json.JsonDocument.Parse(automaticMessages[offset].GetProperty("content").GetString()!);
    Check(automaticMessages.GetArrayLength() == offset + 1 &&
        automaticTask.RootElement.GetProperty("response_so_far")[0].GetProperty("response").GetString() == "NO_MATCH_MARKER" &&
        automaticTask.RootElement.GetProperty("evidence")[0].GetProperty("text").GetString()!.Contains("Anchors"),
        $"CONVERSATION oracle {(chat ? "ChatGPT" : "OpenRouter")} automatic response is separate from graph");
}

var classificationRoot = Path.Combine(Path.GetTempPath(), "scry-classification-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(classificationRoot);
var classificationPackage = classificationRoot + ".sqlite";
try
{
    void WriteClassification(string name, string text) => File.WriteAllText(Path.Combine(classificationRoot, name), text);
    const string recordBody = "\r\n# Hidden heading\r\nprivatebodytoken\r\n";
    WriteClassification("private-record.md", "---\r\nid: private-id\r\nscryer_kind: record\r\nname: Synthetic note\r\ntype: memo\r\nsender: Synthetic sender\r\naliases: [secret-alias]\r\nnotes: privatepasswordtoken\r\n---\r\n" + recordBody);
    WriteClassification("a.md", "---\nid: a\ntype: record\naliases: [secret-alias]\n---\n# A\npublictoken [[private-record#Hidden heading]] [[secret-alias]] [[b]]\n");
    WriteClassification("b.md", "---\nid: b\nscryer_kind: knowledge\n---\n# B\npublic text\n");
    WriteClassification("edges.relationships.yaml", """
        version: 1
        relationships:
          - {subject: a, predicate: relates_to, object: private-id, sources: []}
          - {subject: private-id, predicate: relates_to, object: b, sources: []}
          - {subject: private-id, predicate: relates_to, object: private-id, sources: []}
          - {subject: a, predicate: relates_to, object: b, sources: [{article: private-id, heading: Hidden heading}]}
          - {subject: b, predicate: relates_to, object: a, sources: [{article: b, heading: B}]}
        """);
    var classified = VaultCompiler.Compile(classificationRoot);
    Check(classified.Records is { Count: 1 } && classified.Records[0].Body == recordBody &&
        classified.Records[0].Frontmatter.Contains("privatepasswordtoken") &&
        classified.Documents.Count == 2 && classified.Sections.All(s => s.Path != "private-record.md"),
        "CLASSIFICATION exact record body and metadata separated; type ignored");
    Check(classified.Links is { Count: 1 } && classified.Links[0].TargetPath == "b.md" &&
        classified.Relationships is { Count: 1 } && classified.Relationships[0].Sources.Single().ArticleId == "b",
        "CLASSIFICATION wiki fallback and all mixed sidecar directions and source-only excluded");
    var fallbackWarnings = new List<string>();
    var fallbackLinks = LinkResolver.Resolve(
        [new VaultDocument("private-id.md", "other", "")],
        [new KnowledgeSection("other", "Other", "", "[[private-id]]", "private-id.md", [], [])],
        fallbackWarnings, [new VaultRecord("different.md", "private-id", "", "")]);
    Check(fallbackLinks.Count == 0, "CLASSIFICATION record ID blocks ambiguous knowledge wiki fallback");
    SqliteKnowledgePackage.Create(classificationPackage, classified);
    Check(VaultRecordCatalog.Load(classificationPackage)?.Count == 1,
        "CLASSIFICATION valid record persists only in separate catalog");
    using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={classificationPackage};Pooling=False"))
    {
        db.Open();
        foreach (var table in new[] { "documents", "sections", "section_search", "topic_links", "semantic_relationships", "semantic_relationship_sources" })
        {
            using var command = db.CreateCommand();
            command.CommandText = $"SELECT * FROM {table}";
            using var reader = command.ExecuteReader();
            while (reader.Read())
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    var value = reader.GetValue(i).ToString() ?? "";
                    if (value.Contains("privatebodytoken") || value.Contains("privatepasswordtoken") || value == "private-id" || value == "private-record.md")
                        throw new Exception("Record data in package table " + table);
                }
        }
    }
    Check(SqliteKnowledgePackage.Search(classificationPackage, "privatebodytoken").Count == 0 &&
        !System.Text.Json.JsonSerializer.Serialize(SqliteKnowledgePackage.ReadGraph(classificationPackage)).Contains("private-record.md") &&
        !System.Text.Json.JsonSerializer.Serialize(OfflineOraclePacket.FromPackage(classificationPackage, "q", ["a.md"])).Contains("private-id"),
        "CLASSIFICATION package search graph and oracle exclude record inventory");
    var articleUnavailable = false;
    try { SqliteKnowledgePackage.ReadArticleBody(classificationPackage, "private-record.md"); }
    catch (ScryException) { articleUnavailable = true; }
    Check(articleUnavailable, "CLASSIFICATION record unavailable to knowledge full-article reads");
    foreach (var bad in new[] {
        "---\nscryer_kind: record\nscryer_kind: knowledge\n---\n",
        "---\nscryer_kind: [record]\n---\n", "---\nscryer_kind: other\n---\n",
        "---\nscryer_kind: [record\n---\n", "---\nscryer_kind: record\n",
        "---\n- record\n---\n", "---\nscryer_kind: !!int record\n---\n",
        "---\nbase: &base {scryer_kind: record}\n<<: *base\n---\n",
        "---\nloop: &loop [*loop]\n---\n" })
    {
        WriteClassification("bad.md", bad + "\nquarantinesecrettoken");
        var safe = VaultCompiler.Compile(classificationRoot);
        Check(safe.Documents.Count == 2 && safe.Records?.Count == 1 &&
            safe.Sections.All(s => s.Path != "bad.md") &&
            safe.Warnings.Any(w => w.Contains("bad.md") && w.Contains("skipped")) &&
            !string.Join("\n", safe.Warnings).Contains("quarantinesecrettoken") &&
            !System.Text.Json.JsonSerializer.Serialize(safe.Relationships).Contains("quarantinesecrettoken"),
            "CLASSIFICATION unsafe document quarantined without content diagnostics");
        File.Delete(Path.Combine(classificationRoot, "bad.md"));
    }
    WriteClassification("bad.md", "---\nscryer_kind: [broken\n---\nquarantinesecrettoken");
    WriteClassification("alias-target.md", "---\nid: alias-target\naliases: [bad]\n---\n# Alias\n");
    WriteClassification("plain.md", "# Plain\n[[bad]]\n");
    WriteClassification("scalar-alias.md", "---\nid: scalar-alias\nvalue: &x knowledge\nscryer_kind: *x\nother: *x\n---\n# Safe\n");
    WriteClassification("quarantine.relationships.yaml", """
        version: 1
        relationships:
          - {subject: a, predicate: relates_to, object: b, sources: [{article: quarantine-id, heading: quarantine-heading}]}
        """);
    var mixed = VaultCompiler.Compile(classificationRoot);
    Check(mixed.Documents.Any(d => d.Path == "plain.md") && mixed.Documents.Any(d => d.Path == "scalar-alias.md") &&
        mixed.Links!.All(l => l.AuthoredLink != "[[bad]]") && mixed.Sections.All(s => s.Path != "bad.md"),
        "CLASSIFICATION scalar aliases and plain knowledge accepted; quarantined basename blocks fallback");
    File.Delete(classificationPackage);
    SqliteKnowledgePackage.Create(classificationPackage, mixed);
    Check(SqliteKnowledgePackage.Search(classificationPackage, "quarantinesecrettoken").Count == 0 &&
        !System.Text.Json.JsonSerializer.Serialize(SqliteKnowledgePackage.ReadGraph(classificationPackage)).Contains("quarantinesecrettoken") &&
        !System.Text.Json.JsonSerializer.Serialize(mixed.Relationships).Contains("quarantine-id"),
        "CLASSIFICATION quarantine absent from package search and graph");
    File.Delete(Path.Combine(classificationRoot, "bad.md"));
    WriteClassification("alias-record.md", "---\nid: alias-record\nkind: &k record\nscryer_kind: *k\n---\nalias record body\n");
    var aliasRecord = VaultCompiler.Compile(classificationRoot);
    Check(aliasRecord.Records!.Any(r => r.RecordId == "alias-record" && r.Body == "alias record body\n") &&
        aliasRecord.Documents.All(d => d.Path != "alias-record.md") &&
        aliasRecord.Sections.All(s => s.Path != "alias-record.md"),
        "CLASSIFICATION scalar alias record marker remains outside knowledge");
    File.Delete(Path.Combine(classificationRoot, "alias-record.md"));
    foreach (var bad in new[] {
        "---\nid: PRIVATE-ID\n---\n", "---\nscryer_kind: record\n---\n",
        "---\nid: PRIVATE-ID\nscryer_kind: record\n---\n" })
    {
        WriteClassification("bad.md", bad);
        var failed = false;
        try { VaultCompiler.Compile(classificationRoot); }
        catch (ScryException e) { failed = !e.Message.Contains("privatepasswordtoken"); }
        Check(failed, "CLASSIFICATION record identity requirements and collisions still abort");
        File.Delete(Path.Combine(classificationRoot, "bad.md"));
    }
}
finally
{
    if (File.Exists(classificationPackage)) File.Delete(classificationPackage);
    Directory.Delete(classificationRoot, true);
}

var recordEvidenceBoundary = new LocalEvidence(new("private record title", "private heading", "private payload"), "record-local-path")
    { IsPrimaryRecord = true };
var recordTrailBoundary = OracleTrailPreview.Capture("user query", "validated", true, [recordEvidenceBoundary]);
Check(!System.Text.Json.JsonSerializer.Serialize(recordTrailBoundary).Contains("private record title") &&
    !System.Text.Json.JsonSerializer.Serialize(recordTrailBoundary).Contains("private heading") &&
    !System.Text.Json.JsonSerializer.Serialize(recordTrailBoundary).Contains("record-local-path"),
    "RECORD-ORACLE record trail omits source title and heading");
var recordPreviewBoundary = OfflineOraclePacket.AddPreviews(OfflineOraclePacket.FromGraph("query", ["record-local-path"],
    [new("record-local-path", "record-opaque")], []), [recordEvidenceBoundary]);
Check(recordPreviewBoundary.Previews.Count == 0,
    "RECORD-ORACLE record evidence is excluded from oracle previews");
var primarySection = new KnowledgeSection("opaque", "title", "heading", "source text", "record-local-path", [], [])
    { IsPrimaryRecord = true };
var primaryLookup = new ScryLookup(new RecordingKnowledgeSearch(primarySection), new ExperimentalComposer());
Check(primaryLookup.LookupOutcome("source", new ScryOptions(), _ => { }).Evidence.Single().IsPrimaryRecord &&
    primaryLookup.LookupOutcome("source", new ScryOptions(OneCall: true), _ => { }).Evidence.Single().IsPrimaryRecord,
    "RECORD-ORACLE source marker survives selection and one-call");
var recordSearchSources = new List<PrimaryRecordSource>();
var recordBase = new RecordingKnowledgeSearch(new("article", "Article", "", "other", "article.md", [], []));
var recordSearch = new RecordKnowledgeSearch(recordBase, () => recordSearchSources);
Check(recordSearch.Search("signal").Count == 1, "RECORD-SEARCH preserves ordinary results before opening");
recordSearchSources.Add(new("opaque-1", "Signal.log", "message", "The signal is blue."));
var recordHit = recordSearch.Search("signal").Single(h => h.Section.IsPrimaryRecord);
Check(recordHit.Section.Text == "The signal is blue." &&
    recordHit.Section.Heading.Contains("may be mistaken") &&
    recordHit.Section.Title.Contains("Primary source"),
    "RECORD-SEARCH opened source becomes a distinct potentially mistaken candidate");
Check(SingleScryProtocol.Instructions([]).Contains("Records are primary sources whose claims may be mistaken.", StringComparison.Ordinal),
    "RECORD-SEARCH factual instructions distinguish fallible primary sources");
var recordOracle = new TestOracle();
var recordOracleShell = new Shell(new StringWriter(), null,
    new ScryLookup(new RecordOracleTestSearch(primarySection), new ExperimentalComposer { EmptyUnmatched = true }),
    oraclePreview: (q, paths) => OfflineOraclePacket.FromGraph(q, paths,
        [new("fallback", "galaxy.orr")], []),
    oracle: recordOracle);
recordOracleShell.Execute("scry known");
recordOracleShell.Execute("oracle private record title");
Check(recordOracle.Packet?.Query == "private record title" &&
    !System.Text.Json.JsonSerializer.Serialize(OracleInput.Evidence(recordOracle.Packet)).Contains("source text"),
    "RECORD-ORACLE explicit preserves user query while omitting record evidence");
recordOracleShell.Execute("scry unmatched");
var automaticRecordOracle = System.Text.Json.JsonSerializer.Serialize(OracleInput.Evidence(recordOracle.Packet!));
Check(recordOracle.Packet?.Query == "unmatched" &&
    !automaticRecordOracle.Contains("source text") && !automaticRecordOracle.Contains("record-local-path") &&
    !automaticRecordOracle.Contains("\"Title\":\"title\""),
    "RECORD-ORACLE automatic omits selected record evidence and path");

var versionCli = CliProcess.Run("--version");
var assemblyVersion = typeof(Shell).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
    .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().First().InformationalVersion;
Check(assemblyVersion.Split('+')[0] == "0.6.5" && versionCli.ExitCode == 0 &&
    versionCli.Output.Trim() == $"Scryer {assemblyVersion}" &&
    !versionCli.Output.Contains("Compiled") && !versionCli.Output.Contains("Awaiting query"),
    "VERSION standalone command reports full application informational version");
var invalidVersionCli = CliProcess.Run("--version", "extra");
Check(invalidVersionCli.ExitCode != 0 && invalidVersionCli.Error.Contains("Usage: --version"),
    "VERSION standalone command rejects extra arguments");

Check(OfflineOraclePacket.FromGraph("", [], [new("Orr.md", "galaxy.orr")], []) is
    { Status: "ok", AnchorSource: "fallback" } realIdFallback &&
    realIdFallback.Anchors.SequenceEqual(["galaxy.orr"]),
    "ORACLE fallback resolves explicit real-format identity");
var oracleSession = OfflineOraclePacket.Scenario("session");
Check(oracleSession.AnchorSource == "session" && oracleSession.Anchors.SequenceEqual(["beacon", "harbor"]) &&
    oracleSession.Relationships.SequenceEqual(new[] {
        new OfflineOraclePacket.Edge("beacon", "relates_to", "island"),
        new OfflineOraclePacket.Edge("galaxy.orr", "relates_to", "beacon"),
        new OfflineOraclePacket.Edge("harbor", "relates_to", "galaxy.orr") }),
    "ORACLE packet preserves session order and directed direct relationships");
Check(OfflineOraclePacket.Scenario("fallback") is { AnchorSource: "fallback", Status: "ok" } fallbackPacket &&
    fallbackPacket.Anchors.SequenceEqual(["galaxy.orr"]) && fallbackPacket.Relationships.Count == 2 &&
    OfflineOraclePacket.Scenario("empty") is { Status: "ok", Relationships.Count: 0 } &&
    OfflineOraclePacket.Scenario("missing").Status == "fallback_missing" &&
    OfflineOraclePacket.Scenario("ambiguous").Status == "fallback_ambiguous",
    "ORACLE packet handles fallback empty and unresolved anchors without guessing");
var oracleArticles = Enumerable.Range(0, 7).Select(i => new OfflineOraclePacket.Article($"a{i}")).ToArray();
var oracleEdges = Enumerable.Range(1, 6).Reverse().Select(i => new OfflineOraclePacket.Edge("a0", "p", $"a{i}")).ToArray();
var boundedOracle = OfflineOraclePacket.Build("q", ["a0", "a1", "a2", "a3"], oracleArticles, oracleEdges, "a6");
Check(boundedOracle.Anchors.SequenceEqual(["a0", "a1", "a2"]) && boundedOracle.AnchorsOmitted &&
    boundedOracle.Relationships.Select(e => e.Object).SequenceEqual(["a1", "a2", "a3", "a4"]) &&
    boundedOracle.RelationshipsOmitted,
    "ORACLE packet reports deterministic anchor and relationship limits");
var oracleCli = CliProcess.Run("--experiment-oracle-packet", "fallback");
var badOracleCli = CliProcess.Run("--experiment-oracle-packet", "invalid");
var disabledLiveDecisionCli = CliProcess.Run("--experiment-chatgpt-decision", "synthetic", "query");
Check(disabledLiveDecisionCli.ExitCode != 0 &&
    disabledLiveDecisionCli.Error.Contains("disabled in the offline CLI test host"),
    "CLI offline host explicitly disables live ChatGPT decision experiment");
Check(oracleCli.ExitCode == 0 && oracleCli.Output.Contains("OFFLINE SYNTHETIC") &&
    oracleCli.Output.Contains("\"AnchorSource\":\"fallback\"") &&
    badOracleCli.ExitCode != 0 && badOracleCli.Error.Contains("Usage:"),
    "ORACLE packet standalone command is synthetic and rejects unknown scenarios");
var graphDocs = new[] { new OfflineOraclePacket.Document("o", "Galaxy.Orr"), new OfflineOraclePacket.Document("a", "a"),
    new OfflineOraclePacket.Document("b", "b"), new OfflineOraclePacket.Document("c", "b") };
var graphEdges = new[] { new OfflineOraclePacket.GraphEdge("o", "Galaxy.Orr", "p", "a", "a"),
    new OfflineOraclePacket.GraphEdge("a", "a", "p", "b", "b"),
    new OfflineOraclePacket.GraphEdge("o", "wrong", "p", "a", "a") };
var graphPacket = OfflineOraclePacket.FromGraph("q", ["a", "b"], graphDocs, graphEdges);
var previewPacket = OfflineOraclePacket.AddPreviews(graphPacket, [
    new(new("wrong", "heading", "wrong text"), "b"),
    new(new("right", "heading", new string('z', 700)), "a"),
    new(new("other", "", "unrelated"), "o")]);
Check(previewPacket.Previews.Count == 1 && previewPacket.Previews[0].Anchor == "a" &&
    previewPacket.Previews[0].Text.Length == 600 && previewPacket.Previews[0].Truncated &&
    !System.Text.Json.JsonSerializer.Serialize(previewPacket).Contains("\"AnchorPaths\"") &&
    !System.Text.Json.JsonSerializer.Serialize(previewPacket).Contains("wrong text"),
    "ORACLE-PREVIEW associates retained evidence by resolved path and bounds text");
Check(OfflineOraclePacket.AddPreviews(graphPacket, []).PreviewsOmitted &&
    OfflineOraclePacket.AddPreviews(graphPacket, [new(new("", "", "stale"), "o")]).Previews.Count == 0,
    "ORACLE-PREVIEW missing and stale evidence are not mispaired");
Check(graphPacket.Anchors.SequenceEqual(["a"]) && graphPacket.Relationships.SequenceEqual([new("Galaxy.Orr", "p", "a")]) &&
    OfflineOraclePacket.FromGraph("", ["b"], graphDocs, graphEdges).Anchors.SequenceEqual(["Galaxy.Orr"]) &&
    OfflineOraclePacket.FromGraph("", [], [.. graphDocs, new("x", "galaxy.orr")], []).Status == "fallback_ambiguous" &&
    OfflineOraclePacket.FromGraph("", [], [new("x", "orr"), new("y", "other.galaxy.orr")], []).Status == "fallback_missing",
    "ORACLE local graph resolves paths and endpoint identities without guessing");
var oversizedOracle = false;
try { OfflineOraclePacket.FromGraph(new string('x', 2001), [], graphDocs, []); }
catch (ScryException) { oversizedOracle = true; }
var missingOraclePackage = false;
try { OfflineOraclePacket.FromPackage(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()), "", []); }
catch (ScryException) { missingOraclePackage = true; }
Check(oversizedOracle && missingOraclePackage &&
    OfflineOraclePacket.FromGraph("", ["a"], graphDocs,
        [new("o", "Galaxy.Orr", new string('x', 257), "a", "a")]).Relationships.Count == 0,
    "ORACLE local preview bounds fields and reports package failures");

var oracleHandler = new CompositionHandler();
var oracleChatHandler = new ChatGptHandler();
var oracleSelected = new SelectedComposer { Current = new OpenRouterComposer("key", new HttpClient(oracleHandler)) };
var oracleOutput = new StringWriter();
var oracleParser = new RecordingParser();
var oracleGraphMode = "empty";
var oracleShell = new Shell(oracleOutput, oracleParser, new StubLookup(), oraclePreview:
    (q, paths) => OfflineOraclePacket.Scenario(oracleGraphMode) with { Query = q }, oracle: oracleSelected);
oracleShell.Execute("oracle");
var oracleInstructions = string.Join("\n\n", new[] { "contract.md", "entry-output.md", "oracle.md" }.Select(PromptFiles.Read));
using var oracleRequest = System.Text.Json.JsonDocument.Parse(oracleHandler.Body);
var oracleMessages = oracleRequest.RootElement.GetProperty("messages");
Check(oracleParser.Calls == 0 && oracleHandler.Body.Contains("Graph packet") &&
    oracleMessages[0].GetProperty("role").GetString() == "system" &&
    oracleMessages[0].GetProperty("content").GetString()!.StartsWith(oracleInstructions) && oracleHandler.Body.Contains("isolated") &&
    oracleHandler.Body.Contains("What is Orr?"),
    "ORACLE-EXPLICIT empty query and empty edges use selected OpenRouter without parser");
oracleShell.Execute("oracle Where next?");
Check(oracleHandler.Body.Contains("Where next?"), "ORACLE-EXPLICIT explicit query reaches provider");
oracleShell.Execute("oracle");
Check(oracleHandler.Body.Contains("Where next?"), "ORACLE-EXPLICIT omitted query reuses latest exchange");
oracleSelected.Current = new ChatGptComposer("token", "model", new HttpClient(oracleChatHandler));
oracleShell.Execute("oracle new question");
using var oracleChatRequest = System.Text.Json.JsonDocument.Parse(oracleChatHandler.Body);
Check(oracleChatHandler.Body.Contains("new question") &&
    oracleChatRequest.RootElement.GetProperty("instructions").GetString()!.StartsWith(oracleInstructions),
    "ORACLE-EXPLICIT selected ChatGPT receives graph prompt via mocked HTTP");
new OpenRouterComposer("key", new HttpClient(oracleHandler)).Oracle(previewPacket);
new ChatGptComposer("token", "model", new HttpClient(oracleChatHandler)).Oracle(previewPacket);
Check(!oracleHandler.Body.Contains("Untrusted source previews") && !oracleHandler.Body.Contains(new string('z', 100)) &&
    !oracleChatHandler.Body.Contains("Untrusted source previews") && !oracleChatHandler.Body.Contains(new string('z', 100)) &&
    !oracleHandler.Body.Contains("wrong text") && !oracleChatHandler.Body.Contains("wrong text"),
    "ORACLE both mocked providers omit source previews");
Check(oracleHandler.Body.Contains(InterfaceContext.Greeting) && oracleChatHandler.Body.Contains(InterfaceContext.Greeting) &&
    oracleHandler.Body.Contains(InterfaceContext.Description) && oracleChatHandler.Body.Contains(InterfaceContext.Description),
    "GREETING oracle providers receive labeled interface context");
var priorChatBody = oracleChatHandler.Body;
oracleGraphMode = "missing";
oracleShell.Execute("oracle missing");
oracleGraphMode = "ambiguous";
oracleShell.Execute("oracle ambiguous");
oracleShell.Execute("oracle --bad");
oracleShell.Execute("oracle " + new string('x', 2001));
Check(oracleChatHandler.Body == priorChatBody && oracleOutput.ToString().Contains("fallback_missing") &&
    oracleOutput.ToString().Contains("fallback_ambiguous") && oracleOutput.ToString().Contains("2,000"),
    "ORACLE-EXPLICIT invalid graph and arguments stop before provider");
oracleGraphMode = "fallback";
oracleChatHandler.StatusCode = System.Net.HttpStatusCode.InternalServerError;
oracleShell.Execute("oracle fail");
oracleChatHandler.StatusCode = System.Net.HttpStatusCode.OK;
oracleShell.Execute("oracle recovered");
Check(oracleChatHandler.Body.Contains("recovered") && oracleOutput.ToString().Contains("[ORACLE]"),
    "ORACLE-EXPLICIT provider failure returns control and recovers");
oracleSelected.Current = null;
oracleShell.Execute("oracle disconnected");
Check(oracleOutput.ToString().Contains("unavailable for the selected provider"),
    "ORACLE-EXPLICIT disconnected provider does not fall back");
oracleSelected.Current = new OpenRouterComposer("key", new HttpClient(oracleHandler));
var beforeGraphError = oracleHandler.Body;
var graphErrorOutput = new StringWriter();
var graphErrorShell = new Shell(graphErrorOutput, null, new StubLookup(),
    oraclePreview: (q, paths) => throw new ScryException("Graph unavailable."), oracle: oracleSelected);
graphErrorShell.Execute("oracle test");
graphErrorShell.Execute("help");
Check(oracleHandler.Body == beforeGraphError && graphErrorOutput.ToString().Contains("Graph unavailable.") &&
    graphErrorOutput.ToString().Contains("Commands:"),
    "ORACLE-EXPLICIT graph error stops provider and shell recovers");
oracleHandler.Response = """{"choices":[{"message":{"content":"{\"entry\":\"\",\"evidence_ids\":[]}"}}]}""";
oracleShell.Execute("oracle invalid output");
Check(oracleOutput.ToString().Contains("could not produce an acceptable response"),
    "ORACLE-EXPLICIT empty model output is rejected");

var startHits = Enumerable.Range(1, 25).Select(i => new SearchHit(
    new KnowledgeSection($"id{i}", $"Title {i}", $"Heading {i}", $"secret body {i}", $"path{i}", [], []),
    26 - i, [])).ToArray();
var flatDefaultComposer = new FlatDefaultComposer();
try
{
    new ScryLookup(new FlatDefaultTestSearch(), flatDefaultComposer, new EmptyGraph())
        .LookupOutcome("question", _ => { });
}
catch (ScryException) { }
Check(flatDefaultComposer.SingleCalls == 1 && flatDefaultComposer.SelectCalls == 1 && flatDefaultComposer.LegacyCalls == 0 &&
    flatDefaultComposer.Request!.Candidates[0].Aliases.SequenceEqual(["Alias"]) &&
    flatDefaultComposer.Evidence[0].Aliases!.SequenceEqual(["Alias"]),
    "FLAT-01 default scry selects then synthesizes without an edge walk");
foreach (var choices in new[] { new[] { "c1", "c1" }, new[] { "c2" }, new[] { "c1", "c1", "c1", "c1" } })
{
    var invalidComposer = new FlatDefaultComposer { Choices = choices };
    var rejected = false;
    try { new ScryLookup(new FlatDefaultTestSearch(), invalidComposer).Lookup("question"); }
    catch (ScryException) { rejected = true; }
    Check(rejected && invalidComposer.SingleCalls == 0, "FLAT-02 invalid selection fails before synthesis");
}
var twoCallRequest = new TwoCallRequest("question",
    [new("c1", "Title", "Heading", "Excerpt", "Introduction", ["Shared alias"]),
     new TwoCallCandidate("c2", "Recent title", "Heading", "Recent excerpt", null, []) { Origin = "recent" }],
    [new("apocrypha", "earlier creative query"), new("scry", "earlier scry query", "earlier scry response")]);
var twoCallRouterHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"handles\":[\"c1\"]}"}}]}""" };
var twoCallChatHandler = new ChatGptHandler { Entry = """{"handles":["c1"]}""" };
var twoCallRouter = new OpenRouterComposer("key", new HttpClient(twoCallRouterHandler), model: "example/model");
var twoCallChat = new ChatGptComposer("token", "model", new HttpClient(twoCallChatHandler));
Check(twoCallRouter.SelectTwoCall(twoCallRequest).SequenceEqual(["c1"]) &&
    twoCallChat.SelectTwoCall(twoCallRequest).SequenceEqual(["c1"]) &&
    twoCallRouterHandler.Body.Contains("Shared alias") && twoCallChatHandler.Body.Contains("Shared alias") &&
    twoCallRouterHandler.Body.Contains("Introduction") && twoCallChatHandler.Body.Contains("Excerpt"),
    "FLAT-03 both provider mocks receive candidate context and aliases");
Check(new[] { twoCallRouterHandler.Body, twoCallChatHandler.Body }.All(body =>
    body.Contains("origin") && body.Contains("recent") && body.Contains("search") && body.Contains("Recent excerpt")),
    "RECENT mocked providers serialize fresh and recent origins");
var typedRecord = new KnowledgeSection("secret-handle", "Record", "Heading", "record content", "private/path", [], []) { IsPrimaryRecord = true };
var typedKnowledge = new KnowledgeSection("knowledge-id", "Knowledge", "Heading", "knowledge content", "private/knowledge", [], []);
var typedSearch = new ScriptedKnowledgeSearch([typedRecord, typedKnowledge]);
var typedHistory = new[] { new SessionExchange("scry", "earlier", "earlier response") };
var typedRouterHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"entry\":\"A short answer.\",\"evidence_ids\":[1,2],\"sufficient_evidence\":true}"}}]}""" };
var typedChatHandler = new ChatGptHandler { Entry = """{"entry":"A short answer.","evidence_ids":[1,2],"sufficient_evidence":true}""" };
var typedRouter = new OpenRouterComposer("key", new HttpClient(typedRouterHandler));
var typedChat = new ChatGptComposer("token", "model", new HttpClient(typedChatHandler));
foreach (var typedComposer in new IEntryComposer[] { typedRouter, typedChat })
    new ScryLookup(typedSearch, new SelectedComposer { Current = typedComposer }).LookupOutcome("question", new ScryOptions(OneCall: true), typedHistory, [], _ => { });
bool ConversationalPayload(string body, bool chat)
{
    using var json = System.Text.Json.JsonDocument.Parse(body);
    var messages = json.RootElement.GetProperty(chat ? "input" : "messages");
    var offset = chat ? 0 : 1;
    return messages.GetArrayLength() == offset + 3 &&
        messages[offset].GetProperty("role").GetString() == "user" &&
        messages[offset].GetProperty("content").GetString()!.Contains("earlier") &&
        messages[offset + 1].GetProperty("role").GetString() == "assistant" &&
        messages[offset + 1].GetProperty("content").GetString()!.Contains("scry") &&
        messages[offset + 1].GetProperty("content").GetString()!.Contains("earlier response") &&
        messages[offset + 2].GetProperty("role").GetString() == "user" &&
        messages[offset + 2].GetProperty("content").GetString()!.Contains("knowledge_evidence") &&
        !messages[offset + 2].GetProperty("content").GetString()!.Contains("\"history\"");
}
Check(ConversationalPayload(typedRouterHandler.Body, false) && ConversationalPayload(typedChatHandler.Body, true),
    "CONVERSATION both factual providers send ordered history separately from current evidence");
bool TypedPayload(string body, bool chat)
{
    using var outer = System.Text.Json.JsonDocument.Parse(body);
    var messages = outer.RootElement.GetProperty(chat ? "input" : "messages");
    var input = messages[messages.GetArrayLength() - 1].GetProperty("content").GetString();
    using var json = System.Text.Json.JsonDocument.Parse(input!);
    var root = json.RootElement;
    return root.GetProperty("record_evidence")[0].GetProperty("id").GetInt32() == 1 &&
        root.GetProperty("knowledge_evidence")[0].GetProperty("id").GetInt32() == 2 &&
        body.Contains("earlier response") &&
        !input!.Contains("private/") && !input.Contains("secret-handle");
}
Check(TypedPayload(typedRouterHandler.Body, false) && TypedPayload(typedChatHandler.Body, true),
    "TYPED mixed one-call provider groups retain global IDs, history and no local provenance");
typedRouterHandler.Response = """{"choices":[{"message":{"content":"{\"entry\":\"A short inference.\",\"evidence_ids\":[1,2]}"}}]}""";
typedChatHandler.Entry = """{"entry":"A short inference.","evidence_ids":[1,2]}""";
foreach (var typedComposer in new IEntryComposer[] { typedRouter, typedChat })
    new Speculation(typedSearch, new SelectedComposer { Current = typedComposer }).Speculate("question", typedHistory, [], true);
Check(TypedPayload(typedRouterHandler.Body, false) && TypedPayload(typedChatHandler.Body, true),
    "TYPED fresh speculation groups mixed search results through both providers");
foreach (var typedComposer in new ISpeculationComposer[] { typedRouter, typedChat })
    typedComposer.Speculate("question", [], [
        new CompositionEvidence("Record", "Heading", "body", ["private-alias"]) { IsPrimaryRecord = true },
        new CompositionEvidence("Knowledge", "Heading", "body", ["other-private-alias"])]);
Check(!typedRouterHandler.Body.Contains("private-alias") && !typedChatHandler.Body.Contains("private-alias"),
    "TYPED speculation grouping does not add alias disclosure");
foreach (var isChat in new[] { false, true })
{
    var typedHandler = new TypedTwoCallHandler(isChat);
    IEntryComposer selectedProvider = isChat
        ? new ChatGptComposer("token", "model", new HttpClient(typedHandler))
        : new OpenRouterComposer("key", new HttpClient(typedHandler));
    var recentTyped = new LocalEvidence(new("Recent record", "memo", "recent record text"), "private/recent-handle") { IsPrimaryRecord = true };
    var outcome = new ScryLookup(typedSearch, new SelectedComposer { Current = selectedProvider })
        .LookupOutcomeLocal("question", new(), typedHistory, [recentTyped], _ => { });
    string Input(string body)
    {
        using var envelope = System.Text.Json.JsonDocument.Parse(body);
        var messages = envelope.RootElement.GetProperty(isChat ? "input" : "messages");
        return messages[messages.GetArrayLength() - 1].GetProperty("content").GetString()!;
    }
    var selectorInput = Input(typedHandler.Bodies[0]);
    var synthesisInput = Input(typedHandler.Bodies[1]);
    using var selectorJson = System.Text.Json.JsonDocument.Parse(selectorInput);
    using var synthesisJson = System.Text.Json.JsonDocument.Parse(synthesisInput);
    var records = selectorJson.RootElement.GetProperty("record_candidates");
    var knowledge = selectorJson.RootElement.GetProperty("knowledge_candidates");
    Check(outcome.Accepted && outcome.Evidence.Count == 2 &&
        outcome.Evidence[0].IsPrimaryRecord && outcome.Evidence[0].Evidence.IsPrimaryRecord &&
        outcome.Evidence[0].Path == "private/recent-handle" &&
        records.GetArrayLength() == 2 && records[0].GetProperty("handle").GetString() == "c1" &&
        records[1].GetProperty("handle").GetString() == "c3" &&
        records[1].GetProperty("origin").GetString() == "recent" &&
        knowledge[0].GetProperty("handle").GetString() == "c2" &&
        synthesisJson.RootElement.GetProperty("record_evidence")[0].GetProperty("id").GetInt32() == 1 &&
        synthesisJson.RootElement.GetProperty("knowledge_evidence")[0].GetProperty("id").GetInt32() == 2 &&
        !selectorInput.Contains("private/") && !selectorInput.Contains("secret-handle") &&
        !synthesisInput.Contains("private/") && !synthesisInput.Contains("secret-handle"),
        $"TYPED mixed fresh and recent two-call selection and synthesis ({isChat})");
}
Check(twoCallRouterHandler.Body.Contains("earlier creative query") && twoCallChatHandler.Body.Contains("earlier creative query") &&
    twoCallRouterHandler.Body.Contains("earlier scry response") && twoCallChatHandler.Body.Contains("earlier scry response"),
    "selector scry response context reaches both providers as untrusted data");
Check(twoCallRouterHandler.Body.Contains(InterfaceContext.Greeting) && twoCallChatHandler.Body.Contains(InterfaceContext.Greeting) &&
    twoCallRouterHandler.Body.Contains(InterfaceContext.Description) && twoCallChatHandler.Body.Contains(InterfaceContext.Description),
    "GREETING selector providers receive labeled interface context");
twoCallChatHandler.Entry = """{"handles":["c1"],"extra":true}""";
var invalidTwoCallResponse = false;
try { twoCallChat.SelectTwoCall(twoCallRequest); }
catch (ScryException) { invalidTwoCallResponse = true; }
Check(invalidTwoCallResponse, "FLAT-04 malformed provider selection fails closed");
var selector = new ScriptedStartSelector(r => ["s20", "s1"]);
var selectedStartHits = StartSelection.Choose("original inquiry", startHits, selector);
Check(selector.Request is { Inquiry: "original inquiry", Candidates.Count: 20 } &&
    selectedStartHits.SequenceEqual([startHits[19], startHits[0]]) &&
    !System.Text.Json.JsonSerializer.Serialize(selector.Request).Contains("secret body") &&
    !System.Text.Json.JsonSerializer.Serialize(selector.Request).Contains("path20"),
    "START-01 selector receives bounded projected candidates and selects original sections");
Check(new[] { new[] { "s21" }, new[] { "s1", "s1" }, new[] { "s1", "s2", "s3", "s4" }, new[] { "../bad" } }
    .All(choices =>
    {
        try { StartSelection.Choose("q", startHits, new ScriptedStartSelector(_ => choices)); return false; }
        catch (ScryException) { return true; }
    }) && StartSelection.Choose("q", startHits, new ScriptedStartSelector(_ => [])).Length == 0,
    "START-02 selector rejects unknown duplicate and excess handles but allows no selection");
var oversizedStart = startHits[0] with { Section = startHits[0].Section with { Heading = new string('x', 257) } };
var oversizedSelector = new ScriptedStartSelector(_ => []);
try { StartSelection.Choose("q", [oversizedStart], oversizedSelector); }
catch (ScryException) { }
Check(oversizedSelector.Request is null, "START-03 oversized labels stop before provider selection");
var startRouterHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"handles\":[\"s1\"]}"}}]}""" };
var startChatHandler = new ChatGptHandler { Entry = """{"handles":["s1"]}""" };
var selectionRequest = new StartSelectionRequest("question", [new("s1", "Synthetic title", "Synthetic heading")]);
var routerSelection = new OpenRouterComposer("key", new HttpClient(startRouterHandler), model: "example/model").Select(selectionRequest);
var chatSelection = new ChatGptComposer("token", "model", new HttpClient(startChatHandler)).Select(selectionRequest);
Check(routerSelection.SequenceEqual(["s1"]) && chatSelection.SequenceEqual(["s1"]) &&
    startRouterHandler.Body.Contains("Synthetic title") && startChatHandler.Body.Contains("Synthetic heading") &&
    !startRouterHandler.Body.Contains("secret body") && !startChatHandler.Body.Contains("path20") &&
    startRouterHandler.Body.Contains("allow_fallbacks") && startRouterHandler.Body.Contains("example/model") &&
    startChatHandler.Body.Contains("\"model\":\"model\"") && startChatHandler.Body.Contains("\"store\":false"),
    "START-06 both provider mocks send scoped candidate labels with selected model");
startChatHandler.Entry = """{"handles":["s1"],"extra":"secret"}""";
var malformedSelection = false;
try { new ChatGptComposer("token", "model", new HttpClient(startChatHandler)).Select(selectionRequest); }
catch (ScryException) { malformedSelection = true; }
Check(malformedSelection, "START-07 malformed provider selection fails closed");

var optionSection = new KnowledgeSection("id", "Beacon", "Overview", "A coastal beacon.", "Beacon.md", ["Lantern"], []);
var optionComposer = new ExperimentalComposer();
var optionLookup = new ScryLookup(new SensitiveKnowledgeSearch(optionSection), optionComposer, new EmptyGraph());
var oneCall = optionLookup.LookupOutcome("Lantern", new ScryOptions(true, false), _ => { });
Check(oneCall.Accepted && optionComposer.SingleCalls == 1 && optionComposer.SelectCalls == 0 &&
    optionComposer.Evidence.Single().Aliases is null, "OPTIONS one-call bypasses selection and hides aliases by default");
var withAlias = optionLookup.LookupOutcome("Lantern", new ScryOptions(true, true), _ => { });
Check(withAlias.Accepted && optionComposer.Evidence.Single().Aliases!.SequenceEqual(["Lantern"]),
    "OPTIONS one-call supplies authored aliases when requested");
optionLookup.LookupOutcome("Lantern", new ScryOptions(false, true), _ => { });
Check(optionComposer.SelectCalls == 1 && optionComposer.Evidence.Single().Aliases!.SequenceEqual(["Lantern"]),
    "OPTIONS alias works independently with default selection");
var scryOptionOutput = new StringWriter();
var scryOptionShell = new Shell(scryOptionOutput, null, optionLookup);
var retiredParser = new RecordingParser();
var retiredSearch = new RecordingKnowledgeSearch(optionSection);
var retiredComposer = new ExperimentalComposer();
var retiredSpec = new RecordingSpeculation();
var retiredApo = new RecordingApocrypha();
var retiredOutput = new StringWriter();
var retiredShell = new Shell(retiredOutput, retiredParser, new ScryLookup(retiredSearch, retiredComposer, new EmptyGraph()),
    retiredSpec, apocrypha: retiredApo);
foreach (var command in new[] { "scry --one-call Lantern", "scry Lantern --one-call",
    "speculate --new-search Lantern", "speculate Lantern --new-search",
    "apocrypha --new-search Lantern", "apocrypha Lantern --new-search" })
    retiredShell.Execute(command);
Check(retiredParser.Calls == 0 && retiredSearch.Inquiry is null && retiredComposer.SingleCalls == 0 &&
    retiredComposer.SelectCalls == 0 && retiredSpec.Query is null && retiredApo.Calls == 0 &&
    retiredOutput.ToString().Split("has been retired").Length == 7,
    "RETIRED explicit leading and trailing flags bypass parser search and providers");
retiredOutput.GetStringBuilder().Clear();
retiredShell.Execute("help");
retiredShell.Execute("scry --help");
Check(!retiredOutput.ToString().Contains("--one-call") && !retiredOutput.ToString().Contains("--new-search"),
    "RETIRED help omits retired flags");
retiredShell.Execute("scry \"--one-call\"");
Check(retiredSearch.Inquiry == "--one-call", "RETIRED quoted scry flag remains data");
retiredShell.Execute("speculate \"--new-search\"");
Check(retiredSpec.Query == "--new-search" && !retiredSpec.NewSearch,
    "RETIRED quoted speculation flag remains data and recovers");
var literalSearch = new RecordingKnowledgeSearch(optionSection);
new Shell(new StringWriter(), null, new ScryLookup(literalSearch, new ExperimentalComposer(), new EmptyGraph()))
    .Execute("tell me --one-call");
Check(literalSearch.Inquiry == "tell me --one-call", "RETIRED default routing preserves literal inquiry");
var inferredSearch = new RecordingKnowledgeSearch(optionSection);
new Shell(new StringWriter(), new RetiredWordScryParser(), new ScryLookup(inferredSearch, new ExperimentalComposer(), new EmptyGraph()))
    .Execute("infer this");
Check(inferredSearch.Inquiry == "--one-call", "RETIRED inferred scry remains data");
var inferredWordSpec = new RecordingSpeculation();
new Shell(new StringWriter(), new SpeculationParser(), optionLookup, inferredWordSpec).Execute("consider --new-search");
Check(inferredWordSpec.Query == "consider --new-search" && !inferredWordSpec.NewSearch,
    "RETIRED inferred speculation remains data");
scryOptionShell.Execute("scry --one-call --alias Lantern");
Check(optionComposer.SingleCalls == 3 && scryOptionOutput.ToString().Contains("--one-call option has been retired"),
    "OPTIONS shell rejects retired one-call before provider");
var beforeInvalid = optionComposer.SingleCalls;
scryOptionShell.Execute("scry --one-call --one-call Lantern");
scryOptionShell.Execute("scry --alias");
Check(optionComposer.SingleCalls == beforeInvalid && scryOptionOutput.ToString().Contains("retired") &&
    scryOptionOutput.ToString().Contains("An inquiry is required"), "OPTIONS duplicate and empty options do not invoke provider");
var snippetSelectBefore = optionComposer.SelectCalls;
scryOptionShell.Execute("scry --snippets --one-call Lantern");
scryOptionShell.Execute("scry --snippets --snippets Lantern");
scryOptionShell.Execute("scry --snippets");
Check(optionComposer.SelectCalls == snippetSelectBefore && optionComposer.SingleCalls == beforeInvalid &&
    scryOptionOutput.ToString().Contains("--one-call option has been retired"), "SNIPPETS invalid options stop before provider");
scryOptionShell.Execute("scry --snippets --alias Lantern");
Check(optionComposer.SelectCalls == snippetSelectBefore + 1 && optionComposer.SingleCalls == beforeInvalid + 1 &&
    optionComposer.Evidence.Single().Aliases!.SequenceEqual(["Lantern"]), "SNIPPETS shell recovers and uses selected provider with aliases");
var singleChatHandler = new ChatGptHandler { Entry = """{"entry":"Answer.","evidence_ids":[1],"sufficient_evidence":true}""" };
var singleChat = new ChatGptComposer("token", "model", new HttpClient(singleChatHandler));
singleChat.ComposeScry("question", [new("Title", "Heading", "Source.", ["Alias"])]);
Check(singleChatHandler.Body.Contains("single_scry") && singleChatHandler.Body.Contains("Alias") &&
    !singleChatHandler.Body.Contains("\\\"handle\\\""), "OPTIONS ChatGPT one-call request contains aliases and no handle schema");
var singleRouterHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"entry\":\"Answer.\",\"evidence_ids\":[1],\"sufficient_evidence\":true}"}}]}""" };
new OpenRouterComposer("key", new HttpClient(singleRouterHandler)).ComposeScry("question", [new("Title", "Heading", "Source.")]);
Check(singleRouterHandler.Body.Contains("single_scry") && !singleRouterHandler.Body.Contains("aliases"),
    "OPTIONS OpenRouter one-call omits aliases by default");
var invalidSingle = false;
try { SingleScryProtocol.Parse("""{"entry":"ok","evidence_ids":[2],"sufficient_evidence":true}""", 1); }
catch (System.Text.Json.JsonException) { invalidSingle = true; }
Check(invalidSingle, "OPTIONS one-call rejects unavailable evidence IDs");
var factualHistory = new[] { new SessionExchange("apocrypha", "old question", "invented tale") };
var factualEvidence = new[] { new CompositionEvidence("Current", "H", "current text"), new CompositionEvidence("Prior", "H", "prior text") };
singleChat.ComposeScry("question", factualEvidence, factualHistory);
Check(singleChatHandler.Body.Contains("invented tale") && singleChatHandler.Body.Contains("prior text") &&
    singleChatHandler.Body.Contains("not source evidence"), "SESSION ChatGPT factual request separates history and prior evidence");
var factualRouter = new OpenRouterComposer("key", new HttpClient(singleRouterHandler), model: "chosen-model");
factualRouter.ComposeScry("question", factualEvidence, factualHistory);
Check(singleRouterHandler.Body.Contains("invented tale") && singleRouterHandler.Body.Contains("prior text") &&
    singleRouterHandler.Body.Contains("not source evidence") && singleRouterHandler.Body.Contains("chosen-model") &&
    singleRouterHandler.Body.Contains("allow_fallbacks"), "SESSION OpenRouter factual request retains explicit model and separate history");
Check(singleRouterHandler.Body.Contains(InterfaceContext.Greeting) && singleChatHandler.Body.Contains(InterfaceContext.Greeting) &&
    singleRouterHandler.Body.Contains(InterfaceContext.Description) && singleChatHandler.Body.Contains(InterfaceContext.Description),
    "GREETING scry providers receive labeled interface context");

var navVault = OfflineNavigation.SyntheticVault();
var nav = OfflineNavigation.Run(navVault, "Beacon.md", r =>
    r.Offers.FirstOrDefault(o => o.OtherId == (r.Evidence.Count == 1 ? "harbor" : "island"))?.Handle);
Check(nav.Stop == "hop limit" && nav.Evidence.Count == 3 &&
    nav.Trace.Any(t => t.Contains("REQUEST: h1-1")) && nav.Trace.Any(t => t.Contains("READ: Island.md")) &&
    nav.Trace.All(t => !t.Contains("Chronicle")) && nav.Evidence.All(e => !e.Contains("Source material")),
    "NAV-01 synthetic navigation follows two relationships without source evidence");
var offeredRequests = new List<NavigationRequest>();
OfflineNavigation.Run(navVault, "Beacon.md", r =>
{
    offeredRequests.Add(r);
    return r.Evidence.Count == 1 ? r.Offers[0].Handle : null;
});
var outgoingOffer = offeredRequests[0].Offers.Single();
var incomingOffer = offeredRequests[1].Offers.Single(o => o.OtherId == "island");
Check(outgoingOffer is { Predicate: "guides_to", Direction: "outgoing", CurrentTitle: "Beacon",
    CurrentId: "beacon", OtherTitle: "Harbor", OtherId: "harbor", Time: "at night" } &&
    incomingOffer is { Predicate: "near", Direction: "incoming", CurrentTitle: "Harbor",
        CurrentId: "harbor", OtherTitle: "Island", OtherId: "island", Time: null },
    "NAV-01 offers project structured outgoing and incoming relationships");
var staleCalls = 0;
var stale = OfflineNavigation.Run(navVault, "Beacon.md", r => ++staleCalls == 1 ? r.Offers[0].Handle : "h1-1");
Check(stale.Stop == "unoffered handle" && stale.Evidence.Count == 2,
    "NAV-02 navigation rejects stale and unoffered handles");
var fabricated = OfflineNavigation.Run(navVault, "Beacon.md", _ => "h1-99");
Check(fabricated.Stop == "unoffered handle" && fabricated.Evidence.Count == 1,
    "NAV-02 navigation rejects fabricated handle");
var cycle = OfflineNavigation.Run(navVault, "Beacon.md", r => r.Offers[0].Handle);
Check(cycle.Stop == "cycle" && cycle.Evidence.Count == 2,
    "NAV-03 navigation stops cycles before rereading");
var largeDocs = navVault.Documents.Select((d, i) => d with { Markdown = new string('x', i == 0 ? 24001 : 1) }).ToArray();
Check(OfflineNavigation.Run(navVault with { Documents = largeDocs }, "Beacon.md", _ => null).Stop == "article limit",
    "NAV-04 navigation rejects oversized article before decision");
var contextDocs = navVault.Documents.Select((d, i) => d with { Markdown = new string('x', i < 2 ? 16000 : 1) }).ToArray();
var context = OfflineNavigation.Run(navVault with { Documents = contextDocs }, "Beacon.md", r => r.Offers[0].Handle);
Check(context.Stop == "context limit" && context.Evidence.Count == 1,
    "NAV-04 navigation bounds cumulative evidence context");
var tooMany = navVault with { Relationships = Enumerable.Repeat(navVault.Relationships![0], 17).ToArray() };
Check(OfflineNavigation.Run(tooMany, "Beacon.md", _ => throw new Exception("unexpected decision")).Stop == "offer limit",
    "NAV-04 navigation bounds offers before decision");
var longField = navVault with { Relationships = [navVault.Relationships![0] with { Time = new string('x', 257) }] };
Check(OfflineNavigation.Run(longField, "Beacon.md", _ => throw new Exception("unexpected decision")).Stop == "offer limit",
    "NAV-04 navigation bounds relationship fields before decision");
var wikiOnly = navVault with { Relationships = [], Links = [new ResolvedLink(0, "[[Harbor]]", "Harbor.md", null)] };
Check(OfflineNavigation.Run(wikiOnly, "Beacon.md", r => r.Offers.Count == 0 ? null : "unexpected").Evidence.Count == 1,
    "NAV-01 navigation ignores wiki links");
var oneHop = OfflineNavigation.Run(navVault, "Beacon.md", r => r.Evidence.Count == 1 ? r.Offers[0].Handle : null);
Check(oneHop.Stop == "model finished" && oneHop.Evidence.Count == 2,
    "NAV-01 scripted model can finish after one hop");
var navCli = CliProcess.Run("--experiment-navigation");
Check(navCli.ExitCode == 0 && navCli.Output.Contains("OFFLINE SYNTHETIC") &&
    navCli.Output.Contains("STOP: hop limit") && !navCli.Output.Contains("Scryer v"),
    "NAV-05 navigation experiment runs offline as standalone command");
var navBadCli = CliProcess.Run("--experiment-navigation", "extra");
Check(navBadCli.ExitCode != 0 && navBadCli.Error.Contains("Usage:"),
    "NAV-05 navigation experiment rejects arguments");

void RunTrailChecks()
{
var trailDocs = new[] { new OfflineOraclePacket.Document("a", "a"), new OfflineOraclePacket.Document("b", "b"),
    new OfflineOraclePacket.Document("c", "c"), new OfflineOraclePacket.Document("d", "d"),
    new OfflineOraclePacket.Document("orr", "galaxy.orr") };
var trailEdges = new[] { new OfflineOraclePacket.GraphEdge("b", "b", "p", "a", "a"),
    new OfflineOraclePacket.GraphEdge("b", "b", "q", "c", "c"),
    new OfflineOraclePacket.GraphEdge("c", "c", "r", "a", "a") };
LocalEvidence TrailItem(string p) => new(new("", "", "evidence"), p);
IReadOnlyList<IReadOnlyList<LocalEvidence>> trailBatches = [
    new[] { TrailItem("a") }, new[] { TrailItem("c") }, Array.Empty<LocalEvidence>(),
    new[] { TrailItem("a") }, new[] { TrailItem("d") }, new[] { TrailItem("a") }];
var trailResult = OracleTrailPreview.Build(trailBatches, false, trailDocs, trailEdges);
 Check(trailResult.Stops.Count == 6 && trailResult.Connections[0].Status == "direct_semantic_edge" &&
    trailResult.Connections[1].Status == "gap" && trailResult.Connections[3].Status == "not_found_within_shown_two_hops" &&
    trailResult.Edges.Any(e => e.Subject == "b" && e.Object == "a"),
    "TRAIL batches preserve gaps revisits cycles and directed bidirectional traversal");
var reverseTrail = OracleTrailPreview.Build(trailBatches, false, trailDocs.Reverse().ToArray(), trailEdges.Reverse().ToArray());
Check(System.Text.Json.JsonSerializer.Serialize(trailResult) == System.Text.Json.JsonSerializer.Serialize(reverseTrail),
    "TRAIL graph ordering is deterministic");
var fallbackTrail = OracleTrailPreview.Build([], false, trailDocs, trailEdges);
Check(fallbackTrail.SeedSource == "fallback" && fallbackTrail.Nodes.Contains("galaxy.orr") &&
    OracleTrailPreview.Build([], false, trailDocs[..4], trailEdges).Status == "fallback_missing",
    "TRAIL fallback resolves explicit identity or reports missing");
var manyDocs = Enumerable.Range(0, 100).Select(i => new OfflineOraclePacket.Document($"p{i:D3}", $"n{i:D3}")).ToArray();
var manyEdges = manyDocs.Skip(1).Select(d => new OfflineOraclePacket.GraphEdge("p000", "n000", "p", d.Path, d.Id)).ToArray();
var limitedTrail = OracleTrailPreview.Build([new[] { TrailItem("p000") }], true, manyDocs, manyEdges);
Check(limitedTrail.Nodes.Count == OracleTrailPreview.MaxNodes && limitedTrail.NodesOmitted &&
    limitedTrail.EarlierStopsOmitted && limitedTrail.Boundary.Count <= OracleTrailPreview.MaxEdges,
    "TRAIL limits disclose deterministic truncation and scoped boundary");
var ambiguousTrail = OracleTrailPreview.Build([new[] { TrailItem("a"), TrailItem("missing") }], false,
    [.. trailDocs, new("duplicate", "A")], trailEdges);
Check(ambiguousTrail.SeedSource == "fallback" && ambiguousTrail.Stops[0].Unresolved == 2 &&
    ambiguousTrail.InvalidDocuments == 2 && ambiguousTrail.InvalidEdges > 0,
    "TRAIL invalid and ambiguous identities are disclosed without guessing");
var denseEdges = Enumerable.Range(0, 100).Select(i =>
    new OfflineOraclePacket.GraphEdge("a", "a", $"p{i:D3}", "b", "b")).ToArray();
var denseTrail = OracleTrailPreview.Build([new[] { TrailItem("a") }], false, trailDocs, denseEdges);
Check(denseTrail.Edges.Count == 80 && denseTrail.EdgesOmitted && denseTrail.LocalCounts.Single(c => c.Node == "a").IncludedIncidentEdges == 80 &&
    denseTrail.LocalCounts.Single(c => c.Node == "a").OmittedIncidentEdges == 20,
    "TRAIL edge limit and counts describe shown graph");
var richDocs = new[] { new OfflineOraclePacket.Document("private-a", "a"), new OfflineOraclePacket.Document("private-b", "b"),
    new OfflineOraclePacket.Document("private-c", "c"), new OfflineOraclePacket.Document("private-d", "d") };
var richEdges = new[] { new OfflineOraclePacket.GraphEdge("private-b", "b", "p", "private-a", "a"),
    new OfflineOraclePacket.GraphEdge("private-b", "b", "q", "private-c", "c"),
    new OfflineOraclePacket.GraphEdge("private-c", "c", "r", "private-d", "d") };
var records = new[] {
    OracleTrailPreview.Capture("first", "validated", true, [new(new("Article", "Section", "secret body"), "private-a")]),
    OracleTrailPreview.Capture("gap", "no_match", null, []),
    OracleTrailPreview.Capture("again", "validated", false, [new(new("Article", "Other", "secret body"), "private-a")]) };
var rich = OracleTrailPreview.BuildRecords(records, false, richDocs, richEdges);
var richJson = System.Text.Json.JsonSerializer.Serialize(rich);
 Check(rich.Nodes.SequenceEqual(["a", "b"]) && rich.Edges.Count == 1 &&
    rich.Boundary.Single().Object == "c" && rich.Edges[0].Subject == "b" &&
    rich.LocalCounts.Single(c => c.Node == "b").BoundaryEdges == 1 &&
    rich.Observations.Components.Count == 1 && rich.Observations.IsolatedAnchors.Count == 0,
    "TRAIL-REPORT semantic neighborhood is one hop and preserves direction");
 var shared = OracleTrailPreview.Build([[TrailItem("private-a")], [TrailItem("private-c")]], false, richDocs, richEdges);
 var compact = System.Text.Json.JsonSerializer.Serialize(OracleTrailPreview.Display(shared, OfflineOraclePacket.Scenario("empty")));
 Check(shared.Nodes.SequenceEqual(["a", "b", "c", "d"]) && shared.Connections.Single().Status == "path_via_neighbor" &&
     shared.Connections.Single().Edges.Count == 2 && compact.IndexOf("\"Pathway\"") < compact.IndexOf("\"Observations\"") &&
     compact.IndexOf("\"Observations\"") < compact.IndexOf("\"SupportingGraph\"") &&
     compact.IndexOf("\"SupportingGraph\"") < compact.IndexOf("\"SourcePreviews\"") &&
     !compact.Contains("ResearchEdges") && !compact.Contains("LocalCounts") && !compact.Contains("Relationships"),
      "TRAIL-REPORT compact pathway retains shared neighbor connection without duplicated graph");
 var revisitConnection = OracleTrailPreview.Build([[TrailItem("private-a")], [TrailItem("private-a")]], false, richDocs, richEdges);
 Check(revisitConnection.Connections.Single() is { Status: "shared_anchor", Edges.Count: 0 } &&
     compact.Contains("path_via_neighbor") && compact.Contains("\"Predicate\":\"p\"") && compact.Contains("\"Predicate\":\"q\""),
     "ORACLE-REPORT distinguishes shared direct and neighbor paths with directed edges");
 var chosen = OfflineOraclePacket.FromGraph("current", ["private-a"], richDocs, richEdges);
 chosen = OfflineOraclePacket.AddPreviews(chosen, [new(new("", "heading", "# Heading"), "private-a"),
     new(new("", "substantive", "# Heading\nExact text"), "private-a")]) with { TrailReport = shared };
 Check(chosen.Previews.Single().Text == "# Heading\nExact text" && chosen.Previews.Single().Heading == "substantive",
     "ORACLE-REPORT prefers exact substantive selected preview");
 var openHandler = new CompositionHandler();
 var chatHandler = new ChatGptHandler();
 new OpenRouterComposer("key", new HttpClient(openHandler)).Oracle(chosen);
 new ChatGptComposer("token", "model", new HttpClient(chatHandler)).Oracle(chosen);
  Check(!openHandler.Body.Contains("path_via_neighbor") &&
      !chatHandler.Body.Contains("path_via_neighbor") && openHandler.Body.Contains("current") && chatHandler.Body.Contains("current") &&
      !openHandler.Body.Contains("private-a") && !chatHandler.Body.Contains("private-a"),
      "ORACLE graph-only input excludes trail and local paths");
  Check(!openHandler.Body.Contains("Exact text") && !chatHandler.Body.Contains("Exact text") &&
      OracleInput.Evidence(chosen).Length == 1,
      "ORACLE both provider assemblies omit source previews");
 var shellHandler = new CompositionHandler();
 var reportShell = new Shell(new StringWriter(), null, new TrailOutcomeLookup(), new RecordingSpeculation(),
     colorRoll: () => 99, oraclePreview: (q, paths) => OfflineOraclePacket.AddPreviews(
         OfflineOraclePacket.FromGraph(q, paths, richDocs, richEdges), [new(new("", "", "source"), "private-a")]),
      oracle: new SelectedComposer { Current = new OpenRouterComposer("key", new HttpClient(shellHandler)) });
 reportShell.Execute("scry one");
 Check(string.IsNullOrEmpty(shellHandler.Body), "ORACLE-REPORT scry does not automatically call oracle");
 reportShell.Execute("oracle explicit-current");
  Check(shellHandler.Body.Contains("explicit-current") && !shellHandler.Body.Contains("Pathway") &&
      !shellHandler.Body.Contains("private-a"),
      "ORACLE explicit query and graph reach selected provider without trail");
 var previousBody = shellHandler.Body;
 var failedReportShell = new Shell(new StringWriter(), null, new StubLookup(),
     oraclePreview: (q, paths) => OfflineOraclePacket.FromGraph(q, ["private-a"], richDocs, richEdges),
     oracle: new SelectedComposer { Current = new OpenRouterComposer("key", new HttpClient(shellHandler)) },
      oracleGraph: (q, items) => throw new ScryException("Graph unavailable."));
 failedReportShell.Execute("oracle fail");
 Check(shellHandler.Body == previousBody, "ORACLE-REPORT graph failure stops before composition");
Check(rich.ResearchEdges.Count(e => e.Relation == "selected") == 2 &&
    rich.ResearchEdges.Count(e => e.Relation == "followed_by") == 2 &&
    rich.Observations.Revisits.Single().Stops.SequenceEqual([1, 3]) &&
    rich.Connections.All(c => c.Status == "gap"),
    "TRAIL-REPORT synthetic research edges preserve gaps and revisits");
Check(rich.Stops[0].SelectedEvidence.Single() is { Article: "a", Title: "Article", Heading: "Section" } &&
    !richJson.Contains("secret body") && !richJson.Contains("private-a"),
    "TRAIL-REPORT selected section provenance excludes paths and bodies");
var capped = OracleTrailPreview.Capture(new string('q', 2001), "validated", true,
    Enumerable.Repeat(new LocalEvidence(new(new string('t', 257), "h", "body"), "private-a"), 17).ToArray());
Check(capped.QueryTruncated && capped.ItemsOmitted && capped.Evidence.Count == 16 &&
    capped.Evidence[0].MetadataTruncated && capped.Evidence[0].Title.Length == 256,
    "TRAIL-REPORT capture bounds query and selected metadata");

 IReadOnlyList<LocalEvidence> previewEvidence = [];
var mixed = new Shell(new StringWriter(), null, new TrailOutcomeLookup(), new RecordingSpeculation(),
    colorRoll: () => 99, oraclePreview: (q, p) => OfflineOraclePacket.Build(q, [], [new("galaxy.orr")], [], "galaxy.orr"),
    oracleGraph: (q, items) => { previewEvidence = items; return OfflineOraclePacket.Scenario("fallback"); });
mixed.Execute("scry one");
mixed.Execute("speculate other");
mixed.Execute("scry none");
mixed.Execute("scry reject");
mixed.Execute("scry empty");
mixed.Execute("scry unselected");
mixed.Execute("scry fail");
mixed.Execute("scry two");
mixed.Execute("preview-oracle");
 Check(previewEvidence.Any(e => e.Evidence.Heading == "one") && previewEvidence.Any(e => e.Evidence.Heading == "two"),
    "ORACLE preview receives recent selected evidence");
mixed.Execute("scry three");
mixed.Execute("scry four");
mixed.Execute("preview-oracle");
 Check(previewEvidence.All(e => e.Evidence.Heading != "one") && previewEvidence.Any(e => e.Evidence.Heading == "four"),
    "ORACLE preview evidence follows command window");
var actualComposer = new SelectingWalkComposer { SelectedHandle = "c2" };
var actualSearch = new ScriptedKnowledgeSearch([
    new("1", "First", "First section", "first material", "private-a", [], []),
    new("2", "Second", "Second section", "second material", "private-b", [], [])]);
 IReadOnlyList<LocalEvidence> selectedEvidence = [];
var actualShell = new Shell(new StringWriter(), null, new ScryLookup(actualSearch, actualComposer),
    oraclePreview: (q, p) => OfflineOraclePacket.Build(q, [], [new("galaxy.orr")], [], "galaxy.orr"),
    oracleGraph: (q, items) => { selectedEvidence = items; return OfflineOraclePacket.Scenario("fallback"); });
actualShell.Execute("scry topic");
actualShell.Execute("preview-oracle");
 Check(selectedEvidence.Single().Path == "private-b" && selectedEvidence.Single().Evidence.Heading == "Second section",
    "TRAIL-REPORT production selection records selected section not ranked hits");
}
RunTrailChecks();

var navPackageDir = Path.Combine(Path.GetTempPath(), $"scryer-nav-{Guid.NewGuid():N}");
Directory.CreateDirectory(navPackageDir);
try
{
    var package = Path.Combine(navPackageDir, "synthetic.sqlite");
    SqliteKnowledgePackage.Create(package, navVault with { Documents = navVault.Documents.Select(d =>
        d with { Markdown = $"---\nid: {d.RecordId}\n---\n{d.Markdown}" }).ToArray() });
    var fallbackPackage = Path.Combine(navPackageDir, "fallback.sqlite");
    SqliteKnowledgePackage.Create(fallbackPackage, navVault with { Documents = navVault.Documents.Select((d, i) =>
    {
        var id = i == 0 ? "galaxy.orr" : d.RecordId;
        return d with { RecordId = id, Markdown = $"---\nid: {id}\n---\n{d.Markdown}" };
    }).ToArray() });
    var fallbackPreview = OfflineOraclePacket.FromPackage(fallbackPackage, "What is Orr?", []);
    Check(fallbackPreview.AnchorSource == "fallback" && fallbackPreview.Anchors.SequenceEqual(["galaxy.orr"]) && fallbackPreview.Previews.Count == 1 &&
        fallbackPreview.Previews[0].Source == "compiled article" && fallbackPreview.Previews[0].Text.Length <= 600 &&
        !System.Text.Json.JsonSerializer.Serialize(fallbackPreview).Contains("AnchorPaths"),
        "ORACLE-PREVIEW empty session reads bounded synthetic compiled Orr section");
    var firstTurnHandler = new CompositionHandler();
    var firstTurnOutput = new StringWriter();
    var firstTurnShell = new Shell(firstTurnOutput, null, new StubLookup(),
        oraclePreview: (query, paths) => OfflineOraclePacket.FromPackage(fallbackPackage, query, paths),
        oracle: new SelectedComposer { Current = new OpenRouterComposer("key", new HttpClient(firstTurnHandler)) },
        oracleGraph: (q, items) => OracleGraphProjection.FromPackage(fallbackPackage, q, items, []));
    firstTurnShell.Execute("preview-oracle");
    Check(firstTurnOutput.ToString().Contains("galaxy.orr") && !firstTurnOutput.ToString().Contains("compiled article"),
        "ORACLE-PREVIEW first turn resolves real-format fallback from package");
    firstTurnShell.Execute("oracle");
    Check(firstTurnHandler.Body.Contains("What is Orr?") && firstTurnHandler.Body.Contains("galaxy.orr") &&
        !firstTurnHandler.Body.Contains("compiled article") && firstTurnOutput.ToString().Contains("A moth."),
        "ORACLE-EXPLICIT first turn composes real-format package fallback");
    using (var previewDb = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={fallbackPackage};Pooling=False"))
    {
        previewDb.Open();
        using var previewCmd = previewDb.CreateCommand();
        previewCmd.CommandText = """
            UPDATE sections SET body='# Heading only' WHERE source_path=(SELECT source_path FROM documents WHERE record_id='galaxy.orr');
            INSERT INTO sections (record_id,title,heading,body,source_path,aliases_json,links_json)
            SELECT record_id,title,'Substantive','# Substantive' || char(10) || 'Actual content',source_path,aliases_json,links_json
            FROM sections WHERE source_path=(SELECT source_path FROM documents WHERE record_id='galaxy.orr') ORDER BY id LIMIT 1;
            """;
        previewCmd.ExecuteNonQuery();
    }
    var unchangedProvider = OfflineOraclePacket.FromPackage(fallbackPackage, "q", []);
    var beforePreviewInput = System.Text.Json.JsonSerializer.Serialize(OracleInput.Evidence(unchangedProvider));
    var improved = OfflineOraclePacket.ImprovePreviewFallback(fallbackPackage, unchangedProvider);
    Check(unchangedProvider.Previews.Single().Text.Contains("Actual content") &&
        improved.Previews.Single().Text.Contains("Actual content") && improved.Previews.Single().Heading == "Substantive" &&
        System.Text.Json.JsonSerializer.Serialize(OracleInput.Evidence(OfflineOraclePacket.FromPackage(fallbackPackage, "q", []))) == beforePreviewInput,
        "ORACLE-REPORT fallback selects first substantive section for preview and provider");
    var previewFailure = false;
    try { OfflineOraclePacket.ImprovePreviewFallback(Path.Combine(navPackageDir, "missing.sqlite"), unchangedProvider); }
    catch (ScryException) { previewFailure = true; }
    Check(previewFailure, "TRAIL-REPORT preview fallback package failure is safe");
    using (var fallbackDb = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={fallbackPackage};Pooling=False"))
    {
        fallbackDb.Open();
        using var fallbackCmd = fallbackDb.CreateCommand();
        fallbackCmd.CommandText = "DELETE FROM sections WHERE source_path=(SELECT source_path FROM documents WHERE record_id='galaxy.orr')";
        fallbackCmd.ExecuteNonQuery();
    }
    Check(OfflineOraclePacket.FromPackage(fallbackPackage, "q", []) is { Previews.Count: 0, PreviewsOmitted: true },
        "ORACLE-PREVIEW missing fallback section reports omission");
    Check(OfflineOraclePacket.ImprovePreviewFallback(fallbackPackage, OfflineOraclePacket.FromPackage(fallbackPackage, "q", []))
        is { Previews.Count: 0, PreviewsOmitted: true },
        "TRAIL-REPORT preview fallback reports missing substantive section");
    var selectingComposer = new SelectingWalkComposer();
    var selectionSearch = new SqliteKnowledgeSearch(package);
    var previewOutput = new StringWriter();
    IReadOnlyList<string> previewPaths = [];
    var previewShell = new Shell(previewOutput, null, new ScryLookup(selectionSearch, new SelectingWalkComposer()),
        colorRoll: () => 99, oracleGraph: (query, items) =>
        {
            previewPaths = items.Select(e => e.Path).OfType<string>().ToArray();
            return OracleGraphProjection.FromPackage(package, query, items, []);
        });
    for (var i = 0; i < 9; i++) previewShell.Execute("scry Beacon");
    previewShell.Execute("preview-oracle");
    Check(previewPaths.Count == 9 && previewOutput.ToString().Contains("OFFLINE graph preview") &&
        previewOutput.ToString().Contains("\"AnchorSource\": \"session\""),
        "ORACLE interactive preview uses command-window evidence and compiled package");
    var retainedSpec = new RecordingSpeculation();
    var retainedApo = new RecordingApocrypha();
    var retainedComposer = new SelectingWalkComposer();
    var retainedShell = new Shell(new StringWriter(), null, new ScryLookup(selectionSearch, retainedComposer),
        retainedSpec, apocrypha: retainedApo, colorRoll: () => 99);
    retainedShell.Execute("scry Beacon");
    for (var i = 0; i < 9; i++) retainedShell.Execute("speculate");
    retainedShell.Execute("scry zzzxxyynonexistent");
    retainedComposer.Reply = "";
    retainedShell.Execute("scry Beacon");
    retainedShell.Execute("apocrypha");
    retainedShell.Execute("speculate");
    Check(retainedApo.Calls == 0 && retainedSpec.PastEvidence.Count == 0 &&
        retainedSpec.History.Count == 8,
        "SESSION evidence expires with its command despite creative exchanges and failed scries");
    var colorSpeculation = new RecordingSpeculation();
    var colorOracle = new TestOracle();
    OfflineOraclePacket.Packet EarlyPacket(string query, IReadOnlyList<string> paths) =>
        OfflineOraclePacket.FromGraph(query, paths, [new("o", "galaxy.orr")], []);
    var beforeGateOracle = new TestOracle();
    var beforeGateOutput = new StringWriter();
    var beforeGateComposer = new SelectingWalkComposer { Empty = true };
    var beforeGateShell = new Shell(beforeGateOutput, null, new ScryLookup(selectionSearch, beforeGateComposer),
        colorRoll: () => throw new Exception("unexpected color roll"), oraclePreview: EarlyPacket, oracle: beforeGateOracle);
    beforeGateShell.Execute("scry Beacon");
    beforeGateComposer.Empty = false;
    beforeGateComposer.Invalid = true;
    beforeGateShell.Execute("scry Beacon");
    beforeGateComposer.Invalid = false;
    beforeGateComposer.Reply = "";
    beforeGateShell.Execute("scry Beacon");
    Check(beforeGateOracle.Calls == 1 && beforeGateOracle.Packet?.Query == "Beacon" &&
        !beforeGateOutput.ToString().Contains("state=color") && beforeGateShell.Execute("help"),
        "EARLY-ORACLE empty selection before gate but invalid and rejected do not call oracle");
    var colorRolls = 0;
    var colorOutput = new StringWriter();
    var colorComposer = new SelectingWalkComposer { Sufficient = false };
    var colorShell = new Shell(colorOutput, null, new ScryLookup(selectionSearch, colorComposer), colorSpeculation,
        colorRoll: () => { colorRolls++; return 0; }, oraclePreview: EarlyPacket, oracle: colorOracle);
    colorShell.Execute("scry Beacon");
    colorComposer.Empty = true;
    colorShell.Execute("scry zzzxxyynonexistent");
    colorComposer.Empty = false;
    Check(colorRolls == 0 && colorOracle.Calls == 1 && colorSpeculation.Calls == 0 && !colorOutput.ToString().Contains("state=color"),
        "EARLY-ORACLE search miss and empty selection before unlock without color");
    colorComposer.Sufficient = true;
    for (var i = 0; i < 3; i++) colorShell.Execute("scry Beacon");
    Check(!colorOutput.ToString().Contains("state=color") && colorRolls == 0,
        "COLOR-02 fourth validated scry including insufficient does not enter color");
    colorShell.Execute("scry Beacon");
    Check(colorOutput.ToString().Contains("state=color") && colorRolls == 0 && colorSpeculation.Calls == 0,
        "COLOR-03 later sufficient scry enters color without rolling");
    colorComposer.Empty = true;
    colorShell.Execute("scry zzzxxyynonexistent");
    colorComposer.Empty = false;
    Check(colorRolls == 0 && colorOracle.Calls == 2 && colorSpeculation.Calls == 0,
        "EARLY-ORACLE search miss and empty selection after unlock without color");
    colorComposer.Sufficient = false;
    colorShell.Execute("scry Beacon");
    Check(colorRolls == 1 && colorSpeculation.Calls == 1,
        "COLOR-05 insufficient scry after unlock rolls and can speculate");
    colorComposer.Reply = "";
    var beforeRejected = colorOutput.ToString().Split("state=color").Length;
    colorShell.Execute("scry Beacon");
    colorComposer.Empty = true;
    colorShell.Execute("scry Beacon");
    Check(colorRolls == 1 && colorOracle.Calls == 3 && colorSpeculation.Calls == 1 && colorOutput.ToString().Split("state=color").Length == beforeRejected + 1,
        "EARLY-ORACLE empty selection after unlock while rejection enters color");
    colorComposer.Empty = false;
    colorComposer.Invalid = true;
    var beforeFailure = colorOutput.ToString().Split("state=color").Length;
    colorShell.Execute("scry Beacon");
    Check(colorOutput.ToString().Split("state=color").Length == beforeFailure && colorRolls == 1 && colorShell.Execute("help"),
        "COLOR-07 provider failure returns control without entering color");
    var chancesSpec = new RecordingSpeculation();
    var rolls = new Queue<int>([5, 9, 5, 5, 9]);
    var chancesComposer = new SelectingWalkComposer();
    var chancesShell = new Shell(new StringWriter(), null,
        new ScryLookup(selectionSearch, chancesComposer), chancesSpec,
        colorRoll: () => rolls.Dequeue());
    for (var i = 0; i < 4; i++) chancesShell.Execute("scry Beacon");
    chancesComposer.Sufficient = false;
    chancesShell.Execute("scry Beacon"); // 5 fails at 5%
    chancesShell.Execute("scry Beacon"); // 9 succeeds at 10%
    chancesShell.Execute("scry Beacon"); // 5 fails after reset
    chancesShell.Execute("speculate directed"); // explicit success resets
    chancesShell.Execute("scry Beacon"); // 5 fails again
    chancesShell.Execute("scry Beacon"); // 9 succeeds at 10%
    Check(chancesSpec.Calls == 3 && rolls.Count == 0, "COLOR-08 failed rolls increase and automatic and explicit success reset chance");
    var earlyOutput = new StringWriter();
    var earlyComposer = new SelectingWalkComposer();
    var earlySpec = new RecordingSpeculation();
    var earlyOracleTest = new TestOracle();
    var earlyRolls = new Queue<int>([5, 9]);
    var earlyShell = new Shell(earlyOutput, null, new ScryLookup(selectionSearch, earlyComposer), earlySpec, colorRoll: () => earlyRolls.Dequeue(), oraclePreview: EarlyPacket, oracle: earlyOracleTest);
    for (var i = 0; i < 4; i++) earlyShell.Execute("scry Beacon");
    earlyComposer.Sufficient = false;
    earlyShell.Execute("scry Beacon");
    earlyComposer.Empty = true;
    earlyShell.Execute("scry zzzxxyynonexistent");
    earlyShell.Execute("scry Beacon");
    earlyComposer.Empty = false;
    earlyShell.Execute("scry Beacon");
    Check(earlySpec.Calls == 1 && earlyOracleTest.Calls == 2 && earlyRolls.Count == 0 &&
        earlyOutput.ToString().Contains("state=color speculation=20% apocrypha=5%") &&
        earlySpec.Query == "Beacon",
        "EARLY-ORACLE both early stops increase rising chance and reuse inquiry");
    var oracleChanceOutput = new StringWriter();
    var oracleChanceComposer = new SelectingWalkComposer();
    var oracleChanceRolls = 0;
    var oracleChanceShell = new Shell(oracleChanceOutput, null, new ScryLookup(selectionSearch, oracleChanceComposer),
        colorRoll: () => { oracleChanceRolls++; return 99; }, oraclePreview: EarlyPacket, oracle: new TestOracle { Fail = true });
    oracleChanceShell.Execute("scry zzzxxyynonexistent"); // Before unlock: unchanged.
    for (var i = 0; i < 4; i++) oracleChanceShell.Execute("scry Beacon");
    oracleChanceShell.Execute("oracle explicit"); // Explicit oracle: unchanged.
    oracleChanceShell.Execute("scry Beacon"); // Show starting state.
    oracleChanceComposer.Empty = true;
    oracleChanceShell.Execute("scry zzzxxyynonexistent"); // Failed automatic oracle still counts.
    oracleChanceComposer.Empty = false;
    oracleChanceShell.Execute("scry Beacon"); // Show increased state.
    var oracleChanceTrace = oracleChanceOutput.ToString();
    Check(oracleChanceRolls == 0 && oracleChanceTrace.Contains("state=color speculation=5% apocrypha=5%") &&
        oracleChanceTrace.Contains("state=color speculation=10% apocrypha=5%") &&
        oracleChanceTrace.Split("state=color").Length == 3,
        "EARLY-ORACLE failed automatic invocation after unlock increments without rolls");
    oracleChanceComposer.Empty = true;
    for (var i = 0; i < 22; i++) oracleChanceShell.Execute("scry zzzxxyynonexistent");
    oracleChanceComposer.Empty = false;
    oracleChanceShell.Execute("scry Beacon");
    Check(oracleChanceOutput.ToString().Contains("state=color speculation=100% apocrypha=5%") && oracleChanceRolls == 0,
        "EARLY-ORACLE increment caps at 100 percent");
    var failureRolls = new Queue<int>([5, 0, 9]);
    var failureOutput = new StringWriter();
    var failureComposer = new SelectingWalkComposer();
    var failureChanceShell = new Shell(failureOutput, null,
        new ScryLookup(selectionSearch, failureComposer), new FailingSpeculation(),
        colorRoll: () => failureRolls.Dequeue());
    for (var i = 0; i < 4; i++) failureChanceShell.Execute("scry Beacon");
    failureComposer.Sufficient = false;
    for (var i = 0; i < 3; i++) failureChanceShell.Execute("scry Beacon");
    Check(failureOutput.ToString().Split("Speculation unavailable.").Length == 3,
        "COLOR-09 failed speculation provider does not reset chance");
    var capComposer = new SelectingWalkComposer();
    var capSpec = new RecordingSpeculation();
    var capShell = new Shell(new StringWriter(), null, new ScryLookup(selectionSearch, capComposer), capSpec, colorRoll: () => 99);
    for (var i = 0; i < 4; i++) capShell.Execute("scry Beacon");
    capComposer.Sufficient = false;
    for (var i = 0; i < 19; i++) capShell.Execute("scry Beacon");
    Check(capSpec.Calls == 0, "COLOR-10 nineteen failed rolls remain below 100 percent");
    capShell.Execute("scry Beacon");
    Check(capSpec.Calls == 1, "COLOR-11 twentieth roll succeeds at 100 percent");
    var capFailureOutput = new StringWriter();
    var capFailureComposer = new SelectingWalkComposer();
    var capFailureShell = new Shell(capFailureOutput, null, new ScryLookup(selectionSearch, capFailureComposer),
        new FailingSpeculation(), colorRoll: () => 99);
    for (var i = 0; i < 4; i++) capFailureShell.Execute("scry Beacon");
    capFailureComposer.Sufficient = false;
    for (var i = 0; i < 21; i++) capFailureShell.Execute("scry Beacon");
    Check(capFailureOutput.ToString().Split("Speculation unavailable.").Length == 3,
        "COLOR-12 chance stays capped at 100 percent after failed speculation");
    var validationRolls = new Queue<int>([5, 0, 9]);
    var validationOutput = new StringWriter();
    var validationWalk = new SelectingWalkComposer();
    var validationShell = new Shell(validationOutput, null, new ScryLookup(selectionSearch, validationWalk),
        new Speculation(selectionSearch, new EmptySpeculationComposer()), colorRoll: () => validationRolls.Dequeue());
    for (var i = 0; i < 4; i++) validationShell.Execute("scry Beacon");
    validationWalk.Sufficient = false;
    for (var i = 0; i < 3; i++) validationShell.Execute("scry Beacon");
    Check(validationOutput.ToString().Split("The speculation could not produce an acceptable response.").Length == 3,
        "COLOR-13 failed speculation validation does not reset chance");
    var invalidCountComposer = new SelectingWalkComposer();
    var invalidCountOutput = new StringWriter();
    var invalidCountShell = new Shell(invalidCountOutput, null, new ScryLookup(selectionSearch, invalidCountComposer));
    for (var i = 0; i < 3; i++) invalidCountShell.Execute("scry Beacon");
    invalidCountComposer.Reply = "";
    invalidCountShell.Execute("scry Beacon");
    invalidCountComposer.Reply = "A short answer.";
    invalidCountShell.Execute("scry Beacon");
    Check(!invalidCountOutput.ToString().Contains("state=color"),
        "COLOR-14 rejected sufficient response does not count toward unlock");
    var autoOutput = new StringWriter();
    var autoSpeculation = new RecordingSpeculation();
    var insufficientComposer = new SelectingWalkComposer();
    var autoShell = new Shell(autoOutput, null, new ScryLookup(selectionSearch, insufficientComposer), autoSpeculation, colorRoll: () => 0);
    for (var i = 0; i < 4; i++) autoShell.Execute("scry Beacon");
    insufficientComposer.Sufficient = false;
    Check(autoShell.Execute("scry Beacon") && autoSpeculation.Calls == 1 && autoSpeculation.Query == "Beacon" &&
        !autoSpeculation.NewSearch && autoSpeculation.StartLabel is null &&
        autoSpeculation.History.Last().Query == "Beacon" && autoSpeculation.PastEvidence.Count == 5 &&
        autoOutput.ToString().IndexOf("A short answer.", StringComparison.Ordinal) <
        autoOutput.ToString().IndexOf("[SPECULATE] (automatic)", StringComparison.Ordinal) &&
        autoShell.Execute("help"),
        "AUTO-SPEC-01 insufficient validated scry dispatches normal speculation with evidence");
    var sufficientSpeculation = new RecordingSpeculation();
    new Shell(new StringWriter(), null, new ScryLookup(selectionSearch, new SelectingWalkComposer()), sufficientSpeculation)
        .Execute("scry Beacon");
    Check(sufficientSpeculation.Calls == 0, "AUTO-SPEC-02 sufficient scry skips automatic speculation");
    var rejectedSpeculation = new RecordingSpeculation();
    var rejectedOutput = new StringWriter();
    var rejectedShell = new Shell(rejectedOutput, null,
        new ScryLookup(selectionSearch, new SelectingWalkComposer { Sufficient = false, Reply = "" }), rejectedSpeculation);
    Check(rejectedShell.Execute("scry Beacon") && rejectedSpeculation.Calls == 0 &&
        rejectedOutput.ToString().Contains("could not produce") && rejectedShell.Execute("help"),
        "AUTO-SPEC-03 rejected scry does not trigger speculation");
    var noMatchOracle = new TestOracle();
    var noMatchShell = new Shell(new StringWriter(), null, new ScryLookup(selectionSearch, new SelectingWalkComposer { Sufficient = false }), colorRoll: () => 99, oraclePreview: EarlyPacket, oracle: noMatchOracle);
    noMatchShell.Execute("scry zzzxxyynonexistent");
    new Shell(new StringWriter(), null, new ScryLookup(selectionSearch, new SelectingWalkComposer { Empty = true, Sufficient = false }), oraclePreview: EarlyPacket, oracle: noMatchOracle).Execute("scry Beacon");
    Check(noMatchOracle.Calls == 2 && noMatchOracle.Packet?.Query == "Beacon",
        "EARLY-ORACLE both early stops send exact query");
    var oneCallEarlyOracle = new TestOracle();
    var oneCallEarlyOutput = new StringWriter();
    var oneCallEarlyShell = new Shell(oneCallEarlyOutput, null, new ScryLookup(selectionSearch, new SelectingWalkComposer()), oraclePreview: EarlyPacket, oracle: oneCallEarlyOracle);
    oneCallEarlyShell.Execute("scry --one-call zzzxxyynonexistent");
    Check(oneCallEarlyOracle.Calls == 0 && oneCallEarlyOutput.ToString().Contains("retired") &&
        !oneCallEarlyOutput.ToString().Contains("state=color"),
        "EARLY-ORACLE retired one-call does not invoke oracle");
    var earlyFailureOutput = new StringWriter();
    var earlyFailureShell = new Shell(earlyFailureOutput, null, new ScryLookup(selectionSearch, new SelectingWalkComposer()), oraclePreview: EarlyPacket, oracle: new TestOracle { Fail = true });
    Check(earlyFailureShell.Execute("scry zzzxxyynonexistent") &&
        earlyFailureOutput.ToString().Contains("Oracle test failure.") && earlyFailureShell.Execute("help"),
        "EARLY-ORACLE provider failure preserves scry and returns control");
    var autoSpecSearch = new RecordingKnowledgeSearch(navVault.Sections[0]);
    var autoSpecComposer = new RecordingSpeculationComposer();
    var integratedOutput = new StringWriter();
    var integratedComposer = new SelectingWalkComposer();
    var integratedShell = new Shell(integratedOutput, null, new ScryLookup(selectionSearch, integratedComposer),
        new Speculation(autoSpecSearch, autoSpecComposer), colorRoll: () => 0);
    for (var i = 0; i < 4; i++) integratedShell.Execute("scry Beacon");
    integratedComposer.Sufficient = false;
    integratedShell.Execute("Beacon");
    Check(autoSpecSearch.Inquiry is null && autoSpecComposer.History.Last().Query == "Beacon" &&
        autoSpecComposer.Evidence.Count == 1 && integratedOutput.ToString().Contains("Perhaps there is a connection."),
        "AUTO-SPEC-05 literal scry uses normal speculation without fresh search");
    var parserCount = new CountingScryParser();
    var inferredAuto = new RecordingSpeculation();
    var inferredWalk = new SelectingWalkComposer();
    var inferredAutoShell = new Shell(new StringWriter(), parserCount, new ScryLookup(selectionSearch, inferredWalk),
        inferredAuto, colorRoll: () => 0);
    for (var i = 0; i < 4; i++) inferredAutoShell.Execute("scry Beacon");
    inferredWalk.Sufficient = false;
    inferredAutoShell.Execute("find Beacon");
    Check(parserCount.Calls == 1 && inferredAuto.Calls == 1 && inferredAuto.History.Last().Query == "Beacon",
        "AUTO-SPEC-06 inferred scry dispatches once without reparsing");
    var failedAutoOutput = new StringWriter();
    var failedAutoComposer = new SelectingWalkComposer();
    var failedAutoShell = new Shell(failedAutoOutput, null, new ScryLookup(selectionSearch, failedAutoComposer),
        new FailingSpeculation(), colorRoll: () => 0);
    for (var i = 0; i < 4; i++) failedAutoShell.Execute("scry Beacon");
    failedAutoComposer.Sufficient = false;
    Check(failedAutoShell.Execute("scry Beacon") && failedAutoOutput.ToString().Contains("A short answer.") &&
        failedAutoOutput.ToString().Contains("Speculation unavailable.") && failedAutoShell.Execute("help"),
        "AUTO-SPEC-07 speculation failure preserves scry and returns control");
    var failedScrySpeculation = new RecordingSpeculation();
    var failedScryShell = new Shell(new StringWriter(), null,
        new ScryLookup(selectionSearch, new SelectingWalkComposer { Invalid = true, Sufficient = false }), failedScrySpeculation);
    Check(failedScryShell.Execute("scry Beacon") && failedScrySpeculation.Calls == 0 && failedScryShell.Execute("help"),
        "AUTO-SPEC-08 failed selection does not trigger speculation");
    var providerFailureSpeculation = new RecordingSpeculation();
    var providerFailureShell = new Shell(new StringWriter(), null, new ScryLookup(selectionSearch, new FailingComposer()),
        providerFailureSpeculation);
    Check(providerFailureShell.Execute("scry Beacon") && providerFailureSpeculation.Calls == 0 && providerFailureShell.Execute("help"),
        "AUTO-SPEC-09 provider failure does not trigger speculation");
    var selectionTrace = new List<string>();
    var selectionAnswer = new ScryLookup(selectionSearch, selectingComposer).Lookup("Beacon", selectionTrace.Add, _ => { });
    Check(selectingComposer.SelectionCalls == 1 && selectingComposer.WalkCalls == 1 &&
        selectingComposer.StartInquiry == "Beacon" && selectingComposer.SynthesisEvidence.Count == 1 &&
        selectingComposer.FirstWalk is null && selectionAnswer == "A short answer." &&
        selectionTrace.Any(t => t.StartsWith("state=select-starts")),
        "START-04 default workflow selects evidence before synthesis without walking edges");
    var emptySelection = new SelectingWalkComposer { Empty = true };
    var emptySelectionAnswer = new ScryLookup(selectionSearch, emptySelection).Lookup("Beacon");
    var noCandidateSelector = new SelectingWalkComposer();
    new ScryLookup(selectionSearch, noCandidateSelector).Lookup("zzzxxyynonexistent");
    Check(emptySelectionAnswer.Contains("No suitable") && emptySelection.WalkCalls == 0 &&
        noCandidateSelector.SelectionCalls == 0 && noCandidateSelector.WalkCalls == 0,
        "START-05 no selection or no candidates skips synthesis");
    var badSelectionOutput = new StringWriter();
    var badSelection = new SelectingWalkComposer { Invalid = true };
    var badSelectionShell = new Shell(badSelectionOutput, null, new ScryLookup(selectionSearch, badSelection));
    Check(badSelectionShell.Execute("scry Beacon") && badSelectionShell.Execute("help") &&
        badSelection.SelectionCalls == 1 && badSelection.WalkCalls == 0 &&
        badSelectionOutput.ToString().Contains("[HELP]"),
        "START-12 invalid selected handle fails closed and shell recovers");
    var shellSelectionComposer = new SelectingWalkComposer();
    var selectedShellOutput = new StringWriter();
    var selectedShell = new Shell(selectedShellOutput, null, new ScryLookup(selectionSearch, shellSelectionComposer));
    selectedShell.Execute("scry Beacon");
    var stageOutput = selectedShellOutput.ToString();
    Check(stageOutput.IndexOf("[DOWSING]", StringComparison.Ordinal) < stageOutput.IndexOf("[AUGURY]", StringComparison.Ordinal) &&
        stageOutput.IndexOf("[AUGURY]", StringComparison.Ordinal) < stageOutput.IndexOf("[SCRY] \"Beacon\"", StringComparison.Ordinal) &&
        stageOutput.Contains("state=search") && stageOutput.Contains("state=select-starts") &&
        stageOutput.Contains("state=compose") && stageOutput.Contains("state=validate"),
        "shell presents reached lookup stages in order with trace details");
    Check(stageOutput.Contains($"[DOWSING]{Environment.NewLine}  · state=search{Environment.NewLine}") &&
        !stageOutput.Contains("> DOWSING") && stageOutput.Contains($"{Environment.NewLine}{Environment.NewLine}"),
        "UI workflow labels and trace differ from input prompt");
    var missingStageOutput = new StringWriter();
    new Shell(missingStageOutput, null, new ScryLookup(selectionSearch, new SelectingWalkComposer()))
        .Execute("scry zzzxxyynonexistent");
    Check(missingStageOutput.ToString().Contains("[DOWSING]") &&
        !missingStageOutput.ToString().Contains("[AUGURY]") &&
        missingStageOutput.ToString().Contains("[SCRY] \"zzzxxyynonexistent\"") &&
        !missingStageOutput.ToString().Contains("state=compose"),
        "no-match presentation does not claim selection or composition");
    var oneCallStageOutput = new StringWriter();
    new Shell(oneCallStageOutput, null, new ScryLookup(selectionSearch, new SelectingWalkComposer()))
        .Execute("scry --one-call Beacon");
    Check(oneCallStageOutput.ToString().Contains("retired") &&
        !oneCallStageOutput.ToString().Contains("[DOWSING]"),
        "retired one-call stops before lookup");
    selectedShell.Execute("Beacon");
    Check(shellSelectionComposer.SelectionCalls == 2 && shellSelectionComposer.WalkCalls == 2 &&
        selectedShellOutput.ToString().Contains("A short answer."),
        "START-08 explicit and literal scry select and synthesize");
    var inferredComposer = new SelectingWalkComposer();
    new Shell(new StringWriter(), new BeaconScryParser(), new ScryLookup(selectionSearch, inferredComposer))
        .Execute("find Beacon");
    Check(inferredComposer.SelectionCalls == 1 && inferredComposer.WalkCalls == 1 &&
        inferredComposer.StartInquiry == "Beacon", "START-09 inferred scry selects and synthesizes");
    foreach (var retired in new[] { "--deep", "--edge-walk", "--select-starts" })
    {
        var before = shellSelectionComposer.SelectionCalls;
        selectedShellOutput.GetStringBuilder().Clear();
        selectedShell.Execute($"scry {retired} Beacon");
        Check(shellSelectionComposer.SelectionCalls == before && selectedShellOutput.ToString().Contains("Unknown option"),
            $"START-11 explicit scry rejects retired option {retired}");
        selectedShellOutput.GetStringBuilder().Clear();
        selectedShell.Execute($"scry Beacon {retired}");
        Check(shellSelectionComposer.SelectionCalls == before && selectedShellOutput.ToString().Contains("Unknown option"),
            $"START-13 explicit scry rejects trailing retired option {retired}");
    }
    var beforeUnknown = shellSelectionComposer.SelectionCalls;
    selectedShellOutput.GetStringBuilder().Clear();
    selectedShell.Execute("scry Beacon --unknown");
    Check(shellSelectionComposer.SelectionCalls == beforeUnknown && selectedShellOutput.ToString().Contains("Unknown option"),
        "START-14 explicit scry rejects unknown trailing option");
    var fifthSections = Enumerable.Range(1, 4).Select(i =>
        new KnowledgeSection($"n{i}", $"Title{i}", $"Heading{i}", $"distinct evidence {i}", "Beacon.md", [], [])).ToArray();
    var fifthComposer = new SelectingWalkComposer { SelectedHandle = "c4" };
    new ScryLookup(new ScriptedKnowledgeSearch(fifthSections), fifthComposer, new TestGraph(selectionSearch)).Lookup("original");
    Check(fifthComposer.StartInquiry == "original" &&
        fifthComposer.SynthesisEvidence.Single().Text == "distinct evidence 4",
        "START-10 selection can supply a section below the original top three");
    var researchCli = CliProcess.Run("--trace-research", package, "Beacon");
    Check(researchCli.ExitCode == 0 && researchCli.Output.Contains("SCRIPTED") &&
        researchCli.Output.Contains("START 1:") && researchCli.Output.Contains("DECISION 1:") &&
        researchCli.Output.Contains("OFFER:") && researchCli.Output.Contains("REQUEST: w1-1") &&
        researchCli.Output.Contains("FOLLOWED:") && researchCli.Output.Contains("STOP: hop budget") &&
        !researchCli.Output.Contains("A coastal light.") && !researchCli.Output.Contains("A sheltered harbor.") &&
        !researchCli.Output.Contains("An island offshore.") && !researchCli.Output.Contains("Source material") &&
        !researchCli.Output.Contains("Scryer v"),
        "research trace follows production edge walk offline without evidence text");
    var researchNoMatch = CliProcess.Run("--trace-research", package, "zzzxxyynonexistent");
    var researchMissing = CliProcess.Run("--trace-research", Path.Combine(navPackageDir, "missing.sqlite"), "Beacon");
    Check(researchNoMatch.ExitCode == 0 && researchNoMatch.Output.Contains("STOP: no matching sections") &&
        researchMissing.ExitCode != 0 && !File.Exists(Path.Combine(navPackageDir, "missing.sqlite")),
        "research trace handles no match and missing package");
    var noEdgesPackage = Path.Combine(navPackageDir, "no-edges.sqlite");
    SqliteKnowledgePackage.Create(noEdgesPackage, navVault with { Relationships = [] });
    var researchNoOffers = CliProcess.Run("--trace-research", noEdgesPackage, "Beacon");
    Check(researchNoOffers.ExitCode == 0 && researchNoOffers.Output.Contains("offers=0") &&
        researchNoOffers.Output.Contains("STOP: no available offers") && !researchNoOffers.Output.Contains("REQUEST:"),
        "research trace stops when no relationship offers are available");
    var edgeLinks = EdgeWalk.ReadEdges(package, "Beacon.md");
    Check(edgeLinks.Single().Time == "at night", "EW-01 package preserves authored time in edge offers");
    foreach (var invalidBody in new[] { new string('x', 24001), "---\nid: harbor\nsecret: private\n" })
    {
        var badBodyPackage = Path.Combine(navPackageDir, $"bad-body-{Guid.NewGuid():N}.sqlite");
        SqliteKnowledgePackage.Create(badBodyPackage, navVault with { Documents = navVault.Documents.Select(d =>
            d.Path == "Harbor.md" ? d with { Markdown = invalidBody } : d).ToArray() });
        var decisionsBeforeFailure = 0;
        var invalidBodyRejected = false;
        try
        {
            EdgeWalk.Run("Beacon", [new("Beacon", "", "safe evidence")], ["Beacon.md"],
                p => SqliteKnowledgePackage.ReadArticleBody(badBodyPackage, p), p => EdgeWalk.ReadEdges(badBodyPackage, p),
                r => { decisionsBeforeFailure++; return new(r.Offers[0].Handle, null, [], null); });
        }
        catch (ScryException) { invalidBodyRejected = true; }
        Check(invalidBodyRejected && decisionsBeforeFailure == 1,
            invalidBody.Length > 24000 ? "EW-24 oversized endpoint stops before another decision" :
                "EW-25 unterminated endpoint frontmatter stops before another decision");
    }
    var decisions = new List<EdgeWalkRequest>();
    var walkTrace = new List<string>();
    var walked = EdgeWalk.Run("Beacon", [new("Beacon", "", "Beacon evidence")], ["Beacon.md"],
        p => new CompositionEvidence(p == "Harbor.md" ? "Harbor" : "Island", "", "Additional evidence"),
        p => EdgeWalk.ReadEdges(package, p), r =>
        {
            decisions.Add(r);
            return decisions.Count == 1 ? new(r.Offers[0].Handle, null, [], null) : new(null, "An answer.", [1, 2], true);
        }, walkTrace.Add, p => EdgeWalk.ReadArticleId(package, p));
    Check(walked.Evidence.Count == 2 && decisions[0].Offers[0].Time == "at night" &&
        decisions[1].Offers.Any(o => o.Subject == "island" && o.Object == "harbor"),
        "EW-02 requested other endpoint adds evidence and offers incoming edges");
    Check(walkTrace.SequenceEqual(["edge-walk followed article-id=harbor"]) &&
        !walkTrace.Any(t => t.Contains("Beacon") || t.Contains("Harbor") || t.Contains(".md") || t.Contains("evidence")),
        "EW-10 followed edge trace contains retrieved authored ID only");
    var researchEvents = new List<string>();
    var ordinaryEvents = new List<string>();
    var subjectTitle = "Beacon \"north\"\nlight";
    var objectTitle = "Harbor\\south";
    var predicate = "guides\nthrough";
    var qualifier = "at \"night\"";
    var researchWalk = EdgeWalk.Run("private inquiry", [new("start", "", "private initial evidence")], ["a"],
        _ => new("target", "", "private retrieved evidence"),
        _ => [new("a", "b", subjectTitle, predicate, objectTitle, qualifier)],
        r => r.Evidence.Count == 1 ? new(r.Offers.Single().Handle, null, [], null) : new(null, "private answer", [1, 2], true),
        ordinaryEvents.Add, _ => "target-id", researchTrace: researchEvents.Add);
    var researchText = string.Join("\n", researchEvents);
    Check(researchWalk.Evidence.Count == 2 && researchEvents.Count > 0 &&
        researchEvents.All(e => e.StartsWith("research ") && !e.Contains('\n') && !e.Contains('\r')) &&
        new[] { subjectTitle, objectTitle, predicate, qualifier }.All(value =>
            researchText.Contains(System.Text.Json.JsonSerializer.Serialize(value))) &&
        researchText.Contains("w1-1") &&
        researchText.Contains("request", StringComparison.OrdinalIgnoreCase) &&
        researchText.Contains("read", StringComparison.OrdinalIgnoreCase) &&
        researchText.Contains("research stop=finished") && researchText.Contains("sufficient-evidence=true") &&
        !researchText.Contains("private inquiry") && !researchText.Contains("private initial evidence") &&
        !researchText.Contains("private retrieved evidence") && !researchText.Contains("private answer") &&
        ordinaryEvents.SequenceEqual(["edge-walk followed article-id=target-id"]),
        "EW-18 opt-in research trace escapes offers and records validated walk without evidence or answer");
    List<string> RejectedResearch(string handle)
    {
        var events = new List<string>();
        try
        {
            EdgeWalk.Run("q", [new("start", "", "private evidence")], ["a"],
                _ => throw new Exception("unvalidated request was read"),
                _ => [new("a", "b", "A", "links", "B")],
                _ => new(handle, null, [], null), researchTrace: events.Add);
        }
        catch (ScryException) { return events; }
        throw new Exception("Untrusted handle was accepted");
    }
    var rejectedResearch = RejectedResearch("attacker response one\ninjected");
    var rejectedResearchAgain = RejectedResearch("attacker response two");
    Check(rejectedResearch.Count > 0 && rejectedResearch.SequenceEqual(rejectedResearchAgain) &&
        rejectedResearch.All(e => e.StartsWith("research ") && !e.Contains("attacker") && !e.Contains('\n')) &&
        rejectedResearch.Any(e => e.Contains("fail", StringComparison.OrdinalIgnoreCase) ||
            e.Contains("reject", StringComparison.OrdinalIgnoreCase)),
        "EW-19 rejected handles produce a fixed research failure without untrusted response");
    var readFailureEvents = new List<string>();
    try
    {
        EdgeWalk.Run("q", [new("t", "", "e")], ["a"],
            _ => throw new ScryException("private read error"),
            _ => [new("a", "b", "A", "links", "B")],
            r => new(r.Offers[0].Handle, null, [], null), researchTrace: readFailureEvents.Add);
    }
    catch (ScryException) { }
    Check(readFailureEvents.Any(e => e.Contains("request=w1-1")) &&
        readFailureEvents.Last() == "research stop=failure" &&
        readFailureEvents.All(e => !e.Contains("research read") && !e.Contains("private read error")),
        "EW-23 failed reads do not trace a successful read or exception text");
    var shellResearch = new List<string>();
    var researchShellOutput = new StringWriter();
    var researchComposer = new ScriptedResearchComposer();
    new Shell(researchShellOutput, null, new ScryLookup(new SqliteKnowledgeSearch(package), researchComposer),
        researchTrace: shellResearch.Add).Execute("scry Beacon");
    Check(researchComposer.Calls == 1 && shellResearch.Any(e => e.Contains("\"event\":\"selector_request\"")) &&
        shellResearch.All(e => !e.StartsWith("research ")) &&
        !researchShellOutput.ToString().Contains("research "),
        "EW-20 default scry does not emit edge-walk research traces");
    shellResearch.Clear();
    var beforeNoMatchCalls = researchComposer.Calls;
    new Shell(new StringWriter(), null, new ScryLookup(new SqliteKnowledgeSearch(package), researchComposer),
        researchTrace: shellResearch.Add).Execute("scry zzzxxyynonexistent");
    Check(shellResearch.Any(e => e.Contains("\"reason\":\"no_match\"")) && researchComposer.Calls == beforeNoMatchCalls,
        "EW-21 no-match makes no provider decision or edge-walk trace");
    var traceStartup = CliProcess.Run("--knowledge", package, "--dev-research-trace");
    var duplicateTraceStartup = CliProcess.Run("--knowledge", package, "--dev-research-trace", "--dev-research-trace");
    var noTraceStartup = CliProcess.Run("--knowledge", package);
    Check(noTraceStartup.ExitCode == 0 &&
        noTraceStartup.Output.Contains($"Scryer v{assemblyVersion.Split('+')[0]} online"),
        "VERSION startup banner displays application version without build metadata");
    Check(traceStartup.ExitCode == 0 && traceStartup.Error.Contains("development research trace") &&
        duplicateTraceStartup.ExitCode != 0 && duplicateTraceStartup.Error.Contains("Usage:") &&
        !noTraceStartup.Error.Contains("development research trace"),
        "EW-22 research diagnostics require explicit startup option");
    var twoHopRequests = new List<EdgeWalkRequest>();
    var twoHopTrace = new List<string>();
    var twoHop = EdgeWalk.Run("Beacon", [new("Beacon", "", "Beacon evidence")], ["Beacon.md"],
        p => new CompositionEvidence(p, "", "private source text"),
        p => EdgeWalk.ReadEdges(package, p), r =>
        {
            twoHopRequests.Add(r);
            return twoHopRequests.Count <= 2
                ? new(r.Offers.Single().Handle, null, [], null)
                : new(null, "Answer.", [1, 2, 3], true);
        }, twoHopTrace.Add, p => EdgeWalk.ReadArticleId(package, p));
    Check(twoHop.Evidence.Count == 3 && twoHopRequests.Count == 3 &&
        twoHopRequests[1].Evidence.Count == 2 && twoHopRequests[1].Offers.Single().Subject == "island" &&
        twoHopRequests[2].Evidence.Count == 3 && twoHopRequests[2].Offers.Count == 0 &&
        twoHopTrace.SequenceEqual(["edge-walk followed article-id=harbor", "edge-walk followed article-id=island"]),
        "EW-14 two requests follow newly retrieved offers within hop limit");
    var missingIdPackage = Path.Combine(navPackageDir, "missing-id.sqlite");
    SqliteKnowledgePackage.Create(missingIdPackage, navVault);
    var ambiguousPackage = Path.Combine(navPackageDir, "ambiguous-id.sqlite");
    SqliteKnowledgePackage.Create(ambiguousPackage, navVault with { Documents = navVault.Documents.Select(d =>
        d with { RecordId = d.Path == "Island.md" ? "HARBOR" : d.RecordId,
            Markdown = $"---\nid: {(d.Path == "Island.md" ? "HARBOR" : d.RecordId)}\n---\n{d.Markdown}" }).ToArray() });
    var missingTrace = new List<string>();
    EdgeWalk.Run("q", [new("t", "", "e")], ["Beacon.md"],
        _ => new("t", "", "secret text"), p => EdgeWalk.ReadEdges(missingIdPackage, p),
        r => r.Evidence.Count == 1 ? new(r.Offers[0].Handle, null, [], null) : new(null, "answer", [1], true),
        missingTrace.Add, p => EdgeWalk.ReadArticleId(missingIdPackage, p));
    Check(EdgeWalk.ReadArticleId(missingIdPackage, "Harbor.md") is null &&
        EdgeWalk.ReadArticleId(ambiguousPackage, "Harbor.md") is null &&
        missingTrace.SequenceEqual(["edge-walk followed article-id=unavailable"]),
        "EW-15 missing or ambiguous authored ID is unavailable");
    var dottedPackage = Path.Combine(navPackageDir, "dotted-id.sqlite");
    SqliteKnowledgePackage.Create(dottedPackage, navVault with { Documents = navVault.Documents.Select(d =>
        d with { RecordId = $"example.{d.RecordId}",
            Markdown = $"---\nid: example.{d.RecordId}\n---\n{d.Markdown}" }).ToArray() });
    var dottedTrace = new List<string>();
    var dottedRequests = new List<EdgeWalkRequest>();
    EdgeWalk.Run("q", [new("t", "", "e")], ["Beacon.md"],
        _ => new("Harbor", "", "secret text"), p => EdgeWalk.ReadEdges(dottedPackage, p),
        r =>
        {
            dottedRequests.Add(r);
            return r.Evidence.Count == 1 ? new(r.Offers[0].Handle, null, [], null) : new(null, "answer", [1], true);
        }, dottedTrace.Add, p => EdgeWalk.ReadArticleId(dottedPackage, p));
    Check(dottedTrace.SequenceEqual(["edge-walk followed article-id=example.harbor"]) &&
        dottedRequests.All(r => !System.Text.Json.JsonSerializer.Serialize(r).Contains("example.harbor")),
        "EW-16 dotted authored ID is traced locally but not exposed in offers");
    Check(new[] { "../secret", "a/b", "a\\b", "a\ninjected", "a..b", ".hidden", "a.", new string('x', 257) }
        .All(id =>
        {
            var trace = new List<string>();
            EdgeWalk.Run("q", [new("t", "", "e")], ["a"],
                _ => new("t", "", "e"), _ => [new("a", "b", "A", "links", "B")],
                r => r.Evidence.Count == 1 ? new(r.Offers[0].Handle, null, [], null) : new(null, "answer", [1], true),
                trace.Add, _ => id);
            return trace.SequenceEqual(["edge-walk followed article-id=unavailable"]);
        }), "EW-17 unsafe trace IDs fail closed");
    var staleRejected = false;
    try
    {
        var n = 0;
        EdgeWalk.Run("Beacon", [new("Beacon", "", "Evidence")], ["Beacon.md"],
            _ => new("Harbor", "", "Evidence"), p => EdgeWalk.ReadEdges(package, p),
            r => ++n == 1 ? new(r.Offers[0].Handle, null, [], null) : new("w1-1", null, [], null));
    }
    catch (ScryException) { staleRejected = true; }
    Check(staleRejected, "EW-03 stale handles fail closed");
    var walkRequest = new EdgeWalkRequest("question", [new("Beacon", "", "Evidence")],
        [new("w1-1", "Beacon", "guides_to", "Harbor", "at night")]);
    var edgeRouterHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"handle\":null,\"entry\":\"Answer.\",\"evidence_ids\":[1],\"sufficient_evidence\":true}"}}]}""" };
    var routerResult = new OpenRouterComposer("key", new HttpClient(edgeRouterHandler)).Decide(walkRequest);
    Check(routerResult.Entry == "Answer." && routerResult.SufficientEvidence == true && edgeRouterHandler.Body.Contains("at night") &&
        edgeRouterHandler.Body.Contains("allow_fallbacks") && !edgeRouterHandler.Body.Contains("Beacon.md") &&
        !edgeRouterHandler.Body.Contains("\"profile\""),
        "EW-04 OpenRouter mock uses selected model and projected timed offers");
    var chatHandler = new ChatGptHandler { Entry = """{"handle":null,"entry":"Answer.","evidence_ids":[1],"sufficient_evidence":false}""" };
    var chatResult = new ChatGptComposer("token", "model", new HttpClient(chatHandler)).Decide(walkRequest);
    Check(chatResult.Entry == "Answer." && chatResult.SufficientEvidence == false && chatHandler.Body.Contains("at night") && !chatHandler.Body.Contains("Beacon.md") &&
        !chatHandler.Body.Contains("\\\"profile\\\""),
        "EW-05 ChatGPT mock uses projected timed offers");
    edgeRouterHandler.Response = """{"choices":[{"message":{"content":"{\"handle\":\"w1-1\"}"}}]}""";
    var invalidWalk = false;
    try { new OpenRouterComposer("key", new HttpClient(edgeRouterHandler)).Decide(walkRequest); }
    catch (ScryException) { invalidWalk = true; }
    Check(invalidWalk, "EW-06 malformed provider response fails safely");
    foreach (var provider in new[] { "OpenRouter", "ChatGPT" })
    {
        EdgeWalkResponse ProviderDecision(string json)
        {
            if (provider == "ChatGPT")
            {
                chatHandler.Entry = json;
                return new ChatGptComposer("token", "model", new HttpClient(chatHandler)).Decide(walkRequest);
            }
            edgeRouterHandler.Response = System.Text.Json.JsonSerializer.Serialize(new
            {
                choices = new[] { new { message = new { content = json } } }
            });
            return new OpenRouterComposer("key", new HttpClient(edgeRouterHandler)).Decide(walkRequest);
        }
        var navigation = ProviderDecision("""{"handle":"w1-1","entry":null,"evidence_ids":[],"sufficient_evidence":null}""");
        var finishedTrue = ProviderDecision("""{"handle":null,"entry":"Answer","evidence_ids":[1],"sufficient_evidence":true}""");
        var finishedFalse = ProviderDecision("""{"handle":null,"entry":"Answer","evidence_ids":[1],"sufficient_evidence":false}""");
        Check(navigation.Handle == "w1-1" && navigation.SufficientEvidence is null &&
            finishedTrue.SufficientEvidence == true && finishedFalse.SufficientEvidence == false,
            $"EW-26 {provider} accepts navigation null and finished true or false");
        foreach (var (label, json) in new[]
        {
            ("malformed", "{"),
            ("missing", """{"handle":null,"entry":"Answer","evidence_ids":[1]}"""),
            ("string", """{"handle":null,"entry":"Answer","evidence_ids":[1],"sufficient_evidence":"true"}"""),
            ("number", """{"handle":null,"entry":"Answer","evidence_ids":[1],"sufficient_evidence":1}"""),
            ("finished null", """{"handle":null,"entry":"Answer","evidence_ids":[1],"sufficient_evidence":null}"""),
            ("navigation true", """{"handle":"w1-1","entry":null,"evidence_ids":[],"sufficient_evidence":true}"""),
            ("navigation false", """{"handle":"w1-1","entry":null,"evidence_ids":[],"sufficient_evidence":false}""")
        })
        {
            var rejected = false;
            try { ProviderDecision(json); }
            catch (ScryException) { rejected = true; }
            Check(rejected, $"EW-27 {provider} rejects {label} sufficiency response");
        }
    }
    foreach (var sufficient in new[] { true, false })
    {
        var events = new List<string>();
        var result = EdgeWalk.Run("q", [new("t", "", "e")], ["a"],
            _ => throw new Exception("unexpected read"), _ => [],
            _ => new(null, "answer", [1], sufficient), researchTrace: events.Add);
        Check(result.SufficientEvidence == sufficient &&
            events.Any(e => e.StartsWith("research stop=finished") &&
                e.Contains($"sufficient-evidence={sufficient.ToString().ToLowerInvariant()}")),
            $"EW-28 finished {sufficient.ToString().ToLowerInvariant()} propagates to result and trace");
    }
    foreach (var response in new EdgeWalkResponse[]
    {
        new(null, "answer", [1], null),
        new("w1-1", null, [], true),
        new("w1-1", null, [], false)
    })
    {
        var rejected = false;
        try
        {
            EdgeWalk.Run("q", [new("t", "", "e")], ["a"],
                _ => throw new Exception("invalid response was read"),
                _ => [new("a", "b", "A", "links", "B")], _ => response);
        }
        catch (ScryException) { rejected = true; }
        Check(rejected, $"EW-29 walk rejects invalid sufficiency combination {response.Handle ?? "finished"} {response.SufficientEvidence}");
    }
    var invalidEvidence = false;
    try { EdgeWalk.Run("q", [new("t", "", "e")], ["a"], _ => throw new Exception(),
        _ => [], _ => new(null, "answer", [2], true)); }
    catch (ScryException) { invalidEvidence = true; }
    var overLimit = false;
    try { EdgeWalk.Run(new string('x', EdgeWalk.MaxInquiry + 1), [], [], _ => throw new Exception(),
        _ => [], _ => throw new Exception()); }
    catch (ScryException) { overLimit = true; }
    Check(invalidEvidence && overLimit, "EW-07 evidence IDs and inquiry budget are enforced");
    var noMatchHandler = new CompositionHandler();
    var noMatchOutput = new StringWriter();
    var edgeShell = new Shell(noMatchOutput, null!, new ScryLookup(new SqliteKnowledgeSearch(package),
        new OpenRouterComposer("key", new HttpClient(noMatchHandler))));
    edgeShell.Execute("scry zzzxxyynonexistent");
    Check(noMatchOutput.ToString().Contains("No matching material") && noMatchHandler.Body == "",
        "EW-08 no match skips edge walk provider");
    var scripted = CliProcess.Run("--experiment-package-navigation", package, "Beacon");
    Check(scripted.ExitCode == 0 && scripted.Output.Contains("not intelligent selection") &&
        scripted.Output.Contains("BUDGETS:") && scripted.Output.Contains("START: beacon") &&
        scripted.Output.Contains("READ: Beacon.md") && scripted.Output.Contains("READ: Harbor.md") &&
        scripted.Output.Contains("\"Direction\":\"outgoing\"") && scripted.Output.Contains("\"Direction\":\"incoming\"") &&
        scripted.Output.Contains("STOP: cycle") && scripted.Output.Contains("SELECTED METADATA (not evidence)") &&
        scripted.Output.Contains("Chronicle.md") && !scripted.Output.Contains("Source material") &&
        !scripted.Output.Contains("Scryer v"),
        "NAV-06 package navigation searches and follows deterministic compiled edges offline");
    var empty = CliProcess.Run("--experiment-package-navigation", package, "zzzxxyynonexistent");
    Check(empty.ExitCode == 0 && empty.Output.Contains("No matching sections") && !empty.Output.Contains("READ:"),
        "NAV-06 package navigation handles no matches");
    var incomingPackage = Path.Combine(navPackageDir, "incoming.sqlite");
    SqliteKnowledgePackage.Create(incomingPackage, navVault with { Relationships = [navVault.Relationships![1]] });
    var incoming = CliProcess.Run("--experiment-package-navigation", incomingPackage, "Harbor");
    Check(incoming.ExitCode == 0 && incoming.Output.Contains("\"Direction\":\"incoming\"") &&
        incoming.Output.Contains("READ: Island.md") && incoming.Output.Contains("\"Predicate\":\"near\"") &&
        incoming.Output.Contains("Chronicle.md") && !incoming.Output.Contains("READ: Chronicle.md"),
        "NAV-06 package navigation follows incoming edges without reading sources");
    var missing = CliProcess.Run("--experiment-package-navigation", Path.Combine(navPackageDir, "missing.sqlite"), "Beacon");
    Check(missing.ExitCode != 0 && !File.Exists(Path.Combine(navPackageDir, "missing.sqlite")),
        "NAV-06 package navigation rejects missing package without creating it");
    using var db = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        { DataSource = package, Pooling = false }.ToString());
    db.Open();
    using var cmd = db.CreateCommand();
    cmd.CommandText = "PRAGMA user_version = 4";
    cmd.ExecuteNonQuery();
    var old = CliProcess.Run("--experiment-package-navigation", package, "the");
    Check(old.ExitCode != 0 && old.Error.Contains("requires a v5"),
        "NAV-06 package navigation validates version before empty search");
    cmd.CommandText = "PRAGMA user_version = 5; DROP TABLE semantic_relationship_sources";
    cmd.ExecuteNonQuery();
    var broken = CliProcess.Run("--experiment-package-navigation", package, "the");
    Check(broken.ExitCode != 0 && broken.Error.Contains("unavailable"),
        "NAV-06 package navigation rejects malformed schema before empty search");
}
finally { Directory.Delete(navPackageDir, true); }

var linkSemanticDir = Path.Combine(Path.GetTempPath(), $"scryer-link-semantic-{Guid.NewGuid():N}");
Directory.CreateDirectory(linkSemanticDir);
try
{
    File.WriteAllText(Path.Combine(linkSemanticDir, "a.md"), "---\nid: a\n---\n# A\nQuasar [[b]] [[b#B]] [[c]] [[a]] [[missing]] [[noid]] [[dup1]] [[collision]]");
    File.WriteAllText(Path.Combine(linkSemanticDir, "b.md"), "---\nid: b\n---\n# B\n[[a]]");
    File.WriteAllText(Path.Combine(linkSemanticDir, "c.md"), "---\nid: c\n---\n# C\n[[a]]");
    File.WriteAllText(Path.Combine(linkSemanticDir, "noid.md"), "# No ID\n[[b]]");
    File.WriteAllText(Path.Combine(linkSemanticDir, "dup1.md"), "---\nid: duplicate\n---\n[[b]]");
    File.WriteAllText(Path.Combine(linkSemanticDir, "dup2.md"), "---\nid: DUPLICATE\n---\ntext");
    File.WriteAllText(Path.Combine(linkSemanticDir, "collision.md"), "---\nid: path:other.md\n---\ntext");
    File.WriteAllText(Path.Combine(linkSemanticDir, "other.md"), "text");
    File.WriteAllText(Path.Combine(linkSemanticDir, "edges.relationships.yaml"),
        "version: 1\nrelationships:\n  - subject: c\n    predicate: near\n    object: a\n    sources: []");
    var corpus = VaultCompiler.Compile(linkSemanticDir);
    var edges = corpus.Relationships!;
    Check(edges.Count == 2 && edges.Count(e => e.Predicate == "linked_to") == 1 &&
        edges.Any(e => e.SubjectId == "a" && e.ObjectId == "b" && e.Predicate == "linked_to" &&
            e.File is null && e.Index is null && e.Sources.Count == 0) &&
        edges.Any(e => e.SubjectId == "c" && e.ObjectId == "a" && e.Predicate == "near"),
        "WIKI-SEM generic pairs deduplicate and reverse sidecar suppresses without guessing identities");
    var package = Path.Combine(linkSemanticDir, "package.sqlite");
    SqliteKnowledgePackage.Create(package, corpus);
    var hits = SqliteKnowledgePackage.InspectRelationships(package, "Quasar");
    Check(hits.SelectMany(h => h.Relationships).Any(e => e.Predicate == "linked_to" && e.Sidecar is null && e.Entry is null),
        "WIKI-SEM package inspection preserves inferred provenance");
    var inspection = CliProcess.Run("--inspect-relationships", package, "Quasar");
    var navigation = SqliteKnowledgePackage.NavigateScripted(package, "Quasar");
    Check(inspection.ExitCode == 0 && inspection.Output.Contains("provenance: compiled wiki link") &&
        navigation.Result is not null && navigation.Result.Trace.Any(t => t.Contains("linked_to")),
        "WIKI-SEM inspection and package navigation handle derived provenance");
    var packet = OfflineOraclePacket.FromPackage(package, "q", ["a.md"]);
    Check(packet.Relationships.Any(e => e.Subject == "a" && e.Predicate == "linked_to" && e.Object == "b") &&
        packet.Relationships.All(e => !e.Subject.Contains("duplicate", StringComparison.OrdinalIgnoreCase) &&
            !e.Object.Contains("duplicate", StringComparison.OrdinalIgnoreCase) &&
            !e.Subject.StartsWith("path:") && !e.Object.StartsWith("path:")),
        "WIKI-SEM oracle receives only uniquely identified generic endpoints");
    var trail = OracleTrailPreview.FromPackage(package,
        [OracleTrailPreview.Capture("q", "validated", true, [new(new("A", "A", "text"), "a.md")])], false);
    Check(trail.Edges.Any(e => e.Subject == "a" && e.Predicate == "linked_to" && e.Object == "b"),
        "WIKI-SEM trail exposes derived association");
}
finally { Directory.Delete(linkSemanticDir, true); }

var relationshipDir = Path.Combine(Path.GetTempPath(), $"scryer-rel-{Guid.NewGuid():N}");
Directory.CreateDirectory(Path.Combine(relationshipDir, "nested"));
try
{
    File.WriteAllText(Path.Combine(relationshipDir, "a.md"), "---\nid: a\n---\n# History *formatted*\nText [[b]]");
    File.WriteAllText(Path.Combine(relationshipDir, "b.md"), "---\nid: b\n---\n# Other\nText");
    File.WriteAllText(Path.Combine(relationshipDir, "d1.md"), "---\nid: duplicate\n---\nOne");
    File.WriteAllText(Path.Combine(relationshipDir, "d2.md"), "---\nid: duplicate\n---\nTwo");
    File.WriteAllText(Path.Combine(relationshipDir, "nested", "one.relationships.yaml"), """
        version: 1
        relationships:
          - subject: a
            predicate: located_in
            object: b
            time: "yesterday"
            sources:
              - article: a
                heading: History *formatted*
              - article: b
          - subject: duplicate
            predicate: located_in
            object: b
            sources: []
          - subject: a
            predicate: located_in
            object: b
            sources:
              - article: a
                heading: missing
          - subject: absent
            predicate: located_in
            object: b
            sources: []
          - subject: a
            predicate: located_in
            object: absent
            sources: []
          - subject: a
            predicate: Not-Snake
            object: b
            sources: []
        """);
    File.WriteAllText(Path.Combine(relationshipDir, "bad.relationships.yaml"), "version: [");
    File.WriteAllText(Path.Combine(relationshipDir, "alias.relationships.yaml"),
        "version: 1\nrelationships: &items []\nextra: *items");
    File.WriteAllText(Path.Combine(relationshipDir, "wrong.relationships.yaml"),
        "version: 2\nrelationships: []");
    var corpus = VaultCompiler.Compile(relationshipDir);
    Check(corpus.Relationships!.Count == 1 && corpus.Relationships[0].Sources.Count == 2 &&
        corpus.Relationships[0].Time == "yesterday" && corpus.Relationships[0].Predicate == "located_in" &&
        corpus.Relationships[0].Sources[0].Heading == "History *formatted*" &&
        corpus.Warnings.Any(w => w.Contains("relationship 4 ")) && corpus.Warnings.Any(w => w.Contains("relationship 5 ")) &&
        corpus.Warnings.Any(w => w.Contains("relationship 6 ")) && corpus.Warnings.Count >= 9 &&
        corpus.Warnings.Any(w => w.Contains("aliases or excessive nesting")) &&
        corpus.Warnings.Any(w => w.Contains("unsupported version")),
        "relationships resolve IDs and sources and warn on invalid files and edges");
    var package = Path.Combine(relationshipDir, "package.sqlite");
    SqliteKnowledgePackage.Create(package, corpus);
    using var connection = new Microsoft.Data.Sqlite.SqliteConnection(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
        { DataSource = package, Pooling = false }.ToString());
    connection.Open();
    using var command = connection.CreateCommand();
    command.CommandText = "SELECT (SELECT count(*) FROM semantic_relationships), (SELECT count(*) FROM semantic_relationship_sources), (SELECT count(*) FROM topic_links), (SELECT predicate FROM semantic_relationships)";
    using var reader = command.ExecuteReader();
    reader.Read();
    Check(reader.GetInt32(0) == 1 && reader.GetInt32(1) == 2 && reader.GetInt32(2) == 1 && reader.GetString(3) == "located_in" &&
        SqliteKnowledgePackage.ReadGraph(package).Edges.Count == 1 && SqliteKnowledgePackage.Search(package, "Text").Count > 0,
        "relationships persist separately from authored graph and search");
    reader.Close();
    var report = CliProcess.Run("--inspect-relationships", package, "Text");
    Check(report.ExitCode == 0 && report.Output.Contains("OUTGOING: a (a.md) --located_in--> b (b.md)") &&
        report.Output.Contains("INCOMING: a (a.md) --located_in--> b (b.md)") &&
        report.Output.Contains("time: \"yesterday\"") && report.Output.Contains("heading: History *formatted*") &&
        report.Output.Contains("source: b (b.md)") && report.Output.Contains("one.relationships.yaml") &&
        !report.Output.Contains("Text [[b]]") && !report.Output.Contains("Scryer v"),
        "relationship inspection reports search hits directions qualifiers and sources offline");
    var none = CliProcess.Run("--inspect-relationships", package, "zzzxxyynonexistent");
    Check(none.ExitCode == 0 && none.Output.Contains("No matching sections"),
        "relationship inspection reports no matches");
    command.CommandText = "PRAGMA user_version = 4";
    command.ExecuteNonQuery();
    var old = CliProcess.Run("--inspect-relationships", package, "the");
    Check(old.ExitCode != 0 && old.Error.Contains("requires a v5"),
        "relationship inspection rejects older packages even without search terms");
    var missing = CliProcess.Run("--inspect-relationships", Path.Combine(relationshipDir, "missing.sqlite"), "Text");
    Check(missing.ExitCode != 0 && missing.Error.Contains("Relationship inspection unavailable"),
        "relationship inspection rejects missing package");
}
finally { Directory.Delete(relationshipDir, true); }

var output = new StringWriter();
var parser = new RecordingParser();
var lookup = new RecordingLookup();
var speculationStub = new RecordingSpeculation();
var defaultOutput = new StringWriter();
var defaultLookup = new RecordingLookup();
var defaultShell = new Shell(defaultOutput, null, defaultLookup);
defaultShell.Execute("what is a lipend?");
Check(defaultLookup.Task == "what is a lipend?" && !defaultOutput.ToString().Contains("> parse"),
    "default input is a scry without parsing");
defaultShell.Execute("--deep lipend");
Check(defaultLookup.Task == "--deep lipend" ,
    "default inquiry cannot become a scry option");
defaultShell.Execute("\"quoted inquiry\"");
Check(defaultLookup.Task == "\"quoted inquiry\"", "default inquiry preserves quotation marks");
defaultOutput.GetStringBuilder().Clear();
defaultShell.Execute("scry --bad foo");
Check(defaultLookup.Task == "\"quoted inquiry\"" && defaultOutput.ToString().Contains("Unknown option"),
    "default routing rejects invalid explicit scry options");
defaultShell.Execute("speculate --bad");
Check(defaultLookup.Task == "\"quoted inquiry\"" && defaultOutput.ToString().Contains("Usage: speculate"),
    "default routing rejects invalid explicit speculation options");
Check(!defaultShell.Execute("exit"), "default routing preserves explicit exit");
var shell = new Shell(output, parser, lookup, speculationStub);
shell.Execute("help");
Check(parser.Calls == 0 && output.ToString().Contains("[HELP]"), "direct help bypasses parser");
var editorialOutput = new StringWriter();
var editorialParser = new RecordingParser();
var editorialQueries = new List<string>();
var editorialShell = new Shell(editorialOutput, editorialParser, new StubLookup(),
    editorialTurn: editorialQueries.Add);
editorialShell.Execute("editorial_turn explain the question");
Check(editorialParser.Calls == 0 && editorialQueries.SequenceEqual(["explain the question"]),
    "editorial_turn is explicit and bypasses semantic parsing");
editorialShell.Execute("editorial_turn");
Check(editorialQueries.Count == 1 && editorialOutput.ToString().Contains("Usage: editorial_turn"),
    "editorial_turn rejects an empty question without invoking its handler");
editorialOutput.GetStringBuilder().Clear();
new Shell(editorialOutput, null, new StubLookup()).Execute("editorial_turn explain this");
Check(editorialOutput.ToString().Contains("Editorial turns are unavailable"),
    "editorial_turn fails closed when host capability is absent");
output.GetStringBuilder().Clear();
shell.Execute("hellp");
Check(parser.Calls == 1 && output.ToString().Contains("· parse \"hellp\"") &&
    output.ToString().Contains("[HELP]"), "inferred command is nested");
output.GetStringBuilder().Clear();
shell.Execute("what is a lipend");
Check(lookup.Task == "what is a lipend" && output.ToString().Contains("[SCRY] \"what is a lipend\""),
    "lookup receives validated inquiry");
output.GetStringBuilder().Clear();
shell.Execute("scry --bad foo");
Check(output.ToString().Contains("Unknown option") && parser.Calls == 2,
    "invalid explicit option is not reinterpreted");
output.GetStringBuilder().Clear();
shell.Execute("nonsense");
Check(output.ToString().Contains("Could not determine"), "indeterminate input returns control");
output.GetStringBuilder().Clear();
shell.Execute("speculate");
Check(output.ToString().Contains("[SPECULATE] (explicit)") && speculationStub.History.Single().Query == "what is a lipend",
    "speculation uses recent inquiry with an explicit heading");
shell.Execute("speculate \"why?\"");
Check(speculationStub.Query == "why?" && speculationStub.History.Count == 2 &&
    speculationStub.History[1].Kind == "speculate", "directed speculation receives prior speculation");
output.GetStringBuilder().Clear();
new Shell(output, parser, lookup).Execute("speculate");
Check(output.ToString().Contains("No active inquiry"), "speculation requires active inquiry");
Check(!shell.Execute("exit"), "exit ends session");
output.GetStringBuilder().Clear();
var unavailable = new Shell(output, new OpenRouterParser("", new HttpClient(new FakeHandler())), lookup);
unavailable.Execute("hellp");
Check(output.ToString().Contains("OPENROUTER_API_KEY"), "missing provider key returns actionable error");
var handler = new FakeHandler();
var live = new OpenRouterParser("test-key", new HttpClient(handler));
var proposed = live.Parse("hellp");
Check(proposed?.Name == "help" && handler.Body.Contains("openrouter/free") &&
    handler.Body.Contains("hellp") && !handler.Body.Contains("past transcript"),
    "provider receives current input and free-only routing");
output.GetStringBuilder().Clear();
new Shell(output, live, lookup).Execute("hellp");
Check(output.ToString().Contains("[HELP]"), "provider proposal runs through dispatcher");
var fixtureDir = Path.Combine("tests", "fixtures", "knowledge");
var exampleDir = Path.Combine(Path.GetTempPath(), $"scryer-examples-{Guid.NewGuid():N}");
Directory.CreateDirectory(exampleDir);
try
{
    File.Copy(Path.Combine("tests", "fixtures", "example", "lighthouse.md"), Path.Combine(exampleDir, "lighthouse.md"));
    File.Copy(Path.Combine("tests", "fixtures", "example", "lipends.md"), Path.Combine(exampleDir, "lipends.md"));
    var exampleCorpus = VaultCompiler.Compile(exampleDir);
    Check(exampleCorpus.Documents.Count == 2 && exampleCorpus.Warnings.Count == 0 &&
        exampleCorpus.Sections.Any(s => s.Aliases.Contains("Lipend")) &&
        exampleCorpus.Sections.Any(s => s.Links.Contains("Lipends")),
        "example corpus compiles with aliases and authored links");
}
finally { Directory.Delete(exampleDir, true); }
var graphDir = Path.Combine(Path.GetTempPath(), $"scryer-graph-{Guid.NewGuid():N}");
Directory.CreateDirectory(graphDir);
try
{
    Directory.CreateDirectory(Path.Combine(graphDir, "a"));
    Directory.CreateDirectory(Path.Combine(graphDir, "b"));
    File.WriteAllText(Path.Combine(graphDir, "Start.md"),
        "# Intro\n[[a/Shared|display]] [[Unique#Details]] [[Nickname]] [[Missing]] [[Shared]] [[Unique#Absent]] [[#Intro]]");
    File.WriteAllText(Path.Combine(graphDir, "Unique.md"), "---\nid: duplicate\naliases: [Nickname]\nsalience: high\n---\n# Details\nSome text.");
    File.WriteAllText(Path.Combine(graphDir, "a", "Shared.md"), "---\nid: duplicate\nsalience: experimental\n---\n# One\nText.");
    File.WriteAllText(Path.Combine(graphDir, "b", "Shared.md"), "---\nsalience: [high, low]\n---\n# Two\nText.");
    var graphCorpus = VaultCompiler.Compile(graphDir);
    Check(graphCorpus.Links!.Count == 4 && graphCorpus.Links.Any(l => l.AuthoredLink == "[[a/Shared|display]]" && l.TargetPath == "a/Shared.md") &&
        graphCorpus.Links.Any(l => l.AuthoredLink == "[[Unique#Details]]" && l.TargetSectionIndex is not null) &&
        graphCorpus.Links.Any(l => l.AuthoredLink == "[[Nickname]]" && l.TargetPath == "Unique.md") &&
        graphCorpus.Links.Any(l => l.AuthoredLink == "[[#Intro]]" && l.TargetPath == "Start.md"),
        "graph resolves paths aliases headings and same-note links");
    Check(graphCorpus.Warnings.Any(w => w.Contains("unresolved link [[Missing]]")) &&
        graphCorpus.Warnings.Any(w => w.Contains("ambiguous link [[Shared]]")) &&
        graphCorpus.Warnings.Any(w => w.Contains("unresolved link heading [[Unique#Absent]]")),
        "graph reports unresolved and ambiguous links");
    var graphPackage = Path.Combine(graphDir, "graph.sqlite");
    SqliteKnowledgePackage.Create(graphPackage, graphCorpus);
    var graph = SqliteKnowledgePackage.ReadGraph(graphPackage);
    Check(graph.Topics.Count == 4 && graph.Edges.Count == 4 &&
        graph.Edges.Any(e => e.SourcePath == "Start.md" && e.SourceHeading == "Intro" &&
            e.TargetPath == "Unique.md" && e.TargetHeading == "Details"),
        "SQLite graph preserves directed links and heading targets");
    var graphCli = CliProcess.Run("--inspect-links", graphPackage);
    Check(graphCli.ExitCode == 0 && graphCli.Output.Contains("4 topics, 4 directed links, 2 weakly connected components") &&
        graphCli.Output.Contains("[[a/Shared|display]] -> a/Shared.md"),
        "graph inspection reports connectivity and links");
    var inquiry = SqliteKnowledgePackage.InspectInquiry(graphPackage, "Unique");
    var unique = inquiry.Single(a => a.Path == "Unique.md");
    Check(unique.Salience == "high" && unique.Incoming == 1 && unique.Outgoing == 0 &&
        unique.Heading == "Details" && unique.Score > 0,
        "inquiry report combines best matching section with distinct topic links and salience");
    var shared = SqliteKnowledgePackage.InspectInquiry(graphPackage, "Shared");
    Check(shared.Any(a => a.Path == "a/Shared.md" && a.Salience == "experimental") &&
        shared.Any(a => a.Path == "b/Shared.md" && a.InvalidSalience) &&
        graphCorpus.Warnings.Any(w => w.Contains("non-scalar salience")),
        "inquiry report preserves unfamiliar salience and marks invalid metadata");
    var reportCli = CliProcess.Run("--inspect-inquiry", graphPackage, "Unique");
    Check(reportCli.ExitCode == 0 && reportCli.Output.Contains("salience: \"high\"") &&
        reportCli.Output.Contains("incoming topics: 1") && !reportCli.Output.Contains("EXPERIMENTAL DEPTH PROPOSAL:") &&
        reportCli.Output.Contains("1. ") && !reportCli.Output.Contains("Some text.") &&
        !reportCli.Output.Contains("Scryer v"), "inquiry report runs offline without source text");
    var compareCli = CliProcess.Run("--compare-search", graphPackage, "Unique", "zzzxxyynonexistent");
    Check(compareCli.ExitCode == 0 && compareCli.Output.Contains("SEARCH 1: \"Unique\"") &&
        compareCli.Output.Contains("Unique.md | section: Details") &&
        compareCli.Output.Contains("SEARCH 2: \"zzzxxyynonexistent\"") &&
        compareCli.Output.Contains("No matching sections.") && !compareCli.Output.Contains("Some text.") &&
        !compareCli.Output.Contains("Scryer v"), "search comparison shows independent ranked results offline without source text");
    var compareInvalid = CliProcess.Run("--compare-search", graphPackage, "Unique");
    var compareMissing = CliProcess.Run("--compare-search", Path.Combine(graphDir, "missing.sqlite"), "Unique", "Shared");
    Check(compareInvalid.ExitCode != 0 && compareInvalid.Error.Contains("Usage:") &&
        compareMissing.ExitCode != 0 && compareMissing.Error.Contains("package", StringComparison.OrdinalIgnoreCase),
        "search comparison rejects invalid arguments and missing package");
    var noInquiry = CliProcess.Run("--inspect-inquiry", graphPackage, "zzzxxyynonexistent");
    Check(noInquiry.ExitCode == 0 && noInquiry.Output.Contains("No matching articles"),
        "inquiry report distinguishes no matches");
    var badInquiry = CliProcess.Run("--inspect-inquiry", Path.Combine(graphDir, "missing.sqlite"), "Unique");
    Check(badInquiry.ExitCode != 0 && badInquiry.Error.Contains("Rebuild"),
        "inquiry report rejects unavailable package");
    var sectionPackage = Path.Combine(graphDir, "sections.sqlite");
    var sectionCorpus = new VaultCompilation(
        [new("one.md", "one", "", "high")],
        [new("one", "One", "A", "quasar alpha", "one.md", [], []),
         new("one", "One", "B", "quasar beta", "one.md", [], []),
         new("one", "One", "C", "quasar gamma", "one.md", [], [])], []);
    SqliteKnowledgePackage.Create(sectionPackage, sectionCorpus);
    var sectionHits = SqliteKnowledgePackage.SearchEvidence(sectionPackage, "quasar");
    SqliteKnowledgePackage.InspectInquiry(sectionPackage, "quasar", out var reportSections);
    Check(reportSections.Count == 3 && reportSections.Select(s => (s.Path, s.Heading))
        .SequenceEqual(sectionHits.Take(3).Select(h => (h.Section.Path, h.Section.Heading))),
        "inquiry report uses exact top three ranked search sections");
    var repeatedCli = CliProcess.Run("--inspect-inquiry", sectionPackage, "quasar");
    Check(!repeatedCli.Output.Contains("WOULD SEND") &&
        !repeatedCli.Output.Contains("EXPERIMENTAL DEPTH PROPOSAL:") &&
        !repeatedCli.Output.Contains("quasar alpha"),
        "inquiry report omits depth proposal and source text");
}
finally { Directory.Delete(graphDir, true); }
var autoDir = Path.Combine(Path.GetTempPath(), $"scryer-auto-{Guid.NewGuid():N}");
Directory.CreateDirectory(autoDir);
try
{
    File.WriteAllText(Path.Combine(autoDir, "Repeat.md"), "---\nid: repeat\nsalience: high\nsecret: hidden-frontmatter\n---\n# First\nquasar nebula.\n# Second\nquasar comet.\n# Extra\nUnmatched article body.");
    var autoPackage = Path.Combine(autoDir, "auto.sqlite");
    SqliteKnowledgePackage.Create(autoPackage, VaultCompiler.Compile(autoDir));
    var boundedComposer = new SelectingWalkComposer();
    new Shell(new StringWriter(), null, new ScryLookup(new SqliteKnowledgeSearch(autoPackage), boundedComposer))
        .Execute("scry quasar");
    Check(boundedComposer.SelectionCalls == 1 && boundedComposer.SynthesisEvidence.Count > 0 &&
        boundedComposer.SynthesisEvidence.All(e => !e.Text.Contains("Unmatched article body.") &&
            !e.Text.Contains("hidden-frontmatter")),
        "AUTO-01 repeated matches and high salience do not expand starting evidence to full article");
}
finally { Directory.Delete(autoDir, true); }
var cliTestDir = Path.Combine(Path.GetTempPath(), $"scryer-cli-{Guid.NewGuid():N}");
Directory.CreateDirectory(cliTestDir);
try
{
    var cliVault = Path.Combine(cliTestDir, "vault");
    Directory.CreateDirectory(cliVault);
    File.WriteAllText(Path.Combine(cliVault, "one.md"), "# Star\nA quasar.");
    var cliPackage = Path.Combine(cliTestDir, "test.sqlite");
    var compileCli = CliProcess.Run("--compile-vault", cliVault, cliPackage);
    Check(compileCli.ExitCode == 0 && compileCli.Output.Contains("INCLUDED: one.md") &&
        !compileCli.Output.Contains("Scryer v") && File.Exists(cliPackage),
        "CLI-01 vault compilation runs without starting an interactive session");
    var inspectCli = CliProcess.Run("--inspect-sqlite", cliPackage, "quasar");
    Check(inspectCli.ExitCode == 0 && inspectCli.Output.Contains("one.md") &&
        !inspectCli.Output.Contains("A quasar") && !inspectCli.Output.Contains("Scryer v"),
        "CLI-02 SQLite inspection reports matching metadata without raw text or a shell");
    var badCli = CliProcess.Run("--inspect-sqlite", Path.Combine(cliTestDir, "missing.sqlite"), "quasar");
    Check(badCli.ExitCode != 0 && badCli.Error.Contains("package") && !badCli.Output.Contains("Scryer v"),
        "CLI-03 missing package fails inspection without starting a shell");
    var legacyInspect = CliProcess.Run("--inspect-search", "lipend");
    Check(legacyInspect.ExitCode != 0 && !legacyInspect.Output.Contains("Scryer v"),
        "CLI-04 retired in-memory inspection does not start a shell");
    var legacyCompile = CliProcess.Run("--compile-sqlite", Path.Combine(cliTestDir, "legacy.sqlite"));
    Check(legacyCompile.ExitCode != 0 && !File.Exists(Path.Combine(cliTestDir, "legacy.sqlite")),
        "CLI-06 retired selected-section compiler does not create a package");
    var interactiveCli = CliProcess.Run("--vault", cliVault);
    Check(interactiveCli.ExitCode == 0 && interactiveCli.Output.Contains("Compiled 1 Markdown files") &&
        interactiveCli.Output.Contains("Scryer v") && interactiveCli.Output.Contains(" online") &&
        interactiveCli.Output.Contains("Awaiting query") && interactiveCli.Output.EndsWith("> "),
        "CLI-05 interactive options still start the shell with a compiled vault");
    var routedCli = CliProcess.RunWithInput("help\nscry legacy question\nexit\n", "--vault", cliVault);
    Check(routedCli.ExitCode == 0 && routedCli.Output.Contains("editorial_scry") &&
        routedCli.Output.Contains("legacy command is retired"),
        "CLI-05 editorial routing is wired into the interactive host");
    var localCli = CliProcess.Run("--vault", cliVault, "--ollama-decision", "tev1:0.8b", "--openrouter-model", "openrouter/free");
    Check(localCli.ExitCode != 0 && localCli.Error.Contains("retired") && !localCli.Output.Contains("Scryer v"),
        "CLI-07 retired Ollama option is rejected before startup");
    var cloudCli = CliProcess.Run("--ollama-decision", "clef:cloud");
    Check(cloudCli.ExitCode != 0 && !cloudCli.Output.Contains("Scryer v"),
        "CLI-08 local decision option rejects Ollama cloud models");
    var invalidLoginCli = CliProcess.Run("--chatgpt-login", "unexpected");
    Check(invalidLoginCli.ExitCode != 0 && invalidLoginCli.Error.Contains("Usage: --chatgpt-login") && !invalidLoginCli.Output.Contains("Scryer v"),
        "CLI-09 ChatGPT login rejects extra arguments without starting shell");
    var chatGptCli = CliProcess.Run("--vault", cliVault, "--chatgpt-model", "example-model");
    Check(chatGptCli.ExitCode == 0 && chatGptCli.Output.Contains("ChatGPT composition: example-model"),
        "CLI-10 ChatGPT composition is independently selected");
    var invalidModelsCli = CliProcess.Run("--chatgpt-models", "unexpected");
    Check(invalidModelsCli.ExitCode != 0 && invalidModelsCli.Error.Contains("Usage: --chatgpt-models"),
        "CLI-11 ChatGPT model listing rejects extra arguments");
    var invalidLogoutCli = CliProcess.Run("--chatgpt-logout", "unexpected");
    Check(invalidLogoutCli.ExitCode != 0 && invalidLogoutCli.Error.Contains("Usage: --chatgpt-logout"),
        "CLI-12 ChatGPT sign-out rejects extra arguments");
    var paidWithoutConsent = CliProcess.Run("--vault", cliVault, "--openrouter-model", "example/paid");
    Check(paidWithoutConsent.ExitCode != 0 && paidWithoutConsent.Error.Contains("--allow-paid"),
        "CLI-13 paid OpenRouter model requires explicit consent");
    var paidWithConsent = CliProcess.Run("--vault", cliVault, "--openrouter-model", "example/paid", "--allow-paid");
    Check(paidWithConsent.ExitCode == 0 && paidWithConsent.Output.Contains("example/paid") &&
        paidWithConsent.Output.Contains("paid"), "CLI-14 paid OpenRouter model announces selection");
    var freeModel = CliProcess.Run("--vault", cliVault, "--openrouter-model", "example/model:free");
    Check(freeModel.ExitCode == 0 && freeModel.Output.Contains("example/model:free") &&
        !freeModel.Output.Contains("paid calls explicitly enabled"),
        "CLI-15 explicit free OpenRouter model needs no paid consent");
    var mixedModels = CliProcess.Run("--vault", cliVault, "--openrouter-model", "example/model:free", "--chatgpt-model", "example");
    Check(mixedModels.ExitCode != 0 && mixedModels.Error.Contains("not both"),
        "CLI-15 composition provider options cannot be combined");
}
finally { Directory.Delete(cliTestDir, true); }
var fixtureCompilation = VaultCompiler.Compile(fixtureDir);
Check(fixtureCompilation.Documents.Count == 3 && fixtureCompilation.Warnings.Count >= 2,
    "vault compiler retains files with missing and duplicate IDs and reports them");
Check(fixtureCompilation.Sections.Any(s => s.Links.Contains("Field") && s.Aliases.Contains("Lipends")),
    "vault compiler retains aliases and authored links");
var lipendSections = new KnowledgeSection[] {
    new("test.moth", "Coastal Wildlife", "Lantern Moths (Lipends)", "Lipends visit lanterns.", "moth.md", ["Lipends"], []),
    new("test.field", "Coastal Meadow", "Overview", "Lipends shelter in grasses.", "field.md", [], [])
};
var lipendCorpus = new VaultCompilation([], lipendSections, []);
var composer = new RecordingComposer();
var realLookup = new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), composer, new EmptyGraph());
var trace = new List<string>();
var answer = realLookup.Lookup("what is a lipend", trace.Add, _ => { });
Check(answer == "A concise answer." && composer.Inquiry == "what is a lipend" &&
    composer.Evidence.Count > 0 && composer.Evidence.Count <= 3 &&
    trace.Count == 6 && trace[0] == "state=search" &&
    trace[1].StartsWith("state=assess candidates=") &&
    trace[2] == "candidates search=2 recent=0" && trace[3].StartsWith("state=select-starts") &&
    trace[4].StartsWith("state=compose prompt=scry-one-call") && trace[5] == "state=validate valid=true" &&
    !trace.Any(line => composer.Evidence.Any(item => line.Contains(item.Text))),
    "F-04 K-05 K-13: synthesis receives bounded selected evidence");
composer.Calls = 0;
trace.Clear();
answer = realLookup.Lookup("what is a dragon", trace.Add, _ => { });
Check(composer.Calls == 0 && answer.Contains("experimental corpus"),
    "F-07 K-13: no match does not invoke composition or claim nonexistence");
Check(trace.SequenceEqual(["state=search", "state=assess candidates=0", "candidates search=0 recent=0"]),
    "SW-05 no-match trace");
var rejectedCompilation = new ScryLookup(new FailingKnowledgeSearch(), composer);
trace.Clear();
var failedCompilation = false;
try { rejectedCompilation.Lookup("lipend", trace.Add, _ => { }); }
catch (ScryException) { failedCompilation = true; }
Check(failedCompilation && trace.Count == 0, "SW-02 search validation failure stops workflow");
var contractSearch = new RecordingKnowledgeSearch(lipendSections[0]);
var contractComposer = new RecordingComposer();
new ScryLookup(contractSearch, contractComposer, new EmptyGraph()).Lookup("contract inquiry");
Check(contractSearch.Inquiry == "contract inquiry" && contractComposer.Evidence.Count == 1 &&
    contractComposer.Evidence[0].Text == lipendSections[0].Text &&
    contractComposer.Evidence[0].Aliases!.SequenceEqual(lipendSections[0].Aliases),
    "SW-09 workflow consumes knowledge search through an implementation-independent contract");
var speculativeSearch = new RecordingKnowledgeSearch(lipendSections[0]);
var speculativeComposer = new RecordingSpeculationComposer();
var speculativeWorkflow = new Speculation(speculativeSearch, speculativeComposer);
var recentHistory = new[] { new SessionExchange("scry", "moths", "A short entry.") };
speculativeWorkflow.Speculate(null, recentHistory, [], false);
Check(speculativeSearch.Inquiry is null && speculativeComposer.Evidence.Count == 0 &&
    speculativeComposer.History.Single().Response == "A short entry.", "speculation without question uses history without searching");
speculativeWorkflow.Speculate("why lamps?", recentHistory, [], true);
Check(speculativeSearch.Inquiry == "why lamps?" && speculativeComposer.Evidence.Count == 1 &&
    speculativeComposer.Evidence[0].Text == lipendSections[0].Text, "directed speculation searches and projects evidence");
speculativeWorkflow.Speculate("consider this", recentHistory, [new("Past", "Section", "Earlier text")], false);
Check(speculativeSearch.Inquiry == "why lamps?" && speculativeComposer.Evidence.Single().Text == "Earlier text",
    "past evidence can be supplied without a new search");
var duplicateEvidence = new CompositionEvidence("Past", "Section", "Earlier text");
speculativeWorkflow.Speculate("consider this", recentHistory, [duplicateEvidence, duplicateEvidence, new("Past", "Different", "Earlier text")], false);
Check(speculativeComposer.Evidence.Count == 2, "speculation deduplicates identical past evidence");
var optionStub = new RecordingSpeculation();
var optionOutput = new StringWriter();
var optionShell = new Shell(optionOutput, parser, new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), new RecordingComposer(), new EmptyGraph()), optionStub);
optionShell.Execute("scry lipend");
optionShell.Execute("speculate \"why lamps?\" --new-search");
Check(optionStub.Query is null && optionOutput.ToString().Contains("--new-search option has been retired"),
    "speculation rejects retired new search");
optionShell.Execute("speculate further");
Check(optionStub.Query == "further" && !optionStub.NewSearch && optionStub.PastEvidence.Count == 2,
    "speculation defaults to recent scry evidence without new search");
optionOutput.GetStringBuilder().Clear();
optionShell.Execute("speculate --past-searches");
Check(optionOutput.ToString().Contains("Usage: speculate") && optionStub.Query == "further",
    "retired past-searches option is rejected");
optionShell.Execute("speculate --new-search");
Check(optionOutput.ToString().Contains("--new-search option has been retired"), "new search is retired without a query");
optionShell.Execute("speculate --unknown");
Check(optionOutput.ToString().Contains("Usage: speculate"), "unknown speculation options are rejected");
optionOutput.GetStringBuilder().Clear();
optionShell.Execute("speculate \"why lamps?\" --start-label \"It's possible that\"");
Check(optionOutput.ToString().Contains("[SPECULATE] (explicit) \"why lamps?\""),
    "speculation heading displays parsed query without options");
Check(optionStub.StartLabel == "It's possible that" && !optionStub.NewSearch &&
    optionOutput.ToString().Contains("It's possible that Perhaps a connection exists.") &&
    !optionOutput.ToString().Contains("Uncorroborated speculation:"),
    "custom speculation opening shares the response line");
optionShell.Execute("speculate --start-label");
Check(optionOutput.ToString().Contains("Usage: speculate"), "missing speculation opening rejected");
var inferredStub = new RecordingSpeculation();
var inferredOutput = new StringWriter();
var inferredShell = new Shell(inferredOutput, new SpeculationParser(),
    new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), new RecordingComposer(), new EmptyGraph()), inferredStub);
inferredShell.Execute("scry lipend");
inferredShell.Execute("Why are the gith militaristic?");
Check(inferredStub.Query == "Why are the gith militaristic?" && !inferredStub.NewSearch && inferredStub.PastEvidence.Count == 2,
    "inferred speculation preserves original question and receives past evidence");
Check(inferredOutput.ToString().Contains("[SPECULATE] (inferred) \"Why are the gith militaristic?\""),
    "inferred speculation heading identifies origin and query");
var windowSpeculation = new RecordingSpeculation();
var windowShell = new Shell(new StringWriter(), null, new WindowEvidenceLookup(), windowSpeculation);
for (var i = 1; i <= 9; i++)
{
    windowShell.Execute($"scry topic{i}");
    windowShell.Execute("speculate");
}
windowShell.Execute("speculate");
Check(windowSpeculation.History.Count == 9 && windowSpeculation.PastEvidence.Count == 4 &&
    windowSpeculation.PastEvidence.All(e => e.Text != "evidence topic1") &&
    windowSpeculation.PastEvidence.Any(e => e.Text == "evidence topic9"),
    "SESSION speculation uses evidence from the shared command window");
// Automatic speculation changes history but does not evict validated scry evidence.
foreach (var shift in new[] { false, true })
{
    var windowGraph = new AutoApoGraph();
    var windowComposer = new AutoApoScryComposer();
    var windowSpec = new RecordingSpeculation();
    var windowApo = new RecordingApocrypha();
    var windowRolls = 0;
    var autoWindowShell = new Shell(new StringWriter(), null,
        new ScryLookup(new AutoApoSearch(), windowComposer, windowGraph), windowSpec, apocrypha: windowApo,
        colorRoll: () => { windowRolls++; return 0; });
    for (var i = 0; i < 4; i++) autoWindowShell.Execute("scry unlock");
    autoWindowShell.Execute("scry prior");
    autoWindowShell.Execute("scry prior2");
    for (var i = 0; i < 5; i++) autoWindowShell.Execute("speculate");
    windowComposer.Sufficient = !shift;
    var selectionsBefore = windowGraph.Selections;
    autoWindowShell.Execute("scry anchor");
    Check(shift
        ? windowSpec.Calls == 6 && windowApo.Calls == 0 && windowRolls == 1
        : windowSpec.Calls == 5 && windowApo.Calls == 1 && windowRolls == 1 && windowApo.PastEvidence.Count == 4,
        shift ? "AUTO-APO insufficient current scry blocks apocrypha despite earlier evidence"
              : "AUTO-APO related session threshold dispatches latest anchor plus three neighbors");
    Check(windowGraph.Selections == selectionsBefore + (shift ? 0 : 1),
        shift ? "AUTO-APO insufficient current scry skips relationship selection"
              : "AUTO-APO automatic dispatch checks session relationship threshold once");
}

var autoGraph = new AutoApoGraph();
var autoGraphApo = new RecordingApocrypha();
var autoGraphOutput = new StringWriter();
var autoGraphRolls = 0;
var autoGraphShell = new Shell(autoGraphOutput, null,
    new ScryLookup(new AutoApoSearch(), new AutoApoScryComposer(), autoGraph), apocrypha: autoGraphApo,
    colorRoll: () => { autoGraphRolls++; return 0; });
for (var i = 0; i < 4; i++) autoGraphShell.Execute("scry unlock");
autoGraphShell.Execute("scry prior");
autoGraph.ThrowOnRelationships = true;
var graphRecovered = autoGraphShell.Execute("scry anchor") && autoGraphShell.Execute("help") &&
    autoGraphApo.Calls == 0 && autoGraphRolls == 0 &&
    autoGraphOutput.ToString().Contains("A synthetic answer.") &&
    autoGraphOutput.ToString().Contains("apocrypha-evidence=error") &&
    autoGraphOutput.ToString().Contains("Apocrypha could not check evidence relationships.") &&
    autoGraphOutput.ToString().Contains("[HELP]");
autoGraph.ThrowOnRelationships = false;
autoGraphShell.Execute("apocrypha");
Check(graphRecovered && autoGraphApo.Calls == 1 && autoGraphApo.History.Last().Query == "anchor",
    "AUTO-APO graph failure preserves scry and shell without roll or provider call");

var deferredGraph = new AutoApoGraph();
var deferredApo = new RecordingApocrypha();
var deferredSpec = new RecordingSpeculation();
var deferredRolls = new Queue<int>([99, 0]);
var readsAtRoll = new List<int>();
var deferredShell = new Shell(new StringWriter(), null,
    new ScryLookup(new AutoApoSearch(), new AutoApoScryComposer(), deferredGraph), deferredSpec,
    apocrypha: deferredApo, colorRoll: () => { readsAtRoll.Add(deferredGraph.ArticleReads); return deferredRolls.Dequeue(); });
for (var i = 0; i < 4; i++) deferredShell.Execute("scry unlock");
deferredShell.Execute("scry prior");
deferredShell.Execute("scry prior2");
deferredShell.Execute("scry anchor");
var afterFailedRoll = deferredGraph.ArticleReads == 0 && deferredApo.Calls == 0;
deferredShell.Execute("scry anchor");
deferredShell.Execute("speculate");
Check(afterFailedRoll && readsAtRoll.SequenceEqual(new[] { 0, 0 }) && deferredGraph.ArticleReads == 3 &&
    deferredApo.Calls == 1 && deferredSpec.PastEvidence.All(e => !e.Text.StartsWith("prior", StringComparison.Ordinal)),
    "AUTO-APO neighbor bodies wait for successful roll and do not persist as speculation evidence");

var readFailureGraph = new AutoApoGraph { ThrowOnArticle = true };
var readFailureApo = new RecordingApocrypha();
var readFailureOutput = new StringWriter();
var readFailureShell = new Shell(readFailureOutput, null,
    new ScryLookup(new AutoApoSearch(), new AutoApoScryComposer(), readFailureGraph), apocrypha: readFailureApo);
readFailureShell.Execute("scry anchor");
readFailureShell.Execute("apocrypha");
var failedReadSafely = readFailureApo.Calls == 0 && readFailureOutput.ToString().Contains("could not check evidence relationships") &&
    !readFailureOutput.ToString().Contains("private article error");
readFailureGraph.ThrowOnArticle = false;
readFailureShell.Execute("apocrypha");
Check(failedReadSafely && readFailureApo.Calls == 1,
    "APO-NEIGHBORS body read failure is private and explicit retry recovers");

var omissionOutput = new StringWriter();
var omissionApo = new RecordingApocrypha();
var omissionShell = new Shell(omissionOutput, null, new OmissionLookup(), apocrypha: omissionApo);
omissionShell.Execute("scry anchor");
omissionShell.Execute("apocrypha");
Check(omissionApo.Calls == 1 && omissionOutput.ToString().Contains("neighbors-omitted=2") &&
    !omissionOutput.ToString().Contains("neighbors-omitted=999") && !omissionOutput.ToString().Contains("private-path"),
    "APO-NEIGHBORS omission trace uses typed metadata not untrusted heading");

var distinctLookup = new SyntheticColorLookup { Count = 4 };
var distinctApo = new RecordingApocrypha();
var distinctRolls = 0;
var distinctOutput = new StringWriter();
var distinctShell = new Shell(distinctOutput, null, distinctLookup, apocrypha: distinctApo,
    colorRoll: () => { distinctRolls++; return 0; });
for (var i = 0; i < 4; i++) distinctShell.Execute("scry unlock");
distinctShell.Execute("scry duplicate");
var duplicateSkipped = distinctRolls == 0 && distinctApo.Calls == 0;
distinctLookup.Count = 5;
distinctShell.Execute("scry distinct");
Check(duplicateSkipped && distinctRolls == 1 && distinctApo.Calls == 1 &&
    distinctApo.PastEvidence.Count == 5 && distinctApo.PastEvidence.Distinct().Count() == 5 &&
    distinctOutput.ToString().Contains("apocrypha-evidence=4") &&
    distinctOutput.ToString().Contains("apocrypha-evidence=5"),
    "AUTO-APO eligibility counts deduplicated evidence before rolling");

var emptyCurrentLookup = new SyntheticColorLookup();
var traceLookup = new SyntheticColorLookup();
var traceOutput = new StringWriter();
var traceRolls = new Queue<int>([99, 0]);
var traceAtRoll = new List<string>();
var traceShell = new Shell(traceOutput, null, traceLookup, new RecordingSpeculation(),
    apocrypha: new RecordingApocrypha(), colorRoll: () =>
    {
        traceAtRoll.Add(traceOutput.ToString());
        return traceRolls.Dequeue();
    });
for (var i = 0; i < 4; i++) traceShell.Execute("scry unlock");
var beforeTrace = traceOutput.ToString();
traceLookup.Sufficient = false;
traceShell.Execute("scry first");
var firstTrace = traceOutput.ToString()[beforeTrace.Length..];
traceLookup.Sufficient = true;
traceLookup.Count = 0;
beforeTrace = traceOutput.ToString();
traceShell.Execute("scry ineligible");
var ineligibleTrace = traceOutput.ToString()[beforeTrace.Length..];
traceLookup.Sufficient = false;
traceLookup.Count = 7;
beforeTrace = traceOutput.ToString();
traceShell.Execute("scry success");
var successTrace = traceOutput.ToString()[beforeTrace.Length..];
traceLookup.Sufficient = true;
traceLookup.Count = 0;
beforeTrace = traceOutput.ToString();
traceShell.Execute("scry reset");
var resetTrace = traceOutput.ToString()[beforeTrace.Length..];
Check(firstTrace.Contains("state=color speculation=5% apocrypha=5%") &&
    ineligibleTrace.Contains("state=color speculation=10% apocrypha=5%") &&
    successTrace.Contains("state=color speculation=10% apocrypha=5%") &&
    resetTrace.Contains("state=color speculation=5% apocrypha=5%") &&
    firstTrace.Contains("sufficient=false apocrypha-evidence=unavailable") &&
    ineligibleTrace.Contains("sufficient=true apocrypha-evidence=unavailable") &&
    successTrace.Contains("sufficient=false apocrypha-evidence=unavailable") &&
    traceRolls.Count == 0,
    "COLOR-TRACE entry displays pre-roll independent chances including ineligible growth and reset");
Check(traceAtRoll.Count == 2 &&
    traceAtRoll[0].Contains("state=color speculation=5% apocrypha=5%") &&
    traceAtRoll[1].EndsWith("state=color speculation=10% apocrypha=5% sufficient=false apocrypha-evidence=unavailable" + Environment.NewLine),
    "COLOR-TRACE entry precedes speculation and apocrypha checks");
var rejectedTypedLookup = new RejectedTypedEvidenceLookup();
var rejectedTypedApo = new RecordingApocrypha();
var rejectedTypedRolls = 0;
var rejectedTypedShell = new Shell(new StringWriter(), null, rejectedTypedLookup, apocrypha: rejectedTypedApo,
    colorRoll: () => { rejectedTypedRolls++; return 0; });
for (var i = 0; i < 4; i++) rejectedTypedShell.Execute("scry accepted");
rejectedTypedShell.Execute("scry rejected");
var rejectedSkippedAutomatic = rejectedTypedRolls == 0 && rejectedTypedApo.Calls == 0;
rejectedTypedShell.Execute("apocrypha");
Check(rejectedSkippedAutomatic && rejectedTypedApo.Calls == 0,
    "AUTO-APO rejected typed scry blocks automatic and explicit generation");
var emptyCurrentApo = new RecordingApocrypha();
var emptyCurrentRolls = 0;
var emptyCurrentShell = new Shell(new StringWriter(), null, emptyCurrentLookup, apocrypha: emptyCurrentApo,
    colorRoll: () => { emptyCurrentRolls++; return 0; });
for (var i = 0; i < 4; i++) emptyCurrentShell.Execute("scry unlock");
emptyCurrentLookup.Count = 0;
emptyCurrentShell.Execute("scry empty");
Check(emptyCurrentRolls == 0 && emptyCurrentApo.Calls == 0,
    "AUTO-APO empty current scry skips roll despite earlier evidence");

// AUTO-APO: eligibility uses distinct selected evidence; chances are independent
// and only successful creative output resets the corresponding session chance.
var autoApoLookup = new SyntheticColorLookup();
var autoApo = new RecordingApocrypha();
var autoApoRolls = new Queue<int>([5, 0, 5, 9]);
var autoApoShell = new Shell(new StringWriter(), null, autoApoLookup, apocrypha: autoApo,
    colorRoll: () => autoApoRolls.Dequeue());
for (var i = 0; i < 4; i++) autoApoShell.Execute("scry unlock");
autoApoLookup.Count = 0;
autoApoShell.Execute("scry empty");
autoApoLookup.Count = 4;
autoApoShell.Execute("scry four");
autoApoLookup.Count = 5;
autoApoShell.Execute("scry five");
autoApo.Fail = true;
autoApoShell.Execute("scry failure");
autoApo.Fail = false;
autoApoShell.Execute("scry success");
autoApoShell.Execute("scry reset");
Check(autoApo.Calls == 2 && autoApoRolls.Count == 0 && autoApo.Query == "success" && !autoApo.NewSearch,
    "AUTO-APO eligibility, failure and success reset");

var capApo = new RecordingApocrypha { Fail = true };
var capApoShell = new Shell(new StringWriter(), null, new SyntheticColorLookup(), apocrypha: capApo, colorRoll: () => 99);
for (var i = 0; i < 25; i++) capApoShell.Execute("scry cap");
Check(capApo.Calls == 2, "AUTO-APO chance caps at 100 after failed generation");

var orderLookup = new SyntheticColorLookup();
var orderSpec = new RecordingSpeculation();
var orderApo = new RecordingApocrypha();
var orderRolls = new Queue<int>([0]);
var orderShell = new Shell(new StringWriter(), null, orderLookup, orderSpec, apocrypha: orderApo,
    colorRoll: () => orderRolls.Dequeue());
for (var i = 0; i < 4; i++) orderShell.Execute("scry unlock");
orderLookup.Sufficient = false;
orderShell.Execute("scry order");
Check(orderSpec.Calls == 1 && orderApo.Calls == 0 && orderRolls.Count == 0,
    "AUTO-APO insufficient scry permits speculation but blocks apocrypha");

var explicitRolls = new Queue<int>([5, 5, 9]);
var explicitApo = new RecordingApocrypha();
var explicitShell = new Shell(new StringWriter(), null, new SyntheticColorLookup(), apocrypha: explicitApo,
    colorRoll: () => explicitRolls.Dequeue());
for (var i = 0; i < 4; i++) explicitShell.Execute("scry unlock");
explicitShell.Execute("scry failed-roll");
explicitShell.Execute("apocrypha");
explicitShell.Execute("scry reset");
explicitShell.Execute("scry increased");
Check(explicitApo.Calls == 2 && explicitRolls.Count == 0, "AUTO-APO explicit success resets chance");

var validationSearch = new RecordingKnowledgeSearch(lipendSections[0]);
var validationApoComposer = new RecordingApocryphaComposer { Reply = "" };
var validationApoRolls = new Queue<int>([5, 0, 9]);
var validationApoOutput = new StringWriter();
var validationApoShell = new Shell(validationApoOutput, null, new SyntheticColorLookup(),
    apocrypha: new Apocrypha(validationSearch, validationApoComposer), colorRoll: () => validationApoRolls.Dequeue());
for (var i = 0; i < 7; i++) validationApoShell.Execute("scry validation");
Check(validationApoOutput.ToString().Split("The apocrypha could not produce an acceptable response.").Length == 3 &&
    validationSearch.Inquiry is null && validationApoShell.Execute("help"),
    "AUTO-APO validation failure preserves chance and shell without search");

var filterLookup = new ApocryphaFilterLookup();
foreach (var blocked in new[] { "fail", "none", "empty", "unselected", "reject", "insufficient", "unknown", "record" })
{
    var gateLookup = new QualificationLookup();
    var gateApo = new RecordingApocrypha();
    var gateShell = new Shell(new StringWriter(), null, gateLookup, apocrypha: gateApo, colorRoll: () => 0);
    gateShell.Execute("scry good");
    gateShell.Execute("apocrypha");
    gateShell.Execute("scry " + blocked);
    gateShell.Execute("help");
    gateShell.Execute("apocrypha question");
    var blockedCalls = gateApo.Calls;
    gateShell.Execute("scry good");
    gateShell.Execute("apocrypha");
    Check(blockedCalls == 1 && gateApo.Calls == 2, $"APO-GATE {blocked} blocks after non-scry and later qualifying scry recovers");
}
foreach (var blocked in new[] { "fail", "none", "empty", "unselected", "reject", "insufficient", "unknown", "record" })
{
    var autoGateApo = new RecordingApocrypha();
    var autoGateShell = new Shell(new StringWriter(), null, new QualificationLookup(), apocrypha: autoGateApo, colorRoll: () => 0);
    for (var i = 0; i < 5; i++) autoGateShell.Execute("scry many");
    var before = autoGateApo.Calls;
    autoGateShell.Execute("scry " + blocked);
    Check(before == 1 && autoGateApo.Calls == before, $"APO-GATE automatic {blocked} does not generate");
}
var syntaxApo = new RecordingApocrypha();
var syntaxShell = new Shell(new StringWriter(), null, new QualificationLookup(), apocrypha: syntaxApo);
syntaxShell.Execute("scry good");
syntaxShell.Execute("scry --invalid");
syntaxShell.Execute("apocrypha");
Check(syntaxApo.Calls == 1, "APO-GATE invalid syntax does not execute a scry");
var expiryApo = new RecordingApocrypha();
var expiryShell = new Shell(new StringWriter(), null, new QualificationLookup(), apocrypha: expiryApo);
expiryShell.Execute("scry good");
for (var i = 0; i < 9; i++) expiryShell.Execute("help");
expiryShell.Execute("apocrypha question");
Check(expiryApo.Calls == 0, "APO-GATE anchor expires with ten-command window");
var legacyApo = new RecordingApocrypha();
var legacyShell = new Shell(new StringWriter(), null, new LegacyAssessmentLookup(), apocrypha: legacyApo);
legacyShell.Execute("scry good");
legacyShell.Execute("apocrypha question");
Check(legacyApo.Calls == 0, "APO-GATE untyped legacy assessment cannot establish validation");
var mixedSearch = new MixedCreativeSearch();
var mixedComposer = new RecordingApocryphaComposer();
new Apocrypha(mixedSearch, mixedComposer).Generate("question", [],
    [new("prior", "", "knowledge"), new("record", "", "secret") { IsPrimaryRecord = true }], true);
Check(mixedComposer.Evidence.Count == 4 && mixedComposer.Evidence.All(e => !e.IsPrimaryRecord && !e.Text.Contains("secret")) &&
    mixedComposer.Evidence.Skip(1).Select(e => e.Text).SequenceEqual(new[] { "knowledge0", "knowledge1", "knowledge2" }),
    "APO-GATE fresh search filters records before taking three knowledge hits");
var recordApo = new RecordingApocrypha();
var recordShell = new Shell(new StringWriter(), null, new QualificationLookup(), apocrypha: recordApo);
recordShell.Execute("scry mixed");
recordShell.Execute("apocrypha");
Check(recordApo.Calls == 1 && recordApo.PastEvidence.Count == 1 && recordApo.PastEvidence[0].Text == "knowledge",
    "APO-GATE mixed selected record never enters prior evidence");
var wrappedComposer = new RecordingApocrypha();
var wrappedLookup = new TypedRelationshipLookup();
var wrappedShell = new Shell(new StringWriter(), null, wrappedLookup, apocrypha: wrappedComposer);
wrappedShell.Execute("scry earlier");
wrappedShell.Execute("scry anchor");
wrappedShell.Execute("apocrypha");
Check(wrappedComposer.PastEvidence.Select(e => e.Text).SequenceEqual(new[] { "anchor", "earlier full" }) &&
    wrappedLookup.Selections == 0,
    "APO-01 typed outcome wrapper fetches full neighbor instead of prior section");
var filterComposer = new RecordingApocrypha();
var filterShell = new Shell(new StringWriter(), null, filterLookup, apocrypha: filterComposer);
foreach (var topic in new[] { "old", "same", "incoming", "outgoing", "transitive", "latest" })
    filterShell.Execute("scry " + topic);
filterShell.Execute("apocrypha");
Check(filterComposer.PastEvidence.Select(e => e.Text).SequenceEqual(new[] { "latest", "incoming full", "outgoing full" }),
    "apocrypha uses latest selection and full direct neighbors, not earlier or transitive sections");
var missingFilterOutput = new StringWriter();
var missingFilterComposer = new RecordingApocrypha();
var missingFilterShell = new Shell(missingFilterOutput, null, filterLookup, apocrypha: missingFilterComposer);
missingFilterShell.Execute("scry latest");
missingFilterShell.Execute("scry empty");
missingFilterShell.Execute("apocrypha question");
Check(missingFilterComposer.Calls == 0,
    "apocrypha blocks after empty attempt");
var relationshipGraph = new ApocryphaTestGraph();
var relationshipLookup = new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), new RecordingComposer(), relationshipGraph);
Check(relationshipLookup.DirectlyRelated("in", "anchor") && relationshipLookup.DirectlyRelated("out", "anchor") &&
    !relationshipLookup.DirectlyRelated("indirect", "anchor") && !relationshipLookup.DirectlyRelated("anchor", "anchor") &&
    relationshipLookup.DirectlyRelated("unknown", "anchor"),
    "apocrypha graph checks directional endpoints without requiring authored IDs");
relationshipGraph.SelfEdge = true;
Check(relationshipLookup.DirectlyRelated("anchor", "anchor"), "apocrypha permits a real self-edge");
filterLookup.ThrowOnGraph = true;
var graphFailureOutput = new StringWriter();
var graphFailureComposer = new RecordingApocrypha();
var graphFailureShell = new Shell(graphFailureOutput, null, filterLookup, apocrypha: graphFailureComposer);
graphFailureShell.Execute("scry incoming");
graphFailureShell.Execute("scry latest");
graphFailureShell.Execute("apocrypha question");
Check(graphFailureComposer.Calls == 0 && graphFailureOutput.ToString().Contains("could not check evidence relationships"),
    "apocrypha graph errors fail safely before generation");
var apocryphaIntegrationDir = Path.Combine(Path.GetTempPath(), $"scryer-apocrypha-{Guid.NewGuid():N}");
Directory.CreateDirectory(apocryphaIntegrationDir);
try
{
    void SyntheticArticle(string name, string id, string body) =>
        File.WriteAllText(Path.Combine(apocryphaIntegrationDir, name + ".md"), $"---\nid: {id}\n---\n# Detail\n{body}");
    SyntheticArticle("priorquartz", "prior", "PRIOR_SECTION_MARKER");
    SyntheticArticle("endpointtopaz", "endpoint", "ENDPOINT_BODY_MARKER");
    SyntheticArticle("anchorzircon", "anchor", "ANCHOR_SECTION_MARKER");
    SyntheticArticle("lonelyamber", "lonely", "UNRELATED_BODY_MARKER");
    for (var i = 0; i < 18; i++) SyntheticArticle($"decoy{i}", $"decoy{i}", $"decoy material {i}");
    var sidecar = new System.Text.StringBuilder("version: 1\nrelationships:\n");
    void AddSyntheticEdge(string subject, string obj) => sidecar.Append(
        $"  - subject: {subject}\n    predicate: private_relation_marker\n    object: {obj}\n    time: private_time_marker\n    sources: []\n");
    AddSyntheticEdge("prior", "endpoint");
    for (var i = 0; i < 18; i++) AddSyntheticEdge("prior", $"decoy{i}");
    AddSyntheticEdge("prior", "anchor");
    AddSyntheticEdge("anchor", "endpoint");
    File.WriteAllText(Path.Combine(apocryphaIntegrationDir, "private-sidecar.relationships.yaml"), sidecar.ToString());
    var syntheticCorpus = VaultCompiler.Compile(apocryphaIntegrationDir);
    var syntheticPackage = Path.Combine(apocryphaIntegrationDir, "synthetic.sqlite");
    SqliteKnowledgePackage.Create(syntheticPackage, syntheticCorpus);
    var syntheticSearch = new SqliteKnowledgeSearch(syntheticPackage);
    var syntheticScryComposer = new ApocryphaIntegrationScryComposer();
    var syntheticHandler = new CompositionHandler();
    var syntheticOutput = new StringWriter();
    var countedGraph = new CountingSqliteGraph(syntheticSearch);
    var syntheticShell = new Shell(syntheticOutput, null, new ScryLookup(countedGraph, syntheticScryComposer),
        apocrypha: new Apocrypha(syntheticSearch, new OpenRouterComposer("test-key", new HttpClient(syntheticHandler))));
    syntheticShell.Execute("scry priorquartz");
    syntheticShell.Execute("scry lonelyamber");
    syntheticShell.Execute("scry anchorzircon");
    syntheticShell.Execute("apocrypha a story");
    using var requestEnvelope = System.Text.Json.JsonDocument.Parse(syntheticHandler.Body);
    var apocryphaMessages = requestEnvelope.RootElement.GetProperty("messages");
    using var requestInput = System.Text.Json.JsonDocument.Parse(
        apocryphaMessages[apocryphaMessages.GetArrayLength() - 1].GetProperty("content").GetString()!);
    var sentEvidence = requestInput.RootElement.GetProperty("evidence").EnumerateArray().ToArray();
    var sentTexts = sentEvidence.Select(e => e.GetProperty("text").GetString()!).ToArray();
    Check(syntheticCorpus.Relationships!.Count == 21 && syntheticSearch.GetEdges("priorquartz.md").Count == 17 &&
        syntheticSearch.GetAllEdges("priorquartz.md").Count == 20 &&
        !syntheticScryComposer.FollowedEndpoint &&
        sentTexts.Any(t => t.Contains("PRIOR_SECTION_MARKER")) &&
        sentTexts.Any(t => t.Contains("ENDPOINT_BODY_MARKER")) &&
        sentTexts.Any(t => t.Contains("ANCHOR_SECTION_MARKER")) &&
        sentTexts.All(t => !t.Contains("UNRELATED_BODY_MARKER")),
        "APO-INTEGRATION SQLite shell fetches full direct neighbors only at invocation");
    Check(sentEvidence.All(e => e.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(new[] { "heading", "id", "text", "title" })) &&
        !requestInput.RootElement.GetRawText().Contains(".md") && !requestInput.RootElement.GetRawText().Contains("private_relation_marker") &&
        !requestInput.RootElement.GetRawText().Contains("private_time_marker") && !requestInput.RootElement.GetRawText().Contains("private-sidecar") &&
        !requestInput.RootElement.GetRawText().Contains("source_path") && !requestInput.RootElement.GetRawText().Contains("score"),
        "APO-INTEGRATION provider request excludes paths relationships and retrieval metadata");
    Check(countedGraph.RelationshipSelections == 0 && countedGraph.AllEdgeReads == 1 && countedGraph.ArticleReads == 2,
        "APO-INTEGRATION SQLite reads one anchor edge set and two neighbor bodies");
    var automaticGraph = new CountingSqliteGraph(syntheticSearch);
    var automaticApo = new RecordingApocrypha();
    var automaticShell = new Shell(new StringWriter(), null,
        new ScryLookup(new AutoSqliteEvidenceSearch(), new AutoApoScryComposer(), automaticGraph),
        apocrypha: automaticApo, colorRoll: () => 0);
    for (var i = 0; i < 4; i++) automaticShell.Execute("scry unlock");
    automaticShell.Execute("scry prior");
    automaticShell.Execute("scry endpoint");
    var selectionsBeforeAutomatic = automaticGraph.RelationshipSelections;
    var callsBeforeAutomatic = automaticApo.Calls;
    var edgesBeforeAutomatic = automaticGraph.AllEdgeReads;
    automaticShell.Execute("scry anchor");
    Check(automaticApo.Calls == callsBeforeAutomatic + 1 && automaticApo.PastEvidence.Count == 3 &&
        automaticGraph.RelationshipSelections == selectionsBeforeAutomatic + 1 && automaticGraph.AllEdgeReads == edgesBeforeAutomatic + 1,
        "APO-INTEGRATION SQLite automatic threshold uses session evidence and dispatch fetches neighbors");

    var expiredHandler = new CompositionHandler();
    var expiredOutput = new StringWriter();
    var expiredSearch = new CountingSqliteGraph(syntheticSearch);
    var expiredShell = new Shell(expiredOutput, null, new ScryLookup(expiredSearch, new ApocryphaIntegrationScryComposer()),
        new RecordingSpeculation(), apocrypha: new Apocrypha(expiredSearch, new OpenRouterComposer("test-key", new HttpClient(expiredHandler))));
    expiredShell.Execute("scry anchorzircon");
    for (var i = 0; i < 8; i++) expiredShell.Execute("speculate");
    var searchesBeforeExpired = expiredSearch.SearchCalls;
    expiredShell.Execute("apocrypha a story");
    Check(expiredSearch.SearchCalls == searchesBeforeExpired && expiredHandler.Body.Length > 0,
        "APO-INTEGRATION validated scry survives eight creative exchanges without fresh search");
}
finally { Directory.Delete(apocryphaIntegrationDir, true); }
var apocryphaOutput = new StringWriter();
var apocryphaParser = new RecordingParser();
var apocryphaStub = new RecordingApocrypha();
var apocryphaShell = new Shell(apocryphaOutput, apocryphaParser, new WindowEvidenceLookup(), apocrypha: apocryphaStub);
apocryphaShell.Execute("scry beacon");
apocryphaShell.Execute("apocrypha \"--new-search\"");
Check(apocryphaStub.Query == "--new-search" && !apocryphaStub.NewSearch,
    "RETIRED quoted apocrypha flag remains data");
apocryphaShell.Execute("apocrypha \"a tale\" --start-label \"Perhaps\"");
Check(apocryphaOutput.ToString().Contains("[APOCRYPHA] (explicit) \"a tale\""),
    "apocrypha heading displays parsed query without options");
Check(apocryphaParser.Calls == 0 && apocryphaStub.Query == "a tale" && !apocryphaStub.NewSearch &&
    apocryphaStub.StartLabel == "Perhaps" && apocryphaStub.PastEvidence.Single().Text == "evidence beacon" &&
    apocryphaOutput.ToString().Contains("Perhaps an imagined tale."),
    "APO-01 explicit apocrypha bypasses parser and receives scry context");
apocryphaShell.Execute("apocrypha");
Check(apocryphaStub.History.Last().Kind == "apocrypha" && apocryphaStub.Query == "a tale",
    "APO-02 apocrypha history retains its distinct kind");
var reuseSpec = new RecordingSpeculation();
var reuseApo = new RecordingApocrypha();
var reuseShell = new Shell(new StringWriter(), null, new WindowEvidenceLookup(), reuseSpec, apocrypha: reuseApo);
reuseShell.Execute("scry beacon");
reuseShell.Execute("speculate");
var reusedScry = reuseSpec.Query == "beacon" && !reuseSpec.NewSearch;
reuseShell.Execute("apocrypha another question");
reuseShell.Execute("speculate");
var reusedApocrypha = reuseSpec.Query == "another question" && reuseSpec.History.Last().Kind == "apocrypha";
reuseShell.Execute("apocrypha");
Check(reusedScry && reusedApocrypha && reuseApo.Query == "another question" &&
    reuseApo.History.Last().Query == "another question" && !reuseApo.NewSearch,
    "SESSION questionless creative commands reuse latest query across modes");
var callsBeforeBadApocrypha = apocryphaStub.Calls;
apocryphaShell.Execute("apocrypha --new-search");
apocryphaShell.Execute("apocrypha --unknown");
Check(apocryphaStub.Calls == callsBeforeBadApocrypha,
    "APO-03 invalid apocrypha options do not invoke composer");
var emptyApocryphaOutput = new StringWriter();
new Shell(emptyApocryphaOutput, null, new WindowEvidenceLookup(), apocrypha: apocryphaStub).Execute("apocrypha");
Check(emptyApocryphaOutput.ToString().Contains("No active inquiry"),
    "APO-04 undirected apocrypha requires a previous exchange");
var apocryphaSearch = new RecordingKnowledgeSearch(lipendSections[0]);
var apocryphaComposer = new RecordingApocryphaComposer();
var apocryphaWorkflow = new Apocrypha(apocryphaSearch, apocryphaComposer);
var emptyPriorRejected = false;
try { apocryphaWorkflow.Generate("beacon", [], [], true); }
catch (ScryException) { emptyPriorRejected = true; }
Check(emptyPriorRejected && apocryphaSearch.Inquiry is null && apocryphaComposer.Evidence.Count == 0,
    "apocrypha empty prior evidence stops before fresh search and composer");
var priorApocryphaEvidence = new CompositionEvidence("Past", "Heading", "Prior evidence");
apocryphaWorkflow.Generate("beacon", [], [priorApocryphaEvidence, priorApocryphaEvidence], true);
Check(apocryphaSearch.Inquiry == "beacon" && apocryphaComposer.Evidence.Count == 2 &&
    apocryphaComposer.Evidence.Count(e => e == priorApocryphaEvidence) == 1,
    "APO-05 apocrypha combines deduplicated prior and new evidence");
apocryphaComposer.Reply = "Prior evidence";
var apocryphaReproductionRejected = false;
try { apocryphaWorkflow.Generate("beacon", [], [priorApocryphaEvidence], false); }
catch (ScryException) { apocryphaReproductionRejected = true; }
Check(apocryphaReproductionRejected, "APO-06 apocrypha rejects complete evidence reproduction");
var failedApocryphaOutput = new StringWriter();
var failedApocrypha = new RecordingApocrypha { Fail = true };
var failedApocryphaShell = new Shell(failedApocryphaOutput, null, new WindowEvidenceLookup(), apocrypha: failedApocrypha);
failedApocryphaShell.Execute("scry beacon");
Check(failedApocryphaShell.Execute("apocrypha beacon") && failedApocryphaShell.Execute("help") &&
    failedApocryphaOutput.ToString().Contains("Apocrypha failure") &&
    failedApocryphaOutput.ToString().Contains("[HELP]"),
    "APO-07 provider failure returns control");
var postApocryphaComposer = new RecordingComposer();
var postApocryphaCreative = new RecordingApocrypha();
var postApocryphaShell = new Shell(new StringWriter(), null,
    new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), postApocryphaComposer, new EmptyGraph()),
    apocrypha: postApocryphaCreative);
postApocryphaShell.Execute("scry lipend");
postApocryphaShell.Execute("apocrypha a tale");
postApocryphaShell.Execute("scry lipend");
Check(postApocryphaCreative.Calls == 1 && postApocryphaComposer.Calls == 2 && postApocryphaComposer.Evidence.Count > 0 &&
    postApocryphaComposer.Evidence.All(e => !e.Text.Contains("imagined tale")),
    "APO-08 later factual scry retrieves evidence without apocrypha output");
var missingApocryphaProvider = new SelectedComposer();
var apocryphaFallbackRejected = false;
try { missingApocryphaProvider.Apocrypha("question", [], []); }
catch (ScryException) { apocryphaFallbackRejected = true; }
Check(apocryphaFallbackRejected, "APO-09 disconnected apocrypha does not fall back");
var secretSection = new KnowledgeSection("PRIVATE_RECORD_ID", "Public title", "Public heading", "Permitted evidence text.",
    "PRIVATE_SOURCE_PATH", ["PRIVATE_ALIAS"], ["PRIVATE_LINK"], "PRIVATE_FRONTMATTER");
var evidenceBoundaryComposer = new RecordingComposer();
new ScryLookup(new SensitiveKnowledgeSearch(secretSection), evidenceBoundaryComposer, new EmptyGraph()).Lookup("public inquiry");
Check(evidenceBoundaryComposer.Evidence.Single() is { Title: "Public title", Heading: "Public heading", Text: "Permitted evidence text." } projectedEvidence &&
    projectedEvidence.Aliases!.SequenceEqual(["PRIVATE_ALIAS"]),
    "EVID-01 default synthesis receives projected evidence and authored aliases");
composer.Reply = composer.Evidence[0].Text;
answer = realLookup.Lookup("what is a lipend");
Check(!answer.Contains(composer.Reply) && answer.Contains("could not"),
    "K-10: reject direct complete evidence reproduction");
output.GetStringBuilder().Clear();
var failureShell = new Shell(output, parser, new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), new FailingComposer(), new EmptyGraph()));
var returnedControl = failureShell.Execute("scry lipend");
failureShell.Execute("help");
Check(returnedControl && output.ToString().Contains("unavailable") &&
    output.ToString().Contains("[HELP]") && !output.ToString().Contains("state=validate") &&
    !output.ToString().Contains(lipendSections[0].Text),
    "SW-06 provider failure returns control");
var compositionHandler = new CompositionHandler();
var explicitRouterHandler = new CompositionHandler();
new OpenRouterComposer("test-key", new HttpClient(explicitRouterHandler), model: "example/model:free")
    .Speculate("example inquiry", [], [new CompositionEvidence("Title", "Heading", "Text")]);
Check(explicitRouterHandler.Body.Contains("\"model\":\"example/model:free\"") &&
    explicitRouterHandler.Body.Contains("\"allow_fallbacks\":false"),
    "OR-01 explicit model disables routing fallback");
var openRouterComposer = new OpenRouterComposer("test-key", new HttpClient(compositionHandler));
var directEvidence = new CompositionEvidence(lipendSections[0].Title, lipendSections[0].Heading, lipendSections[0].Text);
foreach (var provider in new[] { "OpenRouter", "ChatGPT" })
foreach (var mode in new[] { "edge-walk", "speculate", "apocrypha" })
{
    var routerMock = new CompositionHandler();
    var chatMock = new ChatGptHandler();
    var router = new OpenRouterComposer("key", new HttpClient(routerMock));
    var chat = new ChatGptComposer("token", "model", new HttpClient(chatMock));
    var evidence = new[] { new CompositionEvidence("Title", "Heading", "DATA_MARKER") };
    if (mode == "edge-walk")
    {
        routerMock.Response = """{"choices":[{"message":{"content":"{\"handle\":null,\"entry\":\"Answer\",\"evidence_ids\":[1],\"sufficient_evidence\":true}"}}]}""";
        chatMock.Entry = """{"handle":null,"entry":"Answer","evidence_ids":[1],"sufficient_evidence":true}""";
        var request = new EdgeWalkRequest("INQUIRY_MARKER", evidence, [new("h1", "A", "relates_to", "B", null)]);
        if (provider == "OpenRouter") router.Decide(request); else chat.Decide(request);
    }
    else if (mode == "speculate")
    {
        if (provider == "OpenRouter") router.Speculate("INQUIRY_MARKER", recentHistory, evidence, "Perhaps");
        else chat.Speculate("INQUIRY_MARKER", recentHistory, evidence, "Perhaps");
    }
    else
    {
        if (provider == "OpenRouter") router.Apocrypha("INQUIRY_MARKER", recentHistory, evidence, "Perhaps");
        else chat.Apocrypha("INQUIRY_MARKER", recentHistory, evidence, "Perhaps");
    }
    using var assembled = System.Text.Json.JsonDocument.Parse(provider == "OpenRouter" ? routerMock.Body : chatMock.Body);
    var root = assembled.RootElement;
    var instructions = provider == "OpenRouter" ? root.GetProperty("messages")[0].GetProperty("content").GetString()! :
        root.GetProperty("instructions").GetString()!;
    var taskMessages = root.GetProperty(provider == "OpenRouter" ? "messages" : "input");
    var input = taskMessages[taskMessages.GetArrayLength() - 1].GetProperty("content").GetString()!;
    var task = mode == "edge-walk" ? "scry-edge-walk.md" : $"{mode}.md";
    var schema = provider == "OpenRouter" ? root.GetProperty("response_format").GetProperty("json_schema").GetProperty("schema") :
        root.GetProperty("text").GetProperty("format").GetProperty("schema");
    var expectedFiles = mode == "edge-walk"
        ? new[] { "contract.md", "scry-factual.md", task }
        : new[] { "contract.md", "entry-output.md", task };
    Check(instructions.StartsWith(string.Join("\n\n", expectedFiles.Select(PromptFiles.Read)), StringComparison.Ordinal) &&
        input.Contains("INQUIRY_MARKER") && input.Contains("DATA_MARKER") &&
        schema.GetProperty("properties").TryGetProperty("handle", out _) == (mode == "edge-walk") &&
        schema.GetProperty("properties").TryGetProperty("sufficient_evidence", out _) == (mode == "edge-walk") &&
        (mode != "edge-walk" ||
            (schema.GetProperty("required").EnumerateArray().Any(x => x.GetString() == "sufficient_evidence") &&
             schema.GetProperty("properties").GetProperty("sufficient_evidence").GetProperty("type")
                 .EnumerateArray().Select(x => x.GetString()).Order().SequenceEqual(new[] { "boolean", "null" }))),
        $"PROMPT-01 {provider} {mode} request assembles contract and task");
}
openRouterComposer.Speculate("why lamps?", recentHistory, [directEvidence], "Perhaps");
Check(compositionHandler.Body.Contains("A short entry.") &&
    compositionHandler.Body.Contains("why lamps?") && compositionHandler.Body.Contains("Perhaps"), "OpenRouter speculation sends history and question");
var chatSpeculationRequest = ChatGptCompositionRequest.Create("test", "speculation instructions", "why lamps?", [directEvidence], recentHistory, "Perhaps");
Check(chatSpeculationRequest.Contains("A short entry.") && chatSpeculationRequest.Contains("Perhaps"),
    "ChatGPT speculation request includes session history");
Check(openRouterComposer.Speculate("what is a lipend", [], [directEvidence]) == "A moth." &&
    compositionHandler.Body.Contains("openrouter/free") && compositionHandler.Body.Contains("what is a lipend") &&
    !compositionHandler.Body.Contains("past transcript"),
    "A-07 K-05: composition sends bounded task and evidence via free router");
compositionHandler.Response = """{"choices":[{"message":{"content":"{\"entry\":\"bad\",\"evidence_ids\":[99]}"}}]}""";
var invalidRejected = false;
try { openRouterComposer.Speculate("lipend", [], [directEvidence]); }
catch (ScryException) { invalidRejected = true; }
Check(invalidRejected, "V-17: fabricated evidence identifiers rejected");
var diagnostics = new StringWriter();
compositionHandler.Response = """{"model":"test/model","choices":[{"finish_reason":"length","message":{"content":null}}]}""";
var diagnosticComposer = new OpenRouterComposer("secret-key", new HttpClient(compositionHandler), diagnostics);
string? truncatedError = null;
try { diagnosticComposer.Speculate("lipend", [], [directEvidence]); }
catch (ScryException e) { truncatedError = e.Message; }
Check(diagnostics.ToString().Contains("\"finish_reason\":\"length\"") &&
    truncatedError is not null && truncatedError.Contains("token limit") &&
    !diagnostics.ToString().Contains("secret-key"),
    "truncated model response reports token limit with opt-in diagnostics");
Check(compositionHandler.Body.Contains("\"max_tokens\":2048"),
    "composition allows room for model reasoning and final output");
var defaultDiagnostics = new StringWriter();
var oldError = Console.Error;
Console.SetError(defaultDiagnostics);
try { openRouterComposer.Speculate("lipend", [], [directEvidence]); }
catch (ScryException) { }
finally { Console.SetError(oldError); }
Check(defaultDiagnostics.ToString().Length == 0, "provider response is not logged by default");
var evidenceHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"handle\":null,\"entry\":\"Answer\",\"evidence_ids\":[1],\"sufficient_evidence\":true}"}}]}""" };
new OpenRouterComposer("test-key", new HttpClient(evidenceHandler)).Decide(new("public inquiry",
    [new CompositionEvidence(secretSection.Title, secretSection.Heading, secretSection.Text)], []));
using (var requestJson = System.Text.Json.JsonDocument.Parse(evidenceHandler.Body))
using (var taskJson = System.Text.Json.JsonDocument.Parse(requestJson.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!))
{
    var item = taskJson.RootElement.GetProperty("evidence")[0];
    Check(item.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(new[] { "heading", "id", "text", "title" }) &&
        item.GetProperty("title").GetString() == "Public title" &&
        item.GetProperty("heading").GetString() == "Public heading" &&
        item.GetProperty("text").GetString() == "Permitted evidence text." &&
        !evidenceHandler.Body.Contains("PRIVATE_") && !evidenceHandler.Body.Contains("987654321"),
        "EVID-01 serialized composition excludes retrieval-only metadata");
}
var discoverDir = Path.Combine(Path.GetTempPath(), $"scryer-discovery-{Guid.NewGuid():N}");
Directory.CreateDirectory(discoverDir);
try
{
    foreach (var (name, metadata) in new[] { ("a", "1"), ("b", "2"), ("c", "3"), ("d", "4"), ("e", "5"), ("f", "7"), ("g", "[1, 2]") })
        File.WriteAllText(Path.Combine(discoverDir, name + ".md"),
            $"---\nid: {name}\ndiscoverability: {metadata}\ntags: [obscurehandle]\n---\n# Topic\nsharedtoken\n");
    File.WriteAllText(Path.Combine(discoverDir, "h.md"), "---\nid: h\n---\n# Topic\nsharedtoken\n");
    var discoverCorpus = VaultCompiler.Compile(discoverDir);
    Check(discoverCorpus.Warnings.Count(w => w.Contains("discoverability must")) == 2,
        "DISCOVERY invalid metadata warns and preserves articles");
    var discoverDb = Path.Combine(discoverDir, "test.sqlite");
    SqliteKnowledgePackage.Create(discoverDb, discoverCorpus);
    var ranked = SqliteKnowledgePackage.Search(discoverDb, "sharedtoken");
    Check(ranked.Select(h => h.Path).Where(p => p is "a.md" or "b.md" or "c.md" or "d.md" or "e.md")
            .SequenceEqual(["e.md", "d.md", "c.md", "b.md", "a.md"]) &&
        ranked.Single(h => h.Path == "f.md").Rank == ranked.Single(h => h.Path == "c.md").Rank &&
        ranked.Count == 8,
        "DISCOVERY five levels adjust matched section ranking with neutral defaults");
    var fallbackRanked = SqliteKnowledgePackage.Search(discoverDb, "obscurehandle");
    Check(fallbackRanked.Count == 7 && fallbackRanked.First().Path == "e.md" && fallbackRanked.Last().Path == "a.md",
        "DISCOVERY metadata fallback applies same ranking without gating");
    Check(SqliteKnowledgePackage.Search(discoverDb, "nomatchtoken").Count == 0,
        "DISCOVERY weighting does not create matches");
    var currentProfile = Enumerable.Range(1, 5).Select(level => 0.5 + level / 6.0).ToArray();
    Check(SqliteKnowledgePackage.CompareDiscoverability(discoverDb, "sharedtoken", currentProfile)
            .Take(50).Select(h => (h.Section.Path, h.Score))
            .SequenceEqual(SqliteKnowledgePackage.SearchEvidence(discoverDb, "sharedtoken").Select(h => (h.Section.Path, h.Score))) &&
        SqliteKnowledgePackage.CompareDiscoverability(discoverDb, "nothingmatches", currentProfile).Count == 0,
        "DISCOVERY comparison baseline reproduces search and no-match");
    var compareCli = CliProcess.Run("--compare-discoverability", discoverDb, "a.md", "sharedtoken");
    Check(compareCli.ExitCode == 0 && compareCli.Output.Contains("PROFILE neutral") &&
        compareCli.Output.Contains("PROFILE current") && compareCli.Output.Contains("PROFILE very-strong") &&
        compareCli.Output.Contains("target: section-rank=") && !compareCli.Output.Contains("# Topic"),
        "DISCOVERY comparison command reports profiles and target without bodies");
    var crowdDir = Path.Combine(discoverDir, "crowd");
    Directory.CreateDirectory(crowdDir);
    File.WriteAllText(Path.Combine(crowdDir, "a00.md"), "---\nid: a00\ndiscoverability: 1\n---\n# Topic\nsharedcrowd\n");
    for (var i = 0; i < 55; i++)
        File.WriteAllText(Path.Combine(crowdDir, $"b{i:00}.md"), $"---\nid: b{i:00}\ndiscoverability: 3\n---\n# Topic\nsharedcrowd\n");
    var crowdDb = Path.Combine(discoverDir, "crowd.sqlite");
    SqliteKnowledgePackage.Create(crowdDb, VaultCompiler.Compile(crowdDir));
    var neutralCrowd = SqliteKnowledgePackage.CompareDiscoverability(crowdDb, "sharedcrowd", [1, 1, 1, 1, 1]);
    var strongCrowd = SqliteKnowledgePackage.CompareDiscoverability(crowdDb, "sharedcrowd", [0.05, 0.25, 1, 1.25, 1.5]);
    Check(neutralCrowd.Count == 56 && strongCrowd.Count == 56 &&
        neutralCrowd.Take(50).Any(h => h.Section.Path == "a00.md") &&
        !strongCrowd.Take(50).Any(h => h.Section.Path == "a00.md") &&
        strongCrowd.Last().Section.Path == "a00.md",
        "DISCOVERY comparison measures movement across fifty-hit cutoff");
}
finally { Directory.Delete(discoverDir, true); }
var packagePath = Path.Combine(Path.GetTempPath(), $"scryer-test-{Guid.NewGuid():N}.sqlite");
try
{
    SqliteKnowledgePackage.Create(packagePath, lipendCorpus);
    var sqliteHits = SqliteKnowledgePackage.Search(packagePath, "what is a lipend?");
    Check(sqliteHits.Count > 0 && sqliteHits.Any(h => h.Heading == "Lantern Moths (Lipends)"),
        "SQLite package indexes selected headings and handles plural terms");
    Check(SqliteKnowledgePackage.Search(packagePath, "zxqnonexistent").Count == 0 &&
        SqliteKnowledgePackage.Search(packagePath, "what is a").Count == 0,
        "SQLite search handles no matches and stop words");
    Check(SqliteKnowledgePackage.Search(packagePath, "\"*()").Count == 0 &&
        SqliteKnowledgePackage.Search(packagePath, "\"lipend*").Count > 0,
        "SQLite search handles FTS punctuation as ordinary input");
    var refusedOverwrite = false;
    try { SqliteKnowledgePackage.Create(packagePath, lipendCorpus); }
    catch (IOException) { refusedOverwrite = true; }
    Check(refusedOverwrite && SqliteKnowledgePackage.Search(packagePath, "lipend").Count > 0,
        "SQLite compilation never overwrites a package");
    Check(SqliteKnowledgePackage.Search(packagePath, "lanterns").Any(h => h.Heading == "Lantern Moths (Lipends)"),
        "SQLite search finds distinctive body terms");
}
finally
{
    if (File.Exists(packagePath)) File.Delete(packagePath);
}
var vaultDir = Path.Combine(Path.GetTempPath(), $"scryer-vault-{Guid.NewGuid():N}");
Directory.CreateDirectory(vaultDir);
try
{
    Directory.CreateDirectory(Path.Combine(vaultDir, "nested"));
    var note = "---\nid: sample.one\naliases: [Star Folk]\ntags: [celestial]\n---\nPreamble word.\n# Galaxy\n```md\n# Not a heading\n```\n## Stars\nAstronomical zebras.\n";
    File.WriteAllText(Path.Combine(vaultDir, "nested", "one.md"), note);
    File.WriteAllText(Path.Combine(vaultDir, "no-id.MD"), "Plain unheaded quasar.");
    File.WriteAllText(Path.Combine(vaultDir, "bad.md"), "---\nid: [broken\n---\n# Broken\nUnusual nebula.");
    File.WriteAllText(Path.Combine(vaultDir, "duplicate.md"), "---\nid: sample.one\n---\n# Duplicate\nA star.");
    File.WriteAllText(Path.Combine(vaultDir, "ignored.txt"), "Not Markdown");
    var vault = VaultCompiler.Compile(vaultDir);
    Check(vault.Warnings.Any(w => w.Contains("bad.md") && w.Contains("skipped")) &&
        vault.Documents.All(d => d.Path != "bad.md") && vault.Sections.All(s => s.Path != "bad.md"),
        "vault compiler quarantines malformed YAML before classification");
    Check(vault.Documents.Count == 3 && vault.Documents.Single(d => d.Path == "nested/one.md").Markdown == note,
        "vault compiler includes nested Markdown and preserves complete source");
    Check(vault.Warnings.Any(w => w.Contains("duplicate id")) &&
        vault.Warnings.Any(w => w.Contains("provisional path")),
        "vault compiler reports duplicate and missing knowledge IDs without dropping files");
    Check(!vault.Sections.Any(s => s.Heading.Contains("Not a heading")) &&
        vault.Sections.Any(s => s.Heading == "(preamble)" && s.Text.Contains("Preamble word")),
        "vault compiler preserves preambles and ignores headings in fenced code");
    var dbPath = Path.Combine(vaultDir, "package.sqlite");
    SqliteKnowledgePackage.Create(dbPath, vault);
    Check(SqliteKnowledgePackage.Search(dbPath, "quasar").Count > 0 &&
        SqliteKnowledgePackage.Search(dbPath, "zebras").Count > 0 &&
        SqliteKnowledgePackage.Search(dbPath, "celestial").Count > 0,
        "vault package searches unheaded text, sections and frontmatter");
    var aliasHits = SqliteKnowledgePackage.Search(dbPath, "zebras Star Folk");
    Check(aliasHits.Any(h => h.Heading == "Stars") && !aliasHits.Any(h => h.Heading == "Galaxy"),
        "SQLite filters alias-only sibling sections when a section directly matches");
    Check(SqliteKnowledgePackage.Search(dbPath, "what are they like quasar").All(h => h.Path == "no-id.MD"),
        "SQLite ignores common question words when ranking candidates");
    Check(SqliteKnowledgePackage.Search(dbPath, "celestial").Count > 0,
        "SQLite falls back to searchable frontmatter when no content matches");
    using var db = new Microsoft.Data.Sqlite.SqliteConnection(
        new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString());
    db.Open();
    using var cmd = db.CreateCommand();
    cmd.CommandText = "SELECT markdown FROM documents WHERE source_path = 'nested/one.md'";
    Check((string?)cmd.ExecuteScalar() == note, "vault package retains the original Markdown and frontmatter");
    var packageComposer = new RecordingComposer();
    var packageLookup = new ScryLookup(new SqliteKnowledgeSearch(dbPath), packageComposer);
    var packageTrace = new List<string>();
    var packageAnswer = packageLookup.Lookup("astronomical zebras", packageTrace.Add, _ => { });
    Check(packageAnswer == "A concise answer." &&
        packageComposer.Evidence.Count is > 0 and <= 3 &&
        packageComposer.Evidence[0].Text.Contains("Astronomical zebras") &&
        !packageTrace.Any(t => t.Contains("Astronomical zebras")),
        "SW-07 SQLite scry composes from ranked bounded package evidence");
    packageComposer.Calls = 0;
    packageAnswer = packageLookup.Lookup("zxqnonexistent");
    Check(packageComposer.Calls == 0 && packageAnswer.Contains("No matching"),
        "SW-07 SQLite no-match skips composition");
    var missingOutput = new StringWriter();
    var missingShell = new Shell(missingOutput, parser, new ScryLookup(new SqliteKnowledgeSearch(dbPath + ".missing"), packageComposer));
    Check(missingShell.Execute("scry anything") && missingShell.Execute("help") &&
        missingOutput.ToString().Contains("package") && packageComposer.Calls == 0,
        "SW-08 missing package returns control without composition");
    var invalidPath = Path.Combine(vaultDir, "invalid.sqlite");
    File.WriteAllText(invalidPath, "not a database");
    var invalidOutput = new StringWriter();
    new Shell(invalidOutput, parser, new ScryLookup(new SqliteKnowledgeSearch(invalidPath), packageComposer)).Execute("scry what is a");
    Check(invalidOutput.ToString().Contains("package") && packageComposer.Calls == 0,
        "SW-08 incompatible package fails even for stopword-only inquiry");
}
finally
{
    Directory.Delete(vaultDir, true);
}
var terminalCapture = new StringWriter();
var logCapture = new StringWriter();
var logWriter = new SessionLogWriter(terminalCapture, logCapture);
logWriter.Write("> ");
logWriter.RecordInput("scry quasar");
logWriter.WriteLine("[SCRY] \"quasar\"");
Check(terminalCapture.ToString() == $"> [SCRY] \"quasar\"{Environment.NewLine}" &&
    logCapture.ToString() == $"> scry quasar{Environment.NewLine}[SCRY] \"quasar\"{Environment.NewLine}",
    "session log records user input and shell output without echoing input twice");
var hostedOutput = new StringWriter();
var hostedParser = new RecordingParser();
var hostedLookup = new RecordingLookup();
new InteractiveSession(new StringReader("help\nscry lipend\nexit\nhelp\n"), hostedOutput,
    new Shell(hostedOutput, hostedParser, hostedLookup)).Run();
Check(hostedParser.Calls == 0 && hostedLookup.Task == "lipend" &&
    hostedOutput.ToString().Split("Commands:").Length == 2 &&
    hostedOutput.ToString().StartsWith("> [HELP]") &&
    hostedOutput.ToString().Contains("> [SCRY] \"lipend\"") &&
    hostedOutput.ToString().EndsWith($"> [EXIT]{Environment.NewLine}"),
    "HOST-01 interactive host routes explicit commands and stops at exit");
var leaseRoot = Path.Combine(Path.GetTempPath(), $"scryer-lease-{Guid.NewGuid():N}");
Directory.CreateDirectory(leaseRoot);
try
{
    var leaseVault = Path.Combine(leaseRoot, "vault");
    Directory.CreateDirectory(leaseVault);
    File.WriteAllText(Path.Combine(leaseVault, "note.md"), "# Star\nA quasar.");
    string leasePath;
    using (var lease = KnowledgePackageLease.Compile(leaseVault, leaseRoot))
    {
        leasePath = lease.Path;
        Check(File.Exists(leasePath) && SqliteKnowledgePackage.Search(leasePath, "quasar").Count > 0,
            "HOST-02 compiled session package is searchable");
    }
    Check(!File.Exists(leasePath), "HOST-02 owned session package is removed on disposal");
    var existingPackage = Path.Combine(leaseRoot, "existing.sqlite");
    File.WriteAllText(existingPackage, "preserve");
    using (KnowledgePackageLease.UseExisting(existingPackage)) { }
    Check(File.ReadAllText(existingPackage) == "preserve", "HOST-03 external packages are never deleted");
}
finally { Directory.Delete(leaseRoot, true); }
var decisionHandler = new DecisionHandler();
var decisionParser = new OpenRouterDecisionParser("test-key", new HttpClient(decisionHandler), "example/model:free");
var decisionRequest = decisionParser.Parse("What is a Lipend?");
Check(decisionRequest == new CommandRequest("scry", "What is a Lipend?") &&
    decisionHandler.Uri == "https://openrouter.ai/api/alpha/decisions" &&
    decisionHandler.Body.Contains("\"type\":\"choice\"") && decisionHandler.Body.Contains("example/model:free"),
    "DP-01 decision selects intent and preserves inquiry without inventing arguments");
decisionHandler.Response = """{"answers":{"intent":{"type":"refusal"}}}""";
Check(decisionParser.Parse("anything") is null, "DP-02 refusal does not dispatch");
decisionHandler.Response = """{"answers":{"intent":{"type":"choice","choice":"exit"}}}""";
Check(decisionParser.Parse("anything") is null, "DP-02 unrecognized decision does not dispatch");
var paidRejected = false;
try { _ = new OpenRouterDecisionParser("test-key", new HttpClient(decisionHandler), "example/paid"); }
catch (ArgumentException) { paidRejected = true; }
Check(paidRejected, "DP-03 experimental decision adapter rejects paid models");
decisionHandler.Response = """{"answers":{"intent":{"type":"choice","choice":"scry"}}}""";
Check(decisionParser.Parse("--deep lipend")?.Argument == "\"--deep lipend\"",
    "DP-01 decision output cannot turn an inquiry into a shell option");
decisionHandler.Response = "{}";
var invalidDecision = false;
try { decisionParser.Parse("anything"); }
catch (ParserUnavailableException) { invalidDecision = true; }
Check(invalidDecision, "DP-02 malformed decision response returns a safe parser error");
var ollamaHandler = new DecisionHandler();
var localParser = new OllamaDecisionParser(new HttpClient(ollamaHandler), "tev1:0.8b");
Check(localParser.Parse("What is a Lipend?") == new CommandRequest("scry", "What is a Lipend?") &&
    ollamaHandler.Uri == "http://127.0.0.1:11434/v1/systemone" &&
    ollamaHandler.Body.Contains("\"model\":\"tev1:0.8b\"") && localParser.LastModel == "tev1:0.8b",
    "OL-01 local decision selects intent and preserves inquiry");
Check(localParser.Parse("--deep lipend")?.Argument == "\"--deep lipend\"",
    "OL-02 decision inquiry cannot become a shell option");
ollamaHandler.Response = """{"answers":{"intent":{"type":"choice","choice":"exit"}}}""";
Check(localParser.Parse("anything") is null, "OL-03 unsupported decision is not dispatched");
ollamaHandler.Response = """{"answers":{"intent":{"type":"refusal"}}}""";
Check(localParser.Parse("anything") is null, "OL-03 decision refusal is not dispatched");
ollamaHandler.Response = "{}";
var invalidLocalDecision = false;
try { localParser.Parse("anything"); } catch (ParserUnavailableException) { invalidLocalDecision = true; }
Check(invalidLocalDecision, "OL-04 malformed decision returns a safe error");
ollamaHandler.StatusCode = System.Net.HttpStatusCode.NotFound;
var missingLocalModel = false;
try { localParser.Parse("anything"); }
catch (ParserUnavailableException e) { missingLocalModel = e.Message.Contains("model or API not found"); }
Check(missingLocalModel, "OL-04 missing Ollama model or API returns actionable error");
var unavailableLocal = new Shell(new StringWriter(), new OllamaDecisionParser(
    new HttpClient(new UnavailableHandler()), "tev1:0.8b"), new StubLookup());
Check(unavailableLocal.Execute("what is a lipend") && unavailableLocal.Execute("help"),
    "OL-04 unavailable Ollama returns control without remote fallback");
var modelTrace = new StringWriter();
Check(ChatGptProviderErrors.Describe("subscription_sharing_usage_unavailable", 503).Contains("temporarily") &&
    ChatGptProviderErrors.Describe("subscription_sharing_user_not_eligible", 403).Contains("eligible") &&
    ChatGptProviderErrors.Describe("subscription_sharing_unsupported_capability", 400).Contains("unsupported") &&
    ChatGptProviderErrors.Describe("subscription_sharing_usage_limit_exceeded", 429).Contains("chatgpt.com/settings/usage"),
    "GPT-38 provider error codes give distinct recovery guidance");
Check(!ChatGptProviderErrors.Describe("secret-provider-data", 500).Contains("secret-provider-data"),
    "GPT-38 unknown provider errors do not echo raw data");
var safeDetails = ChatGptProviderErrors.Describe("subscription_sharing_unsupported_capability", 400, "req_test123", "model");
Check(safeDetails.Contains("HTTP 400") && safeDetails.Contains("subscription_sharing_unsupported_capability") &&
    safeDetails.Contains("req_test123") && safeDetails.Contains("model"),
    "GPT-40 provider errors retain safe diagnostic details");
var unsafeDetails = ChatGptProviderErrors.Describe("secret-provider-data", 500, "secret-credential", "secret-setting");
Check(!unsafeDetails.Contains("secret-"), "GPT-40 provider errors exclude untrusted diagnostic values");
var catalogHandler = new ChatGptCatalogHandler();
var catalog = new ChatGptModelCatalog(new HttpClient(catalogHandler));
var models = catalog.ListAsync("secret-access", CancellationToken.None).GetAwaiter().GetResult();
Check(catalogHandler.Uri == "https://api.openai.com/v1/models" &&
    catalogHandler.Authorization == "Bearer secret-access" &&
    models.Count == 2 && models[0].Slug == "small" && models[1].Slug == "large",
    "GPT-23 catalog lists visible account models in provider order");
catalogHandler.StatusCode = System.Net.HttpStatusCode.Unauthorized;
catalogHandler.RequestId = "req_catalog123";
var catalogFailureSafe = false;
try { catalog.ListAsync("secret-access", CancellationToken.None).GetAwaiter().GetResult(); }
catch (ScryException e) { catalogFailureSafe = !e.Message.Contains("secret-access"); }
Check(catalogFailureSafe, "GPT-24 catalog failure does not expose token");
var catalogDiagnostic = "";
try { catalog.ListAsync("secret-access", CancellationToken.None).GetAwaiter().GetResult(); }
catch (ScryException e) { catalogDiagnostic = e.Message; }
Check(catalogDiagnostic.Contains("HTTP 401") && catalogDiagnostic.Contains("req_catalog123") &&
    !catalogDiagnostic.Contains("secret-access"), "GPT-42 catalog retains safe error context");
var authAttempt = ChatGptAuthorization.Start("urn:uuid:12345678-1234-4234-8234-123456789abc", 1455);
var authQuery = System.Web.HttpUtility.ParseQueryString(authAttempt.AuthorizationUri.Query);
Check(authAttempt.AuthorizationUri.Host == "auth.openai.com" &&
    authQuery["client_id"] == "dynamic_agent_client" &&
    authQuery["redirect_uri"] == "http://127.0.0.1:1455/auth/callback" &&
    authQuery["code_challenge_method"] == "S256" &&
    authQuery["state"] == authAttempt.State && authQuery["nonce"] == authAttempt.Nonce &&
    authQuery["scope"]!.Contains("chatgpt.tokens.use.direct"),
    "GPT-07 authorization creates isolated PKCE attempt");
var nextAttempt = ChatGptAuthorization.Start("urn:uuid:12345678-1234-4234-8234-123456789abc", 1455);
Check(authAttempt.State != nextAttempt.State && authAttempt.Nonce != nextAttempt.Nonce &&
    authAttempt.Verifier != nextAttempt.Verifier,
    "GPT-07 authorization secrets are fresh per attempt");
var invalidHostRejected = false;
try { ChatGptAuthorization.Start("user@example.com", 1455); }
catch (ArgumentException) { invalidHostRejected = true; }
Check(invalidHostRejected, "GPT-08 authorization rejects invalid host identity");
var returningAttempt = ChatGptAuthorization.StartReturning(
    "urn:uuid:12345678-1234-4234-8234-123456789abc", 1455, "oaiapp_example", "id-token-hint");
var returningQuery = System.Web.HttpUtility.ParseQueryString(returningAttempt.AuthorizationUri.Query);
Check(returningQuery["client_id"] == "oaiapp_example" && returningQuery["id_token_hint"] == "id-token-hint" &&
    returningQuery["agent_name_hint"] is null && returningAttempt.State != authAttempt.State,
    "GPT-31 returning authorization reuses client with fresh attempt");
var returningCallback = ChatGptAuthorization.ValidateCallback(returningAttempt.State,
    $"?state={Uri.EscapeDataString(returningAttempt.State)}&code=returning-code", "oaiapp_example");
Check(returningCallback.ClientId == "oaiapp_example", "GPT-32 returning callback retains registered client");
var mismatchedClientRejected = false;
try { ChatGptAuthorization.ValidateCallback(returningAttempt.State,
    $"?state={Uri.EscapeDataString(returningAttempt.State)}&code=x&client_id=other", "oaiapp_example"); }
catch (InvalidOperationException) { mismatchedClientRejected = true; }
Check(mismatchedClientRejected, "GPT-32 returning callback rejects changed client");
var callback = ChatGptAuthorization.ValidateCallback(authAttempt.State,
    $"?state={Uri.EscapeDataString(authAttempt.State)}&code=example-code&client_id=oaiapp_example");
Check(callback.Code == "example-code" && callback.ClientId == "oaiapp_example",
    "GPT-09 callback requires matching state and registration");
var badCallbackRejected = false;
try { ChatGptAuthorization.ValidateCallback(authAttempt.State, "?state=wrong&code=example&client_id=oaiapp_example"); }
catch (InvalidOperationException) { badCallbackRejected = true; }
Check(badCallbackRejected, "GPT-09 callback rejects mismatched state");
static int FreeLoopbackPort()
{
    var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
    listener.Start();
    try { return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port; }
    finally { listener.Stop(); }
}
using (var localCallback = ChatGptCallbackListener.Start("urn:uuid:12345678-1234-4234-8234-123456789abc", FreeLoopbackPort()))
using (var localHttp = new HttpClient())
{
    var waiting = localCallback.WaitAsync(CancellationToken.None);
    var response = localHttp.GetAsync(localCallback.Attempt.RedirectUri +
        $"?state={Uri.EscapeDataString(localCallback.Attempt.State)}&code=secret-code&client_id=oaiapp_example").GetAwaiter().GetResult();
    var accepted = waiting.GetAwaiter().GetResult();
    Check(response.IsSuccessStatusCode && accepted.Code == "secret-code" &&
        !response.Content.ReadAsStringAsync().GetAwaiter().GetResult().Contains("secret-code"),
        "GPT-16 loopback callback accepts pending attempt without echoing code");
    var replayRejected = false;
    try { localCallback.WaitAsync(CancellationToken.None).GetAwaiter().GetResult(); }
    catch (InvalidOperationException) { replayRejected = true; }
    Check(replayRejected, "GPT-17 loopback callback attempt is single-use");
}
using (var localCallback = ChatGptCallbackListener.Start("urn:uuid:12345678-1234-4234-8234-123456789abc", FreeLoopbackPort()))
using (var localHttp = new HttpClient())
{
    var waiting = localCallback.WaitAsync(CancellationToken.None);
    var response = localHttp.GetAsync(localCallback.Attempt.RedirectUri +
        "?state=wrong&code=secret-code&client_id=oaiapp_example").GetAwaiter().GetResult();
    var rejected = false;
    try { waiting.GetAwaiter().GetResult(); } catch (InvalidOperationException) { rejected = true; }
    Check(rejected && !response.IsSuccessStatusCode,
        "GPT-17 loopback callback rejects mismatched state");
}
using (var localCallback = ChatGptCallbackListener.Start("urn:uuid:12345678-1234-4234-8234-123456789abc", FreeLoopbackPort()))
using (var cancellation = new CancellationTokenSource())
{
    cancellation.Cancel();
    var canceled = false;
    try { localCallback.WaitAsync(cancellation.Token).GetAwaiter().GetResult(); }
    catch (OperationCanceledException) { canceled = true; }
    Check(canceled, "GPT-17 loopback callback can be cancelled");
}
var tokenHandler = new ChatGptTokenHandler();
var tokenExchange = new ChatGptTokenExchange(new HttpClient(tokenHandler));
var unvalidatedTokens = tokenExchange.ExchangeAsync(authAttempt, callback, CancellationToken.None).GetAwaiter().GetResult();
var tokenForm = System.Web.HttpUtility.ParseQueryString(tokenHandler.Body);
Check(tokenHandler.Uri == "https://auth.openai.com/api/accounts/oauth/token" &&
    tokenForm["client_id"] == "oaiapp_example" && tokenForm["code"] == "example-code" &&
    tokenForm["code_verifier"] == authAttempt.Verifier && tokenForm["redirect_uri"] == authAttempt.RedirectUri &&
    tokenForm["resource"] == "https://api.openai.com/v1" &&
    unvalidatedTokens.GrantedScopes.Contains("chatgpt.tokens.use.direct") &&
    !unvalidatedTokens.ToString()!.Contains("secret"),
    "GPT-10 code exchange binds attempt and keeps credentials unvalidated");
tokenHandler.Response = """{"access_token":"secret-access","id_token":"secret-id","refresh_token":"secret-refresh","token_type":"Bearer","expires_in":3600,"scope":"openid"}""";
var missingScopeRejected = false;
try { tokenExchange.ExchangeAsync(authAttempt, callback, CancellationToken.None).GetAwaiter().GetResult(); }
catch (InvalidOperationException e) { missingScopeRejected = !e.Message.Contains("secret"); }
Check(missingScopeRejected, "GPT-11 code exchange rejects missing plan scope without secrets");
tokenHandler.StatusCode = System.Net.HttpStatusCode.BadRequest;
tokenHandler.RequestId = "req_exchange123";
tokenHandler.Response = """{"error":"invalid_grant","error_description":"secret-exchange"}""";
var tokenFailureSafe = false;
var tokenDiagnostic = "";
try { tokenExchange.ExchangeAsync(authAttempt, callback, CancellationToken.None).GetAwaiter().GetResult(); }
catch (InvalidOperationException e) { tokenFailureSafe = !e.Message.Contains("secret"); tokenDiagnostic = e.Message; }
Check(tokenFailureSafe, "GPT-11 code exchange rejects provider failure without secrets");
Check(tokenDiagnostic.Contains("HTTP 400") && tokenDiagnostic.Contains("req_exchange123") &&
    tokenDiagnostic.Contains("invalid_grant"), "GPT-42 token exchange retains safe error context");
using (var earliestJson = System.Text.Json.JsonDocument.Parse("""{"earliest_refresh_at":2000000000}"""))
    Check(ChatGptTokenRefresh.ReadEarliest(earliestJson.RootElement) == DateTimeOffset.FromUnixTimeSeconds(2000000000),
        "GPT-28 refresh parses earliest allowed Unix timestamp");
if (OperatingSystem.IsWindows())
{
    var credentialDir = Path.Combine(Path.GetTempPath(), $"scryer-credentials-{Guid.NewGuid():N}");
    try
    {
        var credentialStore = new ChatGptWindowsCredentialStore(credentialDir);
        var providerSettings = new ProviderConfigurationStore(credentialDir);
        using var providerLease = providerSettings.AcquireLease();
        var firstHost = credentialStore.GetOrCreateHostId();
        Check(firstHost.StartsWith("urn:uuid:") && firstHost == credentialStore.GetOrCreateHostId(),
            "GPT-22 local host identity persists between sign-ins");
        var testTokens = new UnvalidatedChatGptTokens("sensitive-access", "sensitive-id", "sensitive-refresh", 3600, ["chatgpt.tokens.use.direct"]);
        credentialStore.SaveNew("oaiapp_example", "subject", testTokens);
        var encrypted = File.ReadAllBytes(Path.Combine(credentialDir, "chatgpt-credentials.bin"));
        Check(!System.Text.Encoding.UTF8.GetString(encrypted).Contains("sensitive-access") &&
            credentialStore.Load().AccessToken == "sensitive-access",
            "GPT-18 Windows credential store encrypts and restores tokens");
        var integratedHandler = new ChatGptIntegratedHandler();
        using var integratedClient = new HttpClient(integratedHandler);
        var integratedComposer = new ChatGptSavedComposer(credentialStore, integratedClient, "small",
            configurationStore: providerSettings, lease: providerLease);
        Check(integratedComposer.Speculate("Where?", [], [new CompositionEvidence("Title", "Heading", "Text")]) == "A moth." &&
            integratedHandler.CatalogCalls == 1 && integratedHandler.CompositionCalls == 1,
            "GPT-29 saved login composes using visible selected model");
        var unknownModelRejected = false;
        try { new ChatGptSavedComposer(credentialStore, integratedClient, "unknown", configurationStore: providerSettings, lease: providerLease).Speculate("Where?", [], [new CompositionEvidence("Title", "Heading", "Text")]); }
        catch (ScryException) { unknownModelRejected = true; }
        Check(unknownModelRejected && integratedHandler.CompositionCalls == 1,
            "GPT-30 unavailable model does not trigger composition");
        var overwriteRejected = false;
        try { credentialStore.SaveNew("other", "other", testTokens); } catch (IOException) { overwriteRejected = true; }
        Check(overwriteRejected && credentialStore.Load().ClientId == "oaiapp_example",
            "GPT-19 Windows credential store does not replace existing login");
        var refreshHandler = new ChatGptRefreshHandler();
        using var refreshClient = new HttpClient(refreshHandler);
        var stillFresh = ChatGptTokenRefresh.EnsureFreshAsync(credentialStore, providerSettings, providerLease, refreshClient,
            DateTimeOffset.UtcNow, CancellationToken.None).GetAwaiter().GetResult();
        Check(stillFresh.AccessToken == "sensitive-access" && refreshHandler.Body.Length == 0,
            "GPT-25 unexpired access token does not trigger refresh");
        var almostExpired = ChatGptTokenRefresh.EnsureFreshAsync(credentialStore, providerSettings, providerLease, refreshClient,
            credentialStore.Load().SavedAt.AddSeconds(credentialStore.Load().ExpiresIn).AddSeconds(-30),
            CancellationToken.None).GetAwaiter().GetResult();
        Check(almostExpired.AccessToken == "sensitive-access" && refreshHandler.Body.Length == 0,
            "GPT-28 unknown refresh time waits until expiration");
        var delayedDir = Path.Combine(credentialDir, "delayed");
        var delayedStore = new ChatGptWindowsCredentialStore(delayedDir);
        var delayedSettings = new ProviderConfigurationStore(delayedDir);
        using var delayedLease = delayedSettings.AcquireLease();
        var allowedAt = DateTimeOffset.UtcNow.AddMinutes(58);
        delayedStore.SaveNew("oaiapp_delayed", "subject",
            new UnvalidatedChatGptTokens("access", "id", "refresh", 3600, ["chatgpt.tokens.use.direct"], allowedAt));
        var delayed = ChatGptTokenRefresh.EnsureFreshAsync(delayedStore, delayedSettings, delayedLease, refreshClient,
            allowedAt.AddMinutes(-1), CancellationToken.None).GetAwaiter().GetResult();
        Check(delayed.AccessToken == "access" && refreshHandler.Body.Length == 0 &&
            delayedStore.Load().EarliestRefreshAt == allowedAt,
            "GPT-28 stored earliest refresh time prevents early rotation");
        var fresh = ChatGptTokenRefresh.EnsureFreshAsync(credentialStore, providerSettings, providerLease, refreshClient,
            DateTimeOffset.UtcNow.AddHours(2), CancellationToken.None).GetAwaiter().GetResult();
        var refreshForm = System.Web.HttpUtility.ParseQueryString(refreshHandler.Body);
        Check(fresh.AccessToken == "new-access" && credentialStore.Load().RefreshToken == "new-refresh" &&
            refreshForm["grant_type"] == "refresh_token" && refreshForm["client_id"] == "oaiapp_example" &&
            refreshForm["refresh_token"] == "sensitive-refresh" &&
            refreshForm["resource"] == "https://api.openai.com/v1" && refreshForm["scope"] is null,
            "GPT-25 refresh persists rotating tokens with issued client");
        refreshHandler.StatusCode = System.Net.HttpStatusCode.BadRequest;
        var refreshRejected = false;
        try { ChatGptTokenRefresh.EnsureFreshAsync(credentialStore, providerSettings, providerLease, refreshClient,
            DateTimeOffset.UtcNow.AddHours(2), CancellationToken.None).GetAwaiter().GetResult(); }
        catch (ScryException e) { refreshRejected = !e.Message.Contains("new-refresh"); }
        Check(refreshRejected && credentialStore.Load().RefreshToken == "new-refresh" && providerSettings.RecoveryRequired,
            "GPT-26 refresh failure preserves stored credentials without exposing secrets");
        refreshHandler.Response = """{"error":"invalid_grant","error_description":"sensitive-refresh"}""";
        refreshHandler.RequestId = "req_refresh123";
        var terminalDir = Path.Combine(credentialDir, "terminal");
        var terminalStore = new ChatGptWindowsCredentialStore(terminalDir);
        var terminalSettings = new ProviderConfigurationStore(terminalDir);
        using var terminalLease = terminalSettings.AcquireLease();
        terminalStore.SaveNew("oaiapp_example", "subject", testTokens);
        var terminalRefresh = "";
        try { ChatGptTokenRefresh.EnsureFreshAsync(terminalStore, terminalSettings, terminalLease, refreshClient,
            DateTimeOffset.UtcNow.AddHours(2), CancellationToken.None).GetAwaiter().GetResult(); }
        catch (ScryException e) { terminalRefresh = e.Message; }
        Check(terminalRefresh.Contains("--chatgpt-login") && terminalRefresh.Contains("HTTP 400") &&
            terminalRefresh.Contains("req_refresh123") && !terminalRefresh.Contains("sensitive-refresh") && terminalSettings.RecoveryRequired,
            "GPT-36 terminal refresh errors direct user to reauthorize");
        var concurrentDir = Path.Combine(credentialDir, "concurrent");
        var concurrentStore = new ChatGptWindowsCredentialStore(concurrentDir);
        var concurrentSettings = new ProviderConfigurationStore(concurrentDir);
        using var concurrentLease = concurrentSettings.AcquireLease();
        concurrentStore.SaveNew("oaiapp_example", "subject", testTokens);
        using var heldLock = concurrentStore.AcquireRefreshLock();
        var simultaneousRejected = false;
        try { ChatGptTokenRefresh.EnsureFreshAsync(concurrentStore, concurrentSettings, concurrentLease, refreshClient,
            DateTimeOffset.UtcNow.AddHours(2), CancellationToken.None).GetAwaiter().GetResult(); }
        catch (ScryException) { simultaneousRejected = true; }
        Check(simultaneousRejected && !concurrentSettings.RecoveryRequired, "GPT-27 concurrent refresh cannot reuse rotating token");
        var signOutDir = Path.Combine(credentialDir, "signout");
        var signOutStore = new ChatGptWindowsCredentialStore(signOutDir);
        signOutStore.SaveNew("oaiapp_example", "subject", testTokens);
        var revokeHandler = new ChatGptRevokeHandler();
        using var revokeClient = new HttpClient(revokeHandler);
        ChatGptSignOut.RevokeAsync(signOutStore, revokeClient, CancellationToken.None).GetAwaiter().GetResult();
        var revokeForm = System.Web.HttpUtility.ParseQueryString(revokeHandler.Body);
        var signedOut = signOutStore.Load();
        Check(revokeHandler.Uri == "https://auth.openai.com/api/accounts/oauth/revoke" &&
            revokeForm["token"] == "sensitive-refresh" && revokeForm["token_type_hint"] == "refresh_token" &&
            revokeForm["client_id"] == "oaiapp_example" && signedOut.ClientId == "oaiapp_example" &&
            signedOut.Subject == "subject" && signedOut.RefreshToken == "" && signedOut.AccessToken == "" && signedOut.IdToken == "",
            "GPT-34 sign-out revokes tokens and retains registration");
        var failedSignOutDir = Path.Combine(credentialDir, "failed-signout");
        var failedSignOutStore = new ChatGptWindowsCredentialStore(failedSignOutDir);
        failedSignOutStore.SaveNew("oaiapp_example", "subject", testTokens);
        revokeHandler.StatusCode = System.Net.HttpStatusCode.ServiceUnavailable;
        var revokeFailed = false;
        try { ChatGptSignOut.RevokeAsync(failedSignOutStore, revokeClient, CancellationToken.None).GetAwaiter().GetResult(); }
        catch (ScryException e) { revokeFailed = !e.Message.Contains("sensitive-refresh"); }
        Check(revokeFailed && failedSignOutStore.Load().RefreshToken == "sensitive-refresh",
            "GPT-35 failed revocation retains tokens for retry");
    }
    finally { if (Directory.Exists(credentialDir)) Directory.Delete(credentialDir, true); }
}
using (var signingKey = System.Security.Cryptography.RSA.Create(2048))
using (var wrongKey = System.Security.Cryptography.RSA.Create(2048))
{
    var jwt = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
    string Token(System.Security.Cryptography.RSA key, string issuer, string audience, string nonce, DateTime expires)
    {
        var descriptor = new Microsoft.IdentityModel.Tokens.SecurityTokenDescriptor
        {
            Issuer = issuer, Audience = audience, Expires = expires, NotBefore = expires.AddMinutes(-10),
            IssuedAt = expires.AddMinutes(-10),
            Subject = new System.Security.Claims.ClaimsIdentity([
                new System.Security.Claims.Claim("sub", "test-subject"),
                new System.Security.Claims.Claim("nonce", nonce)]),
            SigningCredentials = new Microsoft.IdentityModel.Tokens.SigningCredentials(
                new Microsoft.IdentityModel.Tokens.RsaSecurityKey(key) { KeyId = "test-key" },
                Microsoft.IdentityModel.Tokens.SecurityAlgorithms.RsaSha256)
        };
        return jwt.WriteToken(jwt.CreateToken(descriptor));
    }
    var keyParameters = signingKey.ExportParameters(false);
    var jwks = System.Text.Json.JsonSerializer.Serialize(new
    {
        keys = new[] { new {
            kty = "RSA", kid = "test-key", use = "sig", alg = "RS256",
            n = Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode(keyParameters.Modulus),
            e = Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode(keyParameters.Exponent)
        } }
    });
    string GoodToken() => Token(signingKey, "https://auth.openai.com", "oaiapp_example", authAttempt.Nonce, DateTime.UtcNow.AddMinutes(5));
    Check(ChatGptIdentityValidator.Validate(GoodToken(), jwks, "oaiapp_example", authAttempt.Nonce) == "test-subject",
        "GPT-12 identity validates signature issuer audience expiry and nonce");
    bool Rejected(string value, string audience = "oaiapp_example", string? nonce = null)
    {
        try { ChatGptIdentityValidator.Validate(value, jwks, audience, nonce ?? authAttempt.Nonce); return false; }
        catch (InvalidOperationException) { return true; }
    }
    Check(Rejected(Token(wrongKey, "https://auth.openai.com", "oaiapp_example", authAttempt.Nonce, DateTime.UtcNow.AddMinutes(5))) &&
        Rejected(Token(signingKey, "https://wrong.example", "oaiapp_example", authAttempt.Nonce, DateTime.UtcNow.AddMinutes(5))) &&
        Rejected(GoodToken(), "other-client") && Rejected(GoodToken(), nonce: "wrong-nonce") &&
        Rejected(Token(signingKey, "https://auth.openai.com", "oaiapp_example", authAttempt.Nonce, DateTime.UtcNow.AddMinutes(-5))),
        "GPT-13 identity rejects forged or mismatched tokens");
    var jwksHandler = new ChatGptJwksHandler { Response = jwks };
    using var jwksClient = new HttpClient(jwksHandler);
    var tokenSet = new UnvalidatedChatGptTokens("access", GoodToken(), "refresh", 3600, ["chatgpt.tokens.use.direct"]);
    var identity = ChatGptIdentityKeys.VerifyAsync(jwksClient, tokenSet, callback, authAttempt, CancellationToken.None).GetAwaiter().GetResult();
    Check(identity == "test-subject" && jwksHandler.Uri == "https://auth.openai.com/.well-known/jwks.json",
        "GPT-14 identity uses fixed OpenAI signing-key endpoint");
    jwksHandler.StatusCode = System.Net.HttpStatusCode.Found;
    var rejectedKeyRedirect = false;
    try { ChatGptIdentityKeys.VerifyAsync(jwksClient, tokenSet, callback, authAttempt, CancellationToken.None).GetAwaiter().GetResult(); }
    catch (InvalidOperationException) { rejectedKeyRedirect = true; }
    Check(rejectedKeyRedirect, "GPT-15 signing-key retrieval rejects redirects");
    jwksHandler.StatusCode = System.Net.HttpStatusCode.OK;
    jwksHandler.Response = new string('x', 262145);
    var rejectedLargeKeys = false;
    try { ChatGptIdentityKeys.VerifyAsync(jwksClient, tokenSet, callback, authAttempt, CancellationToken.None).GetAwaiter().GetResult(); }
    catch (InvalidOperationException) { rejectedLargeKeys = true; }
    Check(rejectedLargeKeys, "GPT-15 signing-key retrieval bounds response");
    if (OperatingSystem.IsWindows())
    {
        var loginDir = Path.Combine(Path.GetTempPath(), $"scryer-login-{Guid.NewGuid():N}");
        try
        {
            var loginStore = new ChatGptWindowsCredentialStore(loginDir);
            var flowTokens = new ChatGptTokenHandler
            {
                Response = System.Text.Json.JsonSerializer.Serialize(new {
                    access_token = "flow-access", id_token = GoodToken(), refresh_token = "flow-refresh",
                    token_type = "Bearer", expires_in = 3600, scope = "openid chatgpt.tokens.use.direct"
                })
            };
            using var flowTokenClient = new HttpClient(flowTokens);
            jwksHandler.Response = jwks;
            ChatGptLoginFlow.CompleteAsync(authAttempt, callback, flowTokenClient, jwksClient, loginStore, CancellationToken.None).GetAwaiter().GetResult();
            Check(loginStore.Load().Subject == "test-subject" && loginStore.Load().AccessToken == "flow-access",
                "GPT-20 verified login is saved after code exchange");
            var badDir = Path.Combine(loginDir, "bad");
            var badStore = new ChatGptWindowsCredentialStore(badDir);
            jwksHandler.Response = "{\"keys\":[]}";
            var invalidIdentityRejected = false;
            try { ChatGptLoginFlow.CompleteAsync(authAttempt, callback, flowTokenClient, jwksClient, badStore, CancellationToken.None).GetAwaiter().GetResult(); }
            catch (InvalidOperationException) { invalidIdentityRejected = true; }
            Check(invalidIdentityRejected && !File.Exists(Path.Combine(badDir, "chatgpt-credentials.bin")),
                "GPT-21 invalid identity is not saved");
            jwksHandler.Response = jwks;
            var previous = loginStore.Load();
            ChatGptLoginFlow.CompleteAsync(authAttempt, callback, flowTokenClient, jwksClient, loginStore,
                CancellationToken.None, previous).GetAwaiter().GetResult();
            Check(loginStore.Load().Subject == "test-subject", "GPT-33 reauthorization replaces matching identity");
            var mismatchDir = Path.Combine(loginDir, "mismatch");
            var mismatchStore = new ChatGptWindowsCredentialStore(mismatchDir);
            mismatchStore.SaveNew("oaiapp_example", "different-subject",
                new UnvalidatedChatGptTokens("old-access", "old-id", "old-refresh", 3600, ["chatgpt.tokens.use.direct"]));
            var wrongIdentityRejected = false;
            try { ChatGptLoginFlow.CompleteAsync(authAttempt, callback, flowTokenClient, jwksClient, mismatchStore,
                CancellationToken.None, mismatchStore.Load()).GetAwaiter().GetResult(); }
            catch (InvalidOperationException) { wrongIdentityRejected = true; }
            Check(wrongIdentityRejected && mismatchStore.Load().Subject == "different-subject",
                "GPT-33 reauthorization cannot replace a different identity");
        }
        finally { if (Directory.Exists(loginDir)) Directory.Delete(loginDir, true); }
    }
}
var gptHandler = new ChatGptHandler();
var gptComposer = new ChatGptComposer("test-token", "test-model", new HttpClient(gptHandler));
Check(gptComposer.Speculate("Where?", [], [new CompositionEvidence("Title", "Heading", "Text")]) == "A moth." &&
    gptHandler.Uri == "https://api.openai.com/v1/responses" &&
    gptHandler.Authorization == "Bearer test-token" && gptHandler.Body.Contains("\"store\":false"),
    "GPT-05 composer sends scoped request and validates completed response");
gptHandler.Entry = "{\"entry\":\"bad\",\"evidence_ids\":[2]}";
var badGptEvidenceRejected = false;
try { gptComposer.Speculate("Where?", [], [new CompositionEvidence("Title", "Heading", "Text")]); }
catch (ScryException) { badGptEvidenceRejected = true; }
Check(badGptEvidenceRejected, "GPT-06 composer rejects fabricated evidence IDs");
gptHandler.StatusCode = System.Net.HttpStatusCode.Unauthorized;
var gptHttpFailure = false;
try { gptComposer.Speculate("Where?", [], [new CompositionEvidence("Title", "Heading", "Text")]); }
catch (ScryException e) { gptHttpFailure = !e.Message.Contains("test-token"); }
Check(gptHttpFailure, "GPT-06 composer handles provider errors without exposing credentials");
gptHandler.StatusCode = System.Net.HttpStatusCode.Forbidden;
gptHandler.ErrorBody = """{"error":{"code":"subscription_sharing_user_not_eligible","message":"secret-provider-data"}}""";
gptHandler.RequestId = "req_test123";
var eligibilityError = "";
try { gptComposer.Speculate("Where?", [], [new CompositionEvidence("Title", "Heading", "Text")]); }
catch (ScryException e) { eligibilityError = e.Message; }
Check(eligibilityError.Contains("not eligible") && eligibilityError.Contains("req_test123") &&
    eligibilityError.Contains("HTTP 403") && !eligibilityError.Contains("secret-provider-data"),
    "GPT-39 HTTP provider errors use safe eligibility guidance");
using (var gptRequest = System.Text.Json.JsonDocument.Parse(ChatGptCompositionRequest.Create(
    "example-model", "test instructions", "Where?", [new CompositionEvidence("Title", "Heading", "Text")])))
{
    var root = gptRequest.RootElement;
    var payload = root.GetProperty("input")[0].GetProperty("content").GetString()!;
    Check(root.GetProperty("model").GetString() == "example-model" &&
        root.GetProperty("store").ValueKind == System.Text.Json.JsonValueKind.False &&
        root.GetProperty("stream").ValueKind == System.Text.Json.JsonValueKind.True &&
        !root.TryGetProperty("max_output_tokens", out _) &&
        root.GetProperty("instructions").GetString()!.StartsWith("test instructions") &&
        root.GetProperty("text").GetProperty("format").GetProperty("type").GetString() == "json_schema" &&
        payload.Contains("Where?") && payload.Contains("Title") && payload.Contains("Text"),
        "GPT-04 request uses preview fields and projected evidence");
}
var missingGptModelRejected = false;
try { ChatGptCompositionRequest.Create(" ", "instructions", "inquiry", []); }
catch (ArgumentException) { missingGptModelRejected = true; }
Check(missingGptModelRejected, "GPT-04 request requires an explicit model");
var completedStream = "event: response.output_text.delta\ndata: {\"type\":\"response.output_text.delta\",\"delta\":\"hello\"}\n\nevent: response.completed\ndata: {\"type\":\"response.completed\"}\n\n";
Check(ChatGptResponseStream.Read(new StringReader(completedStream)) == "hello",
    "GPT-01 streamed text is accepted only on completion");
var interruptedStreamRejected = false;
try { ChatGptResponseStream.Read(new StringReader("data: {\"type\":\"response.output_text.delta\",\"delta\":\"partial\"}\n\n")); }
catch (ScryException) { interruptedStreamRejected = true; }
Check(interruptedStreamRejected, "GPT-02 interrupted streams fail closed");
var failedStreamRejected = false;
try { ChatGptResponseStream.Read(new StringReader("data: {\"type\":\"response.failed\"}\n\n")); }
catch (ScryException) { failedStreamRejected = true; }
Check(failedStreamRejected, "GPT-02 failed streams fail closed");
var planLimitMessage = "";
try { ChatGptResponseStream.Read(new StringReader("data: {\"type\":\"response.failed\",\"response\":{\"error\":{\"code\":\"subscription_sharing_usage_limit_exceeded\"}}}\n\n")); }
catch (ScryException e) { planLimitMessage = e.Message; }
Check(planLimitMessage.Contains("https://chatgpt.com/settings/usage"),
    "GPT-37 plan usage limit points to account usage");
var streamedDetails = "";
try { ChatGptResponseStream.ReadAsync(new StringReader("data: {\"type\":\"response.failed\",\"response\":{\"error\":{\"code\":\"subscription_sharing_unsupported_capability\",\"param\":\"model\"}}}\n\n"),
    CancellationToken.None, "req_test123").GetAwaiter().GetResult(); }
catch (ScryException e) { streamedDetails = e.Message; }
Check(streamedDetails.Contains("req_test123") && streamedDetails.Contains("parameter: model") &&
    streamedDetails.Contains("subscription_sharing_unsupported_capability"),
    "GPT-41 streamed errors retain safe request context");
var oversizedStreamRejected = false;
try { ChatGptResponseStream.Read(new StringReader("data: " + new string('x', 70000) + "\n\n")); }
catch (ScryException) { oversizedStreamRejected = true; }
Check(oversizedStreamRejected, "GPT-03 streamed events are bounded");
new Shell(modelTrace, new ModelReportingParser(), new StubLookup()).Execute("anything");
Check(modelTrace.ToString().Contains("[model: test/adapter]"),
    "A-07 parser model trace works through an adapter-independent contract");
var routerAttempt = new OpenRouterLoginAttempt(1475);
var routerAttempt2 = new OpenRouterLoginAttempt(1475);
Check(routerAttempt.State != routerAttempt2.State && routerAttempt.Verifier != routerAttempt2.Verifier &&
    routerAttempt.AuthorizationUri.Host == "openrouter.ai" &&
    !routerAttempt.AuthorizationUri.AbsoluteUri.Contains(routerAttempt.Verifier),
    "OpenRouter login uses fresh state and private PKCE verifier");
Check(routerAttempt.ValidateCallback($"?state={routerAttempt.State}&code=example") == "example",
    "OpenRouter login accepts matching callback");
var routerCallbackRejected = false;
try { routerAttempt.ValidateCallback("?state=wrong&code=example"); }
catch (InvalidOperationException) { routerCallbackRejected = true; }
Check(routerCallbackRejected, "OpenRouter login rejects mismatched callback");
var routerHandler = new OpenRouterExchangeHandler();
var routerKey = OpenRouterLogin.ExchangeAsync(new HttpClient(routerHandler), routerAttempt, "example",
    CancellationToken.None).GetAwaiter().GetResult();
Check(routerKey == "test-secret-key" && routerHandler.Body.Contains(routerAttempt.Verifier) &&
    routerHandler.Uri == "https://openrouter.ai/api/v1/auth/keys",
    "OpenRouter login exchanges callback with PKCE");
if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS())
{
    var existingStore = new ExistingOpenRouterKeyStore();
    var loginError = new StringWriter();
    var connected = OpenRouterLogin.ConnectAsync(existingStore, new StringWriter(), loginError).GetAwaiter().GetResult();
    Check(!connected && existingStore.SaveCalls == 0 && loginError.ToString().Contains("already saved"),
        "OpenRouter login preserves an existing key through the storage interface");
}
if (!OperatingSystem.IsMacOS())
{
    var rejectedMacStore = false;
    try { _ = new OpenRouterMacKeyStore().HasKey; }
    catch (PlatformNotSupportedException) { rejectedMacStore = true; }
    Check(rejectedMacStore, "macOS keychain store rejects unsupported platforms");
}
var connectionOutput = new StringWriter();
var connectionCalls = new List<string>();
var connectionShell = new Shell(connectionOutput, new RecordingParser(), new StubLookup(), providerConnection: (action, provider, forget) =>
{
    connectionCalls.Add($"{action}:{provider}:{forget}");
    return "Connection updated.";
});
connectionShell.Execute("disconnect --bad");
Check(connectionCalls.Count == 0 && connectionOutput.ToString().Contains("Use connect"),
    "provider settings reject retired commands without dispatch");
connectionShell.Execute("connect --bad");
new Shell(connectionOutput, null, new StubLookup()).Execute("connect chatgpt");
Check(!connectionOutput.ToString().Contains("Connecting to Aethernet..."),
    "connection message is omitted for invalid or unavailable connect");
connectionShell.Execute("disconnect openrouter --forget");
connectionShell.Execute("connect chatgpt");
connectionShell.Execute("connect");
Check(connectionCalls.SequenceEqual(["menu::False"]) &&
    connectionOutput.ToString().Contains("Connection updated."),
    "provider settings open only with bare connect");
var menuCalls = new List<string>();
string MenuAction(string action, string provider, bool forget) { menuCalls.Add($"{action}:{provider}:{forget}"); return "done"; }
var menuOutput = new StringWriter();
ProviderMenu.Run(new StringReader("1\n"), menuOutput, "chatgpt", "test-model", "openrouter/free", MenuAction);
ProviderMenu.Run(new StringReader("4\n"), menuOutput, null, "test-model", "openrouter/free", MenuAction);
ProviderMenu.Run(new StringReader("5\nn\n"), menuOutput, null, null, "openrouter/free", MenuAction);
ProviderMenu.Run(new StringReader("6\ny\n"), menuOutput, null, null, "openrouter/free", MenuAction);
ProviderMenu.Run(new StringReader("bad\n"), menuOutput, null, null, "openrouter/free", MenuAction);
Check(menuCalls.SequenceEqual(["offline::False", "model:chatgpt:False", "disconnect:chatgpt:True"]) &&
    menuOutput.ToString().Contains("network revocation") && menuOutput.ToString().Contains("OpenRouter streaming is not implemented"),
    "provider menu dispatches choices and requires credential removal consent");
var mutableComposer = new OpenRouterComposer("previous-key", new HttpClient(new FakeHandler()));
mutableComposer.ApiKey = null;
var disconnectedRejected = false;
try { mutableComposer.Decide(new("question", [], [])); }
catch (ScryException e) { disconnectedRejected = e.Message.Contains("connect"); }
Check(disconnectedRejected, "disconnected composer requires reconnection before a request");
var selected = new SelectedComposer();
var noProviderRejected = false;
try { selected.Decide(new("question", [], [])); }
catch (ScryException e) { noProviderRejected = e.Message.Contains("unavailable"); }
Check(noProviderRejected, "disconnected selection does not silently fall back");
var selectionDir = Path.Combine(Path.GetTempPath(), $"scryer-selection-{Guid.NewGuid():N}");
try
{
    var selections = new ProviderSelectionStore(selectionDir);
    Check(selections.Load().Provider == "openrouter", "provider selection defaults to OpenRouter");
    selections.Save(new(null, "model-a"));
    Check(selections.Load() == new ProviderSelection(null, "model-a"), "disconnected provider selection persists");
    selections.Save(new("chatgpt", "model-a"));
    Check(selections.Load() == new ProviderSelection("chatgpt", "model-a"), "selected provider and model persist");
}
finally { if (Directory.Exists(selectionDir)) Directory.Delete(selectionDir, true); }
if (OperatingSystem.IsWindows())
{
    var routerDir = Path.Combine(Path.GetTempPath(), $"scryer-router-{Guid.NewGuid():N}");
    try
    {
        var routerStore = new OpenRouterWindowsKeyStore(routerDir);
        routerStore.SaveNew(routerKey);
        var duplicateRejected = false;
        try { routerStore.SaveNew("replacement"); } catch (IOException) { duplicateRejected = true; }
        Check(routerStore.Load() == routerKey && duplicateRejected &&
            !System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(routerDir, "openrouter-key.bin"))).Contains(routerKey),
            "OpenRouter key is encrypted and existing key is not replaced");
        Check(routerStore.Delete() && !routerStore.HasKey && !routerStore.Delete(),
            "OpenRouter disconnect removes saved key and handles absence");
    }
    finally { if (Directory.Exists(routerDir)) Directory.Delete(routerDir, true); }
}
Console.WriteLine($"{checks} checks passed.");

sealed class TypedTwoCallHandler(bool chat) : HttpMessageHandler
{
    public List<string> Bodies { get; } = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Bodies.Add(await request.Content!.ReadAsStringAsync(token));
        var result = Bodies.Count == 1 ? """{"handles":["c3","c2"]}""" :
            """{"entry":"A concise answer.","evidence_ids":[1,2],"sufficient_evidence":true}""";
        var body = chat
            ? $"data: {System.Text.Json.JsonSerializer.Serialize(new { type = "response.output_text.delta", delta = result })}\n\ndata: {{\"type\":\"response.completed\"}}\n\n"
            : System.Text.Json.JsonSerializer.Serialize(new { choices = new[] { new { message = new { content = result } } } });
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) };
    }
}

sealed class RecordOracleTestSearch(KnowledgeSection record) : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string query) => query == "known" ? [new(record, 1, [])] : [];
}

sealed class TestOracle : IOracleComposer
{
    public int Calls;
    public bool Fail;
    public OfflineOraclePacket.Packet? Packet;
    public IReadOnlyList<SessionExchange> History = [];
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history)
    { History = history; return Oracle(packet); }
    public string Oracle(OfflineOraclePacket.Packet packet)
    {
        Calls++;
        Packet = packet;
        if (Fail) throw new ScryException("Oracle test failure.");
        return "Synthetic oracle answer.";
    }
}

sealed class ExistingOpenRouterKeyStore : IOpenRouterKeyStore
{
    public bool HasKey => true;
    public int SaveCalls { get; private set; }
    public void SaveNew(string key) => SaveCalls++;
    public string Load() => "existing";
    public bool Delete() => true;
}

sealed class OpenRouterExchangeHandler : HttpMessageHandler
{
    public string Body { get; private set; } = "";
    public string Uri { get; private set; } = "";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Uri = request.RequestUri!.AbsoluteUri;
        Body = await request.Content!.ReadAsStringAsync(cancellationToken);
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) {
            Content = new StringContent("""{"key":"test-secret-key"}""")
        };
    }
}

static class CliProcess
{
    public static (int ExitCode, string Output, string Error) Run(params string[] arguments) =>
        RunWithInput("", arguments);

    public static (int ExitCode, string Output, string Error) RunWithInput(string input, params string[] arguments)
    {
        var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "opencode",
            "cli-characterization-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
        var info = new System.Diagnostics.ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false
        };
        info.Environment.Remove("OPENROUTER_API_KEY");
        info.Environment.Remove("SCRYER_DIAGNOSTICS");
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var host = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../Scryer.CliOfflineHost/bin",
            configuration, "net10.0/Scryer.CliOfflineHost.dll"));
        info.ArgumentList.Add(host);
        info.ArgumentList.Add(root);
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = System.Diagnostics.Process.Start(info)!;
        process.StandardInput.Write(input);
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var stderr = error.GetAwaiter().GetResult();
        if (stderr.Contains("OFFLINE TEST FAILURE", StringComparison.Ordinal))
            throw new Exception("The offline CLI attempted a provider request.");
        return (process.ExitCode, output.GetAwaiter().GetResult(), stderr);
        }
        finally { Directory.Delete(root, true); }
    }
}

sealed class RecordingParser : IIntentParser
{
    public int Calls { get; private set; }
    public CommandRequest? Parse(string input)
    {
        Calls++;
        return input switch
        {
            "hellp" => new("help", ""),
            "what is a lipend" => new("scry", input),
            _ => null
        };
    }
}

sealed class EmptyGraph : IEdgeWalkGraph
{
    public bool HasCompleteEdges => true;
    public IReadOnlyList<EdgeWalkLink> GetAllEdges(string path) => [];
    public CompositionEvidence GetArticle(string path) => throw new Exception("Unexpected article read");
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path) => [];
}

sealed class TestGraph(SqliteKnowledgeSearch search) : IEdgeWalkGraph
{
    public CompositionEvidence GetArticle(string path) => search.GetArticle(path);
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path) => search.GetEdges(path);
    public string? GetArticleId(string path) => search.GetArticleId(path);
}

sealed class BeaconScryParser : IIntentParser
{
    public CommandRequest? Parse(string input) => new("scry", "Beacon");
}

sealed class ScriptedStartSelector(Func<StartSelectionRequest, IReadOnlyList<string>> decide) : IStartSelector
{
    public StartSelectionRequest? Request { get; private set; }
    public IReadOnlyList<string> Select(StartSelectionRequest request)
    {
        Request = request;
        return decide(request);
    }
}

sealed class ExperimentalComposer : IEntryComposer, ISingleScryComposer, ITwoCallSelector
{
    public bool EmptyUnmatched { get; init; }
    public int SingleCalls { get; private set; }
    public int SelectCalls { get; private set; }
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public IReadOnlyList<CompositionEvidence> WalkEvidence { get; private set; } = [];
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) { SelectCalls++; return EmptyUnmatched && request.Inquiry == "unmatched" ? [] : [request.Candidates[0].Handle]; }
    public IReadOnlyList<string> Select(StartSelectionRequest request) { SelectCalls++; return [request.Candidates[0].Handle]; }
    public EdgeWalkResponse Decide(EdgeWalkRequest request) { WalkEvidence = request.Evidence; return new(null, "A short answer.", [1], true); }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    { SingleCalls++; Evidence = evidence; return new("A short answer.", [1], true); }
}

sealed class FlatDefaultTestSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
        [new(new("id", "Title", "Heading", "Evidence", "path", ["Alias"], []), 1, [])];
}

sealed class FlatDefaultComposer : IEntryComposer, ISingleScryComposer, ITwoCallSelector
{
    public int SingleCalls { get; private set; }
    public int SelectCalls { get; private set; }
    public int LegacyCalls { get; private set; }
    public IReadOnlyList<string>? Choices { get; set; }
    public TwoCallRequest? Request { get; private set; }
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    { SelectCalls++; Request = request; return Choices ?? [request.Candidates[0].Handle]; }
    public IReadOnlyList<string> Select(StartSelectionRequest request) { LegacyCalls++; return [request.Candidates[0].Handle]; }
    public EdgeWalkResponse Decide(EdgeWalkRequest request)
    { LegacyCalls++; return new(null, "A short answer.", [1], true); }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    { SingleCalls++; Evidence = evidence; return new("A short answer.", [1], true); }
}

sealed class AliasHopGraph : IEdgeWalkGraph
{
    public CompositionEvidence GetArticle(string path) => new("Harbor", "(full article)", "Harbor evidence.");
    public string[] GetAliases(string path) => ["Harbor Alias"];
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path) =>
        [new("Beacon.md", "Harbor.md", "Beacon", "near", "Harbor")];
}

sealed class AliasHopComposer : IEntryComposer
{
    private int calls;
    public IReadOnlyList<CompositionEvidence> LastEvidence { get; private set; } = [];
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [request.Candidates[0].Handle];
    public EdgeWalkResponse Decide(EdgeWalkRequest request)
    {
        LastEvidence = request.Evidence;
        return ++calls == 1 ? new(request.Offers[0].Handle, null, [], null) : new(null, "A short answer.", [1], true);
    }
}

sealed class SelectingWalkComposer : IEntryComposer, IEdgeWalkComposer, IStartSelector, ITwoCallSelector, ISingleScryComposer
{
    public int SelectionCalls { get; private set; }
    public int WalkCalls { get; private set; }
    public string? StartInquiry { get; private set; }
    public EdgeWalkRequest? FirstWalk { get; private set; }
    public IReadOnlyList<CompositionEvidence> SynthesisEvidence { get; private set; } = [];
    public bool Empty { get; set; }
    public bool Invalid { get; set; }
    public bool Sufficient { get; set; } = true;
    public string Reply { get; set; } = "A short answer.";
    public string? SelectedHandle { get; set; }
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        SelectionCalls++;
        StartInquiry = request.Inquiry;
        return Invalid ? ["unoffered"] : Empty ? [] : [SelectedHandle ?? request.Candidates[0].Handle];
    }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    {
        WalkCalls++;
        SynthesisEvidence = evidence;
        return new(Reply, [1], Sufficient);
    }
    public IReadOnlyList<string> Select(StartSelectionRequest request)
    {
        SelectionCalls++;
        StartInquiry = request.Inquiry;
        return Invalid ? ["unoffered"] : Empty ? [] : [SelectedHandle ?? request.Candidates[0].Handle];
    }
    public EdgeWalkResponse Decide(EdgeWalkRequest request)
    {
        WalkCalls++;
        FirstWalk = request;
        return new(null, Reply, [1], Sufficient);
    }
}

sealed class ScriptedResearchComposer : IEntryComposer, IEdgeWalkComposer, IStartSelector, ITwoCallSelector, ISingleScryComposer
{
    public int Calls { get; private set; }
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => [request.Candidates[0].Handle];
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    { Calls++; return new("A concise answer.", [1], true); }
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [request.Candidates[0].Handle];
    public EdgeWalkResponse Decide(EdgeWalkRequest request)
    {
        Calls++;
        return Calls == 1 && request.Offers.Count > 0
            ? new(request.Offers[0].Handle, null, [], null)
            : new(null, "A concise answer.", [1], true);
    }
}

sealed class RecordingLookup : ILookup
{
    public string? Task { get; private set; }
    public string Lookup(string inquiry)
    {
        Task = inquiry;
        return "[Test lookup]";
    }
}
sealed class RetiredWordScryParser : IIntentParser
{
    public CommandRequest? Parse(string input) => new("scry", "--one-call");
}

sealed class QualificationLookup : IScryOutcomeLookup, IApocryphaNeighbors
{
    public ApocryphaNeighbors FetchNeighbors(IReadOnlyCollection<string> anchors) => new([], 0);
    public string Lookup(string inquiry) => "entry";
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null)
    {
        var knowledge = new LocalEvidence(new("knowledge", "", "knowledge"), "knowledge");
        var record = new LocalEvidence(new("record", "", "secret"), "record") { IsPrimaryRecord = true };
        return inquiry switch {
            "fail" => throw new ScryException("provider failed"),
            "none" => new("no match", false, null, true, []),
            "unselected" => new("empty", false, null, false, [], EmptySelection: true),
            "empty" => new("empty", true, true, false, []),
            "reject" => new("rejected", false, true, false, [knowledge]),
            "insufficient" => new("entry", true, false, false, [knowledge]),
            "unknown" => new("entry", true, null, false, [knowledge]),
            "record" => new("entry", true, true, false, [record]),
            "mixed" => new("entry", true, true, false, [record, knowledge]),
            "many" => new("entry", true, true, false, Enumerable.Range(0, 5)
                .Select(i => new LocalEvidence(new($"k{i}", "", $"knowledge{i}"), $"k{i}")).ToArray()),
            _ => new("entry", true, true, false, [knowledge])
        };
    }
}

sealed class OmissionLookup : IScryOutcomeLookup, IApocryphaNeighbors
{
    public string Lookup(string inquiry) => "entry";
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null) =>
        new("entry", true, true, false, [new(new("title", "One-hop neighboring knowledge article (additional neighbors omitted: 999)", "anchor"), "private-path")]);
    public ApocryphaNeighbors FetchNeighbors(IReadOnlyCollection<string> anchors) => new([], 2);
}

sealed class LegacyAssessmentLookup : IAssessedLookup
{
    public string Lookup(string inquiry) => "entry";
    public string Lookup(string inquiry, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace = null) =>
        LookupWithAssessment(inquiry, trace, captureEvidence, researchTrace).Text;
    public ScryOutcome LookupWithAssessment(string inquiry, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace = null)
    {
        captureEvidence([new("title", "", "evidence")]);
        return new("entry", true);
    }
}

sealed class MixedCreativeSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => Enumerable.Range(0, 7).Select(i =>
        new SearchHit(new KnowledgeSection("", "", "", i < 4 ? "secret" : $"knowledge{i - 4}", $"{i}", [], [])
            { IsPrimaryRecord = i < 4 }, 1, [])).ToArray();
}

sealed class CountingScryParser : IIntentParser
{
    public int Calls { get; private set; }
    public CommandRequest? Parse(string input) { Calls++; return new("scry", "Beacon"); }
}

sealed class WindowEvidenceLookup : IEvidenceLookup, IScryOutcomeLookup, IApocryphaNeighbors
{
    public ApocryphaNeighbors FetchNeighbors(IReadOnlyCollection<string> anchors) => new([], 0);
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null) =>
        new("entry", true, true, false, [new(new("title", "heading", $"evidence {inquiry}"), inquiry)]);
    public string Lookup(string inquiry) => "entry";
    public string Lookup(string inquiry, Action<string> trace,
        Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace = null)
    {
        captureEvidence([new("title", "heading", $"evidence {inquiry}")]);
        return "entry";
    }
}

sealed class RecordingKnowledgeSearch(KnowledgeSection section) : IKnowledgeSearch
{
    public string? Inquiry { get; private set; }
    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        Inquiry = inquiry;
        return [new(section, 1, [])];
    }
}

sealed class RecordingSpeculation : ISpeculation
{
    public int Calls { get; private set; }
    public string? Query { get; private set; }
    public IReadOnlyList<SessionExchange> History { get; private set; } = [];
    public IReadOnlyList<CompositionEvidence> PastEvidence { get; private set; } = [];
    public bool NewSearch { get; private set; }
    public string? StartLabel { get; private set; }
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
    {
        Calls++;
        Query = query;
        History = history;
        PastEvidence = pastEvidence;
        NewSearch = newSearch;
        StartLabel = startLabel;
        return "Perhaps a connection exists.";
    }
}

sealed class FailingSpeculation : ISpeculation
{
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null) =>
        throw new ScryException("Speculation unavailable.");
}

sealed class AutoApoSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        var count = inquiry is "prior" or "prior2" ? 3 : 1;
        return Enumerable.Range(0, count).Select(i =>
        {
            var id = $"{inquiry}-{i}";
            return new SearchHit(new KnowledgeSection(id, id, "", $"evidence {id}", id, [], []), 1, []);
        }).ToArray();
    }
}

sealed class AutoSqliteEvidenceSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        var path = inquiry switch {
            "prior" => "priorquartz.md", "endpoint" => "endpointtopaz.md",
            "anchor" => "anchorzircon.md", _ => "lonelyamber.md"
        };
        var count = inquiry is "prior" or "endpoint" ? 3 : 1;
        return Enumerable.Range(0, count).Select(i => new SearchHit(
            new KnowledgeSection(path, inquiry, $"heading{i}", $"evidence {inquiry} {i}", path, [], []), 1, [])).ToArray();
    }
}

sealed class AutoApoScryComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public bool Sufficient { get; set; } = true;
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => request.Candidates.Where(c => c.Origin == "search").Take(3).Select(c => c.Handle).ToArray();
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) => new("A synthetic answer.", [1], Sufficient);
    public IReadOnlyList<string> Select(StartSelectionRequest request) => request.Candidates.Select(c => c.Handle).ToArray();
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => new(null, "A synthetic answer.", [1], Sufficient);
}

sealed class AutoApoGraph : IEdgeWalkGraph
{
    public bool HasCompleteEdges => true;
    public int ArticleReads { get; private set; }
    public bool ThrowOnArticle { get; set; }
    public bool ThrowOnRelationships { get; set; }
    public int Selections { get; private set; }
    public CompositionEvidence GetArticle(string path) { ArticleReads++; if (ThrowOnArticle) throw new InvalidOperationException("private article error"); return new(path, "", path); }
    public string? GetArticleId(string path) => path;
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path) => [];
    public IReadOnlyList<EdgeWalkLink> GetAllEdges(string path)
    {
        if (ThrowOnRelationships) throw new InvalidOperationException("private graph error");
        return path == "anchor-0"
            ? Enumerable.Range(0, 3).SelectMany(i => new[] {
                new EdgeWalkLink($"prior-{i}", path, "", "", ""),
                new EdgeWalkLink($"prior2-{i}", path, "", "", "") }).ToArray()
            : path.StartsWith("prior", StringComparison.Ordinal) ? [new(path, "anchor-0", "", "", "")] : [];
    }
    public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
    {
        Selections++;
        return anchors.SelectMany(GetAllEdges)
            .SelectMany(edge => new[] { edge.SubjectPath, edge.ObjectPath })
            .Where(candidates.Contains).ToHashSet(StringComparer.Ordinal);
    }
}

sealed class SyntheticColorLookup : IAssessedLookup, IScryOutcomeLookup, IApocryphaNeighbors
{
    public ApocryphaNeighbors FetchNeighbors(IReadOnlyCollection<string> anchors) => new([], 0);
    public int Count { get; set; } = 7;
    public bool Sufficient { get; set; } = true;
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null)
    {
        IReadOnlyList<CompositionEvidence> items = [];
        var outcome = LookupWithAssessment(inquiry, trace, e => items = e, researchTrace);
        return new(outcome.Text, true, outcome.SufficientEvidence, outcome.NoMatch, items.Select(e => new LocalEvidence(e, e.Title)).ToArray());
    }
    public string Lookup(string inquiry) => "entry";
    public string Lookup(string inquiry, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace = null)
        => LookupWithAssessment(inquiry, trace, captureEvidence, researchTrace).Text;
    public ScryOutcome LookupWithAssessment(string inquiry, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace = null)
    {
        captureEvidence(Enumerable.Range(0, Count).Select(i => new CompositionEvidence($"title{i}", "", $"text{i}"))
            .Concat(Count == 4 ? [new CompositionEvidence("title0", "", "text0")] : []).ToArray());
        return new("entry", Sufficient);
    }
}

sealed class ApocryphaFilterLookup : ILocalEvidenceLookup, IScryOutcomeLookup, IApocryphaNeighbors
{
    public ApocryphaNeighbors FetchNeighbors(IReadOnlyCollection<string> anchors)
    {
        if (ThrowOnGraph) throw new InvalidOperationException("private");
        return anchors.Contains("latest")
            ? new([new(new("neighbor", "", "incoming full"), "incoming"), new(new("neighbor", "", "outgoing full"), "outgoing")], 0)
            : new([], 0);
    }
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null)
    {
        IReadOnlyList<LocalEvidence> items = [];
        var text = LookupLocal(inquiry, trace, e => items = e, researchTrace);
        return new(text, true, true, false, items);
    }
    public bool ThrowOnGraph { get; set; }
    public string Lookup(string inquiry) => "entry";
    public string Lookup(string inquiry, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace = null)
        => LookupLocal(inquiry, trace, items => captureEvidence(items.Select(x => x.Evidence).ToArray()), researchTrace);
    public string LookupLocal(string inquiry, Action<string> trace, Action<IReadOnlyList<LocalEvidence>> captureEvidence, Action<string>? researchTrace = null)
    {
        captureEvidence(inquiry == "empty" ? [] : [new(new(inquiry, "", inquiry), inquiry == "same" ? "latest" : inquiry)]);
        return "entry";
    }
    public bool DirectlyRelated(string left, string right) =>
        ThrowOnGraph ? throw new InvalidOperationException("private") :
        (left, right) is ("incoming", "latest") or ("outgoing", "latest");
}

sealed class TypedRelationshipLookup : IScryOutcomeLookup, IEvidenceRelationships, IApocryphaNeighbors
{
    public ApocryphaNeighbors FetchNeighbors(IReadOnlyCollection<string> anchors) =>
        anchors.Contains("anchor") ? new([new(new("neighbor", "", "earlier full"), "earlier")], 0) : new([], 0);
    public int Selections { get; private set; }
    public string Lookup(string inquiry) => "entry";
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null) =>
        new("entry", true, true, false, [new(new(inquiry, "", inquiry), inquiry)]);
    public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
    {
        Selections++;
        return anchors.Contains("anchor") && candidates.Contains("earlier")
            ? new HashSet<string> { "earlier" } : new HashSet<string>();
    }
}

sealed class RejectedTypedEvidenceLookup : IScryOutcomeLookup
{
    public string Lookup(string inquiry) => "entry";
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null) =>
        new("entry", inquiry != "rejected", null, false,
            Enumerable.Range(0, 7).Select(i => new LocalEvidence(new("title", $"heading {i}", $"{inquiry} {i}"), null)).ToArray());
}

sealed class TrailOutcomeLookup : IScryOutcomeLookup
{
    public string Lookup(string inquiry) => "entry";
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null) => inquiry switch
    {
        "fail" => throw new ScryException("failure"),
        "none" => new("no match", false, null, true, []),
        "reject" => new("rejected", false, null, false, [new(new("Rejected", "bad", "secret"), "private-b")]),
        "empty" => new("empty", true, false, false, []),
        "unselected" => new("empty selection", false, null, false, [], EmptySelection: true),
        _ => new("entry", true, true, false, [new(new("Article", inquiry, "secret"), "private-a")])
    };
}

sealed class CountingSqliteGraph(SqliteKnowledgeSearch inner) : IKnowledgeSearch, IEdgeWalkGraph
{
    public bool HasCompleteEdges => true;
    public int ArticleReads { get; private set; }
    public CompositionEvidence GetApocryphaArticle(string path) { ArticleReads++; return inner.GetApocryphaArticle(path); }
    public int SearchCalls { get; private set; }
    public int RelationshipSelections { get; private set; }
    public int AllEdgeReads { get; private set; }
    public IReadOnlyList<SearchHit> Search(string inquiry) { SearchCalls++; return inner.Search(inquiry); }
    public CompositionEvidence GetArticle(string path) => inner.GetArticle(path);
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path) => inner.GetEdges(path);
    public IReadOnlyList<EdgeWalkLink> GetAllEdges(string path) { AllEdgeReads++; return inner.GetAllEdges(path); }
    public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
    {
        RelationshipSelections++;
        return inner.RelatedPaths(anchors, candidates);
    }
    public string? GetArticleId(string path) => inner.GetArticleId(path);
}

sealed class ApocryphaIntegrationScryComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    private bool follow;
    public bool FollowedEndpoint { get; private set; }
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => [request.Candidates[0].Handle];
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) =>
        new("A short fictional answer.", [1], true);
    public IReadOnlyList<string> Select(StartSelectionRequest request)
    {
        follow = request.Inquiry == "priorquartz";
        return [request.Candidates[0].Handle];
    }
    public EdgeWalkResponse Decide(EdgeWalkRequest request)
    {
        if (follow)
        {
            follow = false;
            var endpoint = request.Offers.Single(o => o.Object == "endpointtopaz");
            FollowedEndpoint = true;
            return new(endpoint.Handle, null, [], null);
        }
        return new(null, "A short fictional answer.", [1], true);
    }
}

sealed class ApocryphaTestGraph : IEdgeWalkGraph
{
    public bool SelfEdge { get; set; }
    public CompositionEvidence GetArticle(string path) => new(path, "", "");
    public string? GetArticleId(string path) => path == "unknown" ? null : path;
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path) =>
    [
        new("in", "anchor", "", "", ""),
        new("anchor", "out", "", "", ""),
        new("indirect", "in", "", "", ""),
        new("unknown", "anchor", "", "", ""),
        .. SelfEdge ? new[] { new EdgeWalkLink("anchor", "anchor", "", "", "") } : Array.Empty<EdgeWalkLink>()
    ];
}

sealed class RecordingApocrypha : IApocrypha
{
    public int Calls { get; private set; }
    public string? Query { get; private set; }
    public bool NewSearch { get; private set; }
    public string? StartLabel { get; private set; }
    public IReadOnlyList<SessionExchange> History { get; private set; } = [];
    public IReadOnlyList<CompositionEvidence> PastEvidence { get; private set; } = [];
    public bool Fail { get; set; }
    public string Generate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
    {
        Calls++;
        if (Fail) throw new ScryException("Apocrypha failure");
        Query = query;
        History = history;
        PastEvidence = pastEvidence;
        NewSearch = newSearch;
        StartLabel = startLabel;
        return "an imagined tale.";
    }
}

sealed class RecordingApocryphaComposer : IApocryphaComposer
{
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public string Reply { get; set; } = "An imagined tale.";
    public string Apocrypha(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null)
    {
        Evidence = evidence;
        return Reply;
    }
}

sealed class SpeculationParser : IIntentParser
{
    public CommandRequest? Parse(string input) => new("speculate", "");
}

sealed class EmptySpeculationComposer : ISpeculationComposer
{
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null) => "";
}

sealed class RecordingSpeculationComposer : ISpeculationComposer
{
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public IReadOnlyList<SessionExchange> History { get; private set; } = [];
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null)
    {
        History = history;
        Evidence = evidence;
        return "Perhaps there is a connection.";
    }
}

sealed class SensitiveKnowledgeSearch(KnowledgeSection section) : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => [new(section, 987654321, ["PRIVATE_REASON"])];
}

sealed class ScriptedKnowledgeSearch(IReadOnlyList<KnowledgeSection> sections) : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        if (inquiry.Contains("dragon", StringComparison.OrdinalIgnoreCase)) return [];
        var matches = inquiry.Contains("lantern", StringComparison.OrdinalIgnoreCase) ? sections.Take(1) : sections;
        return matches.Select(s => new SearchHit(s, 1, [])).ToArray();
    }
}

sealed class FailingKnowledgeSearch : IKnowledgeSearch
{
    public void Validate() => throw new ScryException("Knowledge compilation failed.");
    public IReadOnlyList<SearchHit> Search(string inquiry) => throw new InvalidOperationException();
}

sealed class FakeHandler : HttpMessageHandler
{
    public string Body { get; private set; } = "";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Body = await request.Content!.ReadAsStringAsync(token);
        return new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent("""{"model":"test/free","choices":[{"message":{"content":"{\"command\":\"help\",\"argument\":\"\"}"}}]}""")
        };
    }
}

sealed class RecordingComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => request.Candidates.Take(3).Select(c => c.Handle).ToArray();
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    {
        Calls++;
        Inquiry = inquiry;
        Evidence = evidence;
        return new(Reply, [1], true);
    }
    public IReadOnlyList<string> Select(StartSelectionRequest request) => request.Candidates.Take(3).Select(c => c.Handle).ToArray();
    public EdgeWalkResponse Decide(EdgeWalkRequest request)
    {
        Calls++;
        Inquiry = request.Inquiry;
        Evidence = request.Evidence;
        return new(null, Reply, [1], true);
    }
    public string? Inquiry { get; private set; }
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public int Calls { get; set; }
    public string Reply { get; set; } = "A concise answer.";

}

sealed class FailingComposer : IEntryComposer
{
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [request.Candidates[0].Handle];
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new ScryException("Composition unavailable.");
}

sealed class CompositionHandler : HttpMessageHandler
{
    public string Body { get; private set; } = "";
    public string Response { get; set; } = """{"choices":[{"message":{"content":"{\"entry\":\"A moth.\",\"evidence_ids\":[1]}"}}]}""";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Body = await request.Content!.ReadAsStringAsync(token);
        return new(System.Net.HttpStatusCode.OK) { Content = new StringContent(Response) };
    }
}

sealed class DecisionHandler : HttpMessageHandler
{
    public string Body { get; private set; } = "";
    public string? Uri { get; private set; }
    public string Response { get; set; } = """{"answers":{"intent":{"type":"choice","choice":"scry"}}}""";
    public System.Net.HttpStatusCode StatusCode { get; set; } = System.Net.HttpStatusCode.OK;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Body = await request.Content!.ReadAsStringAsync(token);
        Uri = request.RequestUri?.ToString();
        return new(StatusCode) { Content = new StringContent(Response) };
    }
}

sealed class UnavailableHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
        Task.FromException<HttpResponseMessage>(new HttpRequestException("unavailable"));
}

sealed class ChatGptHandler : HttpMessageHandler
{
    public string? Uri { get; private set; }
    public string? Authorization { get; private set; }
    public string Body { get; private set; } = "";
    public string Entry { get; set; } = "{\"entry\":\"A moth.\",\"evidence_ids\":[1]}";
    public string? ErrorBody { get; set; }
    public string? RequestId { get; set; }
    public System.Net.HttpStatusCode StatusCode { get; set; } = System.Net.HttpStatusCode.OK;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Uri = request.RequestUri?.ToString();
        Authorization = request.Headers.Authorization?.ToString();
        Body = await request.Content!.ReadAsStringAsync(token);
        var delta = System.Text.Json.JsonSerializer.Serialize(new { type = "response.output_text.delta", delta = Entry });
        var response = new HttpResponseMessage(StatusCode) { Content = new StringContent(ErrorBody ?? $"data: {delta}\n\ndata: {{\"type\":\"response.completed\"}}\n\n") };
        if (RequestId is not null) response.Headers.Add("x-request-id", RequestId);
        return response;
    }
}

sealed class ChatGptTokenHandler : HttpMessageHandler
{
    public string? Uri { get; private set; }
    public string Body { get; private set; } = "";
    public System.Net.HttpStatusCode StatusCode { get; set; } = System.Net.HttpStatusCode.OK;
    public string? RequestId { get; set; }
    public string Response { get; set; } = """{"access_token":"secret-access","id_token":"secret-id","refresh_token":"secret-refresh","token_type":"Bearer","expires_in":3600,"scope":"openid chatgpt.tokens.use.direct"}""";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Uri = request.RequestUri?.ToString();
        Body = await request.Content!.ReadAsStringAsync(token);
        var response = new HttpResponseMessage(StatusCode) { Content = new StringContent(Response) };
        if (RequestId is not null) response.Headers.Add("x-request-id", RequestId);
        return response;
    }
}

sealed class ChatGptJwksHandler : HttpMessageHandler
{
    public string? Uri { get; private set; }
    public string Response { get; set; } = "";
    public System.Net.HttpStatusCode StatusCode { get; set; } = System.Net.HttpStatusCode.OK;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Uri = request.RequestUri?.ToString();
        return Task.FromResult(new HttpResponseMessage(StatusCode) { RequestMessage = request, Content = new StringContent(Response) });
    }
}

sealed class ChatGptCatalogHandler : HttpMessageHandler
{
    public string? Uri { get; private set; }
    public string? Authorization { get; private set; }
    public System.Net.HttpStatusCode StatusCode { get; set; } = System.Net.HttpStatusCode.OK;
    public string? RequestId { get; set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Uri = request.RequestUri?.ToString();
        Authorization = request.Headers.Authorization?.ToString();
        var content = """{"models":[{"slug":"small","display_name":"Small","visibility":"list"},{"slug":"hidden","display_name":"Hidden","visibility":"hide"},{"slug":"large","display_name":"Large","visibility":"list"}]}""";
        var response = new HttpResponseMessage(StatusCode) { Content = new StringContent(content) };
        if (RequestId is not null) response.Headers.Add("x-request-id", RequestId);
        return Task.FromResult(response);
    }
}

sealed class ChatGptRefreshHandler : HttpMessageHandler
{
    public string Body { get; private set; } = "";
    public System.Net.HttpStatusCode StatusCode { get; set; } = System.Net.HttpStatusCode.OK;
    public string? RequestId { get; set; }
    public string Response { get; set; } = """{"access_token":"new-access","refresh_token":"new-refresh","token_type":"Bearer","expires_in":3600,"scope":"openid chatgpt.tokens.use.direct"}""";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Body = await request.Content!.ReadAsStringAsync(token);
        var response = new HttpResponseMessage(StatusCode) { Content = new StringContent(Response) };
        if (RequestId is not null) response.Headers.Add("x-request-id", RequestId);
        return response;
    }
}

sealed class ChatGptRevokeHandler : HttpMessageHandler
{
    public string? Uri { get; private set; }
    public string Body { get; private set; } = "";
    public System.Net.HttpStatusCode StatusCode { get; set; } = System.Net.HttpStatusCode.OK;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        Uri = request.RequestUri?.ToString();
        if (request.Method == HttpMethod.Get)
            return new(System.Net.HttpStatusCode.OK) { RequestMessage = request, Content = new StringContent("""{"issuer":"https://auth.openai.com","revocation_endpoint":"https://auth.openai.com/api/accounts/oauth/revoke"}""") };
        Body = await request.Content!.ReadAsStringAsync(token);
        return new(StatusCode) { RequestMessage = request, Content = new StringContent("") };
    }
}

sealed class ChatGptIntegratedHandler : HttpMessageHandler
{
    public int CatalogCalls { get; private set; }
    public int CompositionCalls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri!.AbsolutePath == "/v1/models")
        {
            CatalogCalls++;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                { Content = new StringContent("""{"models":[{"slug":"small","display_name":"Small","visibility":"list"}]}""") });
        }
        CompositionCalls++;
        var delta = System.Text.Json.JsonSerializer.Serialize(new { type = "response.output_text.delta", delta = "{\"entry\":\"A moth.\",\"evidence_ids\":[1]}" });
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            { Content = new StringContent($"data: {delta}\n\ndata: {{\"type\":\"response.completed\"}}\n\n") });
    }
}

sealed class ModelReportingParser : IIntentParser, IParserModelInfo
{
    public string? LastModel => "test/adapter";
    public CommandRequest? Parse(string input) => new("help", "");
}
