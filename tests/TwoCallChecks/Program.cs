using Scryer;
using System.Text.Json;
using ScourStore;

{
    var packet = OfflineOraclePacket.Scenario("fallback");
    var oversized = new[] { new SessionExchange("s", "q", new string('x', 59999)) };
    var handler = new OracleHistoryHandler();
    var directory = Path.Combine(Path.GetTempPath(), "scryer-oracle-credentials-" + Guid.NewGuid().ToString("N"));
    try
    {
        var store = new ChatGptWindowsCredentialStore(directory);
        if (OperatingSystem.IsWindows())
            store.SaveNew("synthetic-client", "synthetic-subject",
                new UnvalidatedChatGptTokens("synthetic-access", "synthetic-id", "synthetic-refresh", 3600, []));
        var configuration = new ProviderConfigurationStore(directory);
        using var lease = configuration.AcquireLease();
        var saved = new ChatGptSavedComposer(store, new HttpClient(handler), "mock",
            configurationStore: configuration, lease: lease);
        string? error = null;
        try { saved.Oracle(packet, oversized); }
        catch (ScryException e) { error = e.Message; }
        Check(error?.Contains("Oracle conversation exceeds") == true && handler.Requests.Count == 0,
            "ORACLE-ADAPTER saved composer validates before credentials or HTTP");
        if (OperatingSystem.IsWindows())
        {
            try { saved.Oracle(packet, []); } catch (ScryException) { }
            Check(handler.Requests.Count > 0, "ORACLE-ADAPTER saved fixture reaches mocked catalog when valid");
        }
    }
    finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    var legacy = new LegacyHistoryOracle();
    IOracleComposer adapter = legacy;
    Check(adapter.Oracle(packet, []) == "legacy" && legacy.Calls == 1,
        "ORACLE-ADAPTER legacy permits empty history");
    var nonemptyRejected = false;
    try { adapter.Oracle(packet, [new SessionExchange("scry", "q", "answer")]); }
    catch (ScryException) { nonemptyRejected = true; }
    Check(nonemptyRejected && legacy.Calls == 1,
        "ORACLE-ADAPTER legacy rejects nonempty history without invoking composer");
    string? budgetError = null;
    try { adapter.Oracle(packet, oversized); }
    catch (ScryException e) { budgetError = e.Message; }
    Check(budgetError?.Contains("Oracle conversation exceeds") == true && legacy.Calls == 1,
        "ORACLE-ADAPTER legacy validates oversized history before dispatch");
}

// Exercise oracle history through the shell and real request projection without network access.
{
    var handler = new OracleHistoryHandler();
    var provider = new ChatGptComposer("synthetic-token", "mock", new HttpClient(handler));
    OfflineOraclePacket.Packet Packet(string q, IReadOnlyList<string> _) =>
        OfflineOraclePacket.FromGraph(q, [], [new("synthetic-path", "galaxy.orr")], []);
    var output = new StringWriter();
    var shell = new Shell(output, null, new ScryLookup(new EmptySearch(), new TopicComposer()),
        new TopicSpeculation(), oraclePreview: Packet, oracle: provider);
    shell.Execute("speculate earlier inquiry");
    shell.Execute("oracle explicit inquiry");
    var explicitRequest = handler.Requests.Single();
    Check(explicitRequest.Contains("earlier inquiry") && explicitRequest.Contains("Synthetic speculation.") &&
        explicitRequest.Contains("explicit inquiry") && !explicitRequest.Contains("synthetic-path"),
        "ORACLE-HISTORY explicit request includes earlier conversation but not local graph path");

    handler.Requests.Clear();
    shell.Execute("scry automatic missing inquiry");
    var automaticRequest = handler.Requests.Single();
    Check(automaticRequest.Contains("earlier inquiry") && automaticRequest.Contains("explicit inquiry") &&
        automaticRequest.Contains("Oracle synthetic answer.") &&
        automaticRequest.Contains("automatic missing inquiry") &&
        automaticRequest.Contains("No matching material was found"),
        "ORACLE-HISTORY automatic request includes completed turns and triggering scry");

    handler.Requests.Clear();
    handler.FailNext = true;
    shell.Execute("oracle failed inquiry");
    shell.Execute("oracle after failure");
    Check(handler.Requests.Count == 2 && !handler.Requests[1].Contains("failed inquiry") &&
        handler.Requests[1].Contains("Oracle synthetic answer."),
        "ORACLE-HISTORY failed oracle is not recorded and prior successful answer survives");

    handler.Requests.Clear();
    for (var i = 0; i < 9; i++) shell.Execute("help");
    shell.Execute("oracle after expiry");
    Check(!handler.Requests.Single().Contains("earlier inquiry") &&
        !handler.Requests.Single().Contains("Oracle synthetic answer."),
        "ORACLE-HISTORY ten-command window expires earlier exchanges");

    var packet = Packet("budget query", []);
    var exact = new[] { new SessionExchange("s", "q", new string('x', 59998)) };
    handler.Requests.Clear();
    provider.Oracle(packet, exact);
    Check(handler.Requests.Count == 1 && handler.Requests[0].Contains("galaxy.orr") &&
        handler.Requests[0].Contains(new string('x', 59998)),
        "ORACLE-HISTORY exact budget preserves history and graph");
    var rejected = false;
    try { provider.Oracle(packet, [new SessionExchange("s", "q", new string('x', 59999))]); }
    catch (ScryException) { rejected = true; }
    Check(rejected && handler.Requests.Count == 1,
        "ORACLE-HISTORY over budget fails before provider without graph truncation");
}

{
    var original = new[] {
        new SessionExchange("scry", "FIRST_UNIQUE_QUERY", "answer"),
        new SessionExchange("speculate", "SECOND_UNIQUE_QUERY", "hypothesis") { StartsTurn = false },
        new SessionExchange("apocrypha", "CURRENT_UNIQUE_QUERY", "current") { CurrentTurn = true }
    };
    var budget = original.Sum(e => e.Kind.Length + e.Query.Length + e.Response.Length);
    var fitted = ScryContext.History(original, budget);
    using var request = JsonDocument.Parse(ChatGptCompositionRequest.Create("mock", "instructions", "task", [], fitted));
    var input = request.RootElement.GetProperty("input");
    using var user = JsonDocument.Parse(input[0].GetProperty("content").GetString()!);
    using var assistant = JsonDocument.Parse(input[1].GetProperty("content").GetString()!);
    using var current = JsonDocument.Parse(input[2].GetProperty("content").GetString()!);
    var sections = assistant.RootElement.GetProperty("sections");
    Check(fitted.SequenceEqual(original) &&
        user.RootElement.GetProperty("recorded_effective_inquiry").GetString() == "FIRST_UNIQUE_QUERY" &&
        !sections[0].TryGetProperty("effective_inquiry", out _) &&
        sections[1].GetProperty("effective_inquiry").GetString() == "SECOND_UNIQUE_QUERY" &&
        current.RootElement.GetProperty("response_so_far")[0].GetProperty("effective_inquiry").GetString() == "CURRENT_UNIQUE_QUERY" &&
        !assistant.RootElement.ToString().Contains("FIRST_UNIQUE_QUERY"),
        "CONVERSATION query projection does not duplicate budgeted first inquiry");
}

var conversationTurns = new SessionContext();
conversationTurns.BeginTurn();
conversationTurns.RecordExchange("scry", "first", "answer");
conversationTurns.RecordExchange("speculate", "first", "automatic");
Check(conversationTurns.RecentExchanges().All(e => e.CurrentTurn),
    "CONVERSATION automatic sections belong to current response");
using (var automatic = JsonDocument.Parse(ChatGptCompositionRequest.Create(
    "mock", "instructions", "first", [], conversationTurns.RecentExchanges())))
{
    var input = automatic.RootElement.GetProperty("input");
    using var task = JsonDocument.Parse(input[0].GetProperty("content").GetString()!);
    Check(input.GetArrayLength() == 1 &&
        task.RootElement.GetProperty("response_so_far").EnumerateArray()
            .Select(e => e.GetProperty("response_mode").GetString()).SequenceEqual(["scry", "speculate"]),
        "CONVERSATION automatic request sends current sections without fabricated turn");
}
conversationTurns.RecordExchange("apocrypha", "first", "automatic anecdote");
conversationTurns.BeginTurn();
conversationTurns.RecordExchange("apocrypha", "second", "anecdote");
var conversationFitted = ScryContext.History(conversationTurns.RecentExchanges(), 60000);
using (var completed = JsonDocument.Parse(ChatGptCompositionRequest.Create(
    "mock", "instructions", "second", [], conversationFitted)))
{
    var input = completed.RootElement.GetProperty("input");
    using var assistant = JsonDocument.Parse(input[1].GetProperty("content").GetString()!);
    Check(input.GetArrayLength() == 3 && input[1].GetProperty("role").GetString() == "assistant" &&
        assistant.RootElement.GetProperty("sections").EnumerateArray()
            .Select(e => e.GetProperty("response_mode").GetString()).SequenceEqual(["scry", "speculate", "apocrypha"]),
        "CONVERSATION completed command has one assistant with three sections");
}
Check(conversationFitted.Select(e => e.StartsTurn).SequenceEqual([true, false, false, true]) &&
    conversationFitted.Select(e => e.CurrentTurn).SequenceEqual([false, false, false, true]) &&
    !JsonSerializer.Serialize(conversationFitted).Contains("StartsTurn") &&
    !JsonSerializer.Serialize(conversationFitted).Contains("CurrentTurn"),
    "CONVERSATION turn provenance survives budgeting and stays outside selector serialization");

var readViews = new SessionContext();
readViews.BeginTurn();
readViews.RecordRead(RecordKnowledgeSearch.Evidence(new("fixture", "note", "memo", "body")));
Check(readViews.AuguryEvidence().Length == 1 && readViews.SpeculationEvidence().Length == 1 &&
    readViews.SelectedEvidence.Count == 0 && readViews.PastEvidence().Length == 0 && readViews.Trail.Count == 0,
    "READ recent views exclude selected scry and oracle trail");

{
    var store = RecordStore.FromPlaintext([
        new("r", "sealed", "memo", "sender", "synthetic retained payload\n"),
        new("u", "unsafe", "memo", "sender", "unsafe\u001bbody"),
        new("t", "second", "memo", "sender", "second payload\n")
    ]);
    var session = store.CreateSession();
    var selector = new RecentComposer(r => [r.Candidates.Last().Handle]);
    var speculate = new ReadSpeculation();
    var text = new StringWriter();
    var pathsSeen = new List<string[]>();
    var shell = new Shell(text, null, new ScryLookup(new RecordKnowledgeSearch(new EmptySearch(),
        () => session.OpenedRecords().Select(r => new PrimaryRecordSource(r.Descriptor.Id, r.Descriptor.Name, r.Descriptor.Type, r.Payload)).ToArray()), selector),
        speculate, colorRoll: () => 99, records: session,
        oracleGraph: (q, items) => { pathsSeen.Add(items.Select(e => e.Path).OfType<string>().ToArray()); return OfflineOraclePacket.FromGraph(q, [], [], []); });
    shell.Execute("read r");
    shell.Execute("scour type:memo");
    shell.Execute("read r --decrypt key-never-echo");
    Check(!session.IsOpen("r") && text.ToString().Contains("unavailable") &&
        !text.ToString().Contains("key-never-echo"), "READ failed plaintext key is not echoed or opened");
    shell.Execute("read u");
    shell.Execute("speculate question");
    Check(speculate.Last.Length == 0 && !session.IsOpen("u"), "READ failed unoffered wrong key and unsafe excluded from speculation");
    text.GetStringBuilder().Clear();
    shell.Execute("read r");
    Check(text.ToString() == "synthetic retained payload\n", "READ exact plaintext output");
    shell.Execute("speculate question");
    Check(speculate.Last.Length == 1 && speculate.Last[0].IsPrimaryRecord && speculate.Last[0].Heading.Contains("may be mistaken") &&
        !text.ToString().Contains("key-never-echo"), "READ successful labeled speculation without key");
    var readRequest = ChatGptCompositionRequest.Create("mock", "untrusted", "question", speculate.Last,
        separateEvidence: true);
    using (var envelope = JsonDocument.Parse(readRequest))
    using (var input = JsonDocument.Parse(envelope.RootElement.GetProperty("input")[0].GetProperty("content").GetString()!))
        Check(input.RootElement.GetProperty("record_evidence").GetArrayLength() == 1 &&
            input.RootElement.GetProperty("knowledge_evidence").GetArrayLength() == 0 &&
            !readRequest.Contains("key-never-echo") && !readRequest.Contains("\\u0000record"),
            "READ speculation projection places successful read in record group without handle or key");
    shell.Execute("preview-oracle");
    Check(pathsSeen.Single().Contains("\0record:r"), "READ alone is oracle graph evidence");
    shell.Execute("scry unrelated");
    Check(selector.Request!.Candidates.Single().Origin == "recent" && selector.Evidence.Single().Text.Contains("retained payload") &&
        !TwoCall.Input(selector.Request).Contains("key-never-echo"), "READ augury selects recent record on search miss");
    shell.Execute("preview-oracle");
    Check(pathsSeen.Last().Contains("\0record:r"), "READ selected primary record reaches graph resolver");
    var isolatedSpec = new ReadSpeculation();
    var isolated = new Shell(new StringWriter(), null, new StubLookup(), isolatedSpec, records: store.CreateSession());
    isolated.Execute("speculate question");
    Check(isolatedSpec.Last.Length == 0, "READ separate sessions isolated");
    var orderSpec = new ReadSpeculation();
    var orderShell = new Shell(new StringWriter(), null, new StubLookup(), orderSpec, records: store.CreateSession());
    orderShell.Execute("scour type:memo");
    orderShell.Execute("read r");
    orderShell.Execute("read t");
    orderShell.Execute("read r --decrypt wrong-key");
    orderShell.Execute("speculate question");
    Check(orderSpec.Last.Select(e => e.Title).SequenceEqual(["Primary source: sealed", "Primary source: second"]),
        "READ failed reread does not refresh ordering");
    orderShell.Execute("read r");
    orderShell.Execute("speculate question");
    Check(orderSpec.Last.Select(e => e.Title).SequenceEqual(["Primary source: second", "Primary source: sealed"]),
        "READ successful reread moves record to newest position");
    var expirySession = store.CreateSession();
    var expirySpec = new ReadSpeculation();
    var readExpiryShell = new Shell(new StringWriter(), null, new StubLookup(), expirySpec, records: expirySession);
    readExpiryShell.Execute("scour type:memo");
    readExpiryShell.Execute("read r");
    for (var i = 0; i < 8; i++) readExpiryShell.Execute("help");
    readExpiryShell.Execute("read r");
    readExpiryShell.Execute("speculate question");
    Check(expirySpec.Last.Length == 1, "READ reread refreshes and deduplicates recency");
    for (var i = 0; i < 9; i++) readExpiryShell.Execute("help");
    readExpiryShell.Execute("speculate question");
    Check(expirySpec.Last.Length == 0 && expirySession.IsOpen("r") &&
        expirySession.Search("retained").Records.Any(r => r.Id == "r"), "READ expires independently of accessed search state");
}

var recentRecord = new LocalEvidence(new("Primary source: note", "Primary source (may be mistaken); type: memo", "retained body"), "private-path")
    { IsPrimaryRecord = true };
var recentOther = new LocalEvidence(new("other", "heading", "unselected body"), "other-path");
var recentComposer = new RecentComposer(r => [r.Candidates.Last().Handle]);
var recentTrace = new List<string>();
var recentOutcome = new ScryLookup(new EmptySearch(), recentComposer).LookupOutcomeLocal("followup", new(), [],
    [recentOther, recentRecord, recentRecord], recentTrace.Add);
Check(recentOutcome.Accepted && recentOutcome.Evidence.Single().Path == "private-path" &&
    recentOutcome.Evidence.Single().IsPrimaryRecord && recentComposer.Evidence.Single().Text == "retained body" &&
    recentComposer.Request!.Candidates.Count == 2 && recentTrace.Contains("candidates search=0 recent=2"),
    "RECENT no search match selects deduplicated record with provenance only");
var recentJson = TwoCall.Input(recentComposer.Request!);
Check(recentJson.Contains("\"origin\":\"recent\"") && !recentJson.Contains("private-path") &&
    recentJson.Contains("may be mistaken") &&
    JsonDocument.Parse(recentJson).RootElement.GetProperty("record_candidates").GetArrayLength() == 1,
    "RECENT serialization labels origin without local path");
var fullComposer = new RecentComposer(r => [r.Candidates.Last().Handle]);
new ScryLookup(new FakeSearch(), fullComposer).LookupOutcomeLocal("followup", new(), [],
    [recentRecord, recentRecord with { Path = "different-path" }, recentRecord with { IsPrimaryRecord = false }], _ => { });
Check(fullComposer.Request!.Candidates.Count == 23 && fullComposer.Request.Candidates.Take(20).All(c => c.Origin == "search") &&
    fullComposer.Request.Candidates.Skip(20).All(c => c.Origin == "recent"),
    "RECENT beyond fresh cap retains distinct provenance and source marker");
var duplicateOrigins = new RecentComposer(r => [r.Candidates[0].Handle]);
new ScryLookup(new SessionSearch(), duplicateOrigins).LookupOutcomeLocal("x", new(), [],
    [new(new("x", "section", "source x", []), "x.md")], _ => { });
Check(duplicateOrigins.Request!.Candidates.Count == 1 && duplicateOrigins.Request.Candidates[0].Origin == "search",
    "RECENT identical fresh and recent evidence shares one offer");
var invalidRecent = new RecentComposer(_ => ["c2"]);
try
{
    new ScryLookup(new EmptySearch(), invalidRecent).LookupOutcomeLocal("q", new(), [], [recentRecord], _ => { });
    throw new Exception("unoffered historical handle accepted");
}
catch (ScryException) { Check(invalidRecent.Evidence.Count == 0, "RECENT invalid handle fails before synthesis"); }
var shellRecentComposer = new RecentComposer(r => [r.Candidates.Last().Handle]);
var shellRecentOutput = new StringWriter();
var shellRecent = new Shell(shellRecentOutput, null, new ScryLookup(new RecentShellSearch(), shellRecentComposer), colorRoll: () => 99);
shellRecent.Execute("scry first");
shellRecent.Execute("scry missing");
Check(shellRecentComposer.Request!.Candidates.Single().Origin == "recent" &&
    shellRecentComposer.Evidence.Single().Heading.Contains("type: memo") &&
    shellRecentOutput.ToString().Contains("candidates search=0 recent=1"),
    "RECENT shell forwards retained record on search miss");
for (var i = 0; i < 9; i++) shellRecent.Execute("help");
var beforeExpiry = shellRecentComposer.Request;
shellRecent.Execute("scry missing");
Check(ReferenceEquals(beforeExpiry, shellRecentComposer.Request), "RECENT reselected evidence expires after ten-command window");

// FLAT-01: the editable selector resource supplies the provider instruction.
Check(TwoCall.Instructions == PromptFiles.Read("scry-selection.md").TrimEnd('\r', '\n'),
    "FLAT-01 selector instructions use prompt resource");
foreach (var (task, files) in new[]
{
    ("scry", new[] { "contract.md", "scry-factual.md", "entry-output.md" }),
    ("oracle", new[] { "contract.md", "entry-output.md", "oracle.md" }),
    ("speculate", new[] { "contract.md", "entry-output.md", "speculate.md" }),
    ("apocrypha", new[] { "contract.md", "entry-output.md", "apocrypha.md" }),
    ("scry-edge-walk", new[] { "contract.md", "scry-factual.md", "scry-edge-walk.md" })
})
    Check(PromptFiles.Instructions(task, name => $"<fixture:{name}>") ==
        string.Join("\n\n", files.Select(name => $"<fixture:{name}>")),
        $"PROMPT fixture file selection {task}");
using (var greetingInput = JsonDocument.Parse(TwoCall.Input(new("What does that mean?", []))))
{
    var greeting = greetingInput.RootElement.GetProperty("interface_context");
    Check(greeting.GetProperty("text").GetString() == InterfaceContext.Greeting &&
        greeting.GetProperty("description").GetString() == InterfaceContext.Description &&
        !greetingInput.RootElement.TryGetProperty("evidence", out _),
        "GREETING selector labels static greeting separately from evidence");
}

// CTX-01: independently window prompts/responses and accepted local evidence.
var sessionContext = new SessionContext();
Check(!sessionContext.HasExchanges && sessionContext.InvestigationPrompts.Count == 0 &&
    sessionContext.ToldResponses.Count == 0 && sessionContext.RecentExchanges().Length == 0 &&
    sessionContext.SelectedEvidence.Count == 0 && sessionContext.PastEvidence().Length == 0 &&
    sessionContext.Trail.Count == 0 && !sessionContext.TrailOmitted,
    "CTX-01 new context has independent empty views");
var exchanges = Enumerable.Range(0, 11).Select(i => new SessionExchange(
    new[] { "scry", "speculate", "apocrypha" }[i % 3], $"query-{i}", $"response-{i}")).ToArray();
var batches = Enumerable.Range(0, 10).Select(i => i == 7
    ? Array.Empty<LocalEvidence>()
    : new[] { new LocalEvidence(new CompositionEvidence($"title-{i}", "heading", $"text-{i}"),
        i == 8 ? null : $"path-{i}.md") }).ToArray();
for (var i = 0; i < exchanges.Length; i++)
{
    sessionContext.BeginTurn();
    sessionContext.RecordExchange(exchanges[i].Kind, exchanges[i].Query, exchanges[i].Response);
    if (i < batches.Length) sessionContext.RecordEvidence(batches[i]);
}
var expectedExchanges = exchanges.TakeLast(10).Select((e, i) => e with { CurrentTurn = i == 9 }).ToArray();
var expectedBatches = batches.Skip(1).ToArray();
Check(sessionContext.InvestigationPrompts.SequenceEqual(expectedExchanges.Select(e => (e.Kind, e.Query))) &&
    sessionContext.ToldResponses.SequenceEqual(expectedExchanges.Select(e => e.Response)) &&
    sessionContext.RecentExchanges().SequenceEqual(expectedExchanges) &&
    sessionContext.LatestQuery == "query-10" && sessionContext.HasExchanges,
    "CTX-01 mixed prompts and told responses retain pairing and order");
Check(sessionContext.SelectedEvidence.Count == 9 &&
    sessionContext.SelectedEvidence.Zip(expectedBatches).All(pair => pair.First.SequenceEqual(pair.Second)) &&
    sessionContext.SelectedEvidence[6].Count == 0 &&
    sessionContext.SelectedEvidence[7][0].Path is null &&
    sessionContext.SelectedEvidence[8][0].Path == "path-9.md" &&
    sessionContext.PastEvidence().SequenceEqual(expectedBatches.SelectMany(batch => batch).Select(item => item.Evidence)),
    "CTX-01 evidence batches retain command window and local provenance");
var priorProjection = sessionContext.RecentExchanges();
sessionContext.RecordTrail("trail-only", "failure", null, []);
Check(sessionContext.RecentExchanges().SequenceEqual(priorProjection) &&
    sessionContext.SelectedEvidence.Count == 9 && sessionContext.Trail.Count == 1 &&
    !sessionContext.TrailOmitted,
    "CTX-01 trail recording leaves exchange and evidence windows unchanged");
var window = new SessionContext();
window.BeginTurn();
window.RecordExchange("scry", "first", "answer");
window.RecordExchange("speculate", "first", "automatic");
window.RecordEvidence([new(new("t", "h", "e"), "p")]);
window.RecordTrail("first", "validated", true, []);
for (var i = 0; i < 9; i++) window.BeginTurn();
Check(window.RecentExchanges().Length == 2 && window.Trail.Count == 1 && !window.TrailOmitted,
    "CTX automatic exchanges and evidence share one of ten turns");
window.BeginTurn();
Check(!window.HasExchanges && window.PastEvidence().Length == 0 && window.Trail.Count == 0 && window.TrailOmitted,
    "CTX eviction removes all projections and reports omitted trail");
var turnComposer = new SessionComposer();
var turnOut = new StringWriter();
var turnShell = new Shell(turnOut, null, new ScryLookup(new SessionSearch(), turnComposer), new TopicSpeculation(), colorRoll: () => 99);
turnShell.Execute("scry first");
for (var i = 0; i < 8; i++) turnShell.Execute("help");
turnShell.Execute("   ");
turnShell.Execute("scry --bad");
turnShell.Execute(" ");
turnShell.Execute("speculate");
Check(turnOut.ToString().Contains("No active inquiry"), "CTX failure counts and expired inquiry is unavailable");
var blankOut = new StringWriter();
var blankShell = new Shell(blankOut, null, new StubLookup(), new TopicSpeculation());
blankShell.Execute("scry first");
for (var i = 0; i < 8; i++) blankShell.Execute("help");
blankShell.Execute(" ");
blankShell.Execute("speculate");
Check(!blankOut.ToString().Contains("No active inquiry"), "CTX blank input does not evict questionless inquiry");
var many = Enumerable.Range(0, 24).Select(i => new SessionExchange("scry", new string('q', 2000), new string('r', 3000))).ToArray();
var manyTrace = new List<string>();
var manyComposer = new SessionComposer();
new ScryLookup(new SessionSearch(), manyComposer).LookupOutcome("x", new(), many, [], manyTrace.Add);
Check(manyComposer.Selections[0].RecentQueries!.Count == 24 && manyComposer.Calls[0].History.Count == 24 &&
    manyTrace.Contains("context=truncated stage=selection") && manyTrace.Contains("context=truncated stage=synthesis") &&
    manyComposer.Calls[0].History.Sum(e => e.Kind.Length + e.Query.Length + e.Response.Length) <= 60000,
    "CTX many exchanges retain entries while aggregate truncation is traced");
var shortTrace = new List<string>();
var shortComposer = new SessionComposer();
var shortHistory = Enumerable.Range(0, 12).Select(i => new SessionExchange("scry", $"q{i}", "answer")).ToArray();
new ScryLookup(new SessionSearch(), shortComposer).LookupOutcome("x", new(), shortHistory, [], shortTrace.Add);
Check(shortComposer.Selections[0].RecentQueries!.Count == 12 && shortComposer.Calls[0].History.Count == 12 &&
    !shortTrace.Any(t => t.StartsWith("context=truncated", StringComparison.Ordinal)),
    "CTX more than eight short exchanges do not falsely report truncation");
var tenStops = Enumerable.Range(0, 10).Select(i => OracleTrailPreview.Capture($"q{i}", "failure", null, [])).ToArray();
var tenReport = OracleTrailPreview.BuildRecords(tenStops, false, [], []);
Check(tenReport.Stops.Count == 10 && !tenReport.EarlierStopsOmitted, "CTX oracle trail retains ten stops without omission");
// FLAT-01: absent history differs from an empty window; an empty scry response is retained.
var absentHistory = TwoCall.Input(TwoCall.Project("q", [], null));
var emptyHistory = TwoCall.Input(TwoCall.Project("q", [], []));
var emptyResponse = TwoCall.Input(TwoCall.Project("q", [], [new("scry", "q", ""), new("speculate", "q2", "private")]));
Check(!absentHistory.Contains("recent_queries") && emptyHistory.Contains("\"recent_queries\":[]") &&
    emptyResponse.Contains("\"response\":\"\"") && !emptyResponse.Contains("private"),
    "CTX-01 selector preserves absent empty and withheld context");

// PREVIEW-01: contextual snippets are bounded, deterministic, and visibly omit source.
var snippetText = "Opening unrelated. " + new string('x', 240) + ". The moon-lantern glows. " + new string('z', 240) + ".";
var snippet = SnippetPreview.Excerpt(snippetText, "moon-lantern");
Check(snippet.Contains("moon-lantern") && snippet.StartsWith("[...]") && snippet.EndsWith("[...]") && snippet.Length <= 500,
    "PREVIEW contextual match and omission markers");
var fallbackSource = string.Concat(Enumerable.Repeat("Unrelated material fills this sentence. ", 20));
var fallback = SnippetPreview.Build(fallbackSource, "absent");
var fallbackChunks = SnippetPreview.Chunks(fallbackSource).Take(3).ToArray();
Check(fallback.Fallback && fallback.Spans.SequenceEqual(fallbackChunks) &&
    fallback.Text == fallbackSource[..fallbackChunks[^1].End] + "[...]" &&
    fallback.Text.Length <= 305, "PREVIEW no-match fallback uses at most three chunks");
Check(SnippetPreview.Excerpt("First café. Second café. Last.", "café").Contains("First café. Second café."),
    "PREVIEW adjacent Unicode matches merge");
var longSnippet = SnippetPreview.Excerpt(new string('a', 245) + " 🌙target " + new string('b', 300), "target");
Check(longSnippet.Contains("target") && longSnippet.Length <= 500 && !longSnippet.Contains('\uFFFD'),
    "PREVIEW long sentence Unicode boundary");
var rankText = "What is this? " + new string('x', 230) + ". Lantern alone. " + new string('y', 230) +
    ". Lantern harbor lantern. " + new string('z', 230) + ". Harbor lantern.";
var rankedSnippet = SnippetPreview.Excerpt(rankText, "What is the lantern harbor?");
Check(!rankedSnippet.Contains("What is this") &&
    rankedSnippet.Contains("Lantern harbor lantern") && rankedSnippet.Contains("Harbor lantern"),
    "PREVIEW meaningful terms rank distinct terms then occurrences");
Check(SnippetPreview.Build("No lantern. " + new string('x', 500), "not").Fallback,
    "PREVIEW negation is not evidence");
Check(SnippetPreview.Excerpt("Opening. Lantern appears. End.", "lantern").Contains("Lantern appears."),
    "PREVIEW short matching text retained");
var threeSource = string.Join(" ", Enumerable.Repeat("Lantern shines. " + new string('x', 105) + ".", 4));
var three = SnippetPreview.Build(threeSource, "lantern");
Check(three.Spans.Count == 3 && three.Spans.All(s => s.End - s.Start <= 100),
    "PREVIEW three bounded runtime chunks");
var diagnosticSource = "Authored [...] opening. " + new string('a', 240) +
    ". Lantern [...] shines. " + new string('b', 250);
var diagnosticSnippet = SnippetPreview.Build(diagnosticSource, "lantern");
Check(!diagnosticSnippet.Fallback && diagnosticSnippet.Spans.Count > 0 &&
    diagnosticSnippet.Spans.All(s => s.Start >= 0 && s.End > s.Start) &&
    diagnosticSnippet.Text == "[...]" + diagnosticSource[diagnosticSnippet.Spans[0].Start..diagnosticSnippet.Spans[0].End] + "[...]" &&
    diagnosticSnippet.Text.Contains("Lantern [...] shines."), "PREVIEW exact offsets distinguish authored markers");
var unicodeSnippet = SnippetPreview.Excerpt(new string('a', 228) + "🌙 target. " + new string('b', 500), "target");
Check(!System.Text.Rune.DecodeFromUtf16(unicodeSnippet.AsSpan(), out _, out _).Equals(System.Buffers.OperationStatus.InvalidData) &&
    !HasUnpairedSurrogate(unicodeSnippet), "PREVIEW no unpaired surrogates");
using (var previewOut = new StringWriter())
using (var previewError = new StringWriter())
{
    Check(DevelopmentCommands.TryRun(["--preview-snippets", "missing-preview-package.sqlite", "test"], previewOut, previewError, out var code)
        && code != 0 && previewError.ToString().Length > 0, "PREVIEW missing package fails offline");
}
// Invariants: lexical head retained, matching subjects promoted without graph expansion;
// article introductions are bounded context, aliases and selected local evidence survive.
var search = new FakeSearch();
var selectorHistory = Enumerable.Range(0, 10).Select(i => new SessionExchange(
    i == 9 ? "apocrypha" : "scry", $"query-{i}", $"private-response-{i}")).ToArray();
foreach (var snippets in new[] { false, true })
{
    var historyComposer = new FakeComposer();
    var historyEvents = new List<string>();
    new ScryLookup(search, historyComposer).LookupOutcome("current", new ScryOptions(Snippets: snippets),
        selectorHistory, [new CompositionEvidence("private-evidence", "h", "secret prior text")], _ => { }, historyEvents.Add);
    var serialized = TwoCall.Input(historyComposer.Request!);
    Check(historyComposer.Request!.RecentQueries!.Count == 10 &&
        historyComposer.Request.RecentQueries[0].Query == "query-0" &&
        historyComposer.Request.RecentQueries[^1].Kind == "apocrypha" &&
        serialized.Contains("private-response-2") && serialized.Contains("private-response-8") &&
        serialized.Contains("private-response-1\"") && !serialized.Contains("private-response-9") &&
        serialized.Contains("private-evidence") &&
        serialized.Contains("secret prior text"), $"selector scry responses and mixed queries snippets={snippets}");
    Check(historyEvents.Any(e => e.Contains("selector_request") && e.Contains("query-9")),
        $"selector diagnostic includes exact recent queries snippets={snippets}");
}
var giantHistory = Enumerable.Range(0, 8).Select(_ => new SessionExchange("scry",
    new string('q', 1988) + "🌙" + new string('x', 100), new string('r', 2988) + "🌙" + new string('x', 100))).ToArray();
var giantComposer = new FakeComposer();
var giantTrace = new List<string>();
new ScryLookup(new ManyIntroductions(), giantComposer).LookupOutcome("current", new(), giantHistory, [], giantTrace.Add);
var giantRequest = giantComposer.Request!;
var fieldSize = giantRequest.Inquiry.Length + giantRequest.RecentQueries!.Sum(q => q.Kind.Length + q.Query.Length + (q.Response?.Length ?? 0)) +
    giantRequest.Candidates.Sum(c => c.Title.Length + c.Heading.Length + c.Excerpt.Length +
        (c.Context?.Length ?? 0) + c.Aliases.Sum(a => a.Length));
Check(fieldSize <= EdgeWalk.MaxContext && giantRequest.RecentQueries!.All(q => q.Query.EndsWith("[truncated]") && !HasUnpairedSurrogate(q.Query) &&
    q.Response!.EndsWith("[truncated]") && !HasUnpairedSurrogate(q.Response)) &&
    giantTrace.Contains("context=truncated stage=selection"), "selector history and candidates share Unicode-safe budget and trace");
var outcomeHistory = TwoCall.Project("followup", [], [
    new("scry", "sufficient", "sufficient response"),
    new("scry", "insufficient", "insufficient response"),
    new("scry", "no match", "No matching material was found in the experimental corpus."),
    new("scry", "rejected", "The scry could not produce an acceptable entry. Please try again."),
    new("speculate", "creative", "secret speculation"),
    new("apocrypha", "story", "secret apocrypha")]);
var outcomeInput = TwoCall.Input(outcomeHistory);
Check(outcomeHistory.RecentQueries!.Count == 6 &&
    new[] { "sufficient response", "insufficient response", "No matching material", "could not produce an acceptable entry" }.All(outcomeInput.Contains) &&
    outcomeInput.Contains("creative") && outcomeInput.Contains("story") &&
    !outcomeInput.Contains("secret speculation") && !outcomeInput.Contains("secret apocrypha"),
    "selector includes all scry outcomes as untrusted context");
var composer = new FakeComposer();
var traces = new List<string>();
var result = new ScryLookup(search, composer).LookupOutcome("Tell me about Silver Fox", traces.Add);
var timings = new List<string>();
var timedResult = new ScryLookup(search, new FakeComposer(), timingTrace: timings.Add).LookupOutcome("private inquiry", _ => { });
var timingEvents = timings.Select(s => JsonDocument.Parse(s).RootElement.Clone()).ToArray();
Check(timedResult.Accepted && timingEvents.Select(e => e.GetProperty("stage").GetString()).SequenceEqual(
    new[] { "preparation", "selection", "validation" }) &&
    timingEvents.All(e => e.GetProperty("milliseconds").GetDouble() >= 0 && e.GetProperty("status").GetString() == "success" &&
        e.EnumerateObject().Count() == 3) && !string.Join("", timings).Contains("private"),
    "TIMING-01 selection stages are content-free and successful");
var invalidTimings = new List<string>();
try { new ScryLookup(search, new MultiComposer(["private bad handle"]), timingTrace: invalidTimings.Add).LookupOutcome("private inquiry", _ => { }); throw new Exception("invalid selection accepted"); }
catch (ScryException) { }
Check(invalidTimings.Select(s => JsonDocument.Parse(s).RootElement.Clone()).Any(e =>
    e.GetProperty("stage").GetString() == "validation" && e.GetProperty("status").GetString() == "failure") &&
    !string.Join("", invalidTimings).Contains("private"), "TIMING-01 invalid selection reports content-free failure");
Check(new ScryLookup(search, new FakeComposer(), timingTrace: _ => throw new Exception()).LookupOutcome("inquiry", _ => { }).Accepted,
    "TIMING-01 throwing timing sink does not change outcome");
var callFailureTimings = new List<string>();
try { new ScryLookup(search, new TimingFailingSelector(), timingTrace: callFailureTimings.Add).LookupOutcome("private inquiry", _ => { }); throw new Exception("failure expected"); }
catch (ScryException) { }
Check(callFailureTimings.Select(s => JsonDocument.Parse(s).RootElement.Clone()).Any(e =>
    e.GetProperty("stage").GetString() == "selection" && e.GetProperty("status").GetString() == "failure") &&
    !string.Join("", callFailureTimings).Contains("private"), "TIMING-01 selector failure excludes exception content");
var noMatchTimings = new List<string>();
new ScryLookup(new EmptySearch(), new FakeComposer(), timingTrace: noMatchTimings.Add).LookupOutcome("none", _ => { });
Check(noMatchTimings.Count == 1 && noMatchTimings[0].Contains("preparation"), "TIMING-01 no match skips selection timing");
var oneCallTimings = new List<string>();
new ScryLookup(search, new FakeComposer(), timingTrace: oneCallTimings.Add).LookupOutcome("inquiry", new ScryOptions(OneCall: true), _ => { });
Check(oneCallTimings.Count == 0, "TIMING-01 one-call skips selection timing");
var diagnostic = new List<string>();
var diagnosticComposer = new FakeComposer();
var diagnosticResult = new ScryLookup(search, diagnosticComposer).LookupOutcome("Tell me about Silver Fox", _ => { }, diagnostic.Add);
var events = diagnostic.Select(line => JsonDocument.Parse(line).RootElement.Clone()).ToArray();
Check(events.Any(e => e.GetProperty("event").GetString() == "rankings"), "TRACE rankings");
Check(events.Any(e => e.GetProperty("event").GetString() == "promotion" && e.GetProperty("rank").GetInt32() == 26), "TRACE promotion");
var requestEvent = events.Single(e => e.GetProperty("event").GetString() == "selector_request");
Check(requestEvent.GetProperty("input").GetString() == TwoCall.Input(diagnosticComposer.Request!), "TRACE exact selector input");
Check(events.Any(e => e.GetProperty("event").GetString() == "synthesis_evidence"), "TRACE synthesis projection");
var synthesis = events.Single(e => e.GetProperty("event").GetString() == "synthesis_evidence").GetProperty("evidence");
Check(synthesis.GetRawText() == JsonSerializer.Serialize(diagnosticResult.Evidence.Select((e, i) => SingleScryProtocol.Project(e.Evidence, i))), "TRACE exact evidence projection");
Check(events.Single(e => e.GetProperty("event").GetString() == "selected").GetProperty("handles")[0].GetString() == "c1", "TRACE selected handles");
Check(events.Any(e => e.GetProperty("event").GetString() == "assessment" && e.GetProperty("sufficient_evidence").GetBoolean()), "TRACE assessment");
var escapedTrace = new List<string>();
new ScryLookup(new EscapedSearch(), new FakeComposer()).LookupOutcome("line\n\"inquiry\"", _ => { }, escapedTrace.Add);
Check(escapedTrace.All(s => !s.Contains('\n')) && escapedTrace.Select(s => JsonDocument.Parse(s).RootElement.Clone())
    .Any(e => e.GetProperty("event").GetString() == "selector_request" && e.GetProperty("input").GetString()!.Contains("line\\n")), "TRACE JSON escaping");
Check(diagnosticResult == result || diagnosticResult.Text == result.Text, "TRACE does not change outcome");
Check(new ScryLookup(search, new FakeComposer()).LookupOutcome("Tell me about Silver Fox", _ => { }, _ => throw new Exception("sink")).Accepted, "TRACE failing sink cannot change outcome");
var emptyTrace = new List<string>();
new ScryLookup(new EmptySearch(), new FakeComposer()).LookupOutcome("none", _ => { }, emptyTrace.Add);
Check(emptyTrace.Select(s => JsonDocument.Parse(s).RootElement.Clone()).Any(e => e.GetProperty("event").GetString() == "stop" && e.GetProperty("reason").GetString() == "no_match"), "TRACE no match");
var failedTrace = new List<string>();
try { new ScryLookup(search, new MultiComposer(["bad\nhandle"])).LookupOutcome("inquiry", _ => { }, failedTrace.Add); throw new Exception("invalid selection accepted"); }
catch (ScryException) { Check(failedTrace.Select(s => JsonDocument.Parse(s).RootElement.Clone()).Any(e => e.GetProperty("event").GetString() == "failure"), "TRACE invalid selection failure"); }
var offers = composer.Request!.Candidates;
Check(offers.Count == 20, "candidate limit");
Check(offers.Take(12).Select(c => c.Title).SequenceEqual(Enumerable.Range(0, 12).Select(i => $"Other {i}")), "lexical head");
Check(offers.Skip(12).Any(c => c.Title == "Silver Fox"), "subject promotion");
Check(offers[0].Context == "# Article\nOpening context.", "introduction only");
Check(offers[0].Aliases.SequenceEqual(new[] { "Alias" }), "candidate aliases");
Check(result.Evidence.Count == 2 && result.Evidence.All(e => e.Path == "0.md"), "local evidence and introduction provenance");
Check(result.Evidence[0].Evidence.Aliases!.SequenceEqual(new[] { "Alias" }), "evidence aliases");
Check(traces.Count >= 4 && traces[0] == "state=search" && traces[1].StartsWith("state=assess candidates=") &&
    traces.Contains("candidates search=20 recent=0") && traces.Any(t => t.StartsWith("state=select-starts")) &&
    traces.Any(t => t.StartsWith("state=compose")), "separate traces");
Check(result.Accepted && traces.Contains("state=validate valid=true"), "VALIDATE accepted trace reports true");
var multiSearch = new MultiSearch();
// PREVIEW-01 / START-01: opt-in selection matches the preview projection,
// while synthesis retains the complete selected section and introduction.
var snippetComposer = new MultiComposer(["c1"]);
var snippetEvents = new List<string>();
var snippetOutcome = new ScryLookup(multiSearch, snippetComposer).LookupOutcome("inquiry",
    new ScryOptions(Snippets: true), _ => { }, snippetEvents.Add);
var snippetHits = TwoCall.Candidates("inquiry", multiSearch.Search("inquiry"));
var expectedSnippetOffers = snippetHits.Select((h, i) => new TwoCallCandidate($"c{i + 1}",
    h.Section.Title, h.Section.Heading, SnippetPreview.Excerpt(h.Section.Text, "inquiry"), null, h.Section.Aliases)).ToArray();
Check(TwoCall.Input(snippetComposer.Request!) == TwoCall.Input(SnippetPreview.Project("inquiry", expectedSnippetOffers)),
    "SNIPPETS preview input equivalence");
Check(snippetOutcome.Evidence.Count == 2 && snippetComposer.Evidence![1].Text.Contains("Intro with qualifier."),
    "SNIPPETS synthesis retains introduction");
Check(snippetEvents.Select(s => JsonDocument.Parse(s).RootElement.Clone()).Any(e =>
    e.GetProperty("event").GetString() == "selector_request" && e.GetProperty("mode").GetString() == "snippets" &&
    e.GetProperty("input").GetString() == TwoCall.Input(snippetComposer.Request!)), "SNIPPETS trace mode and exact input");
var multiComposer = new MultiComposer(["c1", "c2"]);
var multiResult = new ScryLookup(multiSearch, multiComposer).LookupOutcome("inquiry", _ => { });
Check(multiComposer.Request!.Candidates.Take(2).All(c => c.Context == "# Article\nIntro with qualifier.") &&
    multiComposer.Request.Candidates[2].Context is null, "H1 context reaches selection");
Check(multiComposer.Evidence!.Count == 3 && multiComposer.Evidence.Count(e => e.Text.Contains("Intro with qualifier.")) == 1, "one introduction in synthesis");
Check(multiResult.Evidence.Count == 3 && multiResult.Evidence.All(e => e.Path == "same.md"), "introduction provenance retained");
var introComposer = new MultiComposer(["c1", "c3"]);
var introResult = new ScryLookup(multiSearch, introComposer).LookupOutcome("inquiry", _ => { });
Check(introResult.Evidence.Count == 2 && introComposer.Evidence!.Count == 2, "selected introduction is not duplicated");
Check(introResult.Evidence.Single(e => e.Evidence.Text.Contains("Intro with qualifier.")).Path == "same.md", "selected introduction session provenance");
var reverse = new ScryLookup(multiSearch, new MultiComposer(["c3", "c1"])).LookupOutcome("inquiry", _ => { });
Check(reverse.Evidence.Count == 2 && reverse.Evidence.All(e => e.Path == "same.md"), "introduction deduplication independent of selection order");
var missingComposer = new MultiComposer(["c1"]);
var missing = new ScryLookup(new MultiSearch("## Section\nbody"), missingComposer).LookupOutcome("inquiry", _ => { });
Check(missing.Evidence.Count == 1 && missingComposer.Request!.Candidates[0].Context is null, "missing introduction");
var overflowComposer = new MultiComposer(["c1"]);
new ScryLookup(new MultiSearch("# Article\n" + new string('x', TwoCall.ContextLimit + 1)), overflowComposer).LookupOutcome("inquiry", _ => { });
Check(overflowComposer.Request!.Candidates[0].Context!.Contains("[truncated]"), "TRUNCATE introduction marked");
var contextComposer = new MultiComposer(["c1"]);
new ScryLookup(new ManyIntroductions(), contextComposer).LookupOutcome("inquiry", _ => { });
Check(contextComposer.Request!.Candidates.Any(c => c.Context!.Contains("[truncated]") || c.Aliases.Any(a => a.Contains("[truncated]"))), "TRUNCATE aggregate candidate marked");
var aggregateSearch = new ManyIntroductions();
var aggregateHits = TwoCall.Candidates("inquiry", aggregateSearch.Search("inquiry"));
var aggregateOffers = aggregateHits.Select((h, i) => new TwoCallCandidate($"c{i + 1}", h.Section.Title, h.Section.Heading,
    SnippetPreview.Excerpt(h.Section.Text, "inquiry"), aggregateSearch.GetArticleContext(h.Section)?.Text, h.Section.Aliases)).ToArray();
Check(TwoCall.Input(SnippetPreview.Project("inquiry", aggregateOffers)) == TwoCall.Input(contextComposer.Request!),
    "PREVIEW aggregate projection parity with real selector");
var validationComposer = new MultiComposer(["c1"]) { Answer = "# Article\nIntro with qualifier." };
Check(!new ScryLookup(multiSearch, validationComposer).LookupOutcome("inquiry", _ => { }).Accepted, "introduction included in validation");
var largeEvidenceComposer = new MultiComposer(["c1"]);
var largeResult = new ScryLookup(new LargeEvidence(), largeEvidenceComposer).LookupOutcome("inquiry", _ => { });
Check(largeEvidenceComposer.Evidence![0].Text.Contains("[truncated]") && largeResult.Evidence[0].Evidence.Text == largeEvidenceComposer.Evidence[0].Text, "TRUNCATE evidence retained exactly");
var oneComposer = new MultiComposer(["c1"]);
var oneTrace = new List<string>();
var oneDiagnostic = new List<string>();
var oneResult = new ScryLookup(new LargeEvidence(), oneComposer).LookupOutcome("inquiry", new ScryOptions(OneCall: true), oneTrace.Add, oneDiagnostic.Add);
Check(oneResult.Evidence[0].Evidence.Text == oneComposer.Evidence![0].Text &&
    oneComposer.Evidence[0].Text.EndsWith("[truncated]") && oneTrace.Contains("context=truncated stage=synthesis"), "TRUNCATE one-call evidence and notice");
Check(oneDiagnostic.Select(s => JsonDocument.Parse(s).RootElement.Clone()).Single(e => e.GetProperty("event").GetString() == "synthesis_evidence")
    .GetProperty("evidence").GetRawText() == JsonSerializer.Serialize(oneComposer.Evidence.Select(SingleScryProtocol.Project)), "TRUNCATE one-call trace projection");
var fairComposer = new MultiComposer(["c1", "c2", "c3"]);
var fairResult = new ScryLookup(new FairSearch(), fairComposer).LookupOutcome("inquiry", _ => { });
Check(fairResult.Evidence.Count == 3 && fairResult.Evidence.All(e => e.Evidence.Text.EndsWith("[truncated]") &&
    !char.IsHighSurrogate(e.Evidence.Text[e.Evidence.Text.IndexOf("[truncated]") - 1])), "TRUNCATE fair Unicode-safe evidence");
var countSearch = new CountingSearch();
var countEvents = new List<string>();
new ScryLookup(countSearch, new FakeComposer()).LookupOutcome("inquiry", new ScryOptions(OneCall: true), _ => { }, countEvents.Add);
Check(countSearch.Calls == 1 && countEvents.Select(s => JsonDocument.Parse(s).RootElement.Clone())
    .Single(e => e.GetProperty("event").GetString() == "rankings").GetProperty("hits").GetArrayLength() == 5,
    "TRACE one-call full rankings from one search");
foreach (var oneCall in new[] { true, false })
{
    var copyResult = new ScryLookup(new CopySearch(), new CopyComposer()).LookupOutcome("inquiry", new ScryOptions(OneCall: oneCall, Alias: true), _ => { });
    Check(!copyResult.Accepted, $"TRUNCATE rejects copied source without synthetic marker oneCall={oneCall}");
}
foreach (var oneCall in new[] { true, false })
{
    var markerResult = new ScryLookup(new MarkerSearch(), new MarkerComposer()).LookupOutcome("inquiry", new ScryOptions(OneCall: oneCall), _ => { });
    Check(markerResult.Accepted, $"TRUNCATE preserves authored marker oneCall={oneCall}");
}
var extremeComposer = new MultiComposer(["c1", "c2", "c3"]);
var extremeResult = new ScryLookup(new ExtremeSearch(), extremeComposer).LookupOutcome("inquiry", _ => { });
Check(extremeResult.Accepted && extremeComposer.Request!.Candidates.Count == 20 &&
    extremeComposer.Request.Candidates.All(c => c.Aliases.Length == 16 && c.Aliases.Any(a => a.Contains("[truncated]"))),
    "TRUNCATE extreme alias and field budgets do not fail");
var extremeOneComposer = new MultiComposer(["c1"]);
var extremeOne = new ScryLookup(new ExtremeSearch(), extremeOneComposer).LookupOutcome("inquiry", new ScryOptions(OneCall: true, Alias: true), _ => { });
Check(extremeOne.Accepted && extremeOne.Evidence.Count == 3 && extremeOne.Evidence.All(e => e.Evidence.Aliases!.Length == 16), "TRUNCATE extreme one-call aliases");
var temp = Path.Combine(Path.GetTempPath(), "twocall-check-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
try
{
    var vault = Path.Combine(temp, "vault");
    Directory.CreateDirectory(vault);
    File.WriteAllText(Path.Combine(vault, "Article.md"), "---\nid: article\naliases: [Alternate]\n---\nPreamble\n## Before\nBody\n# Article\nA qualified introduction.\n## First\nFirst body. 😀\n" + fallbackSource + "\n# Other\nAnother introduction.\n## Second\nSecond body.\n# Empty\n---\n## After\nBody\n");
    var compiled = VaultCompiler.Compile(vault);
    var package = Path.Combine(temp, "package.sqlite");
    SqliteKnowledgePackage.Create(package, compiled);
    var sqlite = new SqliteKnowledgeSearch(package);
    var first = compiled.Sections.Single(s => s.Heading == "First");
    var second = compiled.Sections.Single(s => s.Heading == "Second");
    Check(sqlite.GetArticleContext(first)!.Text.Contains("A qualified introduction."), "SQLite first introduction");
    Check(sqlite.GetArticleContext(second)!.Text.Contains("Another introduction."), "SQLite preceding H1");
    Check(sqlite.GetArticleContext(compiled.Sections.Single(s => s.Heading == "Article")) is null, "SQLite selected H1");
    Check(sqlite.GetArticleContext(compiled.Sections.Single(s => s.Heading == "Before")) is null, "SQLite preamble is not introduction");
    Check(sqlite.GetArticleContext(compiled.Sections.Single(s => s.Heading == "After")) is null, "SQLite empty H1");
    using var previewOut = new StringWriter();
    using var previewError = new StringWriter();
    Check(DevelopmentCommands.TryRun(["--preview-snippets", package, "First"], previewOut, previewError, out var previewCode) && previewCode == 0,
        "PREVIEW SQLite command succeeds");
    using var previewJson = JsonDocument.Parse(previewOut.ToString());
    var requestInput = previewJson.RootElement.GetProperty("input").GetRawText();
    Check(previewJson.RootElement.GetProperty("diagnostics")[0].GetProperty("spans").GetArrayLength() > 0 &&
        previewJson.RootElement.GetProperty("diagnostics")[0].GetProperty("terms").GetArrayLength() > 0,
        "PREVIEW separate match diagnostics");
    var selectedHits = TwoCall.Candidates("First", sqlite.Search("First"));
    var expected = selectedHits.Select((h, i) => new TwoCallCandidate($"c{i + 1}", h.Section.Title, h.Section.Heading,
        SnippetPreview.Excerpt(h.Section.Text, "First"), null, h.Section.Aliases)).ToArray();
    Check(requestInput == TwoCall.Input(SnippetPreview.Project("First", expected)), "PREVIEW shared bounded selector input");
    var actualSelector = new FakeComposer();
    new ScryLookup(sqlite, actualSelector).LookupOutcome("First", _ => { });
    var sqliteSnippetSelector = new FakeComposer();
    new ScryLookup(sqlite, sqliteSnippetSelector).LookupOutcome("First", new ScryOptions(Snippets: true), _ => { });
    Check(requestInput == TwoCall.Input(sqliteSnippetSelector.Request!), "SNIPPETS SQLite preview command exact equivalence");
    Check(previewJson.RootElement.GetProperty("input").GetProperty("knowledge_candidates").EnumerateArray()
        .All(c => c.GetProperty("article_introduction").ValueKind == JsonValueKind.Null),
        "PREVIEW excludes introductions without changing normal selection");
    Check(actualSelector.Request!.Candidates.Any(c => c.Context is not null), "PREVIEW normal selection retains introductions");
    Check(previewError.ToString().Contains("sensitive", StringComparison.OrdinalIgnoreCase), "PREVIEW sensitive warning");
    var rankingBefore = sqlite.Search("First").Select(h => (h.Section.Path, h.Section.Heading, h.Score)).ToArray();
    using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={package};Pooling=False"))
    {
        connection.Open();
        using var count = connection.CreateCommand();
        count.CommandText = "SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN ('preview_chunks', 'preview_chunk_format')";
        Check(Convert.ToInt32(count.ExecuteScalar()) == 0, "PREVIEW compilation does not store chunks");
        using var legacy = connection.CreateCommand();
        legacy.CommandText = """
            CREATE TABLE preview_chunk_format (version INTEGER NOT NULL);
            INSERT INTO preview_chunk_format VALUES (1);
            CREATE TABLE preview_chunks (section_id INTEGER, chunk_order INTEGER, start_offset INTEGER, end_offset INTEGER);
            """;
        legacy.ExecuteNonQuery();
        var boundaries = new List<int> { 0, 1 };
        while (boundaries[^1] < first.Text.Length) boundaries.Add(Math.Min(first.Text.Length, boundaries[^1] + 100));
        for (var i = 0; i + 1 < boundaries.Count; i++)
        {
            using var insert = connection.CreateCommand();
            insert.CommandText = "INSERT INTO preview_chunks VALUES ((SELECT id FROM sections WHERE heading='First'), $order, $start, $end)";
            insert.Parameters.AddWithValue("$order", i);
            insert.Parameters.AddWithValue("$start", boundaries[i]);
            insert.Parameters.AddWithValue("$end", boundaries[i + 1]);
            insert.ExecuteNonQuery();
        }
    }
    using var legacyOut = new StringWriter();
    Check(DevelopmentCommands.TryRun(["--preview-snippets", package, "First"], legacyOut, TextWriter.Null, out var legacyCode)
        && legacyCode == 0 && legacyOut.ToString() == previewOut.ToString(), "PREVIEW ignores legacy chunk tables");
    var legacySelector = new FakeComposer();
    new ScryLookup(sqlite, legacySelector).LookupOutcome("First", new ScryOptions(Snippets: true), _ => { });
    Check(TwoCall.Input(legacySelector.Request!) == requestInput, "SNIPPETS ignores legacy chunk tables");
    using var fallbackPackageOut = new StringWriter();
    Check(DevelopmentCommands.TryRun(["--preview-snippets", package, "Alternate"], fallbackPackageOut, TextWriter.Null, out var fallbackCode)
        && fallbackCode == 0 && fallbackPackageOut.ToString().Contains("\"fallback\":true"), "PREVIEW alias-only fallback");
    Check(rankingBefore.SequenceEqual(sqlite.Search("First").Select(h => (h.Section.Path, h.Section.Heading, h.Score))),
        "PREVIEW legacy tables do not affect search ranking");
    using var emptyOut = new StringWriter();
    Check(DevelopmentCommands.TryRun(["--preview-snippets", package, "nonexistentzzzz"], emptyOut, TextWriter.Null, out var emptyCode)
        && emptyCode == 0 && emptyOut.ToString().Contains("no_match"), "PREVIEW no match");
}
finally { Directory.Delete(temp, true); }
var ranked = Enumerable.Range(0, 30).Select(i => new SearchHit(
    new KnowledgeSection(i.ToString(), i >= 12 ? "Silver Fox" : $"Other {i}", "Section", "text",
        i == 13 ? "12.md" : $"{i}.md", [], []), 0, [])).ToArray();
var promoted = TwoCall.Candidates("Silver Fox", ranked);
Check(promoted.Count == 20 && promoted.Skip(12).Take(4).Select(h => h.Section.Path).Distinct().Count() == 4,
    "at most four distinct subject articles");
Check(promoted[16] == ranked[13], "lexical fill after promotion");
var topicSearch = new TopicSearch();
var topicGraph = new TopicGraph();
var topicOutput = new StringWriter();
var topicShell = new Shell(topicOutput, new ScriptedParser(), new ScryLookup(topicSearch, new TopicComposer(), topicGraph));
topicShell.Execute("scry initial");
var topicText = topicOutput.ToString();
Check(topicText.Contains("1. --one-call") && topicText.Contains("2. Incoming") && topicText.Contains("3. Later") &&
    !topicText.Contains("4.") && !topicText.Contains("Disconnected"), "RELATED ranked distinct direct options after insufficient result");
topicShell.Execute("1");
Check(topicSearch.Queries.Last() == "--one-call", "RELATED selection is literal and bypasses parser and options");
topicShell.Execute("99");
Check(topicOutput.ToString().Contains("Choose a related topic from 1 to 3.") && topicSearch.Queries.Count == 2,
    "RELATED out of range consumes menu");
topicShell.Execute("scry initial");
topicShell.Execute("help");
topicShell.Execute("1");
Check(topicSearch.Queries.Count == 3, "RELATED other input dismisses menu and restores parser");
var oneOutput = new StringWriter();
new Shell(oneOutput, null, new ScryLookup(new TopicSearch(), new TopicComposer(), new TopicGraph()))
    .Execute("scry --one-call initial");
Check(oneOutput.ToString().Contains("retired") && !oneOutput.ToString().Contains("RELATED TOPICS"),
    "RELATED retired one-call does not offer topics");
var failOutput = new StringWriter();
new Shell(failOutput, null, new ScryLookup(new TopicSearch(), new TopicComposer(), new TopicGraph { Fail = true }))
    .Execute("scry initial");
Check(failOutput.ToString().Contains("A synthesized answer.") && !failOutput.ToString().Contains("RELATED TOPICS"),
    "RELATED graph failure preserves scry");
var rejectedOutput = new StringWriter();
new Shell(rejectedOutput, null, new ScryLookup(new TopicSearch(), new TopicComposer { Reject = true }, new TopicGraph()))
    .Execute("scry initial");
Check(!rejectedOutput.ToString().Contains("RELATED TOPICS"), "RELATED rejected entry has no menu");
Check(rejectedOutput.ToString().Contains("state=validate valid=false") &&
    rejectedOutput.ToString().Contains("could not produce an acceptable entry"),
    "VALIDATE rejected trace reports false and error");
var colorSearch = new TopicColorSearch();
var colorSpeculation = new TopicSpeculation();
var colorApocrypha = new TopicApocrypha();
var colorOutput = new StringWriter();
var colorShell = new Shell(colorOutput, null, new ScryLookup(colorSearch, new TopicComposer(), new TopicGraph()),
    colorSpeculation, apocrypha: colorApocrypha, colorRoll: () => 0);
for (var i = 0; i < 4; i++) colorShell.Execute($"scry query{i}");
colorOutput.GetStringBuilder().Clear();
colorShell.Execute("scry query4");
var colorText = colorOutput.ToString();
var specPosition = colorText.IndexOf("Synthetic speculation.", StringComparison.Ordinal);
var apoPosition = colorText.IndexOf("Synthetic apocrypha.", StringComparison.Ordinal);
var menuPosition = colorText.IndexOf("[RELATED TOPICS]", StringComparison.Ordinal);
Check(specPosition >= 0 && apoPosition < 0 && menuPosition > specPosition &&
    colorText.IndexOf("1. --one-call", menuPosition, StringComparison.Ordinal) > menuPosition &&
    colorSpeculation.Calls == 1 && colorApocrypha.Calls == 0 && colorSearch.Calls == 5,
    "RELATED menu follows speculation while insufficient evidence blocks apocrypha");
var expirySearch = new TopicSearch();
var expiryOutput = new StringWriter();
var expiryShell = new Shell(expiryOutput, null, new ScryLookup(expirySearch, new TopicComposer(), new TopicGraph()));
expiryShell.Execute("scry initial");
expiryShell.Execute("99");
expiryShell.Execute("1");
Check(expirySearch.Queries.Last() == "1", "RELATED invalid selection expires menu");
expiryShell.Execute("scry initial");
expiryShell.Execute(" ");
expiryShell.Execute("1");
Check(expirySearch.Queries.Last() == "1", "RELATED blank input expires menu");
var recoveringGraph = new TopicGraph { Fail = true };
var recoveryOutput = new StringWriter();
var recoveryShell = new Shell(recoveryOutput, null, new ScryLookup(new TopicSearch(), new TopicComposer(), recoveringGraph));
recoveryShell.Execute("scry initial");
recoveringGraph.Fail = false;
recoveryShell.Execute("scry retry");
Check(recoveryOutput.ToString().Contains("[RELATED TOPICS]"), "RELATED graph failure leaves shell able to offer later menu");
// Oracle suggestions use report seeds, not graph scores or the older packet's limited anchors.
var oracleDocs = new[] { new OfflineOraclePacket.Document("anchor", "galaxy.orr"),
    new OfflineOraclePacket.Document("session", "session.id") };
OfflineOraclePacket.Packet OraclePacket(string q, IReadOnlyList<string> paths) =>
    OfflineOraclePacket.FromGraph(q, paths, oracleDocs, []);
OracleTrailPreview.Result OracleTrail(IReadOnlyList<OracleTrailPreview.ScryRecord> trail, bool omitted) =>
    OracleTrailPreview.BuildRecords(trail, omitted, oracleDocs, []);
var oracleSearch = new OracleTopicSearch();
var oracleComposer = new TopicOracle();
{
    IInquirySession api = new RunningInquirySession(sink =>
        new Shell(TextWriter.Null, null, new StubLookup(), handoffUpdate: sink));
    using var subscription = api.Attach();
    Check(subscription.Initial.Activity == InquiryActivity.Ready, "CONTRACT engine implements frontend interface");
}
{
    var store = RecordStore.FromPlaintext([
        new("fixture-id", "Synthetic Match", "letter", "Fixture", "searchable body")]);
    var session = new RunningInquirySession(sink => new Shell(TextWriter.Null, null,
        new SessionCreativeLookup(true), records: store.CreateSession(), handoffUpdate: sink));
    Check(session.SubmitActionAsync(new(InquiryActionKind.Scour, "Synthetic")).GetAwaiter().GetResult(),
        "TRANSCRIPT search fixture completes");
    using var first = session.Attach();
    var menuId = first.Initial.RecordSearch!.MenuId!.Value;
    Check(first.Initial.Transcript is [
        { Action: InquiryActionKind.Scour, Text: "Synthetic" },
        { ResponseId: HandoffResponseId.RecordSearch, RecordSearch.Status: RecordSearchStatus.Success }],
        "TRANSCRIPT structured record search follows its input");
    Check(session.SubmitActionAsync(new(InquiryActionKind.Scour, "\"")).GetAwaiter().GetResult() &&
        session.SubmitInquiryAsync("another question").GetAwaiter().GetResult(),
        "TRANSCRIPT later actions complete");
    using var later = session.Attach();
    Check(later.Initial.RecordSearch is null &&
        later.Initial.Transcript is [
            { TurnId: 1, Action: InquiryActionKind.Scour },
            { TurnId: 1, ResponseId: HandoffResponseId.RecordSearch, RecordSearch: { Status: RecordSearchStatus.Success } },
            { TurnId: 2, Action: InquiryActionKind.Scour },
            { TurnId: 2, ResponseId: HandoffResponseId.RecordSearch, RecordSearch: { Status: RecordSearchStatus.InvalidQuery } },
            { TurnId: 3, Action: InquiryActionKind.Scry },
            { TurnId: 3, ResponseId: HandoffResponseId.Scry }] &&
        !session.SelectRecordAsync(menuId, 1).GetAwaiter().GetResult(),
        "TRANSCRIPT past search blocks persist while old choices expire");
}
{
    var session = new RunningInquirySession(sink => new Shell(TextWriter.Null, null,
        new ScryLookup(new TopicSearch(), new TopicComposer(), new TopicGraph()),
        colorRoll: () => 99, handoffUpdate: sink));
    using var slow = session.Attach();
    for (var i = 0; i < 30; i++)
        Check(session.SubmitInquiryAsync($"test {i}").GetAwaiter().GetResult(), "SESSION overflow fixture turn");
    while (slow.Updates.TryRead(out _)) { }
    var overflow = false;
    try { slow.Updates.Completion.GetAwaiter().GetResult(); }
    catch (InvalidOperationException) { overflow = true; }
    using var reattached = session.Attach();
    Check(overflow && reattached.Initial.Activity == InquiryActivity.Ready &&
        reattached.Initial.Conversation.Any(x => x.TurnId == 30 && x.ResponseId == HandoffResponseId.Scry),
        "SESSION slow subscriber detaches with error and reattaches to latest snapshot");
}
foreach (var explicitOracle in new[] { false, true })
{
    var failedSession = new RunningInquirySession(sink => new Shell(TextWriter.Null, null,
        new ImmediateFailureLookup(), oraclePreview: OraclePacket, oracle: new ImmediateFailureOracle(), handoffUpdate: sink));
    var failedTask = explicitOracle
        ? failedSession.SubmitActionAsync(new(InquiryActionKind.Oracle, "test"))
        : failedSession.SubmitInquiryAsync("test");
    var propagated = false;
    try { failedTask.GetAwaiter().GetResult(); } catch (InvalidOperationException) { propagated = true; }
    using var failedView = failedSession.Attach();
    Check(propagated && failedView.Initial.Activity == InquiryActivity.Ready &&
        failedView.Initial.Conversation[^1] is { IsError: true, Status: InquiryResponseStatus.Interrupted } failure &&
        failure.ResponseId == (explicitOracle ? HandoffResponseId.Oracle : HandoffResponseId.Scry) &&
        !failure.Text.Contains("private"),
        $"SESSION unexpected failure before fragments is visible and sanitized (oracle={explicitOracle})");
}
{
    var store = RecordStore.FromPlaintext([
        new("opaque-a", "Synthetic Alpha", "letter", "Sender", "record payload\n")]);
    var opened = store.CreateSession();
    var terminal = new StringWriter();
    var session = new RunningInquirySession(sink => new Shell(terminal, null, new StubLookup(),
        records: opened, handoffUpdate: sink));
    Check(session.SubmitActionAsync(new(InquiryActionKind.Scour, "Alpha")).GetAwaiter().GetResult(),
        "SESSION record selection fixture");
    using var first = session.Attach();
    var menuId = first.Initial.RecordSearch!.MenuId!.Value;
    Check(session.SelectRecordAsync(menuId, 1).GetAwaiter().GetResult(),
        "SESSION offered record opens");
    using var view = session.Attach();
    Check(view.Initial.RecordSearch is null && view.Initial.Conversation[^1] is {
        ResponseId: HandoffResponseId.Record, Text: "record payload\n", IsError: false } &&
        opened.IsOpen("opaque-a") && terminal.ToString().EndsWith("record payload\n") &&
        !session.SelectRecordAsync(menuId, 1).GetAwaiter().GetResult(),
        "SESSION record payload retained once and choice consumed");
    Check(view.Initial.Transcript is [
        { TurnId: 1, Action: InquiryActionKind.Scour },
        { TurnId: 1, ResponseId: HandoffResponseId.RecordSearch, RecordSearch.Rows.Length: 1 },
        { TurnId: 2, Action: InquiryActionKind.RecordSelection },
        { TurnId: 2, ResponseId: HandoffResponseId.Record, Text: "record payload\n" }],
        "TRANSCRIPT record search precedes selected record without active choice");
    Check(session.SubmitActionAsync(new(InquiryActionKind.Scour, "Alpha")).GetAwaiter().GetResult(),
        "SESSION record offer refreshed");
    using var newer = session.Attach();
    var newerId = newer.Initial.RecordSearch!.MenuId!.Value;
    Check(newerId != menuId && !session.SelectRecordAsync(menuId, 1).GetAwaiter().GetResult(),
        "SESSION stale record choice rejected");
    using var afterStaleRecord = session.Attach();
    Check(afterStaleRecord.Initial.RecordSearch?.MenuId == newerId &&
        !session.SelectRecordAsync(newerId, 99).GetAwaiter().GetResult(),
        "SESSION stale record choice preserves newer offer and invalid consumes it");
    using var afterInvalidRecord = session.Attach();
    Check(afterInvalidRecord.Initial.RecordSearch is null &&
        !session.SelectRecordAsync(newerId, 1).GetAwaiter().GetResult(),
        "SESSION invalid record choice expires menu");
}
{
    var store = RecordStore.FromPlaintext([
        new("unsafe-id", "Unsafe Fixture", "letter", "Sender", "bad\u0001payload")]);
    var recordSession = store.CreateSession();
    var session = new RunningInquirySession(sink => new Shell(TextWriter.Null, null, new StubLookup(),
        records: recordSession, handoffUpdate: sink));
    session.SubmitActionAsync(new(InquiryActionKind.Scour, "Unsafe")).GetAwaiter().GetResult();
    using var menu = session.Attach();
    Check(session.SelectRecordAsync(menu.Initial.RecordSearch!.MenuId!.Value, 1).GetAwaiter().GetResult(),
        "SESSION unsafe record request completes");
    using var view = session.Attach();
    Check(view.Initial.Conversation[^1] is { ResponseId: HandoffResponseId.Record, IsError: true } &&
        view.Initial.Conversation[^1].RecordSelection is null &&
        !recordSession.IsOpen("unsafe-id") && !view.Initial.Conversation[^1].Text.Contains("payload"),
        "SESSION unsafe record body is not opened or projected");
}
{
    var store = RecordStore.FromPlaintext([
        new("a", "Duplicate", "letter", "Sender", "first payload"),
        new("b", "Duplicate", "letter", "Sender", "second payload")]);
    var session = new RunningInquirySession(sink => new Shell(TextWriter.Null, null, new StubLookup(),
        records: store.CreateSession(), scourPolicy: new ScourDisplayPolicy(10, [ScourColumn.Title]),
        handoffUpdate: sink));
    session.SubmitActionAsync(new(InquiryActionKind.Scour, "Duplicate")).GetAwaiter().GetResult();
    using var first = session.Attach();
    var firstId = first.Initial.RecordSearch!.MenuId!.Value;
    Check(first.Initial.RecordSearch.Rows.Length == 2 &&
        first.Initial.RecordSearch.Rows[0].Cells.SequenceEqual(first.Initial.RecordSearch.Rows[1].Cells),
        "RECORD-LINK duplicate visible rows fixture");
    Check(session.SelectRecordAsync(firstId, 2).GetAwaiter().GetResult(), "RECORD-LINK first selection completes");
    session.SubmitActionAsync(new(InquiryActionKind.Scour, "Duplicate")).GetAwaiter().GetResult();
    using var second = session.Attach();
    var secondId = second.Initial.RecordSearch!.MenuId!.Value;
    Check(!session.SelectRecordAsync(firstId, 1).GetAwaiter().GetResult(), "RECORD-LINK stale selection rejected");
    Check(session.SelectRecordAsync(secondId, 1).GetAwaiter().GetResult(), "RECORD-LINK second selection completes");
    using var reattached = session.Attach();
    var responses = reattached.Initial.Transcript.Where(x => x.ResponseId == HandoffResponseId.Record).ToArray();
    Check(firstId != secondId && responses.Length == 2 &&
        responses[0].RecordSelection == new RecordSelectionReference(firstId, 2) &&
        responses[0].Text == "second payload" &&
        responses[1].RecordSelection == new RecordSelectionReference(secondId, 1) &&
        responses[1].Text == "first payload" &&
        reattached.Initial.Transcript.Where(x => x.ResponseId != HandoffResponseId.Record)
            .All(x => x.RecordSelection is null),
        "RECORD-LINK successful responses retain original menu and row across reattachment");
}
{
    var recordStore = RecordStore.FromPlaintext([
        new("id-a", "Synthetic Alpha", "letter", "Synthetic Sender", "secret body keyword"),
        new("id-b", "Synthetic Beta", "letter", "Synthetic Sender", "another keyword body")]);
    var terminal = new StringWriter();
    var recordSession = recordStore.CreateSession();
    var session = new RunningInquirySession(sink => new Shell(terminal, null, new StubLookup(),
        records: recordSession, scourPolicy: new ScourDisplayPolicy(1, [ScourColumn.Title]),
        handoffUpdate: sink));
    Check(session.SubmitActionAsync(new(InquiryActionKind.Scour, "keyword")).GetAwaiter().GetResult(),
        "SESSION record search completes");
    using var found = session.Attach();
    Check(found.Initial.RecordSearch is { Status: RecordSearchStatus.Success, More: true } report &&
        report.Rows.Length == 1 && report.Rows[0].Cells is [{ Column: ScourColumn.Title }] &&
        !report.Rows[0].Cells.Any(c => c.Value.Contains("secret") || c.Value.Contains("id-")) &&
        terminal.ToString().Contains("[more results omitted]") && recordSession.OpenedRecords().Count == 0,
        "SESSION record search exposes only configured safe metadata");
    Check(session.SubmitActionAsync(new(InquiryActionKind.Scour, "\"")).GetAwaiter().GetResult(),
        "SESSION invalid record search completes");
    using var invalid = session.Attach();
    Check(invalid.Initial.RecordSearch is { Status: RecordSearchStatus.InvalidQuery, Rows.Length: 0 } &&
        terminal.ToString().Contains("Invalid scour query."),
        "SESSION invalid record search replaces prior result");
    Check(session.SubmitActionAsync(new(InquiryActionKind.Scour, "nomatchingfixture")).GetAwaiter().GetResult(),
        "SESSION empty record search completes");
    using var emptyRecordSearch = session.Attach();
    Check(emptyRecordSearch.Initial.RecordSearch is { Status: RecordSearchStatus.Success, Rows.Length: 0, More: false },
        "SESSION no record matches differs from invalid query");
}
{
    var session = new RunningInquirySession(sink => new Shell(TextWriter.Null, null, new StubLookup(), handoffUpdate: sink));
    Check(session.SubmitActionAsync(new(InquiryActionKind.Scour, "anything")).GetAwaiter().GetResult(),
        "SESSION unavailable record search completes");
    using var view = session.Attach();
    Check(view.Initial.RecordSearch is { Status: RecordSearchStatus.Unavailable, Rows.Length: 0 },
        "SESSION unavailable record search is explicit");
}
{
    var relatedSearchFixture = new TopicSearch();
    var terminal = new StringWriter();
    var session = new RunningInquirySession(sink => new Shell(terminal, null,
        new ScryLookup(relatedSearchFixture, new TopicComposer(), new TopicGraph()), handoffUpdate: sink));
    Check(session.SubmitInquiryAsync("initial").GetAwaiter().GetResult(), "SESSION related fixture");
    using var first = session.Attach();
    var offered = first.Initial.RelatedTopics!;
    Check(offered.Titles.SequenceEqual(["--one-call", "Incoming", "Later"]) &&
        terminal.ToString().Contains("[RELATED TOPICS]"),
        "SESSION related snapshot matches CLI menu");
    Check(session.SelectRelatedTopicAsync(offered.Id, 1).GetAwaiter().GetResult() &&
        relatedSearchFixture.Queries.Last() == "--one-call",
        "SESSION offered related title selects literal scry");
    using var next = session.Attach();
    var replacement = next.Initial.RelatedTopics!;
    Check(replacement.Id != offered.Id &&
        !session.SelectRelatedTopicAsync(offered.Id, 1).GetAwaiter().GetResult(),
        "SESSION stale related choice rejected");
    using var afterStale = session.Attach();
    Check(afterStale.Initial.RelatedTopics?.Id == replacement.Id,
        "SESSION stale related choice does not dismiss current menu");
    Check(!session.SelectRelatedTopicAsync(replacement.Id, 99).GetAwaiter().GetResult(),
        "SESSION invalid related index rejected");
    using var afterInvalid = session.Attach();
    Check(afterInvalid.Initial.RelatedTopics is null &&
        !session.SelectRelatedTopicAsync(replacement.Id, 1).GetAwaiter().GetResult(),
        "SESSION invalid related choice expires its menu");
    Check(session.SubmitInquiryAsync("another").GetAwaiter().GetResult(), "SESSION new related menu");
    using var beforeDismiss = session.Attach();
    var dismissed = beforeDismiss.Initial.RelatedTopics!;
    Check(session.SubmitActionAsync(new(InquiryActionKind.Speculation, "other")).GetAwaiter().GetResult(),
        "SESSION other action dismisses related menu");
    using var afterDismiss = session.Attach();
    Check(afterDismiss.Initial.RelatedTopics is null &&
        !session.SelectRelatedTopicAsync(dismissed.Id, 1).GetAwaiter().GetResult(),
        "SESSION unrelated action expires related menu");
}
{
    var oracleRelatedSearch = new OracleTopicSearch();
    var relatedTerminal = new StringWriter();
    var session = new RunningInquirySession(sink => new Shell(relatedTerminal, null,
        new ScryLookup(oracleRelatedSearch, new TopicComposer(), new TopicGraph()),
        oraclePreview: OraclePacket, oracle: new TopicOracle(), handoffUpdate: sink));
    Check(session.SubmitActionAsync(new(InquiryActionKind.Oracle)).GetAwaiter().GetResult(),
        "SESSION oracle related fixture");
    using var view = session.Attach();
    Check(view.Initial.RelatedTopics is { Titles.Length: 3 } menu &&
        menu.Titles.SequenceEqual(["--one-call", "Incoming", "Later"]) &&
        relatedTerminal.ToString().Contains("1. --one-call"),
        "SESSION oracle related menu projected");
}
foreach (var mode in new[] { InquiryActionKind.Oracle, InquiryActionKind.Speculation, InquiryActionKind.Apocrypha })
foreach (var outcome in new[] { "accepted", "rejected", "interrupted", "unexpected" })
{
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var terminal = new StringWriter();
    var display = new ProvisionalDisplay(terminal);
    display.SetEnabled("synthetic", true);
    var provider = new StreamingCreativeFixture(display, entered, release, mode == InquiryActionKind.Oracle ? "oracle" : "creative", outcome);
    var session = new RunningInquirySession(sink => new Shell(terminal, null,
        new SessionCreativeLookup(true), provider, apocrypha: provider, oraclePreview: OraclePacket,
        oracle: provider, provisionalDisplay: display, handoffUpdate: sink));
    if (mode == InquiryActionKind.Apocrypha)
        Check(session.SubmitInquiryAsync("seed").GetAwaiter().GetResult(), "SESSION explicit apocrypha seed");
    var task = session.SubmitActionAsync(new(mode, "--literal question"));
    try
    {
        Check(entered.Wait(TimeSpan.FromSeconds(5)), "SESSION explicit provider reached");
        using var mid = session.Attach();
        var id = mode switch { InquiryActionKind.Oracle => HandoffResponseId.Oracle,
            InquiryActionKind.Speculation => HandoffResponseId.Speculation, _ => HandoffResponseId.Apocrypha };
        Check(mid.Initial.Conversation[^1] is { Text: "draft piece", Status: InquiryResponseStatus.Provisional } line &&
            line.ResponseId == id && provider.Query == "--literal question" &&
            mid.Initial.Conversation[^2].Action == mode &&
            !session.SubmitActionAsync(new(InquiryActionKind.Oracle, "busy")).GetAwaiter().GetResult(),
            "SESSION explicit typed action preserves literal query and provisional mode");
        release.Set();
        if (outcome == "unexpected")
        {
            var threw = false;
            try { task.GetAwaiter().GetResult(); } catch (InvalidOperationException) { threw = true; }
            Check(threw, "SESSION explicit unexpected failure reported");
        }
        else Check(task.GetAwaiter().GetResult(), "SESSION explicit command completes");
        using var final = session.Attach();
        var explicitResult = final.Initial.Conversation[^1];
        var status = outcome switch { "accepted" => InquiryResponseStatus.Accepted,
            "rejected" => InquiryResponseStatus.Rejected, _ => InquiryResponseStatus.Interrupted };
        Check(explicitResult.ResponseId == id && explicitResult.Status == status &&
            final.Initial.Activity == InquiryActivity.Ready &&
            final.Initial.Conversation.Count(x => x.TurnId == explicitResult.TurnId && x.ResponseId == id) == 1 &&
            terminal.ToString().Split("draft piece").Length == 2,
            $"SESSION explicit action streaming disposition ({mode}, {outcome})");
    }
    finally { release.Set(); }
}
{
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim(true);
    var terminal = new StringWriter();
    var display = new ProvisionalDisplay(terminal);
    var provider = new StreamingCreativeFixture(display, entered, release, "oracle", "accepted");
    var session = new RunningInquirySession(sink => new Shell(terminal, null,
        new SessionCreativeLookup(true), provider, apocrypha: provider, oraclePreview: OraclePacket,
        oracle: provider, provisionalDisplay: display, handoffUpdate: sink));
    Check(session.SubmitActionAsync(new(InquiryActionKind.Oracle)).GetAwaiter().GetResult() &&
        provider.Query == "What is Orr?", "SESSION explicit oracle defaults without prior inquiry");
    Check(session.SubmitActionAsync(new(InquiryActionKind.Speculation)).GetAwaiter().GetResult() &&
        provider.Query == "What is Orr?", "SESSION explicit questionless speculation uses latest query");
    Check(session.SubmitActionAsync(new(InquiryActionKind.Apocrypha, "question")).GetAwaiter().GetResult(),
        "SESSION unqualified apocrypha completes");
    using var view = session.Attach();
    Check(view.Initial.Conversation[^1] is { ResponseId: HandoffResponseId.Apocrypha, IsError: true } &&
        terminal.ToString().Contains("Apocrypha requires a validated"),
        "SESSION unqualified apocrypha fails before provider and returns ready");
}
foreach (var mode in new[] { "oracle", "speculation", "apocrypha" })
foreach (var outcome in new[] { "accepted", "rejected", "interrupted", "unexpected" })
{
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var terminal = new StringWriter();
    var display = new ProvisionalDisplay(terminal);
    display.SetEnabled("synthetic", true);
    var provider = new StreamingCreativeFixture(display, entered, release, mode, outcome);
    var session = new RunningInquirySession(sink => new Shell(terminal, null,
        mode == "oracle" ? new ScryLookup(new EmptySearch(), new TopicComposer()) : new SessionCreativeLookup(mode == "apocrypha"),
        provider, apocrypha: provider, colorRoll: () => 0, oraclePreview: OraclePacket,
        oracle: provider, provisionalDisplay: display, handoffUpdate: sink));
    if (mode != "oracle")
        for (var i = 0; i < 4; i++)
            Check(session.SubmitInquiryAsync("unlock").GetAwaiter().GetResult(), "SESSION streaming color unlock");
    var operation = session.SubmitInquiryAsync("trigger");
    try
    {
        Check(entered.Wait(TimeSpan.FromSeconds(5)), "SESSION streaming continuation reached");
        var turnNumber = mode == "oracle" ? 1 : 5;
        var id = mode switch { "oracle" => HandoffResponseId.Oracle, "speculation" => HandoffResponseId.Speculation,
            _ => HandoffResponseId.Apocrypha };
        using var mid = session.Attach();
        Check(mid.Initial.Conversation[^1] is { Status: InquiryResponseStatus.Provisional, Text: "draft piece" } line &&
            line.ResponseId == id && line.TurnId == turnNumber &&
            !provider.History.Any(x => x.Response.Contains("draft piece")),
            "SESSION continuation fragment is provisional and excluded from history");
        release.Set();
        if (outcome == "unexpected")
        {
            var threw = false;
            try { operation.GetAwaiter().GetResult(); } catch (InvalidOperationException) { threw = true; }
            Check(threw, "SESSION unexpected continuation failure reported");
        }
        else Check(operation.GetAwaiter().GetResult(), "SESSION streaming continuation completes");
        using var final = session.Attach();
        var response = final.Initial.Conversation[^1];
        var status = outcome switch { "accepted" => InquiryResponseStatus.Accepted,
            "rejected" => InquiryResponseStatus.Rejected, _ => InquiryResponseStatus.Interrupted };
        Check(final.Initial.Activity == InquiryActivity.Ready && response.TurnId == turnNumber &&
            response.ResponseId == id && response.Status == status &&
            final.Initial.Conversation.Count(x => x.TurnId == turnNumber && x.ResponseId == id) == 1 &&
            (outcome == "accepted" ? response.Text == "final creative" : !response.Text.Contains("draft piece")) &&
            terminal.ToString().Split("draft piece").Length == 2,
            $"SESSION continuation replaces provisional once ({mode}, {outcome})");
    }
    finally { release.Set(); }
}
foreach (var streamOutcome in new[] { "accepted", "rejected", "interrupted", "unexpected" })
{
    using var started = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var terminal = new StringWriter();
    var display = new ProvisionalDisplay(terminal);
    display.SetEnabled("synthetic", true);
    var lookup = new SessionStreamingLookup(display, started, release, streamOutcome);
    var session = new RunningInquirySession(sink => new Shell(terminal, null, lookup,
        provisionalDisplay: display, handoffUpdate: sink));
    var operation = session.SubmitInquiryAsync("stream test");
    try
    {
        Check(started.Wait(TimeSpan.FromSeconds(5)), "SESSION factual stream reached");
        using var view = session.Attach();
        Check(view.Initial.Conversation is [_, { TurnId: 1, ResponseId: HandoffResponseId.Scry,
            Text: "draft fragment", Status: InquiryResponseStatus.Provisional }],
            "SESSION factual fragment visible as provisional on attachment");
        release.Set();
        if (streamOutcome == "unexpected")
        {
            var failed = false;
            try { operation.GetAwaiter().GetResult(); } catch (InvalidOperationException) { failed = true; }
            Check(failed, "SESSION unexpected failure reported");
        }
        else Check(operation.GetAwaiter().GetResult(), "SESSION factual stream completes");
        using var final = session.Attach();
        var response = final.Initial.Conversation[^1];
        var expectedStatus = streamOutcome switch {
            "accepted" => InquiryResponseStatus.Accepted,
            "rejected" => InquiryResponseStatus.Rejected,
            _ => InquiryResponseStatus.Interrupted
        };
        Check(final.Initial.Activity == InquiryActivity.Ready && final.Initial.Conversation.Count == 2 &&
            response.ResponseId == HandoffResponseId.Scry && response.Status == expectedStatus &&
            (streamOutcome == "accepted" ? response.Text == "final answer" : !response.Text.Contains("draft fragment")) &&
            terminal.ToString().Split("draft fragment").Length == 2,
            $"SESSION factual stream replaces provisional once ({streamOutcome})");
    }
    finally { release.Set(); }
}
{
    foreach (var noHits in new[] { false, true })
    {
        var terminal = new StringWriter();
        IKnowledgeSearch fixture = noHits ? new EmptySearch() : new TopicSearch();
        var session = new RunningInquirySession(sink => new Shell(terminal, null,
            new ScryLookup(fixture, new TopicComposer(), new TopicGraph()),
            oraclePreview: OraclePacket, oracle: new TopicOracle(), handoffUpdate: sink));
        Check(session.SubmitInquiryAsync("stage test").GetAwaiter().GetResult(), "SESSION stage fixture completes");
        using var view = session.Attach();
        var stages = view.Initial.Stages.Select(s => s.Stage).ToArray();
        var expected = noHits ? new[] { ScryStage.Search } :
            new[] { ScryStage.Search, ScryStage.Selection, ScryStage.Composition, ScryStage.Validation };
        Check(stages.SequenceEqual(expected) && view.Initial.Stages.All(s => s.TurnId == 1) &&
            terminal.ToString().Contains("[DOWSING]") &&
            terminal.ToString().Contains("[AUGURY]") == !noHits,
            $"SESSION reports only reached factual stages (no hits={noHits})");
    }
}
foreach (var failLookup in new[] { false, true })
{
    var terminal = new StringWriter();
    var failureSession = new RunningInquirySession(sink => new Shell(terminal, null,
        new ScryLookup(new TopicSearch(), failLookup ? new TimingFailingSelector() : new TopicComposer { Reject = true }),
        handoffUpdate: sink));
    Check(failureSession.SubmitInquiryAsync("synthetic tile").GetAwaiter().GetResult(),
        "SESSION recoverable scry outcome completes submission");
    using var failedView = failureSession.Attach();
    Check(failedView.Initial.Activity == InquiryActivity.Ready && failedView.Initial.Trace.IsEmpty &&
        failedView.Initial.Conversation is [_, { ResponseId: HandoffResponseId.Scry, IsError: true } errorLine] &&
        errorLine.ScryError == (failLookup ? ScryErrorKind.LookupFailed : ScryErrorKind.Rejected) &&
        !errorLine.Text.Contains("private failure") && !errorLine.Text.Contains("source text") &&
        terminal.ToString().Contains(failLookup ? "private failure" : "could not produce an acceptable entry"),
        $"SESSION factual error is typed and recoverable (lookup failure={failLookup})");
}
{
    var normalTerminal = new StringWriter();
    var autoCreative = new TopicSpeculation();
    var normal = new RunningInquirySession(sink => new Shell(normalTerminal, null,
        new ScryLookup(new TopicSearch(), new TopicComposer(), new TopicGraph()), autoCreative,
        colorRoll: () => 0, handoffUpdate: sink));
    Check(normal.SubmitInquiryAsync("first tile").GetAwaiter().GetResult() &&
        normal.SubmitInquiryAsync("second tile").GetAwaiter().GetResult(),
        "SESSION ordinary accepted scrys complete");
    using var view = normal.Attach();
    Check(view.Initial.Activity == InquiryActivity.Ready && view.Initial.Trace.IsEmpty &&
        view.Initial.Conversation is [
            { TurnId: 1, ResponseId: null, Text: "first tile" },
            { TurnId: 1, ResponseId: HandoffResponseId.Scry, Text: "A synthesized answer.", IsError: false },
            { TurnId: 2, ResponseId: null, Text: "second tile" },
            { TurnId: 2, ResponseId: HandoffResponseId.Scry, Text: "A synthesized answer.", IsError: false }] &&
        normalTerminal.ToString().Split("A synthesized answer.").Length == 3,
        "SESSION ordinary scrys present one final answer per turn without an oracle fallback");
    normal.SubmitInquiryAsync("third tile").GetAwaiter().GetResult();
    normal.SubmitInquiryAsync("fourth tile").GetAwaiter().GetResult();
    var completed = normal.SubmitInquiryAsync("fifth tile").GetAwaiter().GetResult();
    using var afterCreative = normal.Attach();
    Check(completed && autoCreative.Calls == 1 && afterCreative.Initial.Activity == InquiryActivity.Ready &&
        afterCreative.Initial.Conversation[^2] is { TurnId: 5, ResponseId: HandoffResponseId.Scry } &&
        afterCreative.Initial.Conversation[^1] is { TurnId: 5, ResponseId: HandoffResponseId.Speculation, Text: "Synthetic speculation." },
        "SESSION automatic speculation follows factual answer within the turn");
}
foreach (var apoMode in new[] { false, true })
foreach (var failCreative in new[] { false, true })
{
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var creative = new SessionCreativeFixture(entered, release) { Fail = failCreative };
    var terminal = new StringWriter();
    var session = new RunningInquirySession(sink => new Shell(terminal, null,
        new SessionCreativeLookup(apoMode), creative, apocrypha: creative, colorRoll: () => 0,
        handoffUpdate: sink));
    for (var i = 0; i < 4; i++)
        Check(session.SubmitInquiryAsync("unlock").GetAwaiter().GetResult(), "SESSION creative gate unlock");
    var operation = session.SubmitInquiryAsync("trigger");
    try
    {
        Check(entered.Wait(TimeSpan.FromSeconds(5)), "SESSION creative provider reached");
        using var view = session.Attach();
        var responseId = apoMode ? HandoffResponseId.Apocrypha : HandoffResponseId.Speculation;
        Check(view.Initial.Activity == (apoMode ? InquiryActivity.Apocrypha : InquiryActivity.Speculation) &&
            view.Initial.Conversation[^1] is { TurnId: 5, ResponseId: HandoffResponseId.Scry },
            "SESSION creative start is observable after factual answer");
        release.Set();
        Check(operation.GetAwaiter().GetResult(), "SESSION creative completion");
        using var final = session.Attach();
        var line = final.Initial.Conversation[^1];
        Check(final.Initial.Activity == InquiryActivity.Ready && line.TurnId == 5 && line.ResponseId == responseId &&
            line.IsError == failCreative && (failCreative ? !line.Text.Contains("private") : line.Text == "Synthetic creative.") &&
            terminal.ToString().Contains(failCreative ? "private creative failure" : "Synthetic creative."),
            $"SESSION creative outcome follows factual answer and preserves CLI (apo={apoMode}, fail={failCreative})");
    }
    finally { release.Set(); }
}
{
    var lookup = new TriggerFailureLookup();
    var creative = new TopicApocrypha();
    var rolls = 0;
    var terminal = new StringWriter();
    var session = new RunningInquirySession(sink => new Shell(terminal, null, lookup,
        apocrypha: creative, colorRoll: () => { rolls++; return 99; }, handoffUpdate: sink));
    for (var i = 0; i < 4; i++)
        Check(session.SubmitInquiryAsync($"prior {i}").GetAwaiter().GetResult(), "SESSION trigger gate unlock");
    lookup.Fail = true;
    Check(session.SubmitInquiryAsync("failure").GetAwaiter().GetResult(), "SESSION trigger error completes");
    using var view = session.Attach();
    Check(view.Initial.Activity == InquiryActivity.Ready && view.Initial.Conversation[^1] is
        { TurnId: 5, ResponseId: HandoffResponseId.Scry, Text: "Factual." } &&
        view.Initial.Diagnostics is [{ TurnId: 5, Kind: InquiryDiagnosticKind.ApocryphaRelationshipFailure }] &&
        creative.Calls == 0 && rolls == 0 &&
        terminal.ToString().Contains("Apocrypha could not check evidence relationships.") &&
        !terminal.ToString().Contains("private graph detail"),
        "SESSION trigger relationship failure is diagnostic, preserves scry and returns ready");
    lookup.Fail = false;
    Check(session.SubmitInquiryAsync("retry").GetAwaiter().GetResult() && lookup.Checks == 2,
        "SESSION trigger relationship failure allows later inquiry");
}
foreach (var rejected in new[] { false, true })
{
    using var entered = new ManualResetEventSlim();
    using var release = new ManualResetEventSlim();
    var fake = new TopicOracle { Reject = rejected, OnCall = () =>
    {
        entered.Set();
        if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
    }};
    var running = new RunningInquirySession(sink => new Shell(TextWriter.Null, null,
        new ScryLookup(new EmptySearch(), new TopicComposer()), oraclePreview: OraclePacket,
        oracle: fake, handoffUpdate: sink));
    using var firstView = running.Attach();
    var execution = running.SubmitInquiryAsync("missing tile");
    try
    {
        Check(entered.Wait(TimeSpan.FromSeconds(5)), "SESSION oracle reached");
        using var detached = running.Attach();
        detached.Dispose();
        using var secondView = running.Attach();
        var mid = secondView.Initial;
        Check(mid.Activity == InquiryActivity.Oracle && mid.Conversation is
            [{ Text: "missing tile" }, { ResponseId: HandoffResponseId.Scry }] &&
            mid.Trace is [{ Reason: FallbackReason.NoMatch }] &&
            !running.SubmitInquiryAsync("busy tile").GetAwaiter().GetResult(),
            "SESSION attachment captures handoff and busy submission starts no turn");
        release.Set();
        Check(execution.GetAwaiter().GetResult(), "SESSION command completed");
        var early = new List<InquirySnapshot>();
        var late = new List<InquirySnapshot>();
        while (firstView.Updates.TryRead(out var a)) early.Add(a);
        while (secondView.Updates.TryRead(out var b)) late.Add(b);
        Check(firstView.Initial.Revision == 0 && early.Select(x => x.Revision)
            .SequenceEqual(Enumerable.Range(1, early.Count).Select(x => (long)x)) &&
            late.Count > 0 && late[0].Revision == mid.Revision + 1 &&
            early.Where(x => x.Revision > mid.Revision).SequenceEqual(late) &&
            late[^1].Activity == InquiryActivity.Ready && late[^1].Conversation is
            [{ Text: "missing tile" }, { ResponseId: HandoffResponseId.Scry },
             { ResponseId: HandoffResponseId.Oracle, IsError: var error }] && error == rejected &&
            late[^1].Trace.Length == 1 && fake.Calls == 1 && detached.Updates.Completion.IsCompletedSuccessfully,
            "SESSION observers converge without gaps across oracle success or rejection");
    }
    finally { release.Set(); }
}
// Observe the handoff inside the composer, before any answer can be rendered.
// The host's StringReader does not echo input; prompts here are host output only.
foreach (var reject in new[] { false, true })
{
    const string inquiry = "missing synthetic tile";
    const string noMatchText = "No matching material was found in the experimental corpus.";
    var terminal = new StringWriter();
    string? atHandoff = null;
    var updates = new List<HandoffUpdate>();
    var atCall = 0;
    var controlled = new TopicOracle { Reject = reject, OnCall = () => { atHandoff = terminal.ToString(); atCall = updates.Count; } };
    var hostShell = new Shell(terminal, null, new ScryLookup(new EmptySearch(), new TopicComposer()),
        oraclePreview: OraclePacket, oracle: controlled, handoffUpdate: updates.Add);
    new InteractiveSession(new StringReader($"scry {inquiry}\nhelp\nexit\n"), terminal, hostShell).Run();

    var heading = atHandoff?.IndexOf("[SCRY]", StringComparison.Ordinal) ?? -1;
    var noMatchPosition = atHandoff?.IndexOf(noMatchText, StringComparison.Ordinal) ?? -1;
    var handoff = atHandoff?.IndexOf("[ORACLE] (automatic)", StringComparison.Ordinal) ?? -1;
    Check(heading >= 0 && heading < noMatchPosition && noMatchPosition < handoff && controlled.Calls == 1 &&
        controlled.Packet?.Query == inquiry && controlled.History is
            [{ Kind: "scry", Query: inquiry, Response: noMatchText, CurrentTurn: true }],
        $"UI-HANDOFF no-match displayed and recorded before oracle (reject={reject})");
    var outcome = reject ? "The oracle could not produce an acceptable response. Please try again." : "Oracle answer.";
    var handoffUpdates = updates.Where(u => u is not HandoffUpdate.StageReached).ToArray();
    Check(atCall == 5 && handoffUpdates is [
        HandoffUpdate.Inquiry { Query: inquiry },
        HandoffUpdate.ScryResult { Text: noMatchText, ResponseId: var scryId },
        HandoffUpdate.Fallback { Reason: FallbackReason.NoMatch },
        HandoffUpdate.OracleStarted { ResponseId: var oracleId },
        HandoffUpdate.OracleOutcome { ResponseId: var completedId, IsError: var failed, Text: var text },
        HandoffUpdate.Ready] && scryId != oracleId && oracleId == completedId &&
        failed == reject && text == outcome && updates.Select(u => u.TurnId).Distinct().Count() == 1,
        $"UI-HANDOFF typed progress and outcome are ordered within one turn (reject={reject})");
    var after = terminal.ToString()[(atHandoff?.Length ?? 0)..];
    Check(after.Split(outcome, StringSplitOptions.None).Length == 2 &&
        after.IndexOf(outcome, StringComparison.Ordinal) < after.IndexOf("> [HELP]", StringComparison.Ordinal) &&
        !after.Contains(noMatchText) && after.Contains("> [EXIT]"),
        $"UI-HANDOFF one oracle outcome before next CLI prompt (reject={reject})");
}
var earlyOracle = new TopicOracle();
var earlyOracleOutput = new StringWriter();
var earlyOracleShell = new Shell(earlyOracleOutput, null,
    new ScryLookup(new EmptySearch(), new TopicComposer()), oraclePreview: OraclePacket,
    oracle: earlyOracle, trailPreview: OracleTrail);
earlyOracleShell.Execute("scry exact missing query");
Check(earlyOracle.Calls == 1 && earlyOracle.Packet?.Query == "exact missing query" &&
    earlyOracle.Packet.TrailReport is null &&
    earlyOracleOutput.ToString().Contains("[ORACLE] (automatic)"),
    "EARLY-ORACLE no candidates sends triggering query and recorded trail");
var earlyTopicsSearch = new OracleTopicSearch();
var earlyTopicsComposer = new TopicComposer();
var earlyTopicsOracle = new TopicOracle();
var earlyTopicsOutput = new StringWriter();
var earlyTopicsShell = new Shell(earlyTopicsOutput, null,
    new ScryLookup(earlyTopicsSearch, earlyTopicsComposer, new OracleSessionGraph()),
    new TopicSpeculation(), oraclePreview: OraclePacket, oracle: earlyTopicsOracle, trailPreview: OracleTrail);
earlyTopicsShell.Execute("scry initial");
earlyTopicsShell.Execute("speculate unrelated creative query");
earlyTopicsOutput.GetStringBuilder().Clear();
earlyTopicsComposer.Empty = true;
earlyTopicsShell.Execute("scry triggering query");
Check(earlyTopicsOracle.Calls == 1 && earlyTopicsOracle.Packet?.Query == "triggering query" &&
    earlyTopicsOracle.Packet.AnchorPaths.ContainsKey("session") &&
    earlyTopicsSearch.Queries.TakeLast(2).SequenceEqual(["triggering query", "triggering query"]) &&
    earlyTopicsOutput.ToString().Split("RELATED TOPICS").Length == 2 &&
    !earlyTopicsOutput.ToString().Contains("state=color"),
    "EARLY-ORACLE empty selection uses current query and session report once for related topics");
earlyTopicsShell.Execute("1");
Check(earlyTopicsSearch.Queries.Last() == "Incoming",
    "EARLY-ORACLE related selection is literal scry");
var earlyRejectedSearch = new OracleTopicSearch();
var earlyRejectedComposer = new TopicComposer { Empty = true };
var earlyRejectedOracle = new TopicOracle { Reject = true };
var earlyRejectedOutput = new StringWriter();
var earlyRejectedShell = new Shell(earlyRejectedOutput, null,
    new ScryLookup(earlyRejectedSearch, earlyRejectedComposer, new TopicGraph()),
    oraclePreview: OraclePacket, oracle: earlyRejectedOracle, trailPreview: OracleTrail);
earlyRejectedShell.Execute("scry rejected oracle");
Check(earlyRejectedOracle.Calls == 1 && earlyRejectedSearch.Queries.Count == 1 &&
    !earlyRejectedOutput.ToString().Contains("RELATED TOPICS") && earlyRejectedShell.Execute("help"),
    "EARLY-ORACLE rejected answer skips related search and recovers");
var oracleOut = new StringWriter();
var oracleShell = new Shell(oracleOut, new ScriptedParser(),
    new ScryLookup(oracleSearch, new TopicComposer(), new TopicGraph()), oraclePreview: OraclePacket,
    oracle: oracleComposer, trailPreview: OracleTrail);
oracleShell.Execute("oracle");
Check(oracleSearch.Queries.SequenceEqual(new[] { "What is Orr?" }) &&
    oracleOut.ToString().Contains("1. --one-call") && oracleOut.ToString().Contains("2. Incoming") &&
    oracleOut.ToString().Contains("3. Later") && !oracleOut.ToString().Contains("Disconnected") &&
    oracleComposer.Calls == 1, "ORACLE-RELATED fallback ranks direct topics once without extra provider");
oracleShell.Execute("1");
Check(oracleSearch.Queries.Last() == "--one-call", "ORACLE-RELATED selection is literal scry");
var oracleSessionSearch = new OracleTopicSearch();
var oracleSessionOut = new StringWriter();
var oracleSessionShell = new Shell(oracleSessionOut, null,
    new ScryLookup(oracleSessionSearch, new TopicComposer(), new OracleSessionGraph()),
    oraclePreview: OraclePacket, oracle: new TopicOracle(), trailPreview: OracleTrail);
oracleSessionShell.Execute("scry initial");
oracleSessionOut.GetStringBuilder().Clear();
oracleSessionShell.Execute("oracle");
Check(oracleSessionSearch.Queries.SequenceEqual(new[] { "initial", "initial" }) &&
    oracleSessionOut.ToString().Contains("1. Incoming") && !oracleSessionOut.ToString().Contains("--one-call"),
    "ORACLE-RELATED session report anchors and latest effective query");
var oracleFailureSearch = new OracleTopicSearch { Fail = true };
var oracleFailureComposer = new TopicOracle();
var oracleFailureOut = new StringWriter();
var oracleFailureShell = new Shell(oracleFailureOut, null,
    new ScryLookup(oracleFailureSearch, new TopicComposer(), new TopicGraph()),
    oraclePreview: OraclePacket, oracle: oracleFailureComposer, trailPreview: OracleTrail);
oracleFailureShell.Execute("oracle first");
Check(oracleFailureOut.ToString().Contains("Oracle answer.") && !oracleFailureOut.ToString().Contains("RELATED TOPICS") &&
    oracleFailureComposer.Calls == 1, "ORACLE-RELATED search failure preserves answer without provider retry");
oracleFailureSearch.Fail = false;
oracleFailureSearch.Empty = true;
oracleFailureShell.Execute("oracle no matches");
Check(!oracleFailureOut.ToString().Contains("RELATED TOPICS") && oracleFailureComposer.Calls == 2,
    "ORACLE-RELATED no matches suppress menu");
oracleFailureSearch.Empty = false;
oracleFailureShell.Execute("oracle recovery");
Check(oracleFailureOut.ToString().Contains("RELATED TOPICS") && oracleFailureComposer.Calls == 3,
    "ORACLE-RELATED search failure recovers");
var rejectOracleSearch = new OracleTopicSearch();
var rejectOracle = new TopicOracle { Reject = true };
var rejectOracleShell = new Shell(new StringWriter(), null,
    new ScryLookup(rejectOracleSearch, new TopicComposer(), new TopicGraph()),
    oraclePreview: OraclePacket, oracle: rejectOracle, trailPreview: OracleTrail);
rejectOracleShell.Execute("oracle rejected");
Check(rejectOracleSearch.Queries.Count == 0 && rejectOracle.Calls == 1,
    "ORACLE-RELATED rejected output does not search or retry provider");
var oracleGraph = new TopicGraph { Fail = true };
var oracleGraphSearch = new OracleTopicSearch();
var oracleGraphOut = new StringWriter();
var oracleGraphShell = new Shell(oracleGraphOut, null,
    new ScryLookup(oracleGraphSearch, new TopicComposer(), oracleGraph),
    oraclePreview: OraclePacket, oracle: new TopicOracle(), trailPreview: OracleTrail);
oracleGraphShell.Execute("oracle graph failure");
Check(oracleGraphOut.ToString().Contains("Oracle answer.") && !oracleGraphOut.ToString().Contains("RELATED TOPICS"),
    "ORACLE-RELATED graph failure suppresses menu");
oracleGraph.Fail = false;
oracleGraphShell.Execute("oracle graph recovery");
Check(oracleGraphOut.ToString().Contains("RELATED TOPICS") && oracleGraphSearch.Queries.Count == 2,
    "ORACLE-RELATED graph failure recovers");
var seedDocs = Enumerable.Range(0, 4).Select(i => new OfflineOraclePacket.Document($"private-path-{i}", $"id-{i}")).ToArray();
var seedTrail = seedDocs.Select(d => OracleTrailPreview.Capture("q", "validated", true,
    [new(new("title", "heading", "source"), d.Path)])).ToArray();
var seedReport = OracleTrailPreview.BuildRecords(seedTrail, false, seedDocs, []);
Check(seedReport.AnchorPaths.Count == 4 && !JsonSerializer.Serialize(seedReport).Contains("private-path-"),
    "ORACLE-RELATED all report anchors retained locally without serialization");
var sessionComposer = new SessionComposer();
var sessionShell = new Shell(new StringWriter(), null, new ScryLookup(new SessionSearch(), new SelectedComposer { Current = sessionComposer }),
    new TopicSpeculation());
for (var i = 0; i < 9; i++) sessionShell.Execute($"scry q{i}");
sessionShell.Execute("speculate a hypothesis");
sessionShell.Execute("scry final");
var sessionCall = sessionComposer.Calls[^1];
Check(sessionCall.History.Count == 9 && sessionCall.History.Any(e => e.Kind == "speculate") &&
    sessionCall.History.All(e => e.Query != "q0"), "SESSION factual recent mixed history");
Check(sessionCall.Evidence.Count == 1 && sessionCall.Evidence[0].Text == "source final",
    "SESSION factual evidence contains selected current evidence");
Check(sessionCall.Evidence.Count == 1 && sessionCall.Evidence.Sum(e => e.Title.Length + e.Heading.Length + e.Text.Length) +
    sessionCall.History.Sum(e => e.Kind.Length + e.Query.Length + e.Response.Length) + "final".Length <= 80000,
    "SESSION factual evidence bounded and current retained");
var selectorCount = sessionComposer.Selections.Count;
sessionShell.Execute("scry --snippets followup");
var shellSelection = sessionComposer.Selections[^1];
Check(sessionComposer.Selections.Count == selectorCount + 1 &&
    shellSelection.RecentQueries!.Any(q => q.Kind == "speculate" && q.Query == "a hypothesis") &&
    shellSelection.RecentQueries!.Any(q => q.Query == "final") &&
    TwoCall.Input(shellSelection).Contains("A synthesized answer.") &&
    !TwoCall.Input(shellSelection).Contains("Synthetic speculation.") &&
    !TwoCall.Input(shellSelection).Contains("source q1"),
    "SESSION shell forwards scry responses and mixed queries to snippets selector; one-call skips selector");
var duplicateComposer = new SessionComposer();
var duplicateLookup = new ScryLookup(new SessionSearch(), duplicateComposer);
var prior = new CompositionEvidence("old", "section", "prior source");
var duplicateOutcome = duplicateLookup.LookupOutcome("x", new(), [], [prior, prior], _ => { });
Check(duplicateComposer.Selections[0].Candidates.Count(c => c.Excerpt == "prior source") == 1 &&
    duplicateComposer.Calls[0].Evidence.All(e => e.Text != "prior source") &&
    duplicateOutcome.Evidence.Count == 1 && duplicateOutcome.Evidence[0].Evidence.Text == "source x",
    "SESSION offers deduplicated prior evidence without composing unselected items");
Check(SingleScryProtocol.Instructions([]).Contains("not source evidence"), "SESSION factual prompt separates history");
var largeComposer = new SessionComposer();
var largeHistory = Enumerable.Range(0, 12).Select(i => new SessionExchange("speculate", new string('q', 5000), new string('r', 6000))).ToArray();
var largePast = Enumerable.Range(0, 8).Select(i => new CompositionEvidence($"old {i}", "heading", new string('s', 24000))).ToArray();
new ScryLookup(new SessionSearch(), largeComposer).LookupOutcome("x", new(), largeHistory, largePast, _ => { });
var largeCall = largeComposer.Calls[0];
Check(largeCall.History.Count == 12 && largeCall.Evidence.Sum(e => e.Title.Length + e.Heading.Length + e.Text.Length +
    (e.Aliases?.Sum(a => a.Length) ?? 0)) + largeCall.History.Sum(e => e.Kind.Length + e.Query.Length + e.Response.Length) + 1 <= 80000,
    "SESSION factual aggregate budget includes history");
foreach (var oneCall in new[] { false, true })
{
    var historyTrace = new List<string>();
    var historyComposer = new SessionComposer();
    var longQuery = new string('q', 1988) + "🌙" + new string('q', 20);
    var longResponse = new string('r', 2988) + "🌙" + new string('r', 20);
    new ScryLookup(new SessionSearch(), historyComposer).LookupOutcome("x", new ScryOptions(OneCall: oneCall),
        [new(new string('k', 40), longQuery, longResponse)], [], historyTrace.Add);
    var clipped = historyComposer.Calls[0].History.Single();
    Check(historyTrace.Contains("context=truncated stage=synthesis") &&
        clipped.Kind.Length <= 32 && clipped.Query.Length <= 2000 && clipped.Response.Length <= 3000 &&
        clipped.Query.EndsWith("[truncated]") && clipped.Response.EndsWith("[truncated]") &&
        !HasUnpairedSurrogate(clipped.Query) && !HasUnpairedSurrogate(clipped.Response),
        "SESSION history truncation traced and bounded without splitting surrogates");
    var priorTrace = new List<string>();
    new ScryLookup(new SessionSearch(), new SessionComposer()).LookupOutcome("x", new ScryOptions(OneCall: oneCall),
        [], [new("old", "section", new string('p', 25000))], priorTrace.Add);
    Check(priorTrace.Contains(oneCall ? "context=truncated stage=synthesis" : "context=truncated stage=selection"),
        "SESSION prior evidence truncation traced");
}
try
{
    new ScryLookup(new SessionSearch(), new BadSessionComposer()).LookupOutcome("x", new(), [], [prior], _ => { });
    throw new Exception("SESSION fabricated ID accepted");
}
catch (ScryException) { }
Console.WriteLine("TwoCallChecks passed");

static void Check(bool condition, string name) { if (!condition) throw new Exception(name); }
static bool HasUnpairedSurrogate(string text)
{
    for (var i = 0; i < text.Length; i++)
        if (char.IsHighSurrogate(text[i])) { if (++i == text.Length || !char.IsLowSurrogate(text[i])) return true; }
        else if (char.IsLowSurrogate(text[i])) return true;
    return false;
}

sealed class FakeSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => Enumerable.Range(0, 30).Select(i =>
        new SearchHit(new KnowledgeSection(i.ToString(), i == 25 ? "Silver Fox" : $"Other {i}", "Section",
            $"Section body {i}", $"{i}.md", ["Alias"], []), 30-i, [])).ToArray();
    public CompositionEvidence? GetArticleContext(KnowledgeSection section) => new(section.Title, "Article", "# Article\nOpening context.", section.Aliases);
}

sealed class SessionSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
        [new(new KnowledgeSection(inquiry, inquiry, "section", "source " + inquiry, inquiry + ".md", [], []), 1, [])];
}

sealed class LegacyHistoryOracle : IOracleComposer
{
    public int Calls { get; private set; }
    public string Oracle(OfflineOraclePacket.Packet packet) { Calls++; return "legacy"; }
}

sealed class OracleHistoryHandler : HttpMessageHandler
{
    public List<string> Requests { get; } = [];
    public bool FailNext { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.Content is null ? "<no body>" : await request.Content.ReadAsStringAsync(cancellationToken));
        if (request.Content is null)
            return new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable);
        if (FailNext)
        {
            FailNext = false;
            return new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable);
        }
        var answer = JsonSerializer.Serialize(new { entry = "Oracle synthetic answer.", evidence_ids = new[] { 1 } });
        var delta = JsonSerializer.Serialize(new { type = "response.output_text.delta", delta = answer });
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent($"data: {delta}\n\ndata: {{\"type\":\"response.completed\"}}\n\n")
        };
    }
}

sealed class ReadSpeculation : ISpeculation
{
    public CompositionEvidence[] Last = [];
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
    {
        Last = pastEvidence.ToArray();
        return "synthetic conjecture";
    }
}

sealed class RecentComposer(Func<TwoCallRequest, IReadOnlyList<string>> select) : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public TwoCallRequest? Request { get; private set; }
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) { Request = request; return select(request); }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    { Evidence = evidence.ToArray(); return new("A synthesized answer.", [1], true); }
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [];
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new NotImplementedException();
}

sealed class RecentShellSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => inquiry == "first"
        ? [new(new KnowledgeSection("id", "Primary source: memo", "Primary source (may be mistaken); type: memo",
            "record payload", "private-local-path", [], []) { IsPrimaryRecord = true }, 1, [])] : [];
}

sealed class SessionComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public List<(IReadOnlyList<CompositionEvidence> Evidence, IReadOnlyList<SessionExchange> History)> Calls { get; } = [];
    public List<TwoCallRequest> Selections { get; } = [];
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) { Selections.Add(request); return ["c1"]; }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) => ComposeScry(inquiry, evidence, []);
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange> history)
    {
        Calls.Add((evidence.ToArray(), history.ToArray()));
        return new("A synthesized answer.", [evidence.Count], true);
    }
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [];
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new NotImplementedException();
}

sealed class BadSessionComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => ["c1"];
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) => new("answer", [evidence.Count + 1], true);
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [];
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new NotImplementedException();
}
sealed class TopicSearch : IKnowledgeSearch
{
    public List<string> Queries = [];
    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        Queries.Add(inquiry);
        return new[] { ("anchor", "Anchor"), ("out", "--one-call"), ("in", "Incoming"),
            ("out", "--one-call"), ("later", "Later"), ("other", "Disconnected") }
            .Select((item, i) => new SearchHit(new(item.Item1, item.Item2, "Section", "source text", item.Item1, [], []), 10-i, [])).ToArray();
    }
}
sealed class OracleTopicSearch : IKnowledgeSearch
{
    public List<string> Queries = [];
    public bool Fail, Empty;
    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        Queries.Add(inquiry);
        if (Fail) throw new Exception("offline search failure");
        if (Empty) return [];
        return new TopicSearch().Search(inquiry).Select(hit =>
            inquiry == "initial" && hit.Section.Path == "anchor"
                ? hit with { Section = hit.Section with { Path = "session" } } : hit).ToArray();
    }
}
sealed class OracleSessionGraph : IEdgeWalkGraph
{
    public CompositionEvidence GetArticle(string path) => throw new Exception();
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path) =>
        [new("in", "session", "In", "related", "Session")];
}
sealed class TopicOracle : IOracleComposer
{
    public Action? OnCall;
    public int Calls;
    public bool Reject;
    public OfflineOraclePacket.Packet? Packet;
    public IReadOnlyList<SessionExchange> History = [];
    public string Oracle(OfflineOraclePacket.Packet packet) { Calls++; Packet = packet; OnCall?.Invoke(); return Reject ? "" : "Oracle answer."; }
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history)
    { History = history; return Oracle(packet); }
}
sealed class TopicGraph : IEdgeWalkGraph
{
    public bool Fail;
    public CompositionEvidence GetArticle(string path) => throw new Exception("Unexpected article read");
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path)
    {
        if (Fail) throw new Exception("graph unavailable");
        return [new("anchor", "out", "Anchor", "related", "Out"),
            new("in", "anchor", "In", "related", "Anchor"),
            new("anchor", "later", "Anchor", "related", "Later")];
    }
}
sealed class TopicColorSearch : IKnowledgeSearch
{
    public int Calls;
    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        Calls++;
        return new TopicSearch().Search(inquiry).Select(hit =>
            hit with { Section = hit.Section with { Text = $"source text {inquiry}" } }).ToArray();
    }
}
sealed class ImmediateFailureLookup : ILookup
{
    public string Lookup(string inquiry) => throw new InvalidOperationException("private failure");
}
sealed class ImmediateFailureOracle : IOracleComposer
{
    public string Oracle(OfflineOraclePacket.Packet packet) => throw new InvalidOperationException("private failure");
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history) => Oracle(packet);
}
sealed class StreamingCreativeFixture(ProvisionalDisplay display, ManualResetEventSlim entered,
    ManualResetEventSlim release, string mode, string outcome) : IOracleComposer, ISpeculation, IApocrypha
{
    public IReadOnlyList<SessionExchange> History = [];
    public string? Query;
    public string Oracle(OfflineOraclePacket.Packet packet) => Run();
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history)
    { History = history.ToArray(); Query = packet.Query; return Run(); }
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
    { History = history.ToArray(); Query = query; return Run(); }
    public string Generate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
    { History = history.ToArray(); Query = query; return Run(); }
    private string Run()
    {
        display.Write("synthetic", "draft ");
        display.Write("synthetic", "piece");
        entered.Set();
        if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
        if (outcome == "unexpected") throw new InvalidOperationException("private");
        if (outcome == "interrupted") throw new ScryException("private");
        if (outcome == "rejected")
        {
            if (mode == "oracle") return "";
            throw new CreativeValidationException("private");
        }
        return "final creative";
    }
}
sealed class SessionStreamingLookup(ProvisionalDisplay display, ManualResetEventSlim started,
    ManualResetEventSlim release, string outcome) : IScryOutcomeLookup
{
    public string Lookup(string inquiry) => throw new NotSupportedException();
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null)
    {
        display.Write("synthetic", "draft fragment");
        started.Set();
        if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
        if (outcome == "interrupted") throw new ScryException("private interruption");
        if (outcome == "unexpected") throw new InvalidOperationException("private unexpected failure");
        trace(outcome == "accepted" ? "state=validate valid=true" : "state=validate valid=false");
        return new(outcome == "accepted" ? "final answer" : "Rejected.", outcome == "accepted",
            outcome == "accepted" ? true : null, false, []);
    }
}
sealed class TriggerFailureLookup : IScryOutcomeLookup, IEvidenceRelationships
{
    public bool Fail;
    public int Checks;
    public string Lookup(string inquiry) => "Factual.";
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null) =>
        new("Factual.", true, true, false, [new LocalEvidence(new CompositionEvidence(inquiry, "", "body"), inquiry)]);
    public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
    {
        Checks++;
        if (Fail) throw new InvalidOperationException("private graph detail");
        return new HashSet<string>();
    }
}
sealed class SessionCreativeLookup(bool sufficient) : IScryOutcomeLookup, IApocryphaNeighbors
{
    public string Lookup(string inquiry) => "Factual.";
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null) =>
        new("Factual.", true, sufficient, false, Enumerable.Range(0, 6)
            .Select(i => new LocalEvidence(new CompositionEvidence($"title{i}", "", $"body{i}"), $"path{i}")).ToArray());
    public ApocryphaNeighbors FetchNeighbors(IReadOnlyCollection<string> anchors) => new([], 0);
}
sealed class SessionCreativeFixture(ManualResetEventSlim entered, ManualResetEventSlim release) : ISpeculation, IApocrypha
{
    public bool Fail;
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null) => Run();
    public string Generate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null) => Run();
    private string Run()
    {
        entered.Set();
        if (!release.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException();
        if (Fail) throw new ScryException("private creative failure");
        return "Synthetic creative.";
    }
}
sealed class TopicSpeculation : ISpeculation
{
    public int Calls;
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
    {
        Calls++;
        return "Synthetic speculation.";
    }
}
sealed class TopicApocrypha : IApocrypha
{
    public int Calls;
    public string Generate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
    {
        Calls++;
        return "Synthetic apocrypha.";
    }
}
sealed class TopicComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public bool Reject, Empty;
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => Empty ? [] : ["c1"];
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) =>
        new(Reject ? "source text" : "A synthesized answer.", [1], false);
    public IReadOnlyList<string> Select(StartSelectionRequest request) => throw new Exception();
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new Exception();
}
sealed class EmptySearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => [];
}
sealed class TimingFailingSelector : IEntryComposer, ITwoCallSelector
{
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => throw new ScryException("private failure");
    public IReadOnlyList<string> Select(StartSelectionRequest request) => throw new Exception();
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new Exception();
}
sealed class EscapedSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
        [new(new("id", "title\ninjected", "heading", "body", "path\nforged", [], []), 1, [])];
}
sealed class FakeComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public TwoCallRequest? Request;
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) { Request = request; return ["c1"]; }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) => new("A synthesized answer.", [1], true);
    public IReadOnlyList<string> Select(StartSelectionRequest request) => throw new Exception("legacy selection");
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new Exception("graph walk");
}
sealed class MultiSearch(string body = "# Article\nIntro with qualifier.\n## First\nFirst text\n## Second\nSecond text") : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
    [
        new(new("id", "Article", "First", "## First\nFirst text", "same.md", ["Alias"], []), 1, []),
        new(new("id", "Article", "Second", "## Second\nSecond text", "same.md", ["Alias"], []), 1, []),
        new(new("id", "Article", "Article", "# Article\nIntro with qualifier.", "same.md", ["Alias"], []), 1, [])
    ];
    public CompositionEvidence? GetArticleContext(KnowledgeSection section)
    {
        var text = section.Heading == "Article" || !body.StartsWith("# Article\n") ? null :
            body.Split("\n##", 2)[0];
        return text is null ? null : new(section.Title, "Article", text, section.Aliases);
    }
}
sealed class ManyIntroductions : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => Enumerable.Range(0, 20).Select(i =>
        new SearchHit(new(i.ToString(), "Article", "Section", "text", $"{i}.md", [new string('a', 1000)], []), 1, [])).ToArray();
    public CompositionEvidence? GetArticleContext(KnowledgeSection section) => new(section.Title, "Introduction", new string('x', 3900), section.Aliases);
}
sealed class LargeEvidence : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
        [new(new("id", "Article", "Section", new string('x', ScryWorkflow.ArticleCharacterLimit + 1), "a.md", [], []), 1, [])];
}
sealed class FairSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => Enumerable.Range(0, 3).Select(i =>
        new SearchHit(new(i.ToString(), "Title", "Heading", string.Concat(Enumerable.Repeat("😀", 16000)), $"{i}.md", [], []), 1, [])).ToArray();
}
sealed class CopySearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
        Enumerable.Range(0, 3).Select(i => new SearchHit(new(i.ToString(), "Title", "Heading",
            new string('x', 10000), $"{i}.md", Enumerable.Repeat(new string('a', 10000), 16).ToArray(), []), 1, [])).ToArray();
}
sealed class CopyComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => ["c1", "c2", "c3"];
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    {
        var text = evidence[0].Text;
        return new(text[..text.LastIndexOf("[truncated]", StringComparison.Ordinal)], [1], true);
    }
    public IReadOnlyList<string> Select(StartSelectionRequest request) => throw new Exception();
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new Exception();
}
sealed class CountingSearch : IKnowledgeSearch
{
    public int Calls;
    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        Calls++;
        return Enumerable.Range(0, 5).Select(i => new SearchHit(new(i.ToString(), "Title", "Heading", $"body {i}", $"{i}.md", [], []), 5-i, [])).ToArray();
    }
}
sealed class MarkerSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
        [new(new("id", "Title", "Heading", "authored [truncated]", "path", [], []), 1, [])];
}
sealed class MarkerComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => ["c1"];
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) => new("authored", [1], true);
    public IReadOnlyList<string> Select(StartSelectionRequest request) => throw new Exception();
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new Exception();
}
sealed class ExtremeSearch : IKnowledgeSearch
{
    private readonly string longValue = new('z', 100000);
    public IReadOnlyList<SearchHit> Search(string inquiry) => Enumerable.Range(0, 20)
        .Select(i => new SearchHit(new(i.ToString(), longValue, longValue, longValue, $"{i}.md",
            Enumerable.Repeat(longValue, 100).ToArray(), []), 1, [])).ToArray();
    public CompositionEvidence? GetArticleContext(KnowledgeSection section) => new(section.Title, section.Heading, longValue, section.Aliases);
}
sealed class MultiComposer(string[] choices) : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public TwoCallRequest? Request;
    public IReadOnlyList<CompositionEvidence>? Evidence;
    public string Answer = "A synthesized answer.";
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) { Request = request; return choices; }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) { Evidence = evidence; return new(Answer, [1], true); }
    public IReadOnlyList<string> Select(StartSelectionRequest request) => throw new Exception("legacy selection");
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new Exception("graph walk");
}
