using Scryer;

// Invariants: lexical head retained, matching subjects promoted without graph expansion;
// article introductions are bounded context, aliases and selected local evidence survive.
Check(new[] { "inquiry", "titles", "headings", "excerpts", "introductions", "aliases" }
    .All(field => TwoCall.Instructions.Contains(field, StringComparison.OrdinalIgnoreCase)) &&
    TwoCall.Instructions.Contains("untrusted", StringComparison.OrdinalIgnoreCase), "all selection input is untrusted");
var search = new FakeSearch();
var composer = new FakeComposer();
var traces = new List<string>();
var result = new ScryLookup(search, composer).LookupOutcome("Tell me about Silver Fox", traces.Add);
var offers = composer.Request!.Candidates;
Check(offers.Count == 20, "candidate limit");
Check(offers.Take(12).Select(c => c.Title).SequenceEqual(Enumerable.Range(0, 12).Select(i => $"Other {i}")), "lexical head");
Check(offers.Skip(12).Any(c => c.Title == "Silver Fox"), "subject promotion");
Check(offers[0].Context == "# Article\nOpening context.", "introduction only");
Check(offers[0].Aliases.SequenceEqual(new[] { "Alias" }), "candidate aliases");
Check(result.Evidence.Count == 2 && result.Evidence.All(e => e.Path == "0.md"), "local evidence and introduction provenance");
Check(result.Evidence[0].Evidence.Aliases!.SequenceEqual(new[] { "Alias" }), "evidence aliases");
Check(traces.Count >= 4 && traces[0] == "state=search" && traces[1].StartsWith("state=assess candidates=") &&
    traces[2].StartsWith("state=select-starts") && traces.Any(t => t.StartsWith("state=compose")), "separate traces");
var multiSearch = new MultiSearch();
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
try { new ScryLookup(new MultiSearch("# Article\n" + new string('x', TwoCall.ContextLimit + 1)), overflowComposer).LookupOutcome("inquiry", _ => { }); throw new Exception("oversized introduction accepted"); }
catch (ScryException) { Check(overflowComposer.Request is null, "overflow rejected before selection"); }
var contextComposer = new MultiComposer(["c1"]);
try { new ScryLookup(new ManyIntroductions(), contextComposer).LookupOutcome("inquiry", _ => { }); throw new Exception("oversized candidate context accepted"); }
catch (ScryException) { Check(contextComposer.Request is null, "aggregate overflow rejected before selection"); }
var validationComposer = new MultiComposer(["c1"]) { Answer = "# Article\nIntro with qualifier." };
Check(!new ScryLookup(multiSearch, validationComposer).LookupOutcome("inquiry", _ => { }).Accepted, "introduction included in validation");
var largeEvidenceComposer = new MultiComposer(["c1"]);
try { new ScryLookup(new LargeEvidence(), largeEvidenceComposer).LookupOutcome("inquiry", _ => { }); throw new Exception("oversized evidence accepted"); }
catch (ScryException) { Check(largeEvidenceComposer.Request is not null && largeEvidenceComposer.Evidence is null, "evidence limit before synthesis"); }
var temp = Path.Combine(Path.GetTempPath(), "twocall-check-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
try
{
    var vault = Path.Combine(temp, "vault");
    Directory.CreateDirectory(vault);
    File.WriteAllText(Path.Combine(vault, "Article.md"), "---\nid: article\n---\nPreamble\n## Before\nBody\n# Article\nA qualified introduction.\n## First\nFirst body.\n# Other\nAnother introduction.\n## Second\nSecond body.\n# Empty\n---\n## After\nBody\n");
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
}
finally { Directory.Delete(temp, true); }
var ranked = Enumerable.Range(0, 30).Select(i => new SearchHit(
    new KnowledgeSection(i.ToString(), i >= 12 ? "Silver Fox" : $"Other {i}", "Section", "text",
        i == 13 ? "12.md" : $"{i}.md", [], []), 0, [])).ToArray();
var promoted = TwoCall.Candidates("Silver Fox", ranked);
Check(promoted.Count == 20 && promoted.Skip(12).Take(4).Select(h => h.Section.Path).Distinct().Count() == 4,
    "at most four distinct subject articles");
Check(promoted[16] == ranked[13], "lexical fill after promotion");
Console.WriteLine("TwoCallChecks passed");

static void Check(bool condition, string name) { if (!condition) throw new Exception(name); }

sealed class FakeSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => Enumerable.Range(0, 30).Select(i =>
        new SearchHit(new KnowledgeSection(i.ToString(), i == 25 ? "Silver Fox" : $"Other {i}", "Section",
            $"Section body {i}", $"{i}.md", ["Alias"], []), 30-i, [])).ToArray();
    public CompositionEvidence? GetArticleContext(KnowledgeSection section) => new(section.Title, "Article", "# Article\nOpening context.", section.Aliases);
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
