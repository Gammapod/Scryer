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
var localComposer = new TwoCallTestComposer();
var localSelector = new ScriptedTwoSelector(_ => ["c2"]);
new ScryLookup(new TwoCallTestSearch(), localComposer, new EmptyGraph(), localSelector)
    .LookupOutcome("question", new ScryOptions(TwoCall: true, GraphView: true), _ => { });
Check(localSelector.Calls == 1 && localSelector.Request!.Graph is not null && localComposer.SelectCount == 0 &&
    localComposer.ComposeCount == 1 && localComposer.Evidence.Any(e => e.Text == "unselected detail"),
    "QWEN local selector replaces only two-call selection including graph view");
var badLocalComposer = new TwoCallTestComposer();
var badLocal = new ScriptedTwoSelector(_ => ["c999"]);
var localOutput = new StringWriter();
var localShell = new Shell(localOutput, null, new ScryLookup(new TwoCallTestSearch(), badLocalComposer, new EmptyGraph(), badLocal));
localShell.Execute("scry --two-call question");
localShell.Execute("help");
Check(badLocal.Calls == 1 && badLocalComposer.SelectCount == 0 && badLocalComposer.ComposeCount == 0 &&
    localOutput.ToString().Contains("unavailable or duplicate") && localOutput.ToString().Contains("help"),
    "QWEN invalid local handles fail without fallback and shell recovers");
var failedLocalComposer = new TwoCallTestComposer();
var failedLocal = new ScriptedTwoSelector(_ => throw new ScryException("Local selector failed."));
var failedLocalOutput = new StringWriter();
var failedLocalShell = new Shell(failedLocalOutput, null,
    new ScryLookup(new TwoCallTestSearch(), failedLocalComposer, new EmptyGraph(), failedLocal));
failedLocalShell.Execute("scry --two-call question");
failedLocalShell.Execute("help");
Check(failedLocal.Calls == 1 && failedLocalComposer.SelectCount == 0 && failedLocalComposer.ComposeCount == 0 &&
    failedLocalOutput.ToString().Contains("Local selector failed.") && failedLocalOutput.ToString().Contains("help"),
    "QWEN inference failure does not fall back and shell recovers");
var untouchedSelector = new ScriptedTwoSelector(_ => throw new Exception("Selector must not be called"));
var untouchedComposer = new TwoCallTestComposer();
new ScryLookup(new EmptyTwoCallSearch(), untouchedComposer, new EmptyGraph(), untouchedSelector)
    .LookupOutcome("question", new ScryOptions(TwoCall: true), _ => { });
new ScryLookup(new TwoCallTestSearch(), untouchedComposer, new EmptyGraph(), untouchedSelector)
    .LookupOutcome("question", new ScryOptions(OneCall: true), _ => { });
Check(untouchedSelector.Calls == 0 && untouchedComposer.SelectCount == 0 && untouchedComposer.ComposeCount == 1,
    "QWEN selector has no impact on no-match and one-call");
using (var missingQwen = new QwenTwoCallSelector("missing-qwen.gguf"))
{
    var missingFailed = false;
    try { missingQwen.SelectTwoCall(new("question", [])); }
    catch (ScryException) { missingFailed = true; }
    Check(missingFailed, "QWEN missing model fails explicitly");
}
var qwenModel = Environment.GetEnvironmentVariable("SCRYER_TEST_QWEN_MODEL");
if (qwenModel is not null)
{
    using var qwen = new QwenTwoCallSelector(qwenModel);
    var request = new TwoCallRequest("What is the capital of Germany?", [
        new("c1", "Germany", "Capital", "Berlin is the capital of Germany.", null),
        new("c2", "Weather", "Rain", "Rain falls from clouds.", null)]);
    var timer = System.Diagnostics.Stopwatch.StartNew();
    var actual = qwen.SelectTwoCall(request);
    timer.Stop();
    Console.WriteLine($"QWEN real inference elapsed={timer.Elapsed.TotalSeconds:F1}s handles={string.Join(",", actual)}");
    Check(actual.SequenceEqual(["c1"]),
        "QWEN real model generates parseable offered handles locally");
    qwen.SelectTwoCall(new("Which candidate discusses rain?", request.Candidates));
    var repeated = qwen.SelectTwoCall(request);
    Check(actual.SequenceEqual(repeated), "QWEN repeated inference does not retain prior request history");
    var overBudget = false;
    try { qwen.SelectTwoCall(new(string.Concat(Enumerable.Repeat(" unrelated", 100000)), [])); }
    catch (ScryException e) { overBudget = e.Message.Contains("token budget"); }
    Check(overBudget, "QWEN real tokenizer rejects over-budget prompt before inference");
}
var rerankSeen = 0;
var rerankedSearch = new RerankedKnowledgeSearch(new TwoCallTestSearch(), (query, text) =>
{
    rerankSeen++;
    return text.Contains("Second") ? 1 : 0;
});
var rerankedHits = rerankedSearch.Search("question");
Check(rerankSeen == 2 && rerankedHits[0].Section.Title.Contains("Second"),
    "RERANK local scoring reorders existing lexical candidates");
var rerankMissing = false;
try { using var unused = new MiniLmReranker("missing-model.onnx", "missing-vocab.txt"); }
catch (ScryException) { rerankMissing = true; }
Check(rerankMissing, "RERANK missing local assets fail safely");
var rerankLong = false;
try { rerankedSearch.Search(new string('x', 2001)); }
catch (ScryException) { rerankLong = true; }
Check(rerankLong && rerankSeen == 2, "RERANK oversized query fails before scoring");
var tiedSearch = new RerankedKnowledgeSearch(new TwoCallTestSearch(), (_, _) => 1);
Check(tiedSearch.Search("question").Select(h => h.Section.Title)
    .SequenceEqual(new TwoCallTestSearch().Search("question").Select(h => h.Section.Title)),
    "RERANK equal scores retain lexical order");
var invalidScore = false;
try { new RerankedKnowledgeSearch(new TwoCallTestSearch(), (_, _) => float.NaN).Search("question"); }
catch (ScryException) { invalidScore = true; }
Check(invalidScore, "RERANK invalid score fails without lexical fallback");
var cappedCalls = 0;
var capped = new RerankedKnowledgeSearch(new GraphTwoCallSearch(), (_, _) => ++cappedCalls);
var cappedHits = capped.Search("question");
Check(cappedCalls == 20 && cappedHits.Count == 20 && cappedHits[0].Section.Title == "Title 20" &&
    cappedHits.All(h => h.Section.Title != "Title 21"), "RERANK scores and retains only first 20 lexical hits");
var failingCalls = 0;
var failingSearch = new RerankedKnowledgeSearch(new GraphTwoCallSearch(), (_, _) =>
    ++failingCalls == 3 ? throw new ScryException("Local reranker inference failed.") : 1);
var failingComposer = new TwoCallTestComposer();
var failingOutput = new StringWriter();
var failingShell = new Shell(failingOutput, null, new ScryLookup(failingSearch, failingComposer, new EmptyGraph()));
failingShell.Execute("scry --two-call question");
failingShell.Execute("help");
Check(failingCalls == 3 && failingComposer.SelectCount == 0 && failingComposer.ComposeCount == 0 &&
    failingOutput.ToString().Contains("Local reranker inference failed.") && failingOutput.ToString().Contains("help"),
    "RERANK inference failure does not fall back and shell remains usable");
var tokenVocabulary = new Dictionary<string, int>(StringComparer.Ordinal) {
    ["[UNK]"] = 0, ["[CLS]"] = 1, ["[SEP]"] = 2, ["[PAD]"] = 3, ["[MASK]"] = 4,
    ["cafe"] = 5, ["un"] = 6, ["##aff"] = 7, ["##able"] = 8, ["!"] = 9,
    ["中"] = 10, ["文"] = 11, ["hello"] = 12, ["world"] = 13, ["\U00020000"] = 14
};
Check(MiniLmReranker.Tokenize("CAFÉ\tunaffable!中文 [MASK] hello\u0000 world \U00020000",
        tokenVocabulary, 0).SequenceEqual([5, 6, 7, 8, 9, 10, 11, 4, 12, 13, 14]) &&
    MiniLmReranker.Tokenize("unfindable", tokenVocabulary, 0).SequenceEqual([0]),
    "RERANK WordPiece handles accents whitespace punctuation CJK special tokens and unknown words");
var invalidUtf16 = false;
try { MiniLmReranker.Tokenize("hello\ud800", tokenVocabulary, 0); }
catch (ArgumentException) { invalidUtf16 = true; }
var invalidLowUtf16 = false;
try { MiniLmReranker.Tokenize("\udc00world", tokenVocabulary, 0); }
catch (ArgumentException) { invalidLowUtf16 = true; }
Check(invalidUtf16 && invalidLowUtf16, "RERANK tokenizer rejects unpaired UTF-16 surrogates");
var rerankComposer = new TwoCallTestComposer { Choices = ["c2"] };
new ScryLookup(rerankedSearch, rerankComposer, new EmptyGraph())
    .LookupOutcome("question", new ScryOptions(TwoCall: true), _ => { });
Check(rerankComposer.Request!.Candidates[0].Title == "Second" &&
    rerankComposer.Evidence.Any(e => e.Text == "selected detail") &&
    rerankComposer.Evidence.Any(e => e.Text == "Context qualification") &&
    rerankComposer.Evidence.All(e => e.Text != "unselected detail"),
    "RERANK provider selection and sourced context remain bounded after reranking");
var rerankModel = Environment.GetEnvironmentVariable("SCRYER_TEST_ONNX_MODEL");
var rerankVocab = Environment.GetEnvironmentVariable("SCRYER_TEST_ONNX_VOCAB");
if (rerankModel is not null && rerankVocab is not null)
{
    using var realReranker = new MiniLmReranker(rerankModel, rerankVocab);
    var positive = realReranker.Score("What is the capital of Germany?", "Berlin is the capital of Germany.");
    var negative = realReranker.Score("What is the capital of Germany?", "The weather is sunny today.");
    Check(positive > negative, "RERANK real local ONNX model orders Berlin above unrelated text");
}
var twoComposer = new TwoCallTestComposer();
var twoSearch = new TwoCallTestSearch();
var twoLookup = new ScryLookup(twoSearch, twoComposer, new EmptyGraph());
var graphSelect = new TwoCallTestComposer();
var graphTrace = new List<string>();
var graphResult = new ScryLookup(new GraphViewTestSearch(), graphSelect, new EmptyGraph())
    .LookupOutcome("question", new ScryOptions(TwoCall: true, GraphView: true), _ => { }, graphTrace.Add);
Check(graphResult.Accepted && graphSelect.SelectCount == 1 && graphSelect.ComposeCount == 1 &&
    graphSelect.Request!.Graph is { Nodes.Count: 2, Edges.Count: 1 } &&
    graphSelect.Request.Candidates.Count == 2 && graphSelect.Evidence.All(e => !e.Text.Contains("links_to")),
    "GRAPHVIEW-01 same section candidates gain graph navigation but edges are not evidence");
var graphJson = TwoCall.Input(graphSelect.Request);
Check(graphJson.Contains("links_to") && graphJson.Contains("Visible") &&
    !graphJson.Contains("PRIVATE_PATH") && graphJson.Contains("source_handles") &&
    graphSelect.Request.Graph!.Edges[0].SourceHandles.SequenceEqual(["c1"]),
    "GRAPHVIEW-02 projection uses local handles and omits private paths");
var flatSelect = new TwoCallTestComposer();
new ScryLookup(new GraphViewTestSearch(), flatSelect, new EmptyGraph())
    .LookupOutcome("question", new ScryOptions(TwoCall: true), _ => { });
Check(flatSelect.Request!.Graph is null &&
    flatSelect.Request.Candidates.SequenceEqual(graphSelect.Request.Candidates),
    "GRAPHVIEW-03 graph and flat modes offer identical section candidates");
var invalidGraphSelect = new TwoCallTestComposer { Choices = ["n1"] };
var nodeRejected = false;
try { new ScryLookup(new GraphViewTestSearch(), invalidGraphSelect, new EmptyGraph())
    .LookupOutcome("question", new ScryOptions(TwoCall: true, GraphView: true), _ => { }); }
catch (ScryException) { nodeRejected = true; }
Check(nodeRejected && invalidGraphSelect.ComposeCount == 0,
    "GRAPHVIEW-04 node handles cannot be selected as evidence");
var graphShellOutput = new StringWriter();
var graphShellComposer = new TwoCallTestComposer();
var graphShell = new Shell(graphShellOutput, null, new ScryLookup(new GraphViewTestSearch(), graphShellComposer, new EmptyGraph()));
graphShell.Execute("scry --graph-view question");
graphShell.Execute("scry --two-call --graph-view question");
Check(graphShellOutput.ToString().Contains("--graph-view requires --two-call") && graphShellComposer.SelectCount == 1 &&
    graphShellComposer.Request!.Graph is not null,
    "GRAPHVIEW-05 shell requires explicit two-call option");
var graphOptionsSearch = new GraphViewTestSearch();
var graphWithAliases = new TwoCallTestComposer();
var flatWithAliases = new TwoCallTestComposer();
new ScryLookup(graphOptionsSearch, graphWithAliases, new EmptyGraph())
    .LookupOutcome("question", new ScryOptions(Alias: true, TwoCall: true, GraphView: true), _ => { });
new ScryLookup(graphOptionsSearch, flatWithAliases, new EmptyGraph())
    .LookupOutcome("question", new ScryOptions(Alias: true, TwoCall: true), _ => { });
Check(graphWithAliases.Request!.Candidates[0].Aliases!.SequenceEqual(["Visible alias"]) &&
    flatWithAliases.Request!.Candidates[0].Aliases!.SequenceEqual(["Visible alias"]) &&
    TwoCall.Input(graphWithAliases.Request).Contains("Visible alias") &&
    TwoCall.Input(flatWithAliases.Request).Contains("Visible alias"),
    "GRAPHVIEW-06 alias opt-in supplies matching metadata in both presentations");
var excessiveEdges = Enumerable.Repeat(new CandidateLink("PRIVATE_PATH/First.md", "PRIVATE_PATH/Second.md",
    "semantic", "links_to", null, []), 40).ToArray();
var limitedGraph = TwoCall.ProjectGraph(graphOptionsSearch.Search("question"), graphSelect.Request.Candidates, excessiveEdges);
Check(limitedGraph.Edges.Count == TwoCall.GraphEdgeLimit,
    "GRAPHVIEW-07 graph projection limits offered edges");
var graphChatHandler = new ChatGptHandler { Entry = """{"handles":["c1"]}""" };
var graphRouterHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"handles\":[\"c1\"]}"}}]}""" };
new ChatGptComposer("token", "model", new HttpClient(graphChatHandler)).SelectTwoCall(graphSelect.Request);
new OpenRouterComposer("key", new HttpClient(graphRouterHandler)).SelectTwoCall(graphSelect.Request);
Check(graphChatHandler.Body.Contains("links_to") && graphRouterHandler.Body.Contains("links_to") &&
    graphChatHandler.Body.Contains("navigation clues") && graphRouterHandler.Body.Contains("navigation clues") &&
    !graphChatHandler.Body.Contains("PRIVATE_PATH") && !graphRouterHandler.Body.Contains("PRIVATE_PATH"),
    "GRAPHVIEW-09 provider mocks send graph as untrusted navigation without paths");
var badGraphMetadata = false;
try { TwoCall.ProjectGraph(graphOptionsSearch.Search("question"), graphSelect.Request.Candidates,
    [new("PRIVATE_PATH/First.md", "PRIVATE_PATH/Second.md", "semantic", new string('x', 257), null, [])]); }
catch (ScryException) { badGraphMetadata = true; }
Check(badGraphMetadata, "GRAPHVIEW-10 oversized graph metadata fails before provider");
Check(graphTrace.Any(t => t.Contains("graph-node=n1")) &&
    graphTrace.Any(t => t.Contains("graph-edge") && t.Contains("links_to")) &&
    graphTrace.All(t => !t.Contains("PRIVATE_PATH") && !t.Contains("Visible first")),
    "GRAPHVIEW-11 diagnostics expose graph structure without paths or excerpt text");
var repeatedGraphHits = new[] {
    new SearchHit(new("a", "A", "Repeated", "First source", "a.md", [], []), 1, []),
    new SearchHit(new("a", "A", "Repeated", "Second source", "a.md", [], []), 1, []),
    new SearchHit(new("b", "B", "Overview", "Target", "b.md", [], []), 1, [])
};
var repeatedGraphOffers = repeatedGraphHits.Select((h, i) =>
    new TwoCallCandidate($"c{i + 1}", h.Section.Title, h.Section.Heading, h.Section.Text, null)).ToArray();
var repeatedGraph = TwoCall.ProjectGraph(repeatedGraphHits, repeatedGraphOffers, [
    new("a.md", "b.md", "semantic", "related_to", null, [new("a.md", "Repeated", null)]),
    new("a.md", "b.md", "wiki", null, null, [new("a.md", "Repeated", "Second source")])
]);
Check(repeatedGraph.Edges[0].SourceHandles.Count == 0 &&
    repeatedGraph.Edges[1].SourceHandles.SequenceEqual(["c2"]),
    "GRAPHVIEW-12 ambiguous heading pointers are omitted while exact wiki sources resolve");
var twoTrace = new List<string>();
var twoResult = twoLookup.LookupOutcome("question", new ScryOptions(TwoCall: true), _ => { }, twoTrace.Add);
Check(twoResult.Accepted && twoComposer.SelectCount == 1 && twoComposer.ComposeCount == 1 &&
    twoComposer.Request!.Candidates.Count == 2 && twoComposer.Request.Candidates[0].Excerpt.Contains("selected detail") &&
    twoComposer.Evidence.Any(e => e.Text.Contains("Context qualification")) &&
    twoComposer.Evidence.Any(e => e.Text.Contains("selected detail")) &&
    !twoComposer.Evidence.Any(e => e.Text.Contains("unselected detail")),
    "TWO-01 selects bounded excerpts then composes selected evidence with context");
Check(twoTrace.Any(t => t.Contains("two-selected=c1")) && twoTrace.Any(t => t.Contains("introduction=yes")) &&
    twoTrace.All(t => !t.Contains("selected detail") && !t.Contains("Context qualification")),
    "TWO-13 diagnostic trace omits snippets and introduction text");
twoComposer.Choices = ["not-offered"];
var twoInvalid = false;
try { twoLookup.LookupOutcome("question", new ScryOptions(TwoCall: true), _ => { }); }
catch (ScryException) { twoInvalid = true; }
Check(twoInvalid && twoComposer.ComposeCount == 1, "TWO-02 rejects unoffered handles before composition");
twoComposer.Choices = [];
var twoEmpty = twoLookup.LookupOutcome("question", new ScryOptions(TwoCall: true), _ => { });
Check(!twoEmpty.Accepted && twoComposer.ComposeCount == 1, "TWO-03 empty selection skips synthesis");
twoComposer.Choices = ["c1", "c1"];
var twoDuplicate = false;
try { twoLookup.LookupOutcome("question", new ScryOptions(TwoCall: true), _ => { }); }
catch (ScryException) { twoDuplicate = true; }
Check(twoDuplicate && twoComposer.ComposeCount == 1, "TWO-04 rejects duplicate handles before composition");
var noTwoCalls = new TwoCallTestComposer();
var noTwoResult = new ScryLookup(new EmptyTwoCallSearch(), noTwoCalls, new EmptyGraph())
    .LookupOutcome("question", new ScryOptions(TwoCall: true), _ => { });
Check(noTwoResult.NoMatch && noTwoCalls.SelectCount == 0 && noTwoCalls.ComposeCount == 0,
    "TWO-09 no match skips both provider decisions");
var largeTwoCalls = new TwoCallTestComposer();
var largeIntroRejected = false;
try { new ScryLookup(new LargeContextSearch(), largeTwoCalls, new EmptyGraph()).LookupOutcome("question", new ScryOptions(TwoCall: true), _ => { }); }
catch (ScryException) { largeIntroRejected = true; }
Check(largeIntroRejected && largeTwoCalls.SelectCount == 0, "TWO-10 oversized introduction stops before provider");
twoComposer.Choices = ["c1"];
var twoShellOutput = new StringWriter();
var twoShell = new Shell(twoShellOutput, null, twoLookup);
twoShell.Execute("scry --two-call --alias question");
var twoBeforeConflict = twoComposer.SelectCount;
twoShell.Execute("scry --two-call --one-call question");
Check(twoComposer.SelectCount == twoBeforeConflict && twoShellOutput.ToString().Contains("Choose either --one-call or --two-call") &&
    twoComposer.Evidence.Any(e => e.Text.Contains("selected detail") && e.Aliases is not null),
    "TWO-05 shell combines alias and rejects conflicting call modes");
var twoChatHandler = new ChatGptHandler { Entry = """{"handles":["c1"]}""" };
var twoRouterHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"handles\":[\"c1\"]}"}}]}""" };
var twoProviderRequest = new TwoCallRequest("question", [new("c1", "Title", "Heading", "Visible snippet", "Context warning")]);
var twoChatChoices = new ChatGptComposer("token", "model", new HttpClient(twoChatHandler)).SelectTwoCall(twoProviderRequest);
var twoRouterChoices = new OpenRouterComposer("key", new HttpClient(twoRouterHandler)).SelectTwoCall(twoProviderRequest);
Check(twoChatChoices.SequenceEqual(["c1"]) && twoRouterChoices.SequenceEqual(["c1"]) &&
    twoChatHandler.Body.Contains("Visible snippet") && twoChatHandler.Body.Contains("Context warning") &&
    twoRouterHandler.Body.Contains("Visible snippet") && twoRouterHandler.Body.Contains("Context warning") &&
    !twoChatHandler.Body.Contains("PRIVATE_SOURCE_PATH") && !twoRouterHandler.Body.Contains("PRIVATE_SOURCE_PATH"),
    "TWO-06 provider mocks receive bounded projected snippets and context");
var surrogateText = new string('x', TwoCall.ExcerptLimit - 1) + "😀tail";
Check(TwoCall.Excerpt(surrogateText).Length == TwoCall.ExcerptLimit - 1,
    "TWO-07 excerpt bound preserves UTF-16 surrogate pairs");
var candidateSearch = new GraphTwoCallSearch();
var assembledTwoCandidates = TwoCall.Candidates(candidateSearch, "signal", candidateSearch.Search("signal"));
Check(assembledTwoCandidates.Length == 20 && assembledTwoCandidates.Count(h => h.Section.Path.StartsWith("graph")) == 4 &&
    assembledTwoCandidates.Take(12).All(h => h.Section.Path.StartsWith("lexical")),
    "TWO-11 candidate assembly bounds lexical and graph additions");
var sameHeading = new TwoCallTestComposer();
new ScryLookup(new DuplicateHeadingSearch(), sameHeading, new EmptyGraph())
    .LookupOutcome("question", new ScryOptions(TwoCall: true), _ => { });
Check(sameHeading.Request!.Candidates.Count == 2 &&
    sameHeading.Request.Candidates[0].Heading == sameHeading.Request.Candidates[1].Heading &&
    sameHeading.Request.Candidates[0].Excerpt != sameHeading.Request.Candidates[1].Excerpt,
    "TWO-12 equal labels remain distinct and expose different snippets");
var twoFixtureDir = Path.Combine(Path.GetTempPath(), "opencode", "scryer-two-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(twoFixtureDir);
try
{
    File.WriteAllText(Path.Combine(twoFixtureDir, "Beacon.md"),
        "---\nid: beacon\n---\n# Beacon\nThese are exploratory notes.\n## Signal\nThe beacon mentions [[Harbor#Facts]].\n# Other branch\nSeparate introduction.\n## Lantern\nA lantern marks the route.\n");
    File.WriteAllText(Path.Combine(twoFixtureDir, "Harbor.md"),
        "---\nid: harbor\n---\n# Harbor\n## Facts\nThe harbor keeps lamps.\n");
    File.WriteAllText(Path.Combine(twoFixtureDir, "edges.relationships.yaml"),
        "version: 1\nrelationships:\n  - subject: beacon\n    predicate: relates_to\n    object: harbor\n    sources:\n      - article: harbor\n        heading: Facts\n");
    var compiled = VaultCompiler.Compile(twoFixtureDir);
    var path = Path.Combine(twoFixtureDir, "synthetic.sqlite");
    SqliteKnowledgePackage.Create(path, compiled);
    var search = new SqliteKnowledgeSearch(path);
    var signal = search.Search("beacon").Single(h => h.Section.Heading == "Signal");
    var articleIntro = search.GetArticleContext(signal);
    var linked = search.GetLinkedCandidates(["Beacon.md"]);
    Check(articleIntro?.Text.Contains("exploratory notes") == true &&
        linked.Any(h => h.Section.Path == "Harbor.md" && h.Section.Heading == "Facts" && h.Section.Text.Contains("keeps lamps")),
        "TWO-08 SQLite retrieves scoped introduction and graph source evidence");
    var lantern = search.Search("lantern").Single(h => h.Section.Heading == "Lantern");
    Check(search.GetArticleContext(lantern)?.Text.Contains("Separate introduction") == true &&
        search.GetArticleContext(lantern)?.Text.Contains("exploratory notes") == false,
        "TWO-14 introduction scope stops at the nearest level-one heading");
    var otherRoot = search.Search("Separate").Single(h => h.Section.Heading == "Other branch");
    Check(search.GetArticleContext(otherRoot) is null,
        "TWO-16 one top-level heading never inherits a prior top-level introduction");
    var integrated = new IntegratedTwoComposer();
    var outcome = new ScryLookup(search, integrated).LookupOutcome("beacon", new ScryOptions(TwoCall: true), _ => { });
    Check(outcome.Accepted && integrated.SelectCalls == 1 && integrated.ComposeCalls == 1 &&
        integrated.Request!.Candidates.Any(c => c.Title == "Harbor" && c.Heading == "Facts") &&
        integrated.Evidence.Any(e => e.Text.Contains("These are exploratory notes.")) &&
        integrated.Evidence.Any(e => e.Heading == "Signal") &&
        integrated.Evidence.All(e => e.Title != "Harbor"),
        "TWO-15 SQLite end-to-end selects snippets and keeps only selected source evidence");
    var harbor = linked.Single(h => h.Section.Path == "Harbor.md" && h.Section.Heading == "Facts");
    var graphCandidates = new[] { signal, harbor };
    var graphOffers = graphCandidates.Select((h, i) => new TwoCallCandidate($"c{i + 1}",
        h.Section.Title, h.Section.Heading, TwoCall.Excerpt(h.Section.Text), null)).ToArray();
    var fixtureGraph = TwoCall.ProjectGraph(graphCandidates, graphOffers, search.GetCandidateLinks(graphCandidates));
    Check(fixtureGraph.Edges.Any(e => e.Kind == "semantic" && e.Predicate == "relates_to" && e.SourceHandles.SequenceEqual(["c2"])) &&
        fixtureGraph.Edges.Any(e => e.Kind == "wiki" && e.SourceHandles.SequenceEqual(["c1"])),
        "GRAPHVIEW-08 SQLite graph distinguishes wiki links and authored source pointers");
    Check(search.GetCandidateLinks([signal]).Count == 0,
        "GRAPHVIEW-13 SQLite graph excludes edges to unoffered articles");
}
finally { Directory.Delete(twoFixtureDir, recursive: true); }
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
Check(optionComposer.SelectCalls == 1 && optionComposer.WalkEvidence.Single().Aliases!.SequenceEqual(["Lantern"]),
    "OPTIONS alias works independently with iterative research");
var scryOptionOutput = new StringWriter();
var scryOptionShell = new Shell(scryOptionOutput, null, optionLookup);
scryOptionShell.Execute("scry --one-call --alias Lantern");
Check(optionComposer.SingleCalls == 3 && optionComposer.Evidence.Single().Aliases!.SequenceEqual(["Lantern"]),
    "OPTIONS shell forwards combined flags");
var beforeInvalid = optionComposer.SingleCalls;
scryOptionShell.Execute("scry --one-call --one-call Lantern");
scryOptionShell.Execute("scry --alias");
Check(optionComposer.SingleCalls == beforeInvalid && scryOptionOutput.ToString().Contains("Unknown option") &&
    scryOptionOutput.ToString().Contains("An inquiry is required"), "OPTIONS duplicate and empty options do not invoke provider");
var singleChatHandler = new ChatGptHandler { Entry = """{"entry":"Answer.","evidence_ids":[1],"sufficient_evidence":true}""" };
var singleChat = new ChatGptComposer("token", "model", new HttpClient(singleChatHandler));
singleChat.ComposeScry("question", [new("Title", "Heading", "Source.", ["Alias"])]);
Check(singleChatHandler.Body.Contains("single_scry") && singleChatHandler.Body.Contains("Alias") &&
    !singleChatHandler.Body.Contains("\\\"handle\\\""), "OPTIONS ChatGPT one-call request contains aliases and no handle schema");
var singleRouterHandler = new CompositionHandler { Response = """{"choices":[{"message":{"content":"{\"entry\":\"Answer.\",\"evidence_ids\":[1],\"sufficient_evidence\":true}"}}]}""" };
new OpenRouterComposer("key", new HttpClient(singleRouterHandler)).ComposeScry("question", [new("Title", "Heading", "Source.")]);
Check(singleRouterHandler.Body.Contains("single_scry") && !singleRouterHandler.Body.Contains("aliases"),
    "OPTIONS OpenRouter one-call omits aliases by default");
var hopComposer = new AliasHopComposer();
var hopLookup = new ScryLookup(new SensitiveKnowledgeSearch(optionSection), hopComposer, new AliasHopGraph());
hopLookup.LookupOutcome("Lantern", new ScryOptions(false, true), _ => { });
Check(hopComposer.LastEvidence.Count == 2 && hopComposer.LastEvidence[1].Aliases!.SequenceEqual(["Harbor Alias"]),
    "OPTIONS iterative aliases include followed article metadata");
var invalidSingle = false;
try { SingleScryProtocol.Parse("""{"entry":"ok","evidence_ids":[2],"sufficient_evidence":true}""", 1); }
catch (System.Text.Json.JsonException) { invalidSingle = true; }
Check(invalidSingle, "OPTIONS one-call rejects unavailable evidence IDs");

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
    Check(retainedApo.Calls == 1 && retainedApo.PastEvidence.Count > 0 && retainedSpec.PastEvidence.Count > 0 &&
        retainedSpec.History.Count == 8,
        "SESSION validated evidence survives creative exchanges no-match and rejected entry");
    var colorSpeculation = new RecordingSpeculation();
    var colorRolls = 0;
    var colorOutput = new StringWriter();
    var colorComposer = new SelectingWalkComposer { Sufficient = false };
    var colorShell = new Shell(colorOutput, null, new ScryLookup(selectionSearch, colorComposer), colorSpeculation,
        colorRoll: () => { colorRolls++; return 0; });
    colorShell.Execute("scry Beacon");
    colorShell.Execute("scry zzzxxyynonexistent");
    Check(colorRolls == 0 && colorSpeculation.Calls == 0 && !colorOutput.ToString().Contains("state=color"),
        "COLOR-01 insufficient and no-match before unlock neither roll nor enter color");
    colorComposer.Sufficient = true;
    for (var i = 0; i < 3; i++) colorShell.Execute("scry Beacon");
    Check(!colorOutput.ToString().Contains("state=color") && colorRolls == 0,
        "COLOR-02 fourth validated scry including insufficient does not enter color");
    colorShell.Execute("scry Beacon");
    Check(colorOutput.ToString().Contains("state=color") && colorRolls == 0 && colorSpeculation.Calls == 0,
        "COLOR-03 later sufficient scry enters color without rolling");
    colorShell.Execute("scry zzzxxyynonexistent");
    Check(colorRolls == 1 && colorSpeculation.Calls == 1,
        "COLOR-04 no-match after unlock rolls and can speculate");
    colorComposer.Sufficient = false;
    colorShell.Execute("scry Beacon");
    Check(colorRolls == 2 && colorSpeculation.Calls == 2,
        "COLOR-05 insufficient scry after unlock rolls and can speculate");
    colorComposer.Reply = "";
    var beforeRejected = colorOutput.ToString().Split("state=color").Length;
    colorShell.Execute("scry Beacon");
    colorComposer.Empty = true;
    colorShell.Execute("scry Beacon");
    Check(colorRolls == 2 && colorOutput.ToString().Split("state=color").Length == beforeRejected + 2,
        "COLOR-06 rejected and empty-selection scrys enter color without rolling");
    colorComposer.Empty = false;
    colorComposer.Invalid = true;
    var beforeFailure = colorOutput.ToString().Split("state=color").Length;
    colorShell.Execute("scry Beacon");
    Check(colorOutput.ToString().Split("state=color").Length == beforeFailure && colorRolls == 2 && colorShell.Execute("help"),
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
    Check(autoShell.Execute("scry Beacon") && autoSpeculation.Calls == 1 && autoSpeculation.Query is null &&
        !autoSpeculation.NewSearch && autoSpeculation.StartLabel is null &&
        autoSpeculation.History.Last().Query == "Beacon" && autoSpeculation.PastEvidence.Count == 5 &&
        autoOutput.ToString().IndexOf("A short answer.", StringComparison.Ordinal) <
        autoOutput.ToString().IndexOf("> speculate", StringComparison.Ordinal) &&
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
    var noMatchSpeculation = new RecordingSpeculation();
    var noMatchShell = new Shell(new StringWriter(), null, new ScryLookup(selectionSearch, new SelectingWalkComposer { Sufficient = false }), noMatchSpeculation, colorRoll: () => 99);
    noMatchShell.Execute("scry zzzxxyynonexistent");
    new Shell(new StringWriter(), null, new ScryLookup(selectionSearch, new SelectingWalkComposer { Empty = true, Sufficient = false }), noMatchSpeculation).Execute("scry Beacon");
    Check(noMatchSpeculation.Calls == 0, "AUTO-SPEC-04 no match or no selected evidence skips speculation");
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
        selectingComposer.StartInquiry == "Beacon" && selectingComposer.FirstWalk?.Evidence.Count == 1 &&
        selectingComposer.FirstWalk.Offers.Count > 0 && selectionAnswer == "A short answer." &&
        selectionTrace.Any(t => t.StartsWith("state=select-starts")),
        "START-04 workflow selects starts before existing edge walk");
    var emptySelection = new SelectingWalkComposer { Empty = true };
    var emptySelectionAnswer = new ScryLookup(selectionSearch, emptySelection).Lookup("Beacon");
    var noCandidateSelector = new SelectingWalkComposer();
    new ScryLookup(selectionSearch, noCandidateSelector).Lookup("zzzxxyynonexistent");
    Check(emptySelectionAnswer.Contains("No suitable") && emptySelection.WalkCalls == 0 &&
        noCandidateSelector.SelectionCalls == 0 && noCandidateSelector.WalkCalls == 0,
        "START-05 no selected starts or no candidates skips edge walk");
    var badSelectionOutput = new StringWriter();
    var badSelection = new SelectingWalkComposer { Invalid = true };
    var badSelectionShell = new Shell(badSelectionOutput, null, new ScryLookup(selectionSearch, badSelection));
    Check(badSelectionShell.Execute("scry Beacon") && badSelectionShell.Execute("help") &&
        badSelection.SelectionCalls == 1 && badSelection.WalkCalls == 0 &&
        badSelectionOutput.ToString().Contains("> help"),
        "START-12 invalid selected handle fails closed and shell recovers");
    var shellSelectionComposer = new SelectingWalkComposer();
    var selectedShellOutput = new StringWriter();
    var selectedShell = new Shell(selectedShellOutput, null, new ScryLookup(selectionSearch, shellSelectionComposer));
    selectedShell.Execute("scry Beacon");
    selectedShell.Execute("Beacon");
    Check(shellSelectionComposer.SelectionCalls == 2 && shellSelectionComposer.WalkCalls == 2 &&
        selectedShellOutput.ToString().Contains("A short answer."),
        "START-08 explicit and literal scry select starts and walk edges");
    var inferredComposer = new SelectingWalkComposer();
    new Shell(new StringWriter(), new BeaconScryParser(), new ScryLookup(selectionSearch, inferredComposer))
        .Execute("find Beacon");
    Check(inferredComposer.SelectionCalls == 1 && inferredComposer.WalkCalls == 1 &&
        inferredComposer.StartInquiry == "Beacon", "START-09 inferred scry selects starts and walks edges");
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
    var fifthComposer = new SelectingWalkComposer { SelectedHandle = "s4" };
    new ScryLookup(new ScriptedKnowledgeSearch(fifthSections), fifthComposer, new TestGraph(selectionSearch)).Lookup("original");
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
    Check(researchComposer.Calls >= 2 && shellResearch.Count > 0 &&
        shellResearch.All(e => e.StartsWith("research ")) &&
        shellResearch.Any(e => e.Contains("w1-1")) &&
        shellResearch.Any(e => e.Contains("finish", StringComparison.OrdinalIgnoreCase)) &&
        !researchShellOutput.ToString().Contains("research "),
        "EW-20 shell forwards opt-in research trace to the actual edge walk separately from normal output");
    shellResearch.Clear();
    var beforeNoMatchCalls = researchComposer.Calls;
    new Shell(new StringWriter(), null, new ScryLookup(new SqliteKnowledgeSearch(package), researchComposer),
        researchTrace: shellResearch.Add).Execute("scry zzzxxyynonexistent");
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
Check(parser.Calls == 0 && output.ToString().Contains("> help"), "direct help bypasses parser");
output.GetStringBuilder().Clear();
shell.Execute("hellp");
Check(parser.Calls == 1 && output.ToString().Contains("> parse \"hellp\"") &&
    output.ToString().Contains("  > help"), "inferred command is nested");
output.GetStringBuilder().Clear();
shell.Execute("what is a lipend");
Check(lookup.Task == "what is a lipend" && output.ToString().Contains("  > scry"),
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
Check(!output.ToString().Contains("Uncorroborated speculation:") && speculationStub.History.Single().Query == "what is a lipend",
    "speculation uses recent inquiry without a heading");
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
    Check(boundedComposer.SelectionCalls == 1 && boundedComposer.FirstWalk is not null &&
        boundedComposer.FirstWalk.Evidence.All(e => !e.Text.Contains("Unmatched article body.") &&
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
    var qwenCli = CliProcess.Run("--vault", cliVault, "--qwen-selector", Path.Combine(cliTestDir, "trusted.gguf"),
        "--openrouter-model", "openrouter/free");
    Check(qwenCli.ExitCode == 0 && qwenCli.Output.Contains("Two-call selector: local Qwen GGUF") &&
        qwenCli.Output.Contains("OpenRouter composition: openrouter/free") && qwenCli.Output.Contains("SCRY >"),
        "QWEN CLI enables local selector independently of provider");
    var invalidQwen = new[] { new[] { "--qwen-selector" }, new[] { "--qwen-selector", "" },
        new[] { "--qwen-selector", "--session-log" },
        new[] { "--qwen-selector", "model.gguf", "--qwen-selector", "model.gguf" } };
    Check(invalidQwen.All(options => {
        var result = CliProcess.Run(options);
        return result.ExitCode != 0 && result.Error.Contains("Usage:") && !result.Output.Contains("SCRY >");
    }), "QWEN CLI rejects missing invalid and duplicate model options");
    // A tiny constant-output ONNX graph with the expected two BERT inputs.
    var localModel = Path.Combine(cliTestDir, "model.onnx");
    var localVocab = Path.Combine(cliTestDir, "vocab.txt");
    File.WriteAllBytes(localModel, Convert.FromBase64String(
        "CAg6kwEKLBIGbG9naXRzIghDb25zdGFudCoYCgV2YWx1ZSoMCAEIARABIgQAAIA/oAEEEgR0ZXN0Wh4KCWlucHV0X2lkcxIRCg8IBxILCgIIAQoFEgNzZXFaIwoOYXR0ZW50aW9uX21hc2sSEQoPCAcSCwoCCAEKBRIDc2VxYhgKBmxvZ2l0cxIOCgwIARIICgIIAQoCCAFCAhAN"));
    File.WriteAllLines(localVocab, ["[PAD]", "[UNK]", "[CLS]", "[SEP]", "[MASK]", "question"]);
    var rerankerCli = CliProcess.Run("--vault", cliVault, "--local-reranker", localModel, localVocab,
        "--openrouter-model", "openrouter/free");
    Check(rerankerCli.ExitCode == 0 && rerankerCli.Output.Contains("Local ONNX reranking enabled") &&
        rerankerCli.Output.Contains("OpenRouter composition: openrouter/free") && rerankerCli.Output.Contains("SCRY >"),
        "RERANK CLI explicit local model starts and announces active reranking independently of provider");
    var malformedRerankerOptions = new[] {
        new[] { "--local-reranker" },
        new[] { "--local-reranker", localModel },
        new[] { "--local-reranker", localModel, "--session-log" },
        new[] { "--local-reranker", "", localVocab },
        new[] { "--local-reranker", localModel, localVocab, "--local-reranker", localModel, localVocab }
    };
    Check(malformedRerankerOptions.All(options => {
        var result = CliProcess.Run(options);
        return result.ExitCode != 0 && result.Error.Contains("Usage:") && !result.Output.Contains("SCRY >");
    }), "RERANK CLI rejects missing invalid and duplicate local options before startup");
    var missingRerankerCli = CliProcess.Run("--vault", cliVault, "--local-reranker",
        Path.Combine(cliTestDir, "missing.onnx"), localVocab);
    var recoveryCli = CliProcess.Run("--vault", cliVault);
    Check(missingRerankerCli.ExitCode != 0 && missingRerankerCli.Error.Contains("Could not load the local reranker") &&
        !missingRerankerCli.Output.Contains("SCRY >") && recoveryCli.ExitCode == 0 &&
        recoveryCli.Output.Contains("SCRY >") && !recoveryCli.Output.Contains("Local ONNX reranking enabled"),
        "RERANK CLI missing model fails closed and later default startup recovers");
    using (var syntheticReranker = new MiniLmReranker(localModel, localVocab))
    {
        var badUnicodeScore = false;
        try { syntheticReranker.Score("question\ud800", "question"); }
        catch (ScryException e) { badUnicodeScore = e.Message.Contains("invalid Unicode"); }
        Check(syntheticReranker.Score("question", "question") == 1 && badUnicodeScore,
            "RERANK synthetic ONNX scores locally and rejects invalid UTF-16 safely");
        var validBoundary = new RerankedKnowledgeSearch(new RerankTextSearch(
            new string('a', 7997) + "\U0001F600" + "tail"), syntheticReranker.Score);
        var invalidBoundary = new RerankedKnowledgeSearch(new RerankTextSearch(
            new string('a', 7997) + "\ud800" + "tail"), syntheticReranker.Score);
        var rejectedBoundary = false;
        try { invalidBoundary.Search("question"); }
        catch (ScryException) { rejectedBoundary = true; }
        Check(validBoundary.Search("question").Count == 1 && rejectedBoundary,
            "RERANK truncation preserves valid pairs and does not hide malformed UTF-16");
    }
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
var realLookup = new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), composer, new EmptyGraph());
var trace = new List<string>();
var answer = realLookup.Lookup("what is a lipend", trace.Add, _ => { });
Check(answer == "A concise answer." && composer.Inquiry == "what is a lipend" &&
    composer.Evidence.Count > 0 && composer.Evidence.Count <= 3 &&
    trace.Count == 5 && trace[0] == "state=search" &&
    trace[1].StartsWith("state=assess candidates=") &&
    trace[2].StartsWith("state=select-starts") &&
    trace[3].StartsWith("state=compose prompt=scry-edge-walk") && trace[4] == "state=validate" &&
    !trace.Any(line => composer.Evidence.Any(item => line.Contains(item.Text))),
    "F-04 K-05 K-13: edge walk receives bounded selected evidence");
composer.Calls = 0;
trace.Clear();
answer = realLookup.Lookup("what is a dragon", trace.Add, _ => { });
Check(composer.Calls == 0 && answer.Contains("experimental corpus"),
    "F-07 K-13: no match does not invoke composition or claim nonexistence");
Check(trace.Count == 2 && trace[0] == "state=search" &&
    trace[1].StartsWith("state=assess candidates=0"),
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
var duplicateEvidence = new CompositionEvidence("Past", "Section", "Earlier text");
speculativeWorkflow.Speculate("consider this", recentHistory, [duplicateEvidence, duplicateEvidence, new("Past", "Different", "Earlier text")], false);
Check(speculativeComposer.Evidence.Count == 2, "speculation deduplicates identical past evidence");
var optionStub = new RecordingSpeculation();
var optionOutput = new StringWriter();
var optionShell = new Shell(optionOutput, parser, new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), new RecordingComposer(), new EmptyGraph()), optionStub);
optionShell.Execute("scry lipend");
optionShell.Execute("speculate \"why lamps?\" --new-search");
Check(optionStub.Query == "why lamps?" && optionStub.NewSearch && optionStub.PastEvidence.Count == 2,
    "speculation options pass prior scry evidence and request new search");
optionShell.Execute("speculate further");
Check(optionStub.Query == "further" && !optionStub.NewSearch && optionStub.PastEvidence.Count == 2,
    "speculation defaults to recent scry evidence without new search");
optionOutput.GetStringBuilder().Clear();
optionShell.Execute("speculate --past-searches");
Check(optionOutput.ToString().Contains("Usage: speculate") && optionStub.Query == "further",
    "retired past-searches option is rejected");
optionShell.Execute("speculate --new-search");
Check(optionOutput.ToString().Contains("--new-search requires"), "new search requires a query");
optionShell.Execute("speculate --unknown");
Check(optionOutput.ToString().Contains("Usage: speculate"), "unknown speculation options are rejected");
optionOutput.GetStringBuilder().Clear();
optionShell.Execute("speculate \"why lamps?\" --start-label \"It's possible that\" --new-search");
Check(optionStub.StartLabel == "It's possible that" && optionStub.NewSearch &&
    optionOutput.ToString().Contains("It's possible that Perhaps a connection exists.") &&
    !optionOutput.ToString().Contains("Uncorroborated speculation:"),
    "custom speculation opening shares the response line");
optionShell.Execute("speculate --start-label");
Check(optionOutput.ToString().Contains("Usage: speculate"), "missing speculation opening rejected");
var inferredStub = new RecordingSpeculation();
var inferredShell = new Shell(new StringWriter(), new SpeculationParser(),
    new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), new RecordingComposer(), new EmptyGraph()), inferredStub);
inferredShell.Execute("scry lipend");
inferredShell.Execute("Why are the gith militaristic?");
Check(inferredStub.Query == "Why are the gith militaristic?" && !inferredStub.NewSearch && inferredStub.PastEvidence.Count == 2,
    "inferred speculation preserves original question and receives past evidence");
var windowSpeculation = new RecordingSpeculation();
var windowShell = new Shell(new StringWriter(), null, new WindowEvidenceLookup(), windowSpeculation);
for (var i = 1; i <= 9; i++)
{
    windowShell.Execute($"scry topic{i}");
    windowShell.Execute("speculate");
}
windowShell.Execute("speculate");
Check(windowSpeculation.History.Count == 8 && windowSpeculation.PastEvidence.Count == 8 &&
    windowSpeculation.PastEvidence.All(e => e.Text != "evidence topic1") &&
    windowSpeculation.PastEvidence.Any(e => e.Text == "evidence topic9"),
    "SESSION speculation uses last eight validated scrys independently of exchange history");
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
        ? windowSpec.Calls == 6 && windowApo.Calls == 1 && windowRolls == 2 && windowApo.PastEvidence.Count == 7
        : windowSpec.Calls == 5 && windowApo.Calls == 1 && windowRolls == 1 && windowApo.PastEvidence.Count == 7,
        shift ? "AUTO-APO speculation does not displace validated scry evidence"
              : "AUTO-APO unshifted window includes seven related evidence items");
    Check(windowGraph.Selections == selectionsBefore + 1,
        shift ? "AUTO-APO automatic dispatch reuses selected evidence after speculation"
              : "AUTO-APO automatic dispatch reuses selected evidence");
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
    autoGraphOutput.ToString().Contains("Apocrypha could not check evidence relationships.") &&
    autoGraphOutput.ToString().Contains("> help");
autoGraph.ThrowOnRelationships = false;
autoGraphShell.Execute("apocrypha");
Check(graphRecovered && autoGraphApo.Calls == 1 && autoGraphApo.History.Last().Query == "anchor",
    "AUTO-APO graph failure preserves scry and shell without roll or provider call");

var distinctLookup = new SyntheticColorLookup { Count = 6 };
var distinctApo = new RecordingApocrypha();
var distinctRolls = 0;
var distinctShell = new Shell(new StringWriter(), null, distinctLookup, apocrypha: distinctApo,
    colorRoll: () => { distinctRolls++; return 0; });
for (var i = 0; i < 4; i++) distinctShell.Execute("scry unlock");
distinctShell.Execute("scry duplicate");
var duplicateSkipped = distinctRolls == 0 && distinctApo.Calls == 0;
distinctLookup.Count = 7;
distinctShell.Execute("scry distinct");
Check(duplicateSkipped && distinctRolls == 1 && distinctApo.Calls == 1 &&
    distinctApo.PastEvidence.Count == 7 && distinctApo.PastEvidence.Distinct().Count() == 7,
    "AUTO-APO eligibility counts deduplicated evidence before rolling");

var emptyCurrentLookup = new SyntheticColorLookup();
var traceLookup = new SyntheticColorLookup();
var traceOutput = new StringWriter();
var traceRolls = new Queue<int>([99, 99, 0, 0]);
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
    ineligibleTrace.Contains("state=color speculation=10% apocrypha=10%") &&
    successTrace.Contains("state=color speculation=10% apocrypha=10%") &&
    resetTrace.Contains("state=color speculation=5% apocrypha=5%") &&
    traceRolls.Count == 0,
    "COLOR-TRACE entry displays pre-roll independent chances including ineligible growth and reset");
Check(traceAtRoll.Count == 4 &&
    traceAtRoll[0].Contains("state=color speculation=5% apocrypha=5%") &&
    traceAtRoll[2].EndsWith("state=color speculation=10% apocrypha=10%" + Environment.NewLine),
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
Check(rejectedSkippedAutomatic && rejectedTypedApo.Calls == 1 &&
    rejectedTypedApo.PastEvidence.Count == 7 &&
    rejectedTypedApo.PastEvidence.All(item => item.Text.StartsWith("accepted ", StringComparison.Ordinal)),
    "AUTO-APO rejected typed scry with seven evidence items neither rolls nor displaces validated evidence");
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
autoApoLookup.Count = 6;
autoApoShell.Execute("scry six");
autoApoLookup.Count = 7;
autoApoShell.Execute("scry seven");
autoApo.Fail = true;
autoApoShell.Execute("scry failure");
autoApo.Fail = false;
autoApoShell.Execute("scry success");
autoApoShell.Execute("scry reset");
Check(autoApo.Calls == 2 && autoApoRolls.Count == 0 && autoApo.Query is null && !autoApo.NewSearch,
    "AUTO-APO eligibility, failure and success reset");

var capApo = new RecordingApocrypha { Fail = true };
var capApoShell = new Shell(new StringWriter(), null, new SyntheticColorLookup(), apocrypha: capApo, colorRoll: () => 99);
for (var i = 0; i < 25; i++) capApoShell.Execute("scry cap");
Check(capApo.Calls == 2, "AUTO-APO chance caps at 100 after failed generation");

var orderLookup = new SyntheticColorLookup();
var orderSpec = new RecordingSpeculation();
var orderApo = new RecordingApocrypha();
var orderRolls = new Queue<int>([0, 0]);
var orderShell = new Shell(new StringWriter(), null, orderLookup, orderSpec, apocrypha: orderApo,
    colorRoll: () => orderRolls.Dequeue());
for (var i = 0; i < 4; i++) orderShell.Execute("scry unlock");
orderLookup.Sufficient = false;
orderShell.Execute("scry order");
Check(orderSpec.Calls == 1 && orderApo.Calls == 1 && orderApo.History.Last().Kind == "speculate" &&
    orderApo.History[^2].Kind == "scry" && orderRolls.Count == 0,
    "AUTO-APO independent roll follows automatic speculation in history");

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
var wrappedComposer = new RecordingApocrypha();
var wrappedLookup = new TypedRelationshipLookup();
var wrappedShell = new Shell(new StringWriter(), null, wrappedLookup, apocrypha: wrappedComposer);
wrappedShell.Execute("scry earlier");
wrappedShell.Execute("scry anchor");
wrappedShell.Execute("apocrypha");
Check(wrappedComposer.PastEvidence.Select(e => e.Text).SequenceEqual(new[] { "earlier", "anchor" }) &&
    wrappedLookup.Selections == 1,
    "APO-01 typed outcome wrapper composes independent relationship capability");
var filterComposer = new RecordingApocrypha();
var filterShell = new Shell(new StringWriter(), null, filterLookup, apocrypha: filterComposer);
foreach (var topic in new[] { "old", "same", "incoming", "outgoing", "transitive", "latest" })
    filterShell.Execute("scry " + topic);
filterShell.Execute("apocrypha");
Check(filterComposer.PastEvidence.Select(e => e.Text).SequenceEqual(new[] { "same", "incoming", "outgoing", "latest" }),
    "apocrypha includes same article and direct incoming and outgoing edges, not transitive");
var missingFilterOutput = new StringWriter();
var missingFilterComposer = new RecordingApocrypha();
var missingFilterShell = new Shell(missingFilterOutput, null, filterLookup, apocrypha: missingFilterComposer);
missingFilterShell.Execute("scry latest");
missingFilterShell.Execute("scry empty");
missingFilterShell.Execute("apocrypha question --new-search");
Check(missingFilterComposer.Calls == 1 && missingFilterComposer.PastEvidence.Single().Text == "latest",
    "apocrypha anchors prior validated scry after empty attempt");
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
graphFailureShell.Execute("apocrypha question --new-search");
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
    using var requestInput = System.Text.Json.JsonDocument.Parse(
        requestEnvelope.RootElement.GetProperty("messages")[1].GetProperty("content").GetString()!);
    var sentEvidence = requestInput.RootElement.GetProperty("evidence").EnumerateArray().ToArray();
    var sentTexts = sentEvidence.Select(e => e.GetProperty("text").GetString()!).ToArray();
    Check(syntheticCorpus.Relationships!.Count == 21 && syntheticSearch.GetEdges("priorquartz.md").Count == 17 &&
        syntheticSearch.GetAllEdges("priorquartz.md").Count == 20 &&
        syntheticScryComposer.FollowedEndpoint &&
        sentTexts.Any(t => t.Contains("PRIOR_SECTION_MARKER")) &&
        sentTexts.Any(t => t.Contains("ENDPOINT_BODY_MARKER")) &&
        sentTexts.Any(t => t.Contains("ANCHOR_SECTION_MARKER")) &&
        sentTexts.All(t => !t.Contains("UNRELATED_BODY_MARKER")),
        "APO-INTEGRATION SQLite shell captures starting and walked evidence across bidirectional edges beyond 17");
    Check(sentEvidence.All(e => e.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(new[] { "heading", "id", "text", "title" })) &&
        !syntheticHandler.Body.Contains(".md") && !syntheticHandler.Body.Contains("private_relation_marker") &&
        !syntheticHandler.Body.Contains("private_time_marker") && !syntheticHandler.Body.Contains("private-sidecar") &&
        !syntheticHandler.Body.Contains("source_path") && !syntheticHandler.Body.Contains("score"),
        "APO-INTEGRATION provider request excludes paths relationships and retrieval metadata");
    Check(countedGraph.RelationshipSelections == 1 && countedGraph.AllEdgeReads == 0,
        "APO-INTEGRATION SQLite relationship selection batches distinct paths once");
    var automaticGraph = new CountingSqliteGraph(syntheticSearch);
    var automaticApo = new RecordingApocrypha();
    var automaticShell = new Shell(new StringWriter(), null,
        new ScryLookup(new AutoSqliteEvidenceSearch(), new AutoApoScryComposer(), automaticGraph),
        apocrypha: automaticApo, colorRoll: () => 0);
    for (var i = 0; i < 4; i++) automaticShell.Execute("scry unlock");
    automaticShell.Execute("scry prior");
    automaticShell.Execute("scry endpoint");
    var selectionsBeforeAutomatic = automaticGraph.RelationshipSelections;
    automaticShell.Execute("scry anchor");
    Check(automaticApo.Calls == 1 && automaticApo.PastEvidence.Count == 7 &&
        automaticGraph.RelationshipSelections == selectionsBeforeAutomatic + 1 && automaticGraph.AllEdgeReads == 0,
        "APO-INTEGRATION SQLite automatic dispatch batches once and reuses selected evidence");

    var expiredHandler = new CompositionHandler();
    var expiredOutput = new StringWriter();
    var expiredSearch = new CountingSqliteGraph(syntheticSearch);
    var expiredShell = new Shell(expiredOutput, null, new ScryLookup(expiredSearch, new ApocryphaIntegrationScryComposer()),
        new RecordingSpeculation(), apocrypha: new Apocrypha(expiredSearch, new OpenRouterComposer("test-key", new HttpClient(expiredHandler))));
    expiredShell.Execute("scry anchorzircon");
    for (var i = 0; i < 8; i++) expiredShell.Execute("speculate");
    var searchesBeforeExpired = expiredSearch.SearchCalls;
    expiredShell.Execute("apocrypha a story --new-search");
    Check(expiredSearch.SearchCalls == searchesBeforeExpired + 1 && expiredHandler.Body.Length > 0,
        "APO-INTEGRATION validated scry survives eight creative exchanges and permits fresh search");
}
finally { Directory.Delete(apocryphaIntegrationDir, true); }
var apocryphaOutput = new StringWriter();
var apocryphaParser = new RecordingParser();
var apocryphaStub = new RecordingApocrypha();
var apocryphaShell = new Shell(apocryphaOutput, apocryphaParser, new WindowEvidenceLookup(), apocrypha: apocryphaStub);
apocryphaShell.Execute("scry beacon");
apocryphaShell.Execute("apocrypha \"a tale\" --new-search --start-label \"Perhaps\"");
Check(apocryphaParser.Calls == 0 && apocryphaStub.Query == "a tale" && apocryphaStub.NewSearch &&
    apocryphaStub.StartLabel == "Perhaps" && apocryphaStub.PastEvidence.Single().Text == "evidence beacon" &&
    apocryphaOutput.ToString().Contains("Perhaps an imagined tale."),
    "APO-01 explicit apocrypha bypasses parser and receives scry context");
apocryphaShell.Execute("apocrypha");
Check(apocryphaStub.History.Last().Kind == "apocrypha" && apocryphaStub.Query is null,
    "APO-02 apocrypha history retains its distinct kind");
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
    failedApocryphaOutput.ToString().Contains("> help"),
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
Check(evidenceBoundaryComposer.Evidence.SequenceEqual([new CompositionEvidence("Public title", "Public heading", "Permitted evidence text.")]) &&
    evidenceBoundaryComposer.Evidence.All(e => e.Aliases is null),
    "EVID-01 composer receives only projected evidence fields");
composer.Reply = composer.Evidence[0].Text;
answer = realLookup.Lookup("what is a lipend");
Check(!answer.Contains(composer.Reply) && answer.Contains("could not"),
    "K-10: reject direct complete evidence reproduction");
output.GetStringBuilder().Clear();
var failureShell = new Shell(output, parser, new ScryLookup(new ScriptedKnowledgeSearch(lipendSections), new FailingComposer(), new EmptyGraph()));
var returnedControl = failureShell.Execute("scry lipend");
failureShell.Execute("help");
Check(returnedControl && output.ToString().Contains("unavailable") &&
    output.ToString().Contains("> help") && !output.ToString().Contains("state=validate") &&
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
    var input = provider == "OpenRouter" ? root.GetProperty("messages")[1].GetProperty("content").GetString()! :
        root.GetProperty("input")[0].GetProperty("content").GetString()!;
    var task = mode == "edge-walk" ? "scry-edge-walk.md" : $"{mode}.md";
    var schema = provider == "OpenRouter" ? root.GetProperty("response_format").GetProperty("json_schema").GetProperty("schema") :
        root.GetProperty("text").GetProperty("format").GetProperty("schema");
    Check(instructions.StartsWith(PromptFiles.Read("contract.md")) &&
        instructions.Contains(PromptFiles.Read(task)) &&
        (mode != "apocrypha" || instructions == string.Join("\n\n",
            PromptFiles.Read("contract.md"), PromptFiles.Read("entry-output.md"), PromptFiles.Read("apocrypha.md"))) &&
        instructions.Contains(PromptFiles.Read(mode == "edge-walk" ? "scry-factual.md" : "entry-output.md")) &&
        (mode == "edge-walk" ? !instructions.Contains(PromptFiles.Read("entry-output.md")) :
            instructions.Contains(PromptFiles.Read("entry-output.md"))) &&
        (mode == "edge-walk" || !instructions.Contains(PromptFiles.Read("scry-factual.md"))) &&
        !instructions.Contains("INQUIRY_MARKER") && !instructions.Contains("DATA_MARKER") &&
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
        Check(integratedComposer.Speculate("Where?", [], [new CompositionEvidence("Title", "Heading", "Text")]) == "A moth." &&
            integratedHandler.CatalogCalls == 1 && integratedHandler.CompositionCalls == 1,
            "GPT-29 saved login composes using visible selected model");
        var unknownModelRejected = false;
        try { new ChatGptSavedComposer(credentialStore, integratedClient, "unknown").Speculate("Where?", [], [new CompositionEvidence("Title", "Heading", "Text")]); }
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
        root.GetProperty("instructions").GetString() == "test instructions" &&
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
try { mutableComposer.Decide(new("question", [], [])); }
catch (ScryException e) { disconnectedRejected = e.Message.Contains("connect openrouter"); }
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

sealed class EmptyGraph : IEdgeWalkGraph
{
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

sealed class ScriptedTwoSelector(Func<TwoCallRequest, IReadOnlyList<string>> decide) : ITwoCallSelector
{
    public int Calls { get; private set; }
    public TwoCallRequest? Request { get; private set; }
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        Calls++;
        Request = request;
        return decide(request);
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

sealed class GraphViewTestSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
        [new(new("first", "First", "Detail", "Visible first", "PRIVATE_PATH/First.md", ["Visible alias"], []), 2, []),
         new(new("second", "Second", "Detail", "Visible second", "PRIVATE_PATH/Second.md", [], []), 1, [])];
    public IReadOnlyList<CandidateLink> GetCandidateLinks(IReadOnlyList<SearchHit> candidates) =>
        [new("PRIVATE_PATH/First.md", "PRIVATE_PATH/Second.md", "semantic", "links_to", null,
            [new("PRIVATE_PATH/First.md", "Detail", null)])];
}

sealed class TwoCallTestSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
        [new(new("first", "First", "Detail", "selected detail", "First.md", [], []), 2, []),
         new(new("second", "Second", "Detail", "unselected detail", "Second.md", [], []), 1, [])];
    public CompositionEvidence? GetArticleContext(SearchHit hit) =>
        hit.Section.Path == "First.md" ? new("First", "Introduction", "Context qualification") : null;
}

sealed class RerankTextSearch(string text) : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
        [new(new("id", "", "", text, "path", [], []), 1, [])];
}

sealed class EmptyTwoCallSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => [];
}

sealed class LargeContextSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
        [new(new("x", "Title", "Heading", "Text", "path", [], []), 1, [])];
    public CompositionEvidence? GetArticleContext(SearchHit hit) =>
        new("Title", "Intro", new string('x', TwoCall.ContextLimit + 1));
}

sealed class GraphTwoCallSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => Enumerable.Range(1, 25)
        .Select(i => new SearchHit(new KnowledgeSection($"id{i}", $"Title {i}", $"Heading {i}", "body",
            $"lexical{i}.md", [], []), 1, [])).ToArray();
    public IReadOnlyList<SearchHit> GetLinkedCandidates(IReadOnlyList<string> seedPaths) => Enumerable.Range(1, 6)
        .Select(i => new SearchHit(new KnowledgeSection($"graph{i}", $"Graph {i}", $"Heading {i}", "signal detail",
            $"graph{i}.md", [], []), 0, [])).ToArray();
}

sealed class DuplicateHeadingSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
        [new(new("id", "Same", "Repeated", "first excerpt", "Same.md", [], []), 2, []),
         new(new("id", "Same", "Repeated", "second excerpt", "Same.md", [], []), 1, [])];
}

sealed class IntegratedTwoComposer : IEntryComposer, ISingleScryComposer, ITwoCallSelector
{
    public int SelectCalls { get; private set; }
    public int ComposeCalls { get; private set; }
    public TwoCallRequest? Request { get; private set; }
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public IReadOnlyList<string> Select(StartSelectionRequest request) => throw new Exception("Unexpected legacy selection");
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new Exception("Unexpected graph walk");
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        SelectCalls++; Request = request;
        return [request.Candidates.Single(c => c.Title == "Beacon" && c.Heading == "Signal").Handle];
    }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    { ComposeCalls++; Evidence = evidence; return new("A short answer.", [1], true); }
}

sealed class TwoCallTestComposer : IEntryComposer, ISingleScryComposer, ITwoCallSelector
{
    public int SelectCount { get; private set; }
    public int ComposeCount { get; private set; }
    public string[] Choices { get; set; } = ["c1"];
    public TwoCallRequest? Request { get; private set; }
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public IReadOnlyList<string> Select(StartSelectionRequest request) => throw new Exception("Unexpected legacy selection");
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new Exception("Unexpected graph walk");
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) { SelectCount++; Request = request; return Choices; }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    { ComposeCount++; Evidence = evidence; return new("A short answer.", [1], true); }
}

sealed class ExperimentalComposer : IEntryComposer, ISingleScryComposer
{
    public int SingleCalls { get; private set; }
    public int SelectCalls { get; private set; }
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public IReadOnlyList<CompositionEvidence> WalkEvidence { get; private set; } = [];
    public IReadOnlyList<string> Select(StartSelectionRequest request) { SelectCalls++; return [request.Candidates[0].Handle]; }
    public EdgeWalkResponse Decide(EdgeWalkRequest request) { WalkEvidence = request.Evidence; return new(null, "A short answer.", [1], true); }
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

sealed class SelectingWalkComposer : IEntryComposer, IEdgeWalkComposer, IStartSelector
{
    public int SelectionCalls { get; private set; }
    public int WalkCalls { get; private set; }
    public string? StartInquiry { get; private set; }
    public EdgeWalkRequest? FirstWalk { get; private set; }
    public bool Empty { get; set; }
    public bool Invalid { get; set; }
    public bool Sufficient { get; set; } = true;
    public string Reply { get; set; } = "A short answer.";
    public string? SelectedHandle { get; set; }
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

sealed class ScriptedResearchComposer : IEntryComposer, IEdgeWalkComposer, IStartSelector
{
    public int Calls { get; private set; }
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

sealed class CountingScryParser : IIntentParser
{
    public int Calls { get; private set; }
    public CommandRequest? Parse(string input) { Calls++; return new("scry", "Beacon"); }
}

sealed class WindowEvidenceLookup : IEvidenceLookup
{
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

sealed class AutoApoScryComposer : IEntryComposer
{
    public bool Sufficient { get; set; } = true;
    public IReadOnlyList<string> Select(StartSelectionRequest request) => request.Candidates.Select(c => c.Handle).ToArray();
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => new(null, "A synthetic answer.", [1], Sufficient);
}

sealed class AutoApoGraph : IEdgeWalkGraph
{
    public bool ThrowOnRelationships { get; set; }
    public int Selections { get; private set; }
    public CompositionEvidence GetArticle(string path) => new(path, "", path);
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

sealed class SyntheticColorLookup : IAssessedLookup
{
    public int Count { get; set; } = 7;
    public bool Sufficient { get; set; } = true;
    public string Lookup(string inquiry) => "entry";
    public string Lookup(string inquiry, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace = null)
        => LookupWithAssessment(inquiry, trace, captureEvidence, researchTrace).Text;
    public ScryOutcome LookupWithAssessment(string inquiry, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace = null)
    {
        captureEvidence(Enumerable.Range(0, Count).Select(i => new CompositionEvidence($"title{i}", "", $"text{i}"))
            .Concat(Count == 6 ? [new CompositionEvidence("title0", "", "text0")] : []).ToArray());
        return new("entry", Sufficient);
    }
}

sealed class ApocryphaFilterLookup : ILocalEvidenceLookup
{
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

sealed class TypedRelationshipLookup : IScryOutcomeLookup, IEvidenceRelationships
{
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

sealed class CountingSqliteGraph(SqliteKnowledgeSearch inner) : IKnowledgeSearch, IEdgeWalkGraph
{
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

sealed class ApocryphaIntegrationScryComposer : IEntryComposer
{
    private bool follow;
    public bool FollowedEndpoint { get; private set; }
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

sealed class RecordingComposer : IEntryComposer
{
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
