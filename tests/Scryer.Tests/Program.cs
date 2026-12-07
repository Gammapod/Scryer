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

var startHits = Enumerable.Range(1, 25).Select(i => new SearchHit(
    new KnowledgeSection($"id{i}", $"Title {i}", $"Heading {i}", $"secret body {i}", $"path{i}", [], []),
    26 - i, [])).ToArray();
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
    navCli.Output.Contains("STOP: hop limit") && !navCli.Output.Contains("SCRY >"),
    "NAV-05 navigation experiment runs offline as standalone command");
var navBadCli = CliProcess.Run("--experiment-navigation", "extra");
Check(navBadCli.ExitCode != 0 && navBadCli.Error.Contains("Usage:"),
    "NAV-05 navigation experiment rejects arguments");

var navPackageDir = Path.Combine(Path.GetTempPath(), $"scryer-nav-{Guid.NewGuid():N}");
Directory.CreateDirectory(navPackageDir);
try
{
    var package = Path.Combine(navPackageDir, "synthetic.sqlite");
    SqliteKnowledgePackage.Create(package, navVault with { Documents = navVault.Documents.Select(d =>
        d with { Markdown = $"---\nid: {d.RecordId}\n---\n{d.Markdown}" }).ToArray() });
    var selectingComposer = new SelectingWalkComposer();
    var selectionSearch = new SqliteKnowledgeSearch(package);
    var selectionTrace = new List<string>();
    var selectionAnswer = ScryWorkflow.Execute(selectionSearch, selectingComposer, "Beacon", false,
        selectionTrace.Add, edgeSearch: selectionSearch, edgeComposer: selectingComposer, startSelector: selectingComposer);
    Check(selectingComposer.SelectionCalls == 1 && selectingComposer.WalkCalls == 1 &&
        selectingComposer.StartInquiry == "Beacon" && selectingComposer.FirstWalk?.Evidence.Count == 1 &&
        selectingComposer.FirstWalk.Offers.Count > 0 && selectionAnswer == "A short answer." &&
        selectionTrace.Any(t => t.StartsWith("state=select-starts")),
        "START-04 workflow selects starts before existing edge walk");
    var emptySelection = new SelectingWalkComposer { Empty = true };
    var emptySelectionAnswer = ScryWorkflow.Execute(selectionSearch, emptySelection, "Beacon", false, _ => { },
        edgeSearch: selectionSearch, edgeComposer: emptySelection, startSelector: emptySelection);
    var noCandidateSelector = new SelectingWalkComposer();
    ScryWorkflow.Execute(selectionSearch, noCandidateSelector, "zzzxxyynonexistent", false, _ => { },
        edgeSearch: selectionSearch, edgeComposer: noCandidateSelector, startSelector: noCandidateSelector);
    Check(emptySelectionAnswer.Contains("No suitable") && emptySelection.WalkCalls == 0 &&
        noCandidateSelector.SelectionCalls == 0 && noCandidateSelector.WalkCalls == 0,
        "START-05 no selected starts or no candidates skips edge walk");
    var shellSelectionComposer = new SelectingWalkComposer();
    var selectedShellOutput = new StringWriter();
    var selectedShell = new Shell(selectedShellOutput, null, new ScryLookup(selectionSearch, shellSelectionComposer));
    selectedShell.Execute("scry Beacon --edge-walk --select-starts");
    Check(shellSelectionComposer.SelectionCalls == 1 && shellSelectionComposer.WalkCalls == 1 &&
        selectedShellOutput.ToString().Contains("A short answer."),
        "START-08 explicit shell option selects starts before edge walk");
    selectedShell.Execute("scry Beacon --select-starts");
    Check(shellSelectionComposer.SelectionCalls == 1 && selectedShellOutput.ToString().Contains("requires --edge-walk"),
        "START-09 selected starts require explicit edge walk");
    var selectFifth = new ScriptedStartSelector(_ => ["s4"]);
    var fifthSections = Enumerable.Range(1, 4).Select(i =>
        new KnowledgeSection($"n{i}", $"Title{i}", $"Heading{i}", $"distinct evidence {i}", "Beacon.md", [], [])).ToArray();
    var fifthComposer = new SelectingWalkComposer();
    ScryWorkflow.Execute(new ScriptedKnowledgeSearch(fifthSections), fifthComposer, "original", false, _ => { },
        edgeSearch: selectionSearch, edgeComposer: fifthComposer, startSelector: selectFifth);
    Check(fifthComposer.FirstWalk?.Inquiry == "original" &&
        fifthComposer.FirstWalk.Evidence.Single().Text == "distinct evidence 4",
        "START-10 selection can supply a section below the original top three");
    var researchCli = CliProcess.Run("--trace-research", package, "Beacon");
    Check(researchCli.ExitCode == 0 && researchCli.Output.Contains("SCRIPTED") &&
        researchCli.Output.Contains("START 1:") && researchCli.Output.Contains("DECISION 1:") &&
        researchCli.Output.Contains("OFFER:") && researchCli.Output.Contains("REQUEST: w1-1") &&
        researchCli.Output.Contains("FOLLOWED:") && researchCli.Output.Contains("STOP: hop budget") &&
        !researchCli.Output.Contains("A coastal light.") && !researchCli.Output.Contains("A sheltered harbor.") &&
        !researchCli.Output.Contains("An island offshore.") && !researchCli.Output.Contains("Source material") &&
        !researchCli.Output.Contains("SCRY >"),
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
    var decisions = new List<EdgeWalkRequest>();
    var walkTrace = new List<string>();
    var walked = EdgeWalk.Run("Beacon", false, [new("Beacon", "", "Beacon evidence")], ["Beacon.md"],
        p => new CompositionEvidence(p == "Harbor.md" ? "Harbor" : "Island", "", "Additional evidence"),
        p => EdgeWalk.ReadEdges(package, p), r =>
        {
            decisions.Add(r);
            return decisions.Count == 1 ? new(r.Offers[0].Handle, null, []) : new(null, "An answer.", [1, 2]);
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
    var researchWalk = EdgeWalk.Run("private inquiry", false, [new("start", "", "private initial evidence")], ["a"],
        _ => new("target", "", "private retrieved evidence"),
        _ => [new("a", "b", subjectTitle, predicate, objectTitle, qualifier)],
        r => r.Evidence.Count == 1 ? new(r.Offers.Single().Handle, null, []) : new(null, "private answer", [1, 2]),
        ordinaryEvents.Add, _ => "target-id", researchTrace: researchEvents.Add);
    var researchText = string.Join("\n", researchEvents);
    Check(researchWalk.Evidence.Count == 2 && researchEvents.Count > 0 &&
        researchEvents.All(e => e.StartsWith("research ") && !e.Contains('\n') && !e.Contains('\r')) &&
        new[] { subjectTitle, objectTitle, predicate, qualifier }.All(value =>
            researchText.Contains(System.Text.Json.JsonSerializer.Serialize(value))) &&
        researchText.Contains("w1-1") &&
        researchText.Contains("request", StringComparison.OrdinalIgnoreCase) &&
        researchText.Contains("read", StringComparison.OrdinalIgnoreCase) &&
        researchText.Contains("finish", StringComparison.OrdinalIgnoreCase) &&
        !researchText.Contains("private inquiry") && !researchText.Contains("private initial evidence") &&
        !researchText.Contains("private retrieved evidence") && !researchText.Contains("private answer") &&
        ordinaryEvents.SequenceEqual(["edge-walk followed article-id=target-id"]),
        "EW-18 opt-in research trace escapes offers and records validated walk without evidence or answer");
    List<string> RejectedResearch(string handle)
    {
        var events = new List<string>();
        try
        {
            EdgeWalk.Run("q", false, [new("start", "", "private evidence")], ["a"],
                _ => throw new Exception("unvalidated request was read"),
                _ => [new("a", "b", "A", "links", "B")],
                _ => new(handle, null, []), researchTrace: events.Add);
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
        EdgeWalk.Run("q", false, [new("t", "", "e")], ["a"],
            _ => throw new ScryException("private read error"),
            _ => [new("a", "b", "A", "links", "B")],
            r => new(r.Offers[0].Handle, null, []), researchTrace: readFailureEvents.Add);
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
        researchTrace: shellResearch.Add).Execute("scry Beacon --edge-walk");
    Check(researchComposer.Calls >= 2 && shellResearch.Count > 0 &&
        shellResearch.All(e => e.StartsWith("research ")) &&
        shellResearch.Any(e => e.Contains("w1-1")) &&
        shellResearch.Any(e => e.Contains("finish", StringComparison.OrdinalIgnoreCase)) &&
        !researchShellOutput.ToString().Contains("research "),
        "EW-20 shell forwards opt-in research trace to the actual edge walk separately from normal output");
    shellResearch.Clear();
    var beforeNoMatchCalls = researchComposer.Calls;
    new Shell(new StringWriter(), null, new ScryLookup(new SqliteKnowledgeSearch(package), researchComposer),
        researchTrace: shellResearch.Add).Execute("scry zzzxxyynonexistent --edge-walk");
    Check(shellResearch.SequenceEqual(["research stop=no-match"]) && researchComposer.Calls == beforeNoMatchCalls,
        "EW-21 no-match trace makes no provider decision");
    var traceStartup = CliProcess.Run("--knowledge", package, "--dev-research-trace");
    var duplicateTraceStartup = CliProcess.Run("--knowledge", package, "--dev-research-trace", "--dev-research-trace");
    var noTraceStartup = CliProcess.Run("--knowledge", package);
    Check(traceStartup.ExitCode == 0 && traceStartup.Error.Contains("development research trace") &&
        duplicateTraceStartup.ExitCode != 0 && duplicateTraceStartup.Error.Contains("Usage:") &&
        !noTraceStartup.Error.Contains("development research trace"),
        "EW-22 research diagnostics require explicit startup option");
    var twoHopRequests = new List<EdgeWalkRequest>();
    var twoHopTrace = new List<string>();
    var twoHop = EdgeWalk.Run("Beacon", false, [new("Beacon", "", "Beacon evidence")], ["Beacon.md"],
        p => new CompositionEvidence(p, "", "private source text"),
        p => EdgeWalk.ReadEdges(package, p), r =>
        {
            twoHopRequests.Add(r);
            return twoHopRequests.Count <= 2
                ? new(r.Offers.Single().Handle, null, [])
                : new(null, "Answer.", [1, 2, 3]);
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
    EdgeWalk.Run("q", false, [new("t", "", "e")], ["Beacon.md"],
        _ => new("t", "", "secret text"), p => EdgeWalk.ReadEdges(missingIdPackage, p),
        r => r.Evidence.Count == 1 ? new(r.Offers[0].Handle, null, []) : new(null, "answer", [1]),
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
    EdgeWalk.Run("q", false, [new("t", "", "e")], ["Beacon.md"],
        _ => new("Harbor", "", "secret text"), p => EdgeWalk.ReadEdges(dottedPackage, p),
        r =>
        {
            dottedRequests.Add(r);
            return r.Evidence.Count == 1 ? new(r.Offers[0].Handle, null, []) : new(null, "answer", [1]);
        }, dottedTrace.Add, p => EdgeWalk.ReadArticleId(dottedPackage, p));
    Check(dottedTrace.SequenceEqual(["edge-walk followed article-id=example.harbor"]) &&
        dottedRequests.All(r => !System.Text.Json.JsonSerializer.Serialize(r).Contains("example.harbor")),
        "EW-16 dotted authored ID is traced locally but not exposed in offers");
    Check(new[] { "../secret", "a/b", "a\\b", "a\ninjected", "a..b", ".hidden", "a.", new string('x', 257) }
        .All(id =>
        {
            var trace = new List<string>();
            EdgeWalk.Run("q", false, [new("t", "", "e")], ["a"],
                _ => new("t", "", "e"), _ => [new("a", "b", "A", "links", "B")],
                r => r.Evidence.Count == 1 ? new(r.Offers[0].Handle, null, []) : new(null, "answer", [1]),
                trace.Add, _ => id);
            return trace.SequenceEqual(["edge-walk followed article-id=unavailable"]);
        }), "EW-17 unsafe trace IDs fail closed");
    var staleRejected = false;
    try
    {
        var n = 0;
        EdgeWalk.Run("Beacon", false, [new("Beacon", "", "Evidence")], ["Beacon.md"],
            _ => new("Harbor", "", "Evidence"), p => EdgeWalk.ReadEdges(package, p),
            r => ++n == 1 ? new(r.Offers[0].Handle, null, []) : new("w1-1", null, []));
    }
    catch (ScryException) { staleRejected = true; }
    Check(staleRejected, "EW-03 stale handles fail closed");
    var walkRequest = new EdgeWalkRequest("question", false, [new("Beacon", "", "Evidence")],
        [new("w1-1", "Beacon", "guides_to", "Harbor", "at night")]);
    var edgeRouterHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"handle\":null,\"entry\":\"Answer.\",\"evidence_ids\":[1]}"}}]}""" };
    var routerResult = new OpenRouterComposer("key", new HttpClient(edgeRouterHandler)).Decide(walkRequest);
    Check(routerResult.Entry == "Answer." && edgeRouterHandler.Body.Contains("at night") &&
        edgeRouterHandler.Body.Contains("allow_fallbacks") && !edgeRouterHandler.Body.Contains("Beacon.md"),
        "EW-04 OpenRouter mock uses selected model and projected timed offers");
    var chatHandler = new ChatGptHandler { Entry = """{"handle":null,"entry":"Answer.","evidence_ids":[1]}""" };
    var chatResult = new ChatGptComposer("token", "model", new HttpClient(chatHandler)).Decide(walkRequest);
    Check(chatResult.Entry == "Answer." && chatHandler.Body.Contains("at night") && !chatHandler.Body.Contains("Beacon.md"),
        "EW-05 ChatGPT mock uses projected timed offers");
    edgeRouterHandler.Response = """{"choices":[{"message":{"content":"{\"handle\":\"w1-1\"}"}}]}""";
    var invalidWalk = false;
    try { new OpenRouterComposer("key", new HttpClient(edgeRouterHandler)).Decide(walkRequest); }
    catch (ScryException) { invalidWalk = true; }
    Check(invalidWalk, "EW-06 malformed provider response fails safely");
    var invalidEvidence = false;
    try { EdgeWalk.Run("q", false, [new("t", "", "e")], ["a"], _ => throw new Exception(),
        _ => [], _ => new(null, "answer", [2])); }
    catch (ScryException) { invalidEvidence = true; }
    var overLimit = false;
    try { EdgeWalk.Run(new string('x', EdgeWalk.MaxInquiry + 1), false, [], [], _ => throw new Exception(),
        _ => [], _ => throw new Exception()); }
    catch (ScryException) { overLimit = true; }
    Check(invalidEvidence && overLimit, "EW-07 evidence IDs and inquiry budget are enforced");
    var noMatchHandler = new CompositionHandler();
    var noMatchOutput = new StringWriter();
    var edgeShell = new Shell(noMatchOutput, null!, new ScryLookup(new SqliteKnowledgeSearch(package),
        new OpenRouterComposer("key", new HttpClient(noMatchHandler))));
    edgeShell.Execute("scry zzzxxyynonexistent --edge-walk");
    Check(noMatchOutput.ToString().Contains("No matching material") && noMatchHandler.Body == "",
        "EW-08 no match skips edge walk provider");
    var explicitOutput = new StringWriter();
    var explicitLookup = new EdgeTestLookup();
    var explicitShell = new Shell(explicitOutput, null!, explicitLookup);
    explicitShell.Execute("scry beacon --edge-walk");
    explicitShell.Execute("beacon --edge-walk");
    Check(explicitLookup.Walks == 1 && explicitLookup.LastInquiry == "beacon --edge-walk",
        "EW-09 only explicit scry enables edge walk");
    var scripted = CliProcess.Run("--experiment-package-navigation", package, "Beacon");
    Check(scripted.ExitCode == 0 && scripted.Output.Contains("not intelligent selection") &&
        scripted.Output.Contains("BUDGETS:") && scripted.Output.Contains("START: beacon") &&
        scripted.Output.Contains("READ: Beacon.md") && scripted.Output.Contains("READ: Harbor.md") &&
        scripted.Output.Contains("\"Direction\":\"outgoing\"") && scripted.Output.Contains("\"Direction\":\"incoming\"") &&
        scripted.Output.Contains("STOP: cycle") && scripted.Output.Contains("SELECTED METADATA (not evidence)") &&
        scripted.Output.Contains("Chronicle.md") && !scripted.Output.Contains("Source material") &&
        !scripted.Output.Contains("SCRY >"),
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
        !report.Output.Contains("Text [[b]]") && !report.Output.Contains("SCRY >"),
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
Check(defaultLookup.Task == "--deep lipend" && !defaultLookup.Deep,
    "default inquiry cannot become a scry option");
defaultShell.Execute("\"quoted inquiry\"");
Check(defaultLookup.Task == "\"quoted inquiry\"", "default inquiry preserves quotation marks");
defaultOutput.GetStringBuilder().Clear();
defaultShell.Execute("scry --bad foo");
Check(defaultLookup.Task == "\"quoted inquiry\"" && defaultOutput.ToString().Contains("Unknown option"),
    "default routing rejects invalid explicit scry options");
defaultOutput.GetStringBuilder().Clear();
defaultShell.Execute("scry --deep --bad foo");
Check(defaultLookup.Task == "\"quoted inquiry\"" && defaultOutput.ToString().Contains("Unknown option"),
    "invalid option after deep is rejected");
defaultShell.Execute("speculate --bad");
Check(defaultLookup.Task == "\"quoted inquiry\"" && defaultOutput.ToString().Contains("Usage: speculate"),
    "default routing rejects invalid explicit speculation options");
Check(!defaultShell.Execute("exit"), "default routing preserves explicit exit");
var shell = new Shell(output, parser, lookup, speculationStub);
shell.Execute("help");
Check(parser.Calls == 0 && output.ToString().Contains("> help"), "direct help bypasses parser");
output.GetStringBuilder().Clear();
shell.Execute("hellp");
Check(parser.Calls == 1 && output.ToString().Contains("> parse \"hellp\"") &&
    output.ToString().Contains("  > help"), "inferred command is nested");
output.GetStringBuilder().Clear();
shell.Execute("what is a lipend");
Check(lookup.Task == "what is a lipend" && output.ToString().Contains("  > scry"),
    "lookup receives validated inquiry");
var profileShell = new Shell(new StringWriter(), parser, lookup);
profileShell.Execute("scry lipend");
var shallowSelected = !lookup.Deep;
profileShell.Execute("scry --deep lipend");
Check(shallowSelected && lookup.Deep, "SW-01 direct and deep command profiles");
output.GetStringBuilder().Clear();
shell.Execute("scry --bad foo");
Check(output.ToString().Contains("Unknown option") && parser.Calls == 2,
    "invalid explicit option is not reinterpreted");
output.GetStringBuilder().Clear();
shell.Execute("nonsense");
Check(output.ToString().Contains("Could not determine"), "indeterminate input returns control");
output.GetStringBuilder().Clear();
shell.Execute("speculate");
Check(output.ToString().Contains("Uncorroborated speculation:") && speculationStub.History.Single().Query == "what is a lipend",
    "speculation uses recent inquiry and is labeled");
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
Check(output.ToString().Contains("  > help"), "provider proposal runs through dispatcher");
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
InquirySection DepthSection(string path, string? salience, bool invalid = false) => new(path, "heading", 1, salience, invalid);
var repeatedProposal = DepthExperiment.Evaluate([DepthSection("one", "low"), DepthSection("two", "high"), DepthSection("one", "low")]);
Check(repeatedProposal.Profile == "deep" && repeatedProposal.Evidence.SequenceEqual([new("one", null), new("two", "heading")]),
    "depth experiment proposes full article for repeated sections and retains other section");
Check(DepthExperiment.Evaluate([DepthSection("a", "high"), DepthSection("b", "HIGH")]).Profile == "deep" &&
    DepthExperiment.Evaluate([DepthSection("a", "high")]).Profile == "deep",
    "depth experiment proposes deep for one or more unique high sections");
Check(DepthExperiment.Evaluate([DepthSection("a", "low"), DepthSection("b", "low"), DepthSection("c", "low")]).Profile == "shallow",
    "depth experiment proposes shallow for three low sections");
Check(DepthExperiment.Evaluate([DepthSection("a", "high"), DepthSection("b", "low"), DepthSection("c", "high")]).Profile == "shallow",
    "depth experiment falls back for high low mixture");
Check(new[] { (string?)null, "mixed", "unknown" }.All(value =>
        DepthExperiment.Evaluate([DepthSection("a", "high"), DepthSection("b", "high"), DepthSection("c", value)]).Profile == "shallow") &&
    DepthExperiment.Evaluate([DepthSection("a", "high"), DepthSection("b", "high"), DepthSection("c", "high", true)]).Profile == "shallow",
    "depth experiment falls back for invalid or unrecognized salience");
Check(DepthExperiment.Evaluate([]) is { Profile: "none", Evidence.Count: 0 },
    "depth experiment does not compose on no match");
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
        reportCli.Output.Contains("incoming topics: 1") && reportCli.Output.Contains("EXPERIMENTAL DEPTH PROPOSAL:") &&
        reportCli.Output.Contains("1. ") && !reportCli.Output.Contains("Some text.") &&
        !reportCli.Output.Contains("SCRY >"), "inquiry report runs offline without source text");
    var compareCli = CliProcess.Run("--compare-search", graphPackage, "Unique", "zzzxxyynonexistent");
    Check(compareCli.ExitCode == 0 && compareCli.Output.Contains("SEARCH 1: \"Unique\"") &&
        compareCli.Output.Contains("Unique.md | section: Details") &&
        compareCli.Output.Contains("SEARCH 2: \"zzzxxyynonexistent\"") &&
        compareCli.Output.Contains("No matching sections.") && !compareCli.Output.Contains("Some text.") &&
        !compareCli.Output.Contains("SCRY >"), "search comparison shows independent ranked results offline without source text");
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
        .SequenceEqual(sectionHits.Take(3).Select(h => (h.Section.Path, h.Section.Heading))) &&
        DepthExperiment.Evaluate(reportSections) is { Profile: "deep", Evidence.Count: 1 } &&
        DepthExperiment.Evaluate(reportSections).Evidence[0].Heading is null,
        "depth report uses exact top three search sections before grouping articles");
    var repeatedCli = CliProcess.Run("--inspect-inquiry", sectionPackage, "quasar");
    Check(repeatedCli.Output.Contains("WOULD SEND article body (without frontmatter): one.md") &&
        repeatedCli.Output.Contains("Explicit overrides") && !repeatedCli.Output.Contains("quasar alpha"),
        "depth report identifies proposed full article without revealing its contents");
}
finally { Directory.Delete(graphDir, true); }
var autoDir = Path.Combine(Path.GetTempPath(), $"scryer-auto-{Guid.NewGuid():N}");
Directory.CreateDirectory(autoDir);
try
{
    File.WriteAllText(Path.Combine(autoDir, "Repeat.md"), "---\nid: repeat\nsalience: low\nsecret: hidden-frontmatter\n---\n# First\nquasar nebula.\n# Second\nquasar comet.\n# Extra\nUnmatched article body.");
    File.WriteAllText(Path.Combine(autoDir, "Other.md"), "---\nid: other\nsalience: low\n---\n# Third\nquasar planet.");
    File.WriteAllText(Path.Combine(autoDir, "High.md"), "---\nid: high\nsalience: high\n---\n# Specific\nxylophonic solitary evidence.");
    File.WriteAllText(Path.Combine(autoDir, "Low.md"), "---\nid: low\nsalience: low\n---\n# Specific\nzephyronic solitary evidence.");
    var autoPackage = Path.Combine(autoDir, "auto.sqlite");
    SqliteKnowledgePackage.Create(autoPackage, VaultCompiler.Compile(autoDir));
    var autoComposer = new RecordingComposer();
    var autoLookup = new ScryLookup(new SqliteKnowledgeSearch(autoPackage), autoComposer);
    autoLookup.Lookup("quasar", false);
    Check(autoComposer.Deep && autoComposer.Evidence.Count == 2 &&
        autoComposer.Evidence.Any(e => e.Title == "Repeat" && e.Text.Contains("Unmatched article body.") &&
            !e.Text.Contains("hidden-frontmatter")) &&
        autoComposer.Evidence.Any(e => e.Title == "Other" && e.Text.Contains("quasar planet")),
        "AUTO-01 repeated article sends body without frontmatter and retains other section");
    var edgeComposer = new RecordingEdgeComposer();
    var edgeTrace = new List<string>();
    var edgeLookup = new ScryLookup(new SqliteKnowledgeSearch(autoPackage), edgeComposer);
    edgeLookup.LookupEdgeWalk("quasar", false, edgeTrace.Add, _ => { });
    var expectedSections = new SqliteKnowledgeSearch(autoPackage).Search("quasar").Take(3)
        .Select(h => new CompositionEvidence(h.Section.Title, h.Section.Heading, h.Section.Text)).ToArray();
    Check(edgeComposer.Request is { Deep: true } && edgeComposer.Request.Evidence.SequenceEqual(expectedSections) &&
        edgeComposer.Request.Evidence.Count == 3 && edgeComposer.Request.Evidence.All(e => !e.Text.Contains("Unmatched article body.")),
        "EW-11 edge walk starts with exact top three sections and preserves automatic profile");
    Check(edgeTrace.Any(t => t.Contains("prompt=scry-edge-walk")) &&
        !edgeTrace.Any(t => t.Contains("prompt=scry-deep") || t.Contains("prompt=scry-shallow")),
        "EW-12 edge walk trace names actual prompt");
    edgeLookup.LookupEdgeWalk("zephyronic", true, _ => { }, _ => { });
    Check(edgeComposer.Request!.Deep, "EW-13 explicit deep overrides edge walk profile");
    autoLookup.Lookup("xylophonic", false);
    Check(autoComposer.Deep && autoComposer.Evidence.Count == 1 && autoComposer.Evidence[0].Heading == "Specific",
        "AUTO-02 single high salience selects deep section");
    autoLookup.Lookup("zephyronic", false);
    Check(!autoComposer.Deep, "AUTO-03 low salience selects shallow");
    autoLookup.Lookup("zephyronic", true);
    Check(autoComposer.Deep, "AUTO-03 explicit deep remains an override");
    autoComposer.Reply = "# First\nquasar nebula.\n";
    Check(autoLookup.Lookup("quasar", false).Contains("could not produce"),
        "AUTO-05 full-article scry rejects complete selected section reproduction");
    autoComposer.Reply = "A concise answer.";
    var hugeDir = Path.Combine(autoDir, "huge");
    Directory.CreateDirectory(hugeDir);
    File.WriteAllText(Path.Combine(hugeDir, "Huge.md"), "# First\noversizeword\n# Second\noversizeword\n# Third\n" + new string('X', 30000));
    var hugePackage = Path.Combine(autoDir, "huge.sqlite");
    SqliteKnowledgePackage.Create(hugePackage, VaultCompiler.Compile(hugeDir));
    autoComposer.Calls = 0;
    var hugeOutput = new StringWriter();
    var hugeShell = new Shell(hugeOutput, parser, new ScryLookup(new SqliteKnowledgeSearch(hugePackage), autoComposer));
    hugeShell.Execute("scry oversizeword");
    hugeShell.Execute("help");
    Check(autoComposer.Calls == 0 && hugeOutput.ToString().Contains("too large") && hugeOutput.ToString().Contains("> help"),
        "AUTO-04 oversized article skips provider and returns shell control");
    var malformedDir = Path.Combine(autoDir, "malformed");
    Directory.CreateDirectory(malformedDir);
    File.WriteAllText(Path.Combine(malformedDir, "Malformed.md"), "---\nsalience: high\nsecret: hidden\n# First\nunclosedquery\n# Second\nunclosedquery");
    var malformedPackage = Path.Combine(autoDir, "malformed.sqlite");
    SqliteKnowledgePackage.Create(malformedPackage, VaultCompiler.Compile(malformedDir));
    var malformedShell = new Shell(hugeOutput, parser, new ScryLookup(new SqliteKnowledgeSearch(malformedPackage), autoComposer));
    autoComposer.Calls = 0;
    malformedShell.Execute("scry unclosedquery");
    Check(autoComposer.Calls == 0 && hugeOutput.ToString().Contains("unterminated frontmatter"),
        "AUTO-06 unterminated frontmatter is not sent as full article evidence");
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
        !compileCli.Output.Contains("SCRY >") && File.Exists(cliPackage),
        "CLI-01 vault compilation runs without starting an interactive session");
    var inspectCli = CliProcess.Run("--inspect-sqlite", cliPackage, "quasar");
    Check(inspectCli.ExitCode == 0 && inspectCli.Output.Contains("one.md") &&
        !inspectCli.Output.Contains("A quasar") && !inspectCli.Output.Contains("SCRY >"),
        "CLI-02 SQLite inspection reports matching metadata without raw text or a shell");
    var badCli = CliProcess.Run("--inspect-sqlite", Path.Combine(cliTestDir, "missing.sqlite"), "quasar");
    Check(badCli.ExitCode != 0 && badCli.Error.Contains("package") && !badCli.Output.Contains("SCRY >"),
        "CLI-03 missing package fails inspection without starting a shell");
    var legacyInspect = CliProcess.Run("--inspect-search", "lipend");
    Check(legacyInspect.ExitCode != 0 && !legacyInspect.Output.Contains("SCRY >"),
        "CLI-04 retired in-memory inspection does not start a shell");
    var legacyCompile = CliProcess.Run("--compile-sqlite", Path.Combine(cliTestDir, "legacy.sqlite"));
    Check(legacyCompile.ExitCode != 0 && !File.Exists(Path.Combine(cliTestDir, "legacy.sqlite")),
        "CLI-06 retired selected-section compiler does not create a package");
    var interactiveCli = CliProcess.Run("--vault", cliVault);
    Check(interactiveCli.ExitCode == 0 && interactiveCli.Output.Contains("Compiled 1 Markdown files") &&
        interactiveCli.Output.Contains("SCRY >"),
        "CLI-05 interactive options still start the shell with a compiled vault");
    var localCli = CliProcess.Run("--vault", cliVault, "--ollama-decision", "tev1:0.8b", "--openrouter-model", "openrouter/free");
    Check(localCli.ExitCode == 0 && localCli.Output.Contains("Intent parser: local Ollama (tev1:0.8b)") &&
        localCli.Output.Contains("scry composition still uses OpenRouter"),
        "CLI-07 Ollama selection is explicit and independent of composition");
    var cloudCli = CliProcess.Run("--ollama-decision", "clef:cloud");
    Check(cloudCli.ExitCode != 0 && !cloudCli.Output.Contains("SCRY >"),
        "CLI-08 local decision option rejects Ollama cloud models");
    var invalidLoginCli = CliProcess.Run("--chatgpt-login", "unexpected");
    Check(invalidLoginCli.ExitCode != 0 && invalidLoginCli.Error.Contains("Usage: --chatgpt-login") && !invalidLoginCli.Output.Contains("SCRY >"),
        "CLI-09 ChatGPT login rejects extra arguments without starting shell");
    var chatGptCli = CliProcess.Run("--vault", cliVault, "--ollama-decision", "tev1:0.8b", "--chatgpt-model", "example-model");
    Check(chatGptCli.ExitCode == 0 && chatGptCli.Output.Contains("ChatGPT composition: example-model") &&
        chatGptCli.Output.Contains("local Ollama"), "CLI-10 ChatGPT composition is independently selected");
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
    Check(freeModel.ExitCode == 0 && freeModel.Output.Contains("free model selected"),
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
var realLookup = new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), composer);
var trace = new List<string>();
var answer = realLookup.Lookup("what is a lipend", false, trace.Add);
Check(answer == "A concise answer." && composer.Inquiry == "what is a lipend" &&
    composer.Evidence.Count > 0 && composer.Evidence.Count <= 3 &&
    trace.Count == 4 && trace[0] == "state=search" &&
    trace[1].StartsWith("state=assess candidates=") &&
    trace[2].StartsWith("state=compose prompt=scry-shallow") &&
    trace[3] == "state=validate" &&
    !trace.Any(line => composer.Evidence.Any(item => line.Contains(item.Text))),
    "F-04 K-05 K-13: shallow composition receives bounded selected evidence");
composer.Calls = 0;
trace.Clear();
answer = realLookup.Lookup("what is a dragon", false, trace.Add);
Check(composer.Calls == 0 && answer.Contains("experimental corpus"),
    "F-07 K-13: no match does not invoke composition or claim nonexistence");
Check(trace.Count == 2 && trace[0] == "state=search" &&
    trace[1].StartsWith("state=assess candidates=0"),
    "SW-05 no-match trace");
trace.Clear();
realLookup.Lookup("what is a lipend", true, trace.Add);
var deepOnMany = composer.Deep && trace.Any(t => t.Contains("prompt=scry-deep"));
trace.Clear();
realLookup.Lookup("what is a lantern moth", false, trace.Add);
Check(deepOnMany && !composer.Deep && trace.Any(t => t.Contains("prompt=scry-shallow")),
    "SW-01 profile is independent of matches");
var rejectedCompilation = new ScryLookup(new FailingKnowledgeSearch(), composer);
trace.Clear();
var failedCompilation = false;
try { rejectedCompilation.Lookup("lipend", false, trace.Add); }
catch (ScryException) { failedCompilation = true; }
Check(failedCompilation && trace.Count == 0, "SW-02 search validation failure stops workflow");
var contractSearch = new RecordingKnowledgeSearch(lipendSections[0]);
var contractComposer = new RecordingComposer();
new ScryLookup(contractSearch, contractComposer).Lookup("contract inquiry", false);
Check(contractSearch.Inquiry == "contract inquiry" && contractComposer.Evidence.Count == 1 &&
    contractComposer.Evidence[0] == new CompositionEvidence(lipendSections[0].Title, lipendSections[0].Heading, lipendSections[0].Text),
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
var optionStub = new RecordingSpeculation();
var optionOutput = new StringWriter();
var optionShell = new Shell(optionOutput, parser, new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), new RecordingComposer()), optionStub);
optionShell.Execute("scry lipend");
optionShell.Execute("speculate \"why lamps?\" --past-searches --new-search");
Check(optionStub.Query == "why lamps?" && optionStub.NewSearch && optionStub.PastEvidence.Count == 2,
    "speculation options pass prior scry evidence and request new search");
optionShell.Execute("speculate further");
Check(optionStub.Query == "further" && !optionStub.NewSearch && optionStub.PastEvidence.Count == 0,
    "speculation defaults to history without search evidence");
optionShell.Execute("speculate --new-search");
Check(optionOutput.ToString().Contains("--new-search requires"), "new search requires a query");
optionShell.Execute("speculate --unknown");
Check(optionOutput.ToString().Contains("Usage: speculate"), "unknown speculation options are rejected");
optionOutput.GetStringBuilder().Clear();
optionShell.Execute("speculate \"why lamps?\" --start-label \"It's possible that\" --new-search");
Check(optionStub.StartLabel == "It's possible that" && optionStub.NewSearch &&
    optionOutput.ToString().Contains("It's possible that Perhaps a connection exists.") &&
    !optionOutput.ToString().Contains("Uncorroborated speculation:"),
    "custom speculation opening replaces label and shares the response line");
optionShell.Execute("speculate --start-label");
Check(optionOutput.ToString().Contains("Usage: speculate"), "missing speculation opening rejected");
var inferredStub = new RecordingSpeculation();
var inferredShell = new Shell(new StringWriter(), new SpeculationParser(), lookup, inferredStub);
inferredShell.Execute("Why are the gith militaristic?");
Check(inferredStub.Query == "Why are the gith militaristic?" && !inferredStub.NewSearch,
    "inferred speculation preserves original question");
var secretSection = new KnowledgeSection("PRIVATE_RECORD_ID", "Public title", "Public heading", "Permitted evidence text.",
    "PRIVATE_SOURCE_PATH", ["PRIVATE_ALIAS"], ["PRIVATE_LINK"], "PRIVATE_FRONTMATTER");
var evidenceBoundaryComposer = new RecordingComposer();
new ScryLookup(new SensitiveKnowledgeSearch(secretSection), evidenceBoundaryComposer).Lookup("public inquiry", false);
Check(evidenceBoundaryComposer.Evidence.SequenceEqual([new CompositionEvidence("Public title", "Public heading", "Permitted evidence text.")]) &&
    typeof(CompositionEvidence).GetProperties().Select(p => p.Name).Order().SequenceEqual(new[] { "Heading", "Text", "Title" }),
    "EVID-01 composer receives only projected evidence fields");
composer.Reply = composer.Evidence[0].Text;
answer = realLookup.Lookup("what is a lipend", false, _ => { });
Check(!answer.Contains(composer.Reply) && answer.Contains("could not"),
    "K-10: reject direct complete evidence reproduction");
output.GetStringBuilder().Clear();
var failureShell = new Shell(output, parser, new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), new FailingComposer()));
var returnedControl = failureShell.Execute("scry lipend");
failureShell.Execute("help");
Check(returnedControl && output.ToString().Contains("unavailable") &&
    output.ToString().Contains("> help") && !output.ToString().Contains("state=validate") &&
    !output.ToString().Contains(lipendSections[0].Text),
    "SW-06 provider failure returns control");
var compositionHandler = new CompositionHandler();
var explicitRouterHandler = new CompositionHandler();
new OpenRouterComposer("test-key", new HttpClient(explicitRouterHandler), model: "example/model:free")
    .Compose("example inquiry", false, [new CompositionEvidence("Title", "Heading", "Text")]);
Check(explicitRouterHandler.Body.Contains("\"model\":\"example/model:free\"") &&
    explicitRouterHandler.Body.Contains("\"allow_fallbacks\":false"),
    "OR-01 explicit model disables routing fallback");
var openRouterComposer = new OpenRouterComposer("test-key", new HttpClient(compositionHandler));
var directEvidence = new CompositionEvidence(lipendSections[0].Title, lipendSections[0].Heading, lipendSections[0].Text);
foreach (var provider in new[] { "OpenRouter", "ChatGPT" })
foreach (var mode in new[] { "shallow", "deep", "edge-walk", "speculate" })
{
    var routerMock = new CompositionHandler();
    var chatMock = new ChatGptHandler();
    var router = new OpenRouterComposer("key", new HttpClient(routerMock));
    var chat = new ChatGptComposer("token", "model", new HttpClient(chatMock));
    var evidence = new[] { new CompositionEvidence("Title", "Heading", "DATA_MARKER") };
    if (mode == "edge-walk")
    {
        routerMock.Response = """{"choices":[{"message":{"content":"{\"handle\":null,\"entry\":\"Answer\",\"evidence_ids\":[1]}"}}]}""";
        chatMock.Entry = """{"handle":null,"entry":"Answer","evidence_ids":[1]}""";
        var request = new EdgeWalkRequest("INQUIRY_MARKER", false, evidence, [new("h1", "A", "relates_to", "B", null)]);
        if (provider == "OpenRouter") router.Decide(request); else chat.Decide(request);
    }
    else if (mode == "speculate")
    {
        if (provider == "OpenRouter") router.Speculate("INQUIRY_MARKER", recentHistory, evidence, "Perhaps");
        else chat.Speculate("INQUIRY_MARKER", recentHistory, evidence, "Perhaps");
    }
    else if (provider == "OpenRouter") router.Compose("INQUIRY_MARKER", mode == "deep", evidence);
    else chat.Compose("INQUIRY_MARKER", mode == "deep", evidence);
    using var assembled = System.Text.Json.JsonDocument.Parse(provider == "OpenRouter" ? routerMock.Body : chatMock.Body);
    var root = assembled.RootElement;
    var instructions = provider == "OpenRouter" ? root.GetProperty("messages")[0].GetProperty("content").GetString()! :
        root.GetProperty("instructions").GetString()!;
    var input = provider == "OpenRouter" ? root.GetProperty("messages")[1].GetProperty("content").GetString()! :
        root.GetProperty("input")[0].GetProperty("content").GetString()!;
    var task = mode == "speculate" ? "speculate.md" : mode == "edge-walk" ? "scry-edge-walk.md" : $"scry-{mode}.md";
    var schema = provider == "OpenRouter" ? root.GetProperty("response_format").GetProperty("json_schema").GetProperty("schema") :
        root.GetProperty("text").GetProperty("format").GetProperty("schema");
    Check(instructions.StartsWith(PromptFiles.Read("contract.md")) &&
        instructions.Contains(PromptFiles.Read(task)) &&
        instructions.Contains(PromptFiles.Read(mode == "speculate" ? "entry-output.md" : "scry-factual.md")) &&
        (mode == "edge-walk" ? !instructions.Contains(PromptFiles.Read("entry-output.md")) :
            instructions.Contains(PromptFiles.Read("entry-output.md"))) &&
        (mode != "speculate" || !instructions.Contains(PromptFiles.Read("scry-factual.md"))) &&
        !instructions.Contains("INQUIRY_MARKER") && !instructions.Contains("DATA_MARKER") &&
        input.Contains("INQUIRY_MARKER") && input.Contains("DATA_MARKER") &&
        schema.GetProperty("properties").TryGetProperty("handle", out _) == (mode == "edge-walk"),
        $"PROMPT-01 {provider} {mode} request assembles contract and task");
}
openRouterComposer.Speculate("why lamps?", recentHistory, [directEvidence], "Perhaps");
Check(compositionHandler.Body.Contains("speculation") && compositionHandler.Body.Contains("A short entry.") &&
    compositionHandler.Body.Contains("why lamps?") && compositionHandler.Body.Contains("Perhaps"), "OpenRouter speculation sends history and question");
var chatSpeculationRequest = ChatGptCompositionRequest.Create("test", "speculation instructions", "why lamps?", false, [directEvidence], recentHistory, "Perhaps");
Check(chatSpeculationRequest.Contains("speculation") && chatSpeculationRequest.Contains("A short entry.") && chatSpeculationRequest.Contains("Perhaps"),
    "ChatGPT speculation request includes session history");
Check(openRouterComposer.Compose("what is a lipend", false, [directEvidence]) == "A moth." &&
    compositionHandler.Body.Contains("openrouter/free") && compositionHandler.Body.Contains("what is a lipend") &&
    !compositionHandler.Body.Contains("past transcript"),
    "A-07 K-05: composition sends bounded task and evidence via free router");
using (var requestJson = System.Text.Json.JsonDocument.Parse(compositionHandler.Body))
{
    var instructions = requestJson.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
    Check(instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "scry-shallow.md"))) &&
        instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "contract.md"))) &&
        !instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "scry-deep.md"))),
    "shallow composition selects its prompt");
}
openRouterComposer.Compose("lipend", true, [directEvidence]);
using (var requestJson = System.Text.Json.JsonDocument.Parse(compositionHandler.Body))
{
    var instructions = requestJson.RootElement.GetProperty("messages")[0].GetProperty("content").GetString()!;
    Check(instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "scry-deep.md"))) &&
        instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "contract.md"))) &&
        !instructions.Contains(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "prompts", "scry-shallow.md"))),
    "deep composition selects its prompt");
}
compositionHandler.Response = """{"choices":[{"message":{"content":"{\"entry\":\"bad\",\"evidence_ids\":[99]}"}}]}""";
var invalidRejected = false;
try { openRouterComposer.Compose("lipend", false, [directEvidence]); }
catch (ScryException) { invalidRejected = true; }
Check(invalidRejected, "V-17: fabricated evidence identifiers rejected");
var diagnostics = new StringWriter();
compositionHandler.Response = """{"model":"test/model","choices":[{"finish_reason":"length","message":{"content":null}}]}""";
var diagnosticComposer = new OpenRouterComposer("secret-key", new HttpClient(compositionHandler), diagnostics);
string? truncatedError = null;
try { diagnosticComposer.Compose("lipend", false, [directEvidence]); }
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
try { openRouterComposer.Compose("lipend", false, [directEvidence]); }
catch (ScryException) { }
finally { Console.SetError(oldError); }
Check(defaultDiagnostics.ToString().Length == 0, "provider response is not logged by default");
var evidenceHandler = new CompositionHandler();
new ScryLookup(new SensitiveKnowledgeSearch(secretSection),
    new OpenRouterComposer("test-key", new HttpClient(evidenceHandler))).Lookup("public inquiry", false);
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
    Check(vault.Documents.Count == 4 && vault.Documents.Single(d => d.Path == "nested/one.md").Markdown == note,
        "vault compiler includes nested Markdown and preserves complete source");
    Check(vault.Warnings.Any(w => w.Contains("duplicate id")) &&
        vault.Warnings.Any(w => w.Contains("invalid YAML")) &&
        vault.Warnings.Any(w => w.Contains("provisional path")),
        "vault compiler reports duplicate, malformed and missing IDs without dropping files");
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
    var packageAnswer = packageLookup.Lookup("astronomical zebras", true, packageTrace.Add);
    Check(packageAnswer == "A concise answer." && packageComposer.Deep &&
        packageComposer.Evidence.Count is > 0 and <= 3 &&
        packageComposer.Evidence[0].Text.Contains("Astronomical zebras") &&
        !packageTrace.Any(t => t.Contains("Astronomical zebras")),
        "SW-07 SQLite scry composes from ranked bounded package evidence");
    packageComposer.Calls = 0;
    packageAnswer = packageLookup.Lookup("zxqnonexistent", false);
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
logWriter.Write("SCRY > ");
logWriter.RecordInput("scry quasar");
logWriter.WriteLine("> scry quasar");
Check(terminalCapture.ToString() == $"SCRY > > scry quasar{Environment.NewLine}" &&
    logCapture.ToString() == $"SCRY > scry quasar{Environment.NewLine}> scry quasar{Environment.NewLine}",
    "session log records user input and shell output without echoing input twice");
var hostedOutput = new StringWriter();
var hostedParser = new RecordingParser();
var hostedLookup = new RecordingLookup();
new InteractiveSession(new StringReader("help\nscry lipend\nexit\nhelp\n"), hostedOutput,
    new Shell(hostedOutput, hostedParser, hostedLookup)).Run();
Check(hostedParser.Calls == 0 && hostedLookup.Task == "lipend" &&
    hostedOutput.ToString().Split("Commands:").Length == 2,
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
        var integratedComposer = new ChatGptSavedComposer(credentialStore, integratedClient, "small");
        Check(integratedComposer.Compose("Where?", false, [new CompositionEvidence("Title", "Heading", "Text")]) == "A moth." &&
            integratedHandler.CatalogCalls == 1 && integratedHandler.CompositionCalls == 1,
            "GPT-29 saved login composes using visible selected model");
        var unknownModelRejected = false;
        try { new ChatGptSavedComposer(credentialStore, integratedClient, "unknown").Compose("Where?", false, [new CompositionEvidence("Title", "Heading", "Text")]); }
        catch (ScryException) { unknownModelRejected = true; }
        Check(unknownModelRejected && integratedHandler.CompositionCalls == 1,
            "GPT-30 unavailable model does not trigger composition");
        var overwriteRejected = false;
        try { credentialStore.SaveNew("other", "other", testTokens); } catch (IOException) { overwriteRejected = true; }
        Check(overwriteRejected && credentialStore.Load().ClientId == "oaiapp_example",
            "GPT-19 Windows credential store does not replace existing login");
        var refreshHandler = new ChatGptRefreshHandler();
        using var refreshClient = new HttpClient(refreshHandler);
        var stillFresh = ChatGptTokenRefresh.EnsureFreshAsync(credentialStore, refreshClient,
            DateTimeOffset.UtcNow, CancellationToken.None).GetAwaiter().GetResult();
        Check(stillFresh.AccessToken == "sensitive-access" && refreshHandler.Body.Length == 0,
            "GPT-25 unexpired access token does not trigger refresh");
        var almostExpired = ChatGptTokenRefresh.EnsureFreshAsync(credentialStore, refreshClient,
            credentialStore.Load().SavedAt.AddSeconds(credentialStore.Load().ExpiresIn).AddSeconds(-30),
            CancellationToken.None).GetAwaiter().GetResult();
        Check(almostExpired.AccessToken == "sensitive-access" && refreshHandler.Body.Length == 0,
            "GPT-28 unknown refresh time waits until expiration");
        var delayedDir = Path.Combine(credentialDir, "delayed");
        var delayedStore = new ChatGptWindowsCredentialStore(delayedDir);
        var allowedAt = DateTimeOffset.UtcNow.AddMinutes(58);
        delayedStore.SaveNew("oaiapp_delayed", "subject",
            new UnvalidatedChatGptTokens("access", "id", "refresh", 3600, ["chatgpt.tokens.use.direct"], allowedAt));
        var delayed = ChatGptTokenRefresh.EnsureFreshAsync(delayedStore, refreshClient,
            allowedAt.AddMinutes(-1), CancellationToken.None).GetAwaiter().GetResult();
        Check(delayed.AccessToken == "access" && refreshHandler.Body.Length == 0 &&
            delayedStore.Load().EarliestRefreshAt == allowedAt,
            "GPT-28 stored earliest refresh time prevents early rotation");
        var fresh = ChatGptTokenRefresh.EnsureFreshAsync(credentialStore, refreshClient,
            DateTimeOffset.UtcNow.AddHours(2), CancellationToken.None).GetAwaiter().GetResult();
        var refreshForm = System.Web.HttpUtility.ParseQueryString(refreshHandler.Body);
        Check(fresh.AccessToken == "new-access" && credentialStore.Load().RefreshToken == "new-refresh" &&
            refreshForm["grant_type"] == "refresh_token" && refreshForm["client_id"] == "oaiapp_example" &&
            refreshForm["refresh_token"] == "sensitive-refresh" &&
            refreshForm["resource"] == "https://api.openai.com/v1" && refreshForm["scope"] is null,
            "GPT-25 refresh persists rotating tokens with issued client");
        refreshHandler.StatusCode = System.Net.HttpStatusCode.BadRequest;
        var refreshRejected = false;
        try { ChatGptTokenRefresh.EnsureFreshAsync(credentialStore, refreshClient,
            DateTimeOffset.UtcNow.AddHours(2), CancellationToken.None).GetAwaiter().GetResult(); }
        catch (ScryException e) { refreshRejected = !e.Message.Contains("new-refresh"); }
        Check(refreshRejected && credentialStore.Load().RefreshToken == "new-refresh",
            "GPT-26 refresh failure preserves stored credentials without exposing secrets");
        refreshHandler.Response = """{"error":"invalid_grant","error_description":"sensitive-refresh"}""";
        refreshHandler.RequestId = "req_refresh123";
        var terminalRefresh = "";
        try { ChatGptTokenRefresh.EnsureFreshAsync(credentialStore, refreshClient,
            DateTimeOffset.UtcNow.AddHours(2), CancellationToken.None).GetAwaiter().GetResult(); }
        catch (ScryException e) { terminalRefresh = e.Message; }
        Check(terminalRefresh.Contains("--chatgpt-login") && terminalRefresh.Contains("HTTP 400") &&
            terminalRefresh.Contains("req_refresh123") && !terminalRefresh.Contains("sensitive-refresh"),
            "GPT-36 terminal refresh errors direct user to reauthorize");
        using var heldLock = credentialStore.AcquireRefreshLock();
        var simultaneousRejected = false;
        try { ChatGptTokenRefresh.EnsureFreshAsync(credentialStore, refreshClient,
            DateTimeOffset.UtcNow.AddHours(2), CancellationToken.None).GetAwaiter().GetResult(); }
        catch (ScryException) { simultaneousRejected = true; }
        Check(simultaneousRejected, "GPT-27 concurrent refresh cannot reuse rotating token");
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
Check(gptComposer.Compose("Where?", false, [new CompositionEvidence("Title", "Heading", "Text")]) == "A moth." &&
    gptHandler.Uri == "https://api.openai.com/v1/responses" &&
    gptHandler.Authorization == "Bearer test-token" && gptHandler.Body.Contains("\"store\":false"),
    "GPT-05 composer sends scoped request and validates completed response");
gptHandler.Entry = "{\"entry\":\"bad\",\"evidence_ids\":[2]}";
var badGptEvidenceRejected = false;
try { gptComposer.Compose("Where?", false, [new CompositionEvidence("Title", "Heading", "Text")]); }
catch (ScryException) { badGptEvidenceRejected = true; }
Check(badGptEvidenceRejected, "GPT-06 composer rejects fabricated evidence IDs");
gptHandler.StatusCode = System.Net.HttpStatusCode.Unauthorized;
var gptHttpFailure = false;
try { gptComposer.Compose("Where?", false, [new CompositionEvidence("Title", "Heading", "Text")]); }
catch (ScryException e) { gptHttpFailure = !e.Message.Contains("test-token"); }
Check(gptHttpFailure, "GPT-06 composer handles provider errors without exposing credentials");
gptHandler.StatusCode = System.Net.HttpStatusCode.Forbidden;
gptHandler.ErrorBody = """{"error":{"code":"subscription_sharing_user_not_eligible","message":"secret-provider-data"}}""";
gptHandler.RequestId = "req_test123";
var eligibilityError = "";
try { gptComposer.Compose("Where?", false, [new CompositionEvidence("Title", "Heading", "Text")]); }
catch (ScryException e) { eligibilityError = e.Message; }
Check(eligibilityError.Contains("not eligible") && eligibilityError.Contains("req_test123") &&
    eligibilityError.Contains("HTTP 403") && !eligibilityError.Contains("secret-provider-data"),
    "GPT-39 HTTP provider errors use safe eligibility guidance");
using (var gptRequest = System.Text.Json.JsonDocument.Parse(ChatGptCompositionRequest.Create(
    "example-model", "test instructions", "Where?", false, [new CompositionEvidence("Title", "Heading", "Text")])))
{
    var root = gptRequest.RootElement;
    var payload = root.GetProperty("input")[0].GetProperty("content").GetString()!;
    Check(root.GetProperty("model").GetString() == "example-model" &&
        root.GetProperty("store").ValueKind == System.Text.Json.JsonValueKind.False &&
        root.GetProperty("stream").ValueKind == System.Text.Json.JsonValueKind.True &&
        !root.TryGetProperty("max_output_tokens", out _) &&
        root.GetProperty("instructions").GetString() == "test instructions" &&
        root.GetProperty("text").GetProperty("format").GetProperty("type").GetString() == "json_schema" &&
        payload.Contains("Where?") && payload.Contains("Title") && payload.Contains("Text"),
        "GPT-04 request uses preview fields and projected evidence");
}
var missingGptModelRejected = false;
try { ChatGptCompositionRequest.Create(" ", "instructions", "inquiry", false, []); }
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
Check(connectionCalls.Count == 0 && connectionOutput.ToString().Contains("Usage: disconnect"),
    "provider connection rejects invalid options without dispatch");
connectionShell.Execute("disconnect openrouter --forget");
connectionShell.Execute("connect chatgpt");
Check(connectionCalls.SequenceEqual(["disconnect:openrouter:True", "connect:chatgpt:False"]) &&
    connectionOutput.ToString().Contains("Connection updated."),
    "provider connection commands dispatch explicitly");
var mutableComposer = new OpenRouterComposer("previous-key", new HttpClient(new FakeHandler()));
mutableComposer.ApiKey = null;
var disconnectedRejected = false;
try { mutableComposer.Compose("question", false, []); }
catch (ScryException e) { disconnectedRejected = e.Message.Contains("connect openrouter"); }
Check(disconnectedRejected, "disconnected composer requires reconnection before a request");
var selected = new SelectedComposer();
var noProviderRejected = false;
try { selected.Compose("question", false, []); }
catch (ScryException e) { noProviderRejected = e.Message.Contains("No provider connected"); }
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
    public static (int ExitCode, string Output, string Error) Run(params string[] arguments)
    {
        var info = new System.Diagnostics.ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false
        };
        info.ArgumentList.Add(typeof(Shell).Assembly.Location);
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = System.Diagnostics.Process.Start(info)!;
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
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

sealed class ScriptedStartSelector(Func<StartSelectionRequest, IReadOnlyList<string>> decide) : IStartSelector
{
    public StartSelectionRequest? Request { get; private set; }
    public IReadOnlyList<string> Select(StartSelectionRequest request)
    {
        Request = request;
        return decide(request);
    }
}

sealed class SelectingWalkComposer : IEntryComposer, IEdgeWalkComposer, IStartSelector
{
    public int SelectionCalls { get; private set; }
    public int WalkCalls { get; private set; }
    public string? StartInquiry { get; private set; }
    public EdgeWalkRequest? FirstWalk { get; private set; }
    public bool Empty { get; set; }
    public IReadOnlyList<string> Select(StartSelectionRequest request)
    {
        SelectionCalls++;
        StartInquiry = request.Inquiry;
        return Empty ? [] : [request.Candidates[0].Handle];
    }
    public EdgeWalkResponse Decide(EdgeWalkRequest request)
    {
        WalkCalls++;
        FirstWalk = request;
        return new(null, "A short answer.", [1]);
    }
    public string Compose(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence) =>
        throw new Exception("Ordinary composition was not expected.");
}

sealed class RecordingEdgeComposer : IEntryComposer, IEdgeWalkComposer
{
    public EdgeWalkRequest? Request { get; private set; }
    public string Compose(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence) => throw new Exception("Unexpected ordinary composition");
    public EdgeWalkResponse Decide(EdgeWalkRequest request)
    {
        Request = request;
        return new(null, "A concise answer.", [1]);
    }
}

sealed class ScriptedResearchComposer : IEntryComposer, IEdgeWalkComposer
{
    public int Calls { get; private set; }
    public string Compose(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence) => throw new Exception("Unexpected ordinary composition");
    public EdgeWalkResponse Decide(EdgeWalkRequest request)
    {
        Calls++;
        return Calls == 1 && request.Offers.Count > 0
            ? new(request.Offers[0].Handle, null, [])
            : new(null, "A concise answer.", [1]);
    }
}

sealed class EdgeTestLookup : ILookup, IEdgeWalkLookup
{
    public int Walks { get; private set; }
    public string LastInquiry { get; private set; } = "";
    public string Lookup(string inquiry, bool deep) { LastInquiry = inquiry; return "answer"; }
    public string LookupEdgeWalk(string inquiry, bool deep, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence)
    { Walks++; return "answer"; }
}

sealed class RecordingLookup : ILookup
{
    public string? Task { get; private set; }
    public bool Deep { get; private set; }
    public string Lookup(string inquiry, bool deep)
    {
        Task = inquiry;
        Deep = deep;
        return "[Test lookup]";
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
    public string? Query { get; private set; }
    public IReadOnlyList<SessionExchange> History { get; private set; } = [];
    public IReadOnlyList<CompositionEvidence> PastEvidence { get; private set; } = [];
    public bool NewSearch { get; private set; }
    public string? StartLabel { get; private set; }
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
    {
        Query = query;
        History = history;
        PastEvidence = pastEvidence;
        NewSearch = newSearch;
        StartLabel = startLabel;
        return "Perhaps a connection exists.";
    }
}

sealed class SpeculationParser : IIntentParser
{
    public CommandRequest? Parse(string input) => new("speculate", "");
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

sealed class RecordingComposer : IEntryComposer
{
    public string? Inquiry { get; private set; }
    public bool Deep { get; private set; }
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public int Calls { get; set; }
    public string Reply { get; set; } = "A concise answer.";
    public string Compose(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence)
    {
        Calls++;
        Inquiry = inquiry;
        Deep = deep;
        Evidence = evidence;
        return Reply;
    }
}

sealed class FailingComposer : IEntryComposer
{
    public string Compose(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence) =>
        throw new ScryException("Composition unavailable.");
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
