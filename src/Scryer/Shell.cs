using System.Text.RegularExpressions;
using System.Text;

namespace Scryer;

public sealed record CommandRequest(string Name, string Argument);

public interface IIntentParser
{
    CommandRequest? Parse(string input);
}

public interface IParserModelInfo
{
    string? LastModel { get; }
}

public interface ILookup
{
    string Lookup(string inquiry);
}

// Deliberately limited stand-in for a future model adapter, not a general parser.
public sealed class ScriptedParser : IIntentParser
{
    public CommandRequest? Parse(string input)
    {
        if (input.Equals("hellp", StringComparison.OrdinalIgnoreCase))
            return new("help", "");
        var search = Regex.Match(input, @"^search\s+(.+)$", RegexOptions.IgnoreCase);
        if (search.Success)
            return new("scry", search.Groups[1].Value.Trim().Trim('"', '\''));
        if (Regex.IsMatch(input, @"^(what|who|where|why|how|when)\b", RegexOptions.IgnoreCase))
            return new("scry", input);
        return null;
    }
}

public sealed class StubLookup : ILookup
{
    public string Lookup(string inquiry) =>
        "[Placeholder only: no canon has been retrieved or generated.]";
}

public sealed class Shell(TextWriter output, IIntentParser? parser, ILookup lookup, ISpeculation? speculation = null,
    Func<string, string, bool, string>? providerConnection = null, Action<string>? researchTrace = null,
    IApocrypha? apocrypha = null, Func<int>? colorRoll = null,
    Func<string, IReadOnlyList<string>, OfflineOraclePacket.Packet>? oraclePreview = null,
    IOracleComposer? oracle = null,
    ScourStore.RecordSession? records = null,
    Func<string, IReadOnlyList<LocalEvidence>, OfflineOraclePacket.Packet>? oracleGraph = null,
    ScourDisplayPolicy? scourPolicy = null, ProvisionalDisplay? provisionalDisplay = null,
    Action<HandoffUpdate>? handoffUpdate = null, Action<string>? editorialTurn = null, bool editorialCli = false,
    Action? editorialExport = null)
{
    private readonly HandoffPresentation handoff = new(output, handoffUpdate);
    private long turnId;
    private HandoffResponseId? streamingResponse;
    private bool headlessExplicit;
    private readonly SessionContext context = new();
    private readonly ColorPolicy color = new(colorRoll);
    private string[] relatedTopics = [];
    private long relatedMenuId;
    private string[] scourChoices = [];
    private long scourMenuId;

    public bool Execute(string input)
    {
        var options = relatedTopics;
        relatedTopics = [];
        var recordOptions = scourChoices;
        scourChoices = [];
        input = input.Trim();
        if (input.Length == 0) return true;
        BeginTurn();
        if (recordOptions.Length > 0 && input.All(c => c is >= '0' and <= '9'))
        {
            if (!int.TryParse(input, out var choice) || choice < 1 || choice > recordOptions.Length)
            {
                output.WriteLine($"Choose a record from 1 to {recordOptions.Length}.");
                return true;
            }
            return Run(new("read", recordOptions[choice - 1]), 0);
        }
        if (!editorialCli && options.Length > 0 && input.Length > 0 && input.All(c => c is >= '0' and <= '9'))
        {
            if (!int.TryParse(input, out var choice) || choice < 1 || choice > options.Length)
            {
                output.WriteLine($"Choose a related topic from 1 to {options.Length}.");
                return true;
            }
            return Run(new("scry", options[choice - 1]), 0, literalInquiry: true);
        }
        var split = -1;
        for (var i = 0; i < input.Length; i++)
            if (char.IsWhiteSpace(input[i])) { split = i; break; }
        var name = (split < 0 ? input : input[..split]).ToLowerInvariant();
        var args = split < 0 ? "" : input[(split + 1)..].Trim();
        if (editorialCli)
        {
            if (name is "scry" or "speculate" or "apocrypha" or "oracle" or "preview-oracle")
            {
                output.WriteLine("This legacy command is retired in the CLI. Use editorial_scry <question> or enter a question.");
                return true;
            }
            if (name is "help" or "scour" or "read" or "exit" or "connect" or "disconnect" or "editorial_scry" or "editorial_turn" or "export")
                return Run(new(name, args), 0);
            return Run(new("editorial_scry", input), 0);
        }
        if (name is "help" or "scry" or "scour" or "read" or "speculate" or "apocrypha" or "oracle" or "exit" or "connect" or "disconnect" or "preview-oracle" or "editorial_turn")
            return Run(new(name, args), 0);

        if (parser is null)
            return Run(new("scry", input), 0, literalInquiry: true);

        Trace(0, $"parse {Quote(input)}");
        CommandRequest? request;
        try
        {
            request = parser.Parse(input);
        }
        catch (ParserUnavailableException e)
        {
            output.WriteLine(e.Message);
            return true;
        }
        if (parser is IParserModelInfo { LastModel: not null } live)
            output.WriteLine($"  [model: {live.LastModel}]");
        if (request is null)
        {
            output.WriteLine("Could not determine a command. Try help.");
            return true;
        }
        // Parser output is untrusted: only explicitly permitted public operations.
        if (request.Name is not ("help" or "scry" or "speculate"))
        {
            output.WriteLine("Could not determine a permitted command. Try help.");
            return true;
        }
        // Inferred speculation uses the original input as data, never as options.
        if (request.Name == "speculate")
            return Run(new("speculate", input), 1, inferredSpeculation: true);
        return Run(request, 1);
    }

    private void BeginTurn()
    {
        context.BeginTurn();
        turnId++;
    }

    // The headless entry point takes inquiry data, never CLI syntax or menu selections.
    internal void ExecuteAction(InquiryActionKind kind, string query)
    {
        relatedTopics = [];
        scourChoices = [];
        BeginTurn();
        if (provisionalDisplay is not null)
            provisionalDisplay.Observer = text =>
            {
                if (streamingResponse is { } id) handoff.Publish(new HandoffUpdate.Fragment(turnId, id, text));
            };
        headlessExplicit = kind != InquiryActionKind.Scry;
        try
        {
            var name = kind switch
            {
                InquiryActionKind.Scry => "scry",
                InquiryActionKind.Oracle => "oracle",
                InquiryActionKind.Speculation => "speculate",
                InquiryActionKind.Apocrypha => "apocrypha",
                InquiryActionKind.Scour => "scour",
                InquiryActionKind.RecordSelection => "read",
                _ => throw new ArgumentOutOfRangeException(nameof(kind))
            };
            Run(new(name, query), 0, literalInquiry: true);
            if (headlessExplicit) handoff.Notify(new HandoffUpdate.Ready(turnId));
        }
        finally
        {
            streamingResponse = null;
            headlessExplicit = false;
            if (provisionalDisplay is not null)
            {
                provisionalDisplay.Observer = null;
                provisionalDisplay.Finish();
            }
        }
    }

    // Only called by the owning session while idle. IDs make stale buttons harmless.
    internal bool TryConsumeRelated(long id, int number, out string title)
    {
        title = "";
        if (id != relatedMenuId || relatedTopics.Length == 0) return false;
        var options = relatedTopics;
        relatedTopics = [];
        if (number < 1 || number > options.Length) return false;
        title = options[number - 1];
        return true;
    }

    internal bool TryConsumeRecord(long menuId, int number, out string id)
    {
        id = "";
        if (menuId != scourMenuId || scourChoices.Length == 0) return false;
        var choices = scourChoices;
        scourChoices = [];
        if (number < 1 || number > choices.Length) return false;
        id = choices[number - 1];
        return true;
    }

    private bool Run(CommandRequest request, int depth, bool inferredSpeculation = false, bool literalInquiry = false,
        bool automatic = false)
    {
        var argument = request.Argument.Trim();
        if (request.Name is "help" or "connect" or "disconnect" or "exit")
            output.WriteLine($"[{request.Name.ToUpperInvariant()}]");
        switch (request.Name)
        {
            case "scour":
                if (records is null)
                {
                    output.WriteLine("Records are unavailable.");
                    if (headlessExplicit) handoff.Notify(new HandoffUpdate.RecordSearchCompleted(turnId,
                        new(turnId, RecordSearchStatus.Unavailable, [], false)));
                    break;
                }
                try
                {
                    var policy = scourPolicy ?? ScourDisplayPolicy.Default;
                    var found = records.Search(argument, policy.RowLimit);
                    var visible = found.Records.Where(item =>
                        SafeRecordText(item.Id, false) && SafeRecordText(item.Name, false) &&
                        SafeRecordText(item.Type, false) && SafeRecordText(item.Sender, false)).ToArray();
                    if (visible.Length != found.Records.Count) output.WriteLine("[unsafe record metadata omitted]");
                    if (visible.Length > 0)
                    {
                        var widths = policy.Columns.Select(column => Math.Max(
                            ScourDisplayPolicy.Heading(column).Length,
                            visible.Max(item => ScourDisplayPolicy.Value(item, column).Length))).ToArray();
                        output.WriteLine((" #  " + string.Join("  ", policy.Columns.Select((column, i) =>
                            ScourDisplayPolicy.Heading(column).PadRight(widths[i])))).TrimEnd());
                        for (var i = 0; i < visible.Length; i++)
                        {
                            var item = visible[i];
                            var cells = string.Join("  ", policy.Columns.Select((column, j) =>
                                ScourDisplayPolicy.Value(item, column).PadRight(widths[j]))).TrimEnd();
                            output.WriteLine($"{i + 1,2}  {cells}" + (item.Locked ? " [encrypted]" : ""));
                        }
                        scourChoices = visible.Select(item => item.Id).ToArray();
                        scourMenuId++;
                        output.WriteLine("Enter a number to read a record.");
                    }
                    output.WriteLine(found.More ? "[more results omitted]" : "[end]");
                    if (headlessExplicit)
                    {
                        var rows = visible.Select(item => new RecordSearchRow(
                            System.Collections.Immutable.ImmutableArray.CreateRange(policy.Columns.Select(column =>
                                new RecordSearchCell(column, ScourDisplayPolicy.Value(item, column)))), item.Locked));
                        handoff.Notify(new HandoffUpdate.RecordSearchCompleted(turnId,
                            new(turnId, RecordSearchStatus.Success, System.Collections.Immutable.ImmutableArray.CreateRange(rows),
                                found.More, visible.Length != found.Records.Count, visible.Length > 0 ? scourMenuId : null)));
                    }
                }
                catch (ArgumentException)
                {
                    output.WriteLine("Invalid scour query.");
                    if (headlessExplicit) handoff.Notify(new HandoffUpdate.RecordSearchCompleted(turnId,
                        new(turnId, RecordSearchStatus.InvalidQuery, [], false)));
                }
                break;
            case "read":
                if (records is null) { output.WriteLine("Records are unavailable."); break; }
                var readArgs = argument.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (readArgs.Length != 1 && !(readArgs.Length == 3 && readArgs[1] == "--decrypt"))
                { output.WriteLine("Usage: read <id> [--decrypt <key>]"); break; }
                var body = records.Open(readArgs[0], readArgs.Length == 3 ? readArgs[2] : null,
                    text => SafeRecordText(text, true));
                if (body is null) output.WriteLine("[unavailable]");
                else
                {
                    output.Write(body);
                    var opened = records.OpenedRecords().First(r => r.Descriptor.Id == readArgs[0]);
                    context.RecordRead(RecordKnowledgeSearch.Evidence(new(opened.Descriptor.Id, opened.Descriptor.Name,
                        opened.Descriptor.Type, opened.Payload)));
                }
                if (headlessExplicit) handoff.Notify(new HandoffUpdate.RecordOutcome(turnId, body));
                break;
            case "help":
                if (argument.Length != 0) { output.WriteLine("Usage: help"); break; }
                output.WriteLine(editorialCli
                    ? "Commands: help, editorial_scry <question>, export, scour <query>, read <id> [--decrypt <key>], connect, disconnect, exit. Ordinary input is an editorial question."
                    : "Commands: help, scour <query>, read <id> [--decrypt <key>], scry [--snippets] [--alias] <inquiry>, scry --help, speculate [question] [--start-label <label>], apocrypha [question] [--start-label <label>], oracle [query], editorial_turn <question>, preview-oracle, connect, exit");
                break;
            case "export":
                if (editorialCli && editorialExport is not null) editorialExport();
                return true;
            case "editorial_scry":
            case "editorial_turn":
                if (argument.Length == 0 || argument.Length > 500 ||
                    argument.Any(c => char.IsControl(c) && c is not '\t'))
                {
                    output.WriteLine(editorialCli ? "Usage: editorial_scry <question>" : "Usage: editorial_turn <question>");
                    break;
                }
                if (editorialTurn is null)
                    output.WriteLine("Editorial turns are unavailable in this host.");
                else
                    editorialTurn(argument);
                break;
            case "oracle":
                void OracleOutcome(string text, bool isError, bool alreadyDisplayed = false,
                    InquiryResponseStatus status = InquiryResponseStatus.Interrupted)
                {
                    if (automatic) handoff.Publish(new HandoffUpdate.OracleOutcome(turnId, text, isError,
                        isError ? status : InquiryResponseStatus.Accepted), alreadyDisplayed);
                    else
                    {
                        if (!alreadyDisplayed) output.WriteLine(text);
                        if (headlessExplicit) handoff.Notify(new HandoffUpdate.OracleOutcome(turnId, text, isError,
                            isError ? status : InquiryResponseStatus.Accepted));
                    }
                }
                if (automatic) handoff.Publish(new HandoffUpdate.OracleStarted(turnId));
                else if (headlessExplicit) handoff.Notify(new HandoffUpdate.OracleStarted(turnId));
                if (!literalInquiry && argument.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(x => x.StartsWith("--", StringComparison.Ordinal)))
                { output.WriteLine("Usage: oracle [query]"); break; }
                if ((oracleGraph is null && oraclePreview is null) || oracle is null) { OracleOutcome("Oracle is unavailable.", true); break; }
                var oracleRejected = false;
                try
                {
                    var query = literalInquiry && argument.Length > 0 ? request.Argument :
                        argument.Length > 0 ? argument.Trim('"', '\'') : context.HasExchanges ? context.LatestQuery : "What is Orr?";
                    if (query.Length > OfflineOraclePacket.MaxQuery) throw new ScryException("Oracle query exceeds 2,000 characters.");
                    var paths = context.SelectedEvidence.SelectMany(items => items).Where(item => !item.IsPrimaryRecord).Select(item => item.Path).OfType<string>().ToArray();
                    var packet = oracleGraph is null ? oraclePreview!(query, paths) :
                        oracleGraph(query, context.SelectedEvidence.SelectMany(items => items).Concat(context.RecentReads).ToArray());
                    if (packet.Status != "ok" || packet.Anchors.Count == 0)
                    { OracleOutcome($"Oracle graph unavailable ({packet.Status}).", true); break; }
                    packet = packet with { Previews = [], PreviewsOmitted = false, TrailReport = null };
                    var oracleHistory = context.RecentExchanges();
                    OracleInput.ValidateHistory(oracleHistory);
                    if (!automatic) output.WriteLine("[ORACLE]");
                    streamingResponse = automatic || headlessExplicit ? HandoffResponseId.Oracle : null;
                    var answer = oracle.Oracle(packet, oracleHistory).Trim();
                    streamingResponse = null;
                    var validOracle = answer.Length is > 0 and <= 3000;
                    var oracleStreamed = provisionalDisplay?.Finish() == true;
                    if (oracleStreamed)
                        output.WriteLine($"  · state=validate valid={(validOracle ? "true" : "false")}");
                    if (!validOracle)
                    {
                        oracleRejected = true;
                        throw new ScryException("The oracle could not produce an acceptable response. Please try again.");
                    }
                    OracleOutcome(answer, false, oracleStreamed);
                    context.RecordExchange("oracle", query, answer);
                    ShowOracleRelatedTopics(query, packet);
                }
                catch (ScryException e)
                {
                    if (provisionalDisplay?.Finish() == true)
                        output.WriteLine("  · state=validate valid=false reason=incomplete");
                    OracleOutcome(e.Message, true, status: oracleRejected ? InquiryResponseStatus.Rejected : InquiryResponseStatus.Interrupted);
                }
                finally { streamingResponse = null; }
                break;
            case "preview-oracle":
                if (argument.Length != 0) { output.WriteLine("Usage: preview-oracle"); break; }
                if (oracleGraph is null) { output.WriteLine("Oracle graph preview is unavailable."); break; }
                output.WriteLine("OFFLINE graph preview; no provider call or answer. Authored graph text may contain sensitive information.");
                try
                {
                    var packet = oracleGraph(context.HasExchanges ? context.LatestQuery : "",
                        context.SelectedEvidence.SelectMany(items => items).Concat(context.RecentReads).ToArray());
                    output.WriteLine(System.Text.Json.JsonSerializer.Serialize(new {
                        packet.Status, packet.AnchorSource,
                        Graph = packet.GraphOnly ?? (object)new { packet.Anchors, packet.Relationships,
                            packet.AnchorsOmitted, packet.RelationshipsOmitted } },
                        new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
                }
                catch (ScryException e) { output.WriteLine(e.Message); }
                break;
            case "connect":
            case "disconnect":
                if (request.Name == "disconnect" || argument.Length != 0)
                    output.WriteLine("Use connect to manage provider settings.");
                else if (providerConnection is null)
                    output.WriteLine("Provider connection management is unavailable.");
                else
                    output.WriteLine(providerConnection("menu", "", false));
                break;
            case "scry":
                if (!literalInquiry && depth == 0 && argument == "--help")
                {
                    output.WriteLine("Usage: scry [--snippets] [--alias] <inquiry>");
                    break;
                }
                var scryOptions = new ScryOptions();
                if (!literalInquiry && depth == 0 &&
                    argument.Length > 0)
                {
                    var tokens = Regex.Matches(argument, "\"[^\"]*\"|'[^']*'|\\S+").Select(m => m.Value).ToArray();
                    if (tokens.Contains("--one-call")) { output.WriteLine("The --one-call option has been retired."); break; }
                    var alias = false;
                    var snippets = false;
                    var invalid = false;
                    var words = new List<string>();
                    foreach (var token in tokens)
                    {
                        if (token == "--alias" && !alias) alias = true;
                        else if (token == "--snippets" && !snippets) snippets = true;
                        else if (token.StartsWith("--", StringComparison.Ordinal) || (words.Count == 0 && token.StartsWith('-'))) invalid = true;
                        else words.Add(token);
                    }
                    if (invalid) { output.WriteLine("Unknown option. Try scry --help."); break; }
                    argument = string.Join(" ", words);
                    scryOptions = new(false, alias, snippets);
                }
                if (!literalInquiry) argument = argument.Trim('"', '\'');
                if (string.IsNullOrWhiteSpace(argument))
                {
                    output.WriteLine("An inquiry is required. Try scry --help.");
                    break;
                }
                string result;
                var scryHeading = false;
                var validationTraced = false;
                void LookupTrace(string detail)
                {
                    ScryStage? reached = detail == "state=search" ? ScryStage.Search :
                        detail.StartsWith("state=select-starts", StringComparison.Ordinal) ? ScryStage.Selection :
                        detail.StartsWith("state=compose", StringComparison.Ordinal) ? ScryStage.Composition :
                        detail.StartsWith("state=validate", StringComparison.Ordinal) ? ScryStage.Validation : null;
                    if (reached.HasValue) handoff.Publish(new HandoffUpdate.StageReached(turnId, reached.Value));
                    if (detail.StartsWith("state=validate", StringComparison.Ordinal))
                    {
                        provisionalDisplay?.EndLine();
                        validationTraced = true;
                    }
                    if (detail == "state=search") output.WriteLine("[DOWSING]");
                    else if (detail.StartsWith("state=select-starts", StringComparison.Ordinal)) output.WriteLine("[AUGURY]");
                    else if (detail.StartsWith("state=compose", StringComparison.Ordinal))
                    {
                        output.WriteLine($"[SCRY] {Quote(argument)}");
                        scryHeading = true;
                    }
                    output.WriteLine($"  · {detail}");
                }
                IReadOnlyList<CompositionEvidence> usedEvidence = [];
                IReadOnlyList<LocalEvidence> usedLocalEvidence = [];
                bool? sufficientEvidence = null;
                var noMatch = false;
                var emptySelection = false;
                var accepted = false;
                var typedOutcome = false;
                IReadOnlyList<SearchHit>? rankedHits = null;
                // Invalid command syntax never reaches this point and is not an attempt.
                context.RecordScryAttempt(false);
                streamingResponse = HandoffResponseId.Scry;
                try
                {
                    if (lookup is ILocalSessionScryLookup localSessionLookup)
                    {
                        var outcome = localSessionLookup.LookupOutcomeLocal(argument, scryOptions, context.RecentExchanges(),
                            scryOptions.OneCall ? context.SelectedEvidence.SelectMany(items => items).ToArray() :
                                context.AuguryEvidence(), LookupTrace, researchTrace);
                        typedOutcome = true;
                        result = outcome.Text;
                        sufficientEvidence = outcome.SufficientEvidence;
                        noMatch = outcome.NoMatch;
                        emptySelection = outcome.EmptySelection;
                        accepted = outcome.Accepted;
                        rankedHits = outcome.RankedHits;
                        usedLocalEvidence = outcome.Evidence.ToArray();
                        usedEvidence = usedLocalEvidence.Select(e => e.Evidence).ToArray();
                    }
                    else if (lookup is ISessionScryLookup sessionLookup)
                    {
                        var recent = context.RecentExchanges();
                        var past = context.PastEvidence();
                        var outcome = sessionLookup.LookupOutcome(argument, scryOptions, recent, past, LookupTrace, researchTrace);
                        typedOutcome = true;
                        result = outcome.Text;
                        sufficientEvidence = outcome.SufficientEvidence;
                        noMatch = outcome.NoMatch;
                        emptySelection = outcome.EmptySelection;
                        accepted = outcome.Accepted;
                        rankedHits = outcome.RankedHits;
                        usedLocalEvidence = outcome.Evidence.ToArray();
                        usedEvidence = usedLocalEvidence.Select(e => e.Evidence).ToArray();
                    }
                    else if (scryOptions.OneCall || scryOptions.Alias || scryOptions.Snippets)
                    {
                        var optionsLookup = lookup as IOptionsScryLookup ?? throw new ScryException("Scry options are unavailable for this knowledge source.");
                        var outcome = optionsLookup.LookupOutcome(argument, scryOptions, LookupTrace, researchTrace);
                        typedOutcome = true;
                        result = outcome.Text;
                        sufficientEvidence = outcome.SufficientEvidence;
                        noMatch = outcome.NoMatch;
                        emptySelection = outcome.EmptySelection;
                        accepted = outcome.Accepted;
                        rankedHits = outcome.RankedHits;
                        usedLocalEvidence = outcome.Evidence.ToArray();
                        usedEvidence = usedLocalEvidence.Select(e => e.Evidence).ToArray();
                    }
                    else if (lookup is IScryOutcomeLookup outcomeLookup)
                    {
                        var outcome = outcomeLookup.LookupOutcome(argument, LookupTrace, researchTrace);
                        typedOutcome = true;
                        result = outcome.Text;
                        sufficientEvidence = outcome.SufficientEvidence;
                        noMatch = outcome.NoMatch;
                        emptySelection = outcome.EmptySelection;
                        accepted = outcome.Accepted;
                        rankedHits = outcome.RankedHits;
                        usedLocalEvidence = outcome.Evidence.ToArray();
                        usedEvidence = usedLocalEvidence.Select(e => e.Evidence).ToArray();
                    }
                    // Legacy adapters cannot explicitly report validation: their captured
                    // evidence or assessment is only an approximation of acceptance.
                    else if (lookup is ILocalEvidenceLookup localLookup)
                    {
                        result = localLookup.LookupLocal(argument, LookupTrace,
                            evidence => { usedLocalEvidence = evidence.ToArray(); usedEvidence = evidence.Select(e => e.Evidence).ToArray(); }, researchTrace);
                        accepted = usedEvidence.Count > 0;
                    }
                    else if (lookup is IAssessedLookup assessed)
                    {
                        var outcome = assessed.LookupWithAssessment(argument, LookupTrace,
                            evidence => usedEvidence = evidence.ToArray(), researchTrace);
                        result = outcome.Text;
                        sufficientEvidence = outcome.SufficientEvidence;
                        noMatch = outcome.NoMatch;
                        accepted = outcome.SufficientEvidence.HasValue;
                    }
                    else
                    {
                        result = lookup is IEvidenceLookup evidenced
                            ? evidenced.Lookup(argument, LookupTrace, evidence => usedEvidence = evidence.ToArray(), researchTrace)
                            : lookup.Lookup(argument);
                        accepted = usedEvidence.Count > 0;
                    }
                }
                catch (ScryException e)
                {
                    var streamedFailure = provisionalDisplay?.Finish() == true;
                    if (streamedFailure && !validationTraced)
                        output.WriteLine("  · state=validate valid=false reason=incomplete");
                    context.RecordTrail(argument, "failure", null, []);
                    handoff.ScryError(turnId, ScryErrorKind.LookupFailed, e.Message);
                    handoff.Publish(new HandoffUpdate.Ready(turnId));
                    break;
                }
                finally { streamingResponse = null; }
                var streamed = provisionalDisplay?.Finish() == true;
                if (streamed && !validationTraced)
                    output.WriteLine($"  · state=validate valid={(typedOutcome && accepted ? "true" : "false")}");
                context.RecordExchange("scry", argument, result);
                context.RecordTrail(argument, noMatch ? "no_match" : emptySelection ? "empty_selection" :
                    accepted ? "validated" : "rejected", accepted ? sufficientEvidence : null,
                    accepted ? (usedLocalEvidence.Count > 0 ? usedLocalEvidence :
                        usedEvidence.Select(e => new LocalEvidence(e, null)).ToArray()) : []);
                if (accepted)
                {
                    context.RecordEvidence(usedLocalEvidence.Count > 0 ? usedLocalEvidence : usedEvidence.Select(e => new LocalEvidence(e, null)).ToArray());
                }
                context.RecordScryAttempt(typedOutcome && accepted && sufficientEvidence == true && !noMatch && !emptySelection &&
                    usedLocalEvidence.Any(e => !e.IsPrimaryRecord && !e.Evidence.IsPrimaryRecord));
                if (!scryHeading) output.WriteLine($"[SCRY] {Quote(argument)}");
                var projectScry = noMatch || emptySelection || (typedOutcome && accepted);
                if (projectScry)
                {
                    handoff.Publish(new HandoffUpdate.Inquiry(turnId, argument));
                    handoff.Publish(new HandoffUpdate.ScryResult(turnId, result), streamed && typedOutcome && accepted);
                }
                else if (typedOutcome)
                {
                    handoff.ScryError(turnId, ScryErrorKind.Rejected, result);
                }
                else
                {
                    output.WriteLine();
                    output.WriteLine(result);
                    output.WriteLine();
                }
                if (noMatch || emptySelection)
                {
                    handoff.Publish(new HandoffUpdate.Fallback(turnId, noMatch ? FallbackReason.NoMatch : FallbackReason.EmptySelection));
                    color.AutomaticOracleInvoked();
                    Run(new("oracle", argument), depth + 1, literalInquiry: true, automatic: true);
                    handoff.Publish(new HandoffUpdate.Ready(turnId));
                    break;
                }
                var projectedWholeTurn = projectScry || typedOutcome;
                if (color.Enter(accepted))
                {
                    CompositionEvidence[]? selected = null;
                    ScryException? selectionError = null;
                    if (context.LatestScryQualifies && apocrypha is not null)
                    {
                        try { selected = SelectApocryphaTriggerEvidence(); }
                        catch (ScryException e) { selectionError = e; }
                    }
                    var sufficiency = sufficientEvidence.HasValue ? (sufficientEvidence.Value ? "true" : "false") : "unavailable";
                    var evidenceCount = selectionError is not null ? "error" : selected is null ? "unavailable" : selected.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    output.WriteLine($"  · state=color speculation={color.SpeculationChance}% apocrypha={color.ApocryphaChance}% sufficient={sufficiency} apocrypha-evidence={evidenceCount}");
                    if (color.CheckSpeculation(noMatch, sufficientEvidence))
                    {
                        Run(new("speculate", ""), depth + 1, automatic: true);
                    }
                    if (selectionError is not null)
                    {
                        handoff.Publish(new HandoffUpdate.Diagnostic(turnId, InquiryDiagnosticKind.ApocryphaRelationshipFailure),
                            cliMessage: selectionError.Message);
                    }
                    else if (selected is not null && color.CheckApocrypha(selected.Length))
                    {
                        Run(new("apocrypha", ""), depth + 1, automatic: true);
                    }
                }
                if (accepted && rankedHits is not null)
                    ShowRelatedTopics(rankedHits, usedLocalEvidence);
                if (projectedWholeTurn) handoff.Publish(new HandoffUpdate.Ready(turnId));
                break;
            case "apocrypha":
            case "speculate":
                var question = argument;
                var newSearch = false;
                string? startLabel = null;
                if (!literalInquiry && !inferredSpeculation && Regex.Matches(argument, "\"[^\"]*\"|'[^']*'|\\S+")
                    .Any(m => m.Value == "--new-search"))
                {
                    output.WriteLine($"[{request.Name.ToUpperInvariant()}] (explicit)");
                    output.WriteLine("The --new-search option has been retired.");
                    break;
                }
                if (!literalInquiry && !inferredSpeculation && !TrySpeculationArguments(argument, out question, out newSearch, out startLabel))
                {
                    output.WriteLine($"[{request.Name.ToUpperInvariant()}] (explicit)");
                    output.WriteLine($"Usage: {request.Name} [question] [--start-label <label>].");
                    break;
                }
                var origin = automatic ? "automatic" : inferredSpeculation ? "inferred" : "explicit";
                var creativeId = request.Name == "speculate" ? HandoffResponseId.Speculation : HandoffResponseId.Apocrypha;
                if (automatic) handoff.Publish(new HandoffUpdate.CreativeStarted(turnId, creativeId));
                else if (headlessExplicit) handoff.Notify(new HandoffUpdate.CreativeStarted(turnId, creativeId));
                output.WriteLine($"[{request.Name.ToUpperInvariant()}] ({origin})" +
                    (question.Length == 0 ? "" : $" {Quote(question)}"));
                if (!context.HasExchanges && question.Length == 0)
                {
                    output.WriteLine("No active inquiry. Scry a subject or provide a question first.");
                    if (automatic) handoff.Publish(new HandoffUpdate.CreativeOutcome(turnId, creativeId, null));
                    else if (headlessExplicit) handoff.Notify(new HandoffUpdate.CreativeOutcome(turnId, creativeId, null));
                    break;
                }
                if (request.Name == "speculate" ? speculation is null : apocrypha is null)
                {
                    output.WriteLine(request.Name == "speculate" ? "Speculation is unavailable." : "Apocrypha is unavailable.");
                    if (automatic) handoff.Publish(new HandoffUpdate.CreativeOutcome(turnId, creativeId, null));
                    else if (headlessExplicit) handoff.Notify(new HandoffUpdate.CreativeOutcome(turnId, creativeId, null));
                    break;
                }
                try
                {
                    var recent = context.RecentExchanges();
                    var past = context.SpeculationEvidence();
                    if (request.Name == "apocrypha")
                    {
                        past = SelectApocryphaEvidence();
                    }
                    var query = question.Length == 0 ? context.LatestQuery : question;
                    provisionalDisplay?.BeginCreative(startLabel);
                    streamingResponse = automatic || headlessExplicit ? creativeId : null;
                    var hypothesis = request.Name == "speculate"
                        ? speculation!.Speculate(query, recent, past, newSearch, startLabel)
                        : apocrypha is Apocrypha bounded
                            ? bounded.Generate(query, recent, past, newSearch, startLabel, message => output.WriteLine($"  · {message}"))
                            : apocrypha!.Generate(query, recent, past, newSearch, startLabel);
                    streamingResponse = null;
                    var presented = startLabel is null ? hypothesis : $"{startLabel} {hypothesis}";
                    var creativeStreamed = provisionalDisplay?.Finish() == true;
                    if (creativeStreamed)
                        output.WriteLine("  · state=validate valid=true");
                    else if (!automatic)
                    {
                        output.WriteLine();
                        output.WriteLine(presented);
                        output.WriteLine();
                    }
                    context.RecordExchange(request.Name, query, presented);
                    if (automatic) handoff.Publish(new HandoffUpdate.CreativeOutcome(turnId, creativeId, presented), creativeStreamed);
                    else if (headlessExplicit) handoff.Notify(new HandoffUpdate.CreativeOutcome(turnId, creativeId, presented));
                    if (request.Name == "speculate")
                    {
                        color.SpeculationSucceeded();
                    }
                    else color.ApocryphaSucceeded();
                }
                catch (ScryException e)
                {
                    if (provisionalDisplay?.Finish() == true)
                        output.WriteLine(e is CreativeValidationException
                            ? "  · state=validate valid=false"
                            : "  · state=validate valid=false reason=incomplete");
                    output.WriteLine(e.Message);
                    if (automatic) handoff.Publish(new HandoffUpdate.CreativeOutcome(turnId, creativeId, null,
                        e is CreativeValidationException ? InquiryResponseStatus.Rejected : InquiryResponseStatus.Interrupted));
                    else if (headlessExplicit) handoff.Notify(new HandoffUpdate.CreativeOutcome(turnId, creativeId, null,
                        e is CreativeValidationException ? InquiryResponseStatus.Rejected : InquiryResponseStatus.Interrupted));
                }
                finally { streamingResponse = null; }
                break;
            case "exit":
                if (argument.Length != 0) { output.WriteLine("Usage: exit"); break; }
                return false;
        }
        return true;
    }

    private void Trace(int depth, string command) =>
        output.WriteLine($"{new string(' ', depth * 2)}· {command}");

    private void ShowRelatedTopics(IReadOnlyList<SearchHit> ranked, IReadOnlyList<LocalEvidence> evidence)
        => ShowRelatedTopics(ranked, evidence.Select(e => e.Path).OfType<string>());

    private void ShowOracleRelatedTopics(string query, OfflineOraclePacket.Packet packet)
    {
        try
        {
            if (lookup is not ILocalRankedSearch search || lookup is not IEvidenceRelationships) return;
            var anchors = (packet.TrailReport is null ? packet.AnchorPaths.Keys : packet.TrailReport.AnchorPaths).ToArray();
            if (anchors.Length == 0) return;
            ShowRelatedTopics(search.SearchRanked(query), anchors);
        }
        catch (Exception)
        {
            // An optional local search must not invalidate a completed oracle.
            relatedTopics = [];
        }
    }

    private void ShowRelatedTopics(IReadOnlyList<SearchHit> ranked, IEnumerable<string> anchorPaths)
    {
        try
        {
            if (lookup is not IEvidenceRelationships graph) return;
            var anchors = anchorPaths.ToHashSet(StringComparer.Ordinal);
            if (anchors.Count == 0) return;
            var candidates = ranked.Where(h => !h.Section.IsPrimaryRecord && !anchors.Contains(h.Section.Path)).ToArray();
            var paths = candidates.Select(h => h.Section.Path).Distinct(StringComparer.Ordinal).ToArray();
            if (paths.Length == 0) return;
            var related = graph.RelatedPaths(anchors, paths);
            relatedTopics = candidates.Where(h => related.Contains(h.Section.Path))
                .Select(h => h.Section.Title)
                .Where(title => !string.IsNullOrWhiteSpace(title) && !title.Any(char.IsControl))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToArray();
        }
        catch (Exception)
        {
            // Suggestions are optional and must never invalidate a completed response.
            relatedTopics = [];
        }
        if (relatedTopics.Length == 0) return;
        output.WriteLine("[RELATED TOPICS]");
        for (var i = 0; i < relatedTopics.Length; i++)
            output.WriteLine($"  {i + 1}. {relatedTopics[i]}");
        relatedMenuId++;
        handoff.Notify(new HandoffUpdate.RelatedOffered(turnId, relatedMenuId,
            System.Collections.Immutable.ImmutableArray.CreateRange(relatedTopics)));
    }

    private CompositionEvidence[] SelectApocryphaEvidence()
    {
        var validatedEvidence = context.SelectedEvidence;
        if (!context.LatestScryQualifies || validatedEvidence.Count == 0)
            throw new ScryException("Apocrypha requires a validated, sufficient latest scry with knowledge evidence.");
        var latest = validatedEvidence[^1].Where(item => !item.IsPrimaryRecord && !item.Evidence.IsPrimaryRecord).ToArray();
        if (latest.Length == 0)
            throw new ScryException("Apocrypha requires a validated, sufficient latest scry with knowledge evidence.");
        try
        {
            var anchors = latest.Select(item => item.Path).OfType<string>().ToHashSet(StringComparer.Ordinal);
            if (anchors.Count == 0 || latest.Any(item => item.Path is null) || lookup is not IApocryphaNeighbors neighbors)
                throw new ScryException("Apocrypha neighbor retrieval is unavailable.");
            var selected = latest.GroupBy(item => item.Path!, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .SelectMany(group => group.Select(item => item.Evidence with { Aliases = null }).Distinct()).ToList();
            var seen = new HashSet<string>(anchors, StringComparer.Ordinal);
            var fetched = neighbors.FetchNeighbors(anchors);
            if (fetched.Omitted > 0)
                output.WriteLine($"  · state=apocrypha neighbors-omitted={fetched.Omitted}");
            foreach (var item in fetched.Items)
                if (item.Path is not null && seen.Add(item.Path) && !item.IsPrimaryRecord && !item.Evidence.IsPrimaryRecord)
                    selected.Add(item.Evidence with { Aliases = null });
            return selected.ToArray();
        }
        catch (Exception)
        {
            throw new ScryException("Apocrypha could not check evidence relationships.");
        }
    }

    private CompositionEvidence[] SelectApocryphaTriggerEvidence()
    {
        var groups = context.SelectedEvidence;
        if (!context.LatestScryQualifies || groups.Count == 0)
            throw new ScryException("Apocrypha requires a validated, sufficient latest scry with knowledge evidence.");
        var latest = groups[^1].Where(item => !item.IsPrimaryRecord && !item.Evidence.IsPrimaryRecord).ToArray();
        if (latest.Length == 0)
            throw new ScryException("Apocrypha requires a validated, sufficient latest scry with knowledge evidence.");
        try
        {
            var anchors = latest.Select(item => item.Path).OfType<string>().ToHashSet(StringComparer.Ordinal);
            var earlier = groups.Take(groups.Count - 1).SelectMany(items => items)
                .Where(item => !item.IsPrimaryRecord && !item.Evidence.IsPrimaryRecord).ToArray();
            var candidates = earlier.Select(item => item.Path).OfType<string>().Where(path => !anchors.Contains(path)).Distinct(StringComparer.Ordinal).ToArray();
            var related = lookup is IEvidenceRelationships graph && anchors.Count > 0 && candidates.Length > 0
                ? graph.RelatedPaths(anchors, candidates) : new HashSet<string>(StringComparer.Ordinal);
            return earlier.Where(item => item.Path is not null && (anchors.Contains(item.Path) || related.Contains(item.Path)))
                .Concat(latest).Select(item => item.Evidence).Distinct().ToArray();
        }
        catch (Exception) { throw new ScryException("Apocrypha could not check evidence relationships."); }
    }

    private static string Quote(string value) => $"\"{value.Replace("\"", "\\\"")}\"";

    private static bool SafeRecordText(string text, bool allowLf)
    {
        try { _ = new System.Text.UTF8Encoding(false, true).GetByteCount(text); }
        catch (System.Text.EncoderFallbackException) { return false; }
        if (allowLf)
            for (var i = 0; i < text.Length; i++)
                if (text[i] == '\r' && (i + 1 == text.Length || text[i + 1] != '\n')) return false;
        foreach (var rune in text.EnumerateRunes())
        {
            if (allowLf && rune.Value == '\n') continue;
            if (allowLf && rune.Value == '\r') continue; // Only CRLF passed the check above.
            var category = System.Text.Rune.GetUnicodeCategory(rune);
            if (category is System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format
                or System.Globalization.UnicodeCategory.LineSeparator or System.Globalization.UnicodeCategory.ParagraphSeparator
                or System.Globalization.UnicodeCategory.Surrogate) return false;
        }
        return true;
    }

    private static bool TrySpeculationArguments(string argument, out string question, out bool newSearch, out string? startLabel)
    {
        newSearch = false;
        startLabel = null;
        var parts = new List<string>();
        var matches = Regex.Matches(argument, """("[^"]*"|'[^']*'|\S+)""");
        for (var i = 0; i < matches.Count; i++)
        {
            var token = matches[i].Value;
            if (token.StartsWith('"') || token.StartsWith('\''))
            {
                if (token.Length < 2 || token[^1] != token[0]) { question = ""; return false; }
                parts.Add(token[1..^1]);
            }
            else if (token == "--start-label" && startLabel is null)
            {
                if (++i >= matches.Count) { question = ""; return false; }
                var label = matches[i].Value;
                if (label.StartsWith('"') || label.StartsWith('\''))
                {
                    if (label.Length < 2 || label[^1] != label[0]) { question = ""; return false; }
                    label = label[1..^1];
                }
                else if (label.StartsWith("--")) { question = ""; return false; }
                if (string.IsNullOrWhiteSpace(label) || label.Any(char.IsControl)) { question = ""; return false; }
                startLabel = label.Trim();
            }
            else if (token.StartsWith("--")) { question = ""; return false; }
            else parts.Add(token);
        }
        question = string.Join(" ", parts).Trim();
        return true;
    }
}
