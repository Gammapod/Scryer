using Scryer;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL " + name);
    Console.WriteLine("PASS " + name);
}

var graph = new Graph();
var lookup = new ScryLookup(new EmptySearch(), new Composer(), graph);
var neighbors = lookup.FetchNeighbors(["anchor", "anchor"]);
Check(neighbors.Items.Select(e => e.Path).SequenceEqual(new[] { "a", "b", "c" }) &&
    graph.Reads.SequenceEqual(new[] { "a", "b", "c" }) &&
    neighbors.Omitted == 1 && neighbors.Items.All(e => !e.Evidence.Heading.Contains("omitted")),
    "NEIGHBORS incoming outgoing stable order dedup and three reads");
Check(neighbors.Items.All(e => e.Evidence.Title == "Neighboring knowledge"), "NEIGHBORS no path in projected title");
graph.Fail = true;
try { lookup.FetchNeighbors(["anchor"]); throw new Exception("expected error"); }
catch (InvalidOperationException) { Console.WriteLine("PASS NEIGHBORS graph failure propagates"); }

var capture = new CreativeComposer();
var apo = new Apocrypha(new EmptySearch(), capture);
var trace = new List<string>();
var text = new string('x', 23999) + "😀" + "tail";
apo.Generate("query", [], [new("title", "heading", text)], false, null, trace.Add);
Check(capture.Evidence.Single().Text.Length <= 24000 &&
    capture.Evidence.Single().Text.EndsWith("[truncated]") &&
    !char.IsHighSurrogate(capture.Evidence.Single().Text[^13]) &&
    trace.Single().Contains("truncated=1"), "BUDGET marker surrogate and trace");
capture.Reply = new string('x', 100);
try
{
    apo.Generate("q", [new("", "", new string('h', 79885))], [new("t", "h", new string('x', 100) + new string('y', 25000))], false);
    throw new Exception("expected copy rejection");
}
catch (ScryException) { Console.WriteLine("PASS BUDGET copy validation uses source prefix"); }
capture.Reply = "a short tale";
trace.Clear();
apo.Generate("q", [], Enumerable.Range(0, 6).Select(i => new CompositionEvidence("t", "h", new string((char)('a' + i), 24000))).ToArray(), false, null, trace.Add);
Check(capture.Evidence.Sum(e => e.Title.Length + e.Heading.Length + e.Text.Length) + 1 <= 80000 &&
    trace.Single().Contains("omitted=2"), "BUDGET aggregate omissions");
try
{
    apo.Generate("q", [], [new(new string('t', 24001), "h", "anchor"), new("neighbor", "h", "neighbor body")], false);
    throw new Exception("expected anchor budget failure");
}
catch (ScryException) { Console.WriteLine("PASS BUDGET fails rather than composing without latest anchor"); }

sealed class EmptySearch : IKnowledgeSearch { public IReadOnlyList<SearchHit> Search(string inquiry) => []; }
sealed class Composer : IEntryComposer
{
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [];
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new NotImplementedException();
}
sealed class CreativeComposer : IApocryphaComposer
{
    public string Reply = "a short tale";
    public IReadOnlyList<CompositionEvidence> Evidence = [];
    public string Apocrypha(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null)
    { Evidence = evidence; return Reply; }
}
sealed class Graph : IEdgeWalkGraph
{
    public bool HasCompleteEdges => true;
    public bool Fail;
    public List<string> Reads = [];
    public CompositionEvidence GetArticle(string path) { Reads.Add(path); return new(path, "", "body " + path); }
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path) => [];
    public IReadOnlyList<EdgeWalkLink> GetAllEdges(string path)
    {
        if (Fail) throw new InvalidOperationException();
        return path == "anchor" ? [new("anchor", "c", "", "", ""), new("b", "anchor", "", "", ""),
            new("anchor", "a", "", "", ""), new("anchor", "d", "", "", ""), new("anchor", "a", "", "", "")] : [];
    }
}
