using System.Net;
using System.Text.Json;
using Scryer;

static string Delta(string text) => "data: " + JsonSerializer.Serialize(new { type = "response.output_text.delta", delta = text }) + "\n\n";
static string Run(string stream, bool accepted, bool enabled, out string log)
{
    var terminal = new StringWriter();
    var logWriter = new StringWriter();
    var output = new SessionLogWriter(terminal, logWriter);
    var display = new ProvisionalDisplay(output);
    display.SetEnabled("synthetic", enabled);
    var handler = new StreamHandler(stream);
    var composer = new ChatGptComposer("synthetic", "synthetic", new HttpClient(handler),
        text => display.Write("synthetic", text));
    var shell = new Shell(output, null, new FixtureLookup(composer, accepted), provisionalDisplay: display);
    shell.Execute("scry test");
    log = logWriter.ToString();
    return terminal.ToString();
}
var prefix = Delta("{\"entry\":\"hello ") + Delta("world\",\"evidence_ids\":[],\"sufficient_evidence\":true}");
var complete = prefix + "data: {\"type\":\"response.completed\"}\n\n";
var success = Run(complete, true, true, out var successLog);
if (!success.Contains("hello world") || success.Split("hello world").Length != 2 ||
    !success.Contains("state=validate valid=true") || success.Contains("[PROVISIONAL") || success != successLog)
    throw new Exception("Inline streaming, validation trace, duplication or logging failed.");
var rejected = Run(complete, false, true, out _);
if (!rejected.Contains("state=validate valid=false") || !rejected.Contains("rejected") ||
    rejected.Contains("state=validate valid=true"))
    throw new Exception("Rejected response was not marked.");
var failure = Run(prefix, true, true, out _);
if (!failure.Contains("state=validate valid=false reason=incomplete") ||
    !failure.Contains("ChatGPT response ended before completion"))
    throw new Exception("Interrupted stream was not marked.");
var invalid = Run(Delta("{\"entry\":\"untrusted\",\"evidence_ids\":[999],\"sufficient_evidence\":true}") +
    "data: {\"type\":\"response.completed\"}\n\n", true, true, out _);
if (!invalid.Contains("state=validate valid=false reason=incomplete") || invalid.Contains("state=validate valid=true"))
    throw new Exception("Invalid structured result was not marked.");
var disabled = Run(complete, true, false, out var disabledLog);
if (!disabled.Contains("state=validate valid=true") || disabled.IndexOf("hello world", StringComparison.Ordinal) <
    disabled.IndexOf("state=validate valid=true", StringComparison.Ordinal) || disabled != disabledLog)
    throw new Exception("Disabled provisional streaming emitted text.");
var isolatedOutput = new StringWriter();
var isolated = new ProvisionalDisplay(isolatedOutput);
isolated.SetEnabled("model-a", true);
isolated.Write("model-b", "not-displayed");
isolated.Finish();
if (isolatedOutput.ToString().Length != 0 || !isolated.IsEnabled("model-a") ||
    isolated.IsEnabled("model-b") || new ProvisionalDisplay(new StringWriter()).IsEnabled("model-a"))
    throw new Exception("Streaming settings leaked across models or sessions.");
Console.WriteLine("PASS: PROVISIONAL mock streaming validation failure and log boundaries");
var historyOutput = new StringWriter();
var historyDisplay = new ProvisionalDisplay(historyOutput);
historyDisplay.SetEnabled("synthetic", true);
var historyComposer = new ChatGptComposer("synthetic", "synthetic", new HttpClient(new StreamHandler(complete)),
    text => historyDisplay.Write("synthetic", text));
var historyLookup = new HistoryLookup(historyComposer);
var historyShell = new Shell(historyOutput, null, historyLookup, provisionalDisplay: historyDisplay);
historyShell.Execute("scry first");
historyShell.Execute("scry second");
if (historyLookup.Previous is null || historyLookup.Previous.Count != 1 ||
    historyLookup.Previous[0].Response != "rejected" ||
    historyLookup.Previous[0].Response.Contains("hello"))
    throw new Exception("Provisional content entered the history projection.");
Console.WriteLine("PASS: PROVISIONAL rejected text is not session history");

static (string Output, string Log, IReadOnlyList<SessionExchange>? History) RunOracle(string events, bool automatic, bool enabled)
{
    var terminal = new StringWriter();
    var log = new StringWriter();
    var output = new SessionLogWriter(terminal, log);
    var display = new ProvisionalDisplay(output);
    display.SetEnabled("synthetic", enabled);
    var composer = new ChatGptComposer("synthetic", "synthetic", new HttpClient(new StreamHandler(events)),
        text => display.Write("synthetic", text));
    var lookup = new OracleHistoryLookup();
    var shell = new Shell(output, null, lookup,
        oraclePreview: (q, _) => new(q, "synthetic", "ok", ["anchor"], [], false, false),
        oracle: composer, provisionalDisplay: display);
    shell.Execute(automatic ? "scry first" : "oracle first");
    shell.Execute("scry after");
    return (terminal.ToString(), log.ToString(), lookup.Previous);
}
var oraclePrefix = Delta("{\"entry\":\"synthetic ") + Delta("answer\",\"evidence_ids\":[]}");
var oracleComplete = oraclePrefix + "data: {\"type\":\"response.completed\"}\n\n";
foreach (var automatic in new[] { false, true })
{
    var oracle = RunOracle(oracleComplete, automatic, true);
    if (oracle.Output.Split("synthetic answer").Length != 2 || oracle.Output != oracle.Log ||
        !oracle.Output.Contains("state=validate valid=true") ||
        !oracle.Output.Contains(automatic ? "[ORACLE] (automatic)" : "[ORACLE]") ||
        oracle.History is null || !oracle.History.Any(e => e.Kind == "oracle" && e.Response == "synthetic answer"))
        throw new Exception("Oracle stream, logging or accepted history failed.");
}
var oracleOff = RunOracle(oracleComplete, false, false);
if (oracleOff.Output.Contains("state=validate valid=") ||
    oracleOff.Output.Split("synthetic answer").Length != 2)
    throw new Exception("Disabled oracle display was not buffered.");
var oracleFail = RunOracle(oraclePrefix, false, true);
if (!oracleFail.Output.Contains("state=validate valid=false reason=incomplete") ||
    oracleFail.History!.Any(e => e.Kind == "oracle"))
    throw new Exception("Interrupted oracle entered history or lacked failure trace.");
var oracleInvalid = RunOracle(Delta("{\"entry\":\"candidate\",\"evidence_ids\":[999]}") +
    "data: {\"type\":\"response.completed\"}\n\n", false, true);
if (!oracleInvalid.Output.Contains("state=validate valid=false reason=incomplete") ||
    oracleInvalid.History!.Any(e => e.Kind == "oracle"))
    throw new Exception("Invalid oracle response entered history.");
var oracleLong = RunOracle(Delta("{\"entry\":\"" + new string('x', 3001) + "\",\"evidence_ids\":[]}") +
    "data: {\"type\":\"response.completed\"}\n\n", false, true);
if (!oracleLong.Output.Contains("state=validate valid=false") ||
    !oracleLong.Output.Contains("could not produce an acceptable response") ||
    oracleLong.History!.Any(e => e.Kind == "oracle"))
    throw new Exception("Rejected oracle response entered history or lacked error.");
Console.WriteLine("PASS: PROVISIONAL oracle streaming validation recovery and history");

static (string Output, string Log, IReadOnlyList<SessionExchange> History) RunCreative(
    string mode, string events, string? label = null, bool enabled = true, bool automatic = false)
{
    var terminal = new StringWriter();
    var log = new StringWriter();
    var output = new SessionLogWriter(terminal, log);
    var display = new ProvisionalDisplay(output);
    display.SetEnabled("synthetic", enabled);
    var composer = new ChatGptComposer("synthetic", "synthetic", new HttpClient(new StreamHandler(events)),
        text => display.Write("synthetic", text));
    var lookup = new CreativeLookup(automatic && mode == "speculate");
    var search = new CreativeSearch();
    var shell = new Shell(output, null, lookup, new Speculation(search, composer),
        apocrypha: new Apocrypha(search, composer), colorRoll: () => 0, provisionalDisplay: display);
    if (automatic)
        for (var i = 1; i <= 5; i++) shell.Execute($"scry seed{i}");
    else
    {
        shell.Execute("scry seed1");
        shell.Execute(mode + " synthetic" + (label is null ? "" : " --start-label \"" + label + "\""));
    }
    shell.Execute("scry inspect");
    return (terminal.ToString(), log.ToString(), lookup.Previous ?? []);
}
foreach (var mode in new[] { "speculate", "apocrypha" })
{
    var events = Delta("{\"entry\":\"Per") + Delta("haps continuation\",\"evidence_ids\":[]}") +
        "data: {\"type\":\"response.completed\"}\n\n";
    var streamed = RunCreative(mode, events, "Perhaps");
    if (streamed.Output.Split("Perhaps continuation").Length != 2 || streamed.Output != streamed.Log ||
        !streamed.Output.Contains("state=validate valid=true") ||
        !streamed.History.Any(e => e.Kind == mode && e.Response == "Perhaps continuation"))
        throw new Exception(mode + " streamed label, validation, logging or history failed.");
    var noRepeat = RunCreative(mode, Delta("{\"entry\":\"continuation\",\"evidence_ids\":[]}") +
        "data: {\"type\":\"response.completed\"}\n\n", "Perhaps");
    if (noRepeat.Output.Split("Perhaps continuation").Length != 2)
        throw new Exception(mode + " omitted opening was not added exactly once.");
    var interrupted = RunCreative(mode, Delta("{\"entry\":\"partial"), "Perhaps");
    if (!interrupted.Output.Contains("state=validate valid=false reason=incomplete") ||
        interrupted.History.Any(e => e.Kind == mode))
        throw new Exception(mode + " interrupted output entered history or lacked failure.");
    var badIds = RunCreative(mode, Delta("{\"entry\":\"bad id answer\",\"evidence_ids\":[999]}") +
        "data: {\"type\":\"response.completed\"}\n\n");
    if (!badIds.Output.Contains("state=validate valid=false reason=incomplete") ||
        badIds.History.Any(e => e.Kind == mode))
        throw new Exception(mode + " invalid evidence ID entered history or lacked failure.");
    var creativeRejected = RunCreative(mode, Delta("{\"entry\":\"fixture-source-1\",\"evidence_ids\":[]}") +
        "data: {\"type\":\"response.completed\"}\n\n");
    if (!creativeRejected.Output.Contains("state=validate valid=false") ||
        creativeRejected.Output.Contains("valid=false reason=incomplete") ||
        !creativeRejected.Output.Contains("could not produce an acceptable response") ||
        creativeRejected.History.Any(e => e.Kind == mode))
        throw new Exception(mode + " rejected output entered history or lacked validation error.");
    var buffered = RunCreative(mode, events, "Perhaps", enabled: false);
    if (buffered.Output.Split("Perhaps continuation").Length != 2 ||
        buffered.Output.Contains("state=validate valid=true"))
        throw new Exception(mode + " disabled streaming failed.");
    var unusual = RunCreative(mode, Delta("{\"entry\":\"continuation\",\"evidence_ids\":[]}") +
        "data: {\"type\":\"response.completed\"}\n\n", "🌟");
    if (!unusual.Output.Contains("🌟 continuation") || unusual.Output.Contains("state=validate valid=true"))
        throw new Exception(mode + " unusual label did not safely use buffered presentation.");
    var auto = RunCreative(mode, Delta("{\"entry\":\"automatic answer\",\"evidence_ids\":[]}") +
        "data: {\"type\":\"response.completed\"}\n\n", automatic: true);
    if (!auto.Output.Contains("[" + mode.ToUpperInvariant() + "] (automatic)") ||
        auto.Output.Split("automatic answer").Length != 2 ||
        !auto.Output.Contains("state=validate valid=true") ||
        !auto.History.Any(e => e.Kind == mode && e.Response == "automatic answer"))
        throw new Exception(mode + " automatic streaming failed.");
    var autoFail = RunCreative(mode, Delta("{\"entry\":\"automatic partial"), automatic: true);
    if (!autoFail.Output.Contains("[" + mode.ToUpperInvariant() + "] (automatic)") ||
        !autoFail.Output.Contains("state=validate valid=false reason=incomplete") ||
        autoFail.History.Any(e => e.Kind == mode))
        throw new Exception(mode + " failed automatic output entered history or lacked failure.");
}
Console.WriteLine("PASS: PROVISIONAL creative streaming labels failures and automatic history");

sealed class FixtureLookup(ChatGptComposer composer, bool accepted) : IScryOutcomeLookup
{
    public string Lookup(string inquiry) => throw new NotSupportedException();
    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null)
    {
        var response = composer.ComposeScry(inquiry, []);
        trace($"state=validate valid={accepted.ToString().ToLowerInvariant()}");
        return new(accepted ? response.Entry : "rejected", accepted, response.SufficientEvidence, false, []);
    }
}

sealed class StreamHandler(string stream) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(stream) });
}

sealed class HistoryLookup(ChatGptComposer composer) : ILookup, ISessionScryLookup
{
    private int count;
    public IReadOnlyList<SessionExchange>? Previous { get; private set; }
    public string Lookup(string inquiry) => throw new NotSupportedException();
    public ValidatedScryOutcome LookupOutcome(string inquiry, ScryOptions options, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, Action<string> trace, Action<string>? researchTrace = null)
    {
        if (++count == 1)
        {
            composer.ComposeScry(inquiry, []);
            return new("rejected", false, true, false, []);
        }
        Previous = history;
        return new("later", true, true, false, []);
    }
}

sealed class OracleHistoryLookup : ILookup, ISessionScryLookup
{
    public IReadOnlyList<SessionExchange>? Previous { get; private set; }
    public string Lookup(string inquiry) => throw new NotSupportedException();
    public ValidatedScryOutcome LookupOutcome(string inquiry, ScryOptions options, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, Action<string> trace, Action<string>? researchTrace = null)
    {
        if (inquiry == "first") return new("no match", false, null, true, []);
        Previous = history;
        return new("later", true, true, false, []);
    }
}

sealed class CreativeSearch : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => [];
}

sealed class CreativeLookup(bool insufficientLast) : ILookup, ILocalSessionScryLookup, IApocryphaNeighbors, IEvidenceRelationships
{
    private int count;
    public IReadOnlyList<SessionExchange>? Previous { get; private set; }
    public string Lookup(string inquiry) => throw new NotSupportedException();
    public ApocryphaNeighbors FetchNeighbors(IReadOnlyCollection<string> anchors) => new([], 0);
    public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates) =>
        candidates.ToHashSet(StringComparer.Ordinal);
    public ValidatedScryOutcome LookupOutcomeLocal(string inquiry, ScryOptions options, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<LocalEvidence> pastEvidence, Action<string> trace, Action<string>? researchTrace = null)
    {
        if (inquiry == "inspect")
        {
            Previous = history.ToArray();
            throw new ScryException("Inspection complete.");
        }
        var number = ++count;
        var evidence = new CompositionEvidence("fixture", "", $"fixture-source-{number}");
        return new("fixture answer", true, !(insufficientLast && number == 5), false,
            [new LocalEvidence(evidence, $"fixture-{number}.md")]);
    }
}
