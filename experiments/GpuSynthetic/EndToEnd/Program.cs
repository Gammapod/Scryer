using System.Text.Json;
using Scryer;
using Scryer.GpuSynthetic.EndToEnd;

if (args.SequenceEqual(["--self-test"])) return Checks.Run();
if (args.Length != 3 && !(args.Length == 4 && args[3] == "--article"))
{
    Console.Error.WriteLine("Usage: EndToEnd <llama-completion.exe> <model.gguf> <VulkanN> [--article] | --self-test");
    return 2;
}

try
{
    var adapter = new LocalAdapter((stage, instructions, input, schema) =>
    {
        Console.WriteLine($"[stage={stage} status=starting]");
        try
        {
            var result = LocalLlama.RunAsync(args[0], args[1], args[2], stage, instructions,
                input, JsonSerializer.Serialize(schema)).GetAwaiter().GetResult();
            if (result.Status != "completed")
            {
                foreach (var line in result.Metrics) Console.Error.WriteLine($"[backend diagnostic] {line}");
                throw new ScryException($"local backend {result.Status} exit={result.ExitCode?.ToString() ?? "unavailable"} wall_ms={result.Elapsed.TotalMilliseconds:F0}");
            }
            Console.WriteLine($"[stage={stage} status=verified wall_ms={result.Elapsed.TotalMilliseconds:F0} {result.Offload}]");
            foreach (var line in result.Metrics) Console.WriteLine(line);
            Console.WriteLine($"[stage={stage} payload] {result.Json}");
            return result.Json!;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[stage={stage} status=failed] {ex.Message}");
            throw;
        }
    });
    var article = args.Length == 4;
    IKnowledgeSearch search = article ? new ArticleFixture() : new FixtureSearch();
    var inquiry = article ? ArticleFixture.Inquiry : FixtureSearch.Inquiry;
    var workflow = new ScryLookup(search, adapter);
    var outcome = workflow.LookupOutcome(inquiry, message => Console.WriteLine($"[workflow] {message}"));
    Console.WriteLine(JsonSerializer.Serialize(new {
        outcome.Accepted, outcome.NoMatch, outcome.EmptySelection, outcome.SufficientEvidence,
        outcome.Text, selected = adapter.Selected,
        evidence = outcome.Evidence.Select(e => new { e.Path, e.IsPrimaryRecord, e.Evidence.Title, e.Evidence.Heading, characters = e.Evidence.Text.Length })
    }, new JsonSerializerOptions { WriteIndented = true }));
    return outcome.Accepted ? 0 : 1;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"[workflow status=failed] {ex.GetType().Name}: {ex.Message}");
    return 1;
}

sealed class FixtureSearch : IKnowledgeSearch
{
    public const string Inquiry = "Why was the Alder ferry suspended, and when did it resume?";
    public const string MainText = "After a cable inspection found fraying, the Alder ferry was suspended on 3 Rainfall. A replacement cable was fitted before service resumed on 8 Rainfall.";
    public IReadOnlyList<SearchHit> Search(string inquiry) =>
    [
        new(new KnowledgeSection("k1", "Alder ferry", "Closure", MainText, "synthetic/ferry.md", [], []), 4, []),
        new(new KnowledgeSection("k2", "Alder ferry", "Routes", "The ferry connects Alder landing with Millbank. Its usual crossing takes twelve minutes.", "synthetic/routes.md", [], []), 3, []),
        new(new KnowledgeSection("k3", "Millbank bridge", "Repairs", "The bridge closed for painting on 5 Rainfall and reopened on 7 Rainfall.", "synthetic/bridge.md", [], []), 2, []),
        new(new KnowledgeSection("r1", "Landing notice", "Notice", "A notice dated 4 Rainfall predicts the ferry will resume on 6 Rainfall, if repairs proceed as planned.", "synthetic/notice.md", [], []) { IsPrimaryRecord = true }, 1, [])
    ];
}

sealed class LocalAdapter(Func<string, string, string, object, string> generate)
    : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public IReadOnlyList<string> Selected { get; private set; } = [];
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        var payload = generate("selection", TwoCall.Instructions, TwoCall.Input(request), TwoCall.Schema);
        Selected = TwoCall.Parse(payload);
        return Selected;
    }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) =>
        ComposeScry(inquiry, evidence, []);
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange> history)
    {
        var input = JsonSerializer.Serialize(new { inquiry, interface_context = InterfaceContext.GreetingContext,
            history, knowledge_evidence = SingleScryProtocol.Group(evidence, false),
            record_evidence = SingleScryProtocol.Group(evidence, true) });
        var payload = generate("synthesis", SingleScryProtocol.Instructions(evidence), input, SingleScryProtocol.Schema);
        return SingleScryProtocol.Parse(payload, evidence.Count);
    }
    public IReadOnlyList<string> Select(StartSelectionRequest request) => throw new NotSupportedException();
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new NotSupportedException();
}

static class Checks
{
    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception("FAIL " + name);
        Console.WriteLine("PASS " + name);
    }
    public static int Run()
    {
        try
        {
            string? synthesisInput = null;
            var adapter = new LocalAdapter((stage, _, input, _) =>
            {
                if (stage == "selection") return """{"handles":["c1","c4"]}""";
                synthesisInput = input;
                return """{"entry":"The cable had frayed; service resumed on 8 Rainfall.","evidence_ids":[1,2],"sufficient_evidence":true}""";
            });
            var outcome = new ScryLookup(new FixtureSearch(), adapter).LookupOutcome(FixtureSearch.Inquiry, _ => { });
            using var input = JsonDocument.Parse(synthesisInput!);
            Check(outcome.Accepted && outcome.Evidence.Count == 2 &&
                outcome.Evidence[0].Path == "synthetic/ferry.md" && !outcome.Evidence[0].IsPrimaryRecord &&
                outcome.Evidence[1].Path == "synthetic/notice.md" && outcome.Evidence[1].IsPrimaryRecord &&
                input.RootElement.GetProperty("knowledge_evidence").GetArrayLength() == 1 &&
                input.RootElement.GetProperty("record_evidence").GetArrayLength() == 1 &&
                !synthesisInput!.Contains("synthetic/", StringComparison.Ordinal),
                "E2E selected evidence provenance and grouped projection");
            string? articleInput = null;
            var articleAdapter = new LocalAdapter((stage, _, value, _) =>
            {
                if (stage == "selection") return """{"handles":["c1"]}""";
                articleInput = value;
                return """{"entry":"The guild is a voluntary river navigation cooperative.","evidence_ids":[1],"sufficient_evidence":true}""";
            });
            var articleOutcome = new ScryLookup(new ArticleFixture(), articleAdapter)
                .LookupOutcome(ArticleFixture.Inquiry, _ => { });
            Check(articleOutcome.Accepted && articleOutcome.Evidence.Count == 1 &&
                articleOutcome.Evidence[0].Path == "synthetic/glassway-guild.md" &&
                articleInput!.Contains("sandbars", StringComparison.Ordinal) &&
                !articleInput.Contains("Lantern Garden", StringComparison.Ordinal) &&
                ArticleFixture.GuildText.Length > TwoCall.ExcerptLimit,
                "E2E article selection projects complete selected fixture only");
            var synthesisCalls = 0;
            var bad = new LocalAdapter((stage, _, _, _) => {
                if (stage == "selection") return """{"handles":["c1","c1"]}""";
                synthesisCalls++; return "{}";
            });
            var rejected = false;
            try { new ScryLookup(new FixtureSearch(), bad).LookupOutcome(FixtureSearch.Inquiry, _ => { }); }
            catch (ScryException) { rejected = true; }
            Check(rejected && synthesisCalls == 0, "E2E invalid selection stops synthesis");
            var invalidIds = new LocalAdapter((stage, _, _, _) => stage == "selection" ?
                """{"handles":["c1"]}""" : """{"entry":"answer","evidence_ids":[2],"sufficient_evidence":true}""");
            rejected = false;
            try { new ScryLookup(new FixtureSearch(), invalidIds).LookupOutcome(FixtureSearch.Inquiry, _ => { }); }
            catch (Exception e) when (e is JsonException or ScryException) { rejected = true; }
            Check(rejected, "E2E invalid evidence IDs stop workflow");
            var copy = new LocalAdapter((stage, _, _, _) => stage == "selection" ?
                """{"handles":["c1"]}""" : JsonSerializer.Serialize(new { entry = FixtureSearch.MainText, evidence_ids = new[] { 1 }, sufficient_evidence = true }));
            Check(!new ScryLookup(new FixtureSearch(), copy).LookupOutcome(FixtureSearch.Inquiry, _ => { }).Accepted,
                "E2E complete source copy rejected");
            var empty = new LocalAdapter((stage, _, _, _) => stage == "selection" ? """{"handles":[]}""" : throw new Exception("unexpected synthesis"));
            Check(new ScryLookup(new FixtureSearch(), empty).LookupOutcome(FixtureSearch.Inquiry, _ => { }).EmptySelection,
                "E2E empty selection stops synthesis");
            var stageCalls = 0;
            var failed = new LocalAdapter((_, _, _, _) => { stageCalls++; throw new ScryException("backend unavailable"); });
            rejected = false;
            try { new ScryLookup(new FixtureSearch(), failed).LookupOutcome(FixtureSearch.Inquiry, _ => { }); }
            catch (ScryException) { rejected = true; }
            Check(rejected && stageCalls == 1, "E2E backend failure stops subsequent stage");
            var gpuLog = "using device Vulkan0 (NVIDIA)\noffloaded 33/33 layers to GPU\nVulkan0 model buffer size = 2571.63 MiB";
            Check(LocalLlama.TryVerifyDevice(gpuLog, "Vulkan0", out _) &&
                !LocalLlama.TryVerifyDevice(gpuLog.Replace("33/33", "0/33"), "Vulkan0", out _) &&
                !LocalLlama.TryVerifyDevice(gpuLog, "Vulkan1", out _) &&
                !LocalLlama.TryVerifyDevice(gpuLog.Replace("2571.63", "0.00"), "Vulkan0", out _) &&
                !LocalLlama.IsValidDevice("none"),
                "E2E backend GPU log verification rejects fallback");
            Check(LocalLlama.CompletionPayload("""{"handles":[]} [end of text]""") == """{"handles":[]}""" &&
                LocalLlama.CompletionPayload("""{"handles":[]} junk""") == """{"handles":[]} junk""",
                "E2E completion trailer exact removal");
            var failure = LocalLlama.RunAsync("definitely-not-a-scryer-executable.exe", "unused", "Vulkan0",
                "selection", "instructions", "input", "{}").GetAwaiter().GetResult();
            Check(failure.Status == "process failed" && failure.Json is null && failure.Metrics.Count == 0,
                "E2E failed process withholds output");
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
