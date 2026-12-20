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
    Func<IReadOnlyList<OracleTrailPreview.ScryRecord>, bool, OracleTrailPreview.Result>? trailPreview = null,
    Func<OfflineOraclePacket.Packet, OfflineOraclePacket.Packet>? improvePreview = null,
    ScourStore.RecordSession? records = null,
    Func<string, IReadOnlyList<LocalEvidence>, OfflineOraclePacket.Packet>? oracleGraph = null,
    ScourDisplayPolicy? scourPolicy = null, ProvisionalDisplay? provisionalDisplay = null,
    IAnswerCoverageObserver? answerCoverageObserver = null)
{
    private readonly SessionContext context = new();
    private readonly ColorPolicy color = new(colorRoll);
    private string[] relatedTopics = [];
    private string[] scourChoices = [];

    public bool Execute(string input)
    {
        var options = relatedTopics;
        relatedTopics = [];
        var recordOptions = scourChoices;
        scourChoices = [];
        input = input.Trim();
        if (input.Length == 0) return true;
        context.BeginTurn();
        if (recordOptions.Length > 0 && input.All(c => c is >= '0' and <= '9'))
        {
            if (!int.TryParse(input, out var choice) || choice < 1 || choice > recordOptions.Length)
            {
                output.WriteLine($"Choose a record from 1 to {recordOptions.Length}.");
                return true;
            }
            return Run(new("read", recordOptions[choice - 1]), 0);
        }
        if (options.Length > 0 && input.Length > 0 && input.All(c => c is >= '0' and <= '9'))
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
        if (name is "help" or "scry" or "scour" or "read" or "speculate" or "apocrypha" or "oracle" or "exit" or "connect" or "disconnect" or "preview-oracle")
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

    private bool Run(CommandRequest request, int depth, bool inferredSpeculation = false, bool literalInquiry = false,
        bool automatic = false)
    {
        var argument = request.Argument.Trim();
        if (request.Name is "help" or "connect" or "disconnect" or "exit")
            output.WriteLine($"[{request.Name.ToUpperInvariant()}]");
        switch (request.Name)
        {
            case "scour":
                if (records is null) { output.WriteLine("Records are unavailable."); break; }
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
                        output.WriteLine("Enter a number to read a record.");
                    }
                    output.WriteLine(found.More ? "[more results omitted]" : "[end]");
                }
                catch (ArgumentException) { output.WriteLine("Invalid scour query."); }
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
                break;
            case "help":
                if (argument.Length != 0) { output.WriteLine("Usage: help"); break; }
                output.WriteLine("Commands: help, scour <query>, read <id> [--decrypt <key>], scry [--snippets] [--alias] <inquiry>, scry --help, speculate [question] [--start-label <label>], apocrypha [question] [--start-label <label>], oracle [query], preview-oracle, connect, exit");
                break;
            case "oracle":
                if (automatic) output.WriteLine("[ORACLE] (automatic)");
                if (!literalInquiry && argument.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(x => x.StartsWith("--", StringComparison.Ordinal)))
                { output.WriteLine("Usage: oracle [query]"); break; }
                if ((oracleGraph is null && oraclePreview is null) || oracle is null) { output.WriteLine("Oracle is unavailable."); break; }
                try
                {
                    var query = literalInquiry ? request.Argument : argument.Length > 0 ? argument.Trim('"', '\'') : context.HasExchanges ? context.LatestQuery : "What is Orr?";
                    if (query.Length > OfflineOraclePacket.MaxQuery) throw new ScryException("Oracle query exceeds 2,000 characters.");
                    var paths = context.SelectedEvidence.SelectMany(items => items).Where(item => !item.IsPrimaryRecord).Select(item => item.Path).OfType<string>().ToArray();
                    var packet = oracleGraph is null ? oraclePreview!(query, paths) :
                        oracleGraph(query, context.SelectedEvidence.SelectMany(items => items).Concat(context.RecentReads).ToArray());
                    if (packet.Status != "ok" || packet.Anchors.Count == 0)
                    { output.WriteLine($"Oracle graph unavailable ({packet.Status})."); break; }
                    packet = packet with { Previews = [], PreviewsOmitted = false, TrailReport = null };
                    if (!automatic) output.WriteLine("[ORACLE]");
                    var answer = oracle.Oracle(packet).Trim();
                    var validOracle = answer.Length is > 0 and <= 3000;
                    var oracleStreamed = provisionalDisplay?.Finish() == true;
                    if (oracleStreamed)
                        output.WriteLine($"  · state=validate valid={(validOracle ? "true" : "false")}");
                    if (!validOracle)
                        throw new ScryException("The oracle could not produce an acceptable response. Please try again.");
                    if (!oracleStreamed) output.WriteLine(answer);
                    context.RecordExchange("oracle", query, answer);
                    ShowOracleRelatedTopics(query, packet);
                }
                catch (ScryException e)
                {
                    if (provisionalDisplay?.Finish() == true)
                        output.WriteLine("  · state=validate valid=false reason=incomplete");
                    output.WriteLine(e.Message);
                }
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
                    output.WriteLine(e.Message);
                    break;
                }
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
                if (!streamed || !typedOutcome || !accepted)
                {
                    output.WriteLine();
                    output.WriteLine(result);
                    output.WriteLine();
                }
                else output.WriteLine();
                if (typedOutcome && accepted && !noMatch && !emptySelection && answerCoverageObserver is not null)
                {
                    try
                    {
                        var observation = answerCoverageObserver.Observe(argument, result);
                        if (observation is not ("sufficient" or "insufficient" or "indeterminate"))
                            throw new InvalidOperationException();
                        output.WriteLine($"  · answer-coverage observation={observation}");
                    }
                    catch (Exception)
                    {
                        output.WriteLine("  · answer-coverage observation failed.");
                    }
                }
                if (noMatch || emptySelection)
                {
                    color.AutomaticOracleInvoked();
                    Run(new("oracle", argument), depth + 1, literalInquiry: true, automatic: true);
                    break;
                }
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
                        Run(new("speculate", ""), depth + 1, automatic: true);
                    if (selectionError is not null) output.WriteLine(selectionError.Message);
                    else if (selected is not null && color.CheckApocrypha(selected.Length))
                        Run(new("apocrypha", ""), depth + 1, automatic: true);
                }
                if (accepted && rankedHits is not null)
                    ShowRelatedTopics(rankedHits, usedLocalEvidence);
                break;
            case "apocrypha":
            case "speculate":
                var question = argument;
                var newSearch = false;
                string? startLabel = null;
                if (!inferredSpeculation && Regex.Matches(argument, "\"[^\"]*\"|'[^']*'|\\S+")
                    .Any(m => m.Value == "--new-search"))
                {
                    output.WriteLine($"[{request.Name.ToUpperInvariant()}] (explicit)");
                    output.WriteLine("The --new-search option has been retired.");
                    break;
                }
                if (!inferredSpeculation && !TrySpeculationArguments(argument, out question, out newSearch, out startLabel))
                {
                    output.WriteLine($"[{request.Name.ToUpperInvariant()}] (explicit)");
                    output.WriteLine($"Usage: {request.Name} [question] [--start-label <label>].");
                    break;
                }
                var origin = automatic ? "automatic" : inferredSpeculation ? "inferred" : "explicit";
                output.WriteLine($"[{request.Name.ToUpperInvariant()}] ({origin})" +
                    (question.Length == 0 ? "" : $" {Quote(question)}"));
                if (!context.HasExchanges && question.Length == 0)
                {
                    output.WriteLine("No active inquiry. Scry a subject or provide a question first.");
                    break;
                }
                if (request.Name == "speculate" ? speculation is null : apocrypha is null)
                {
                    output.WriteLine(request.Name == "speculate" ? "Speculation is unavailable." : "Apocrypha is unavailable.");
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
                    var hypothesis = request.Name == "speculate"
                        ? speculation!.Speculate(query, recent, past, newSearch, startLabel)
                        : apocrypha is Apocrypha bounded
                            ? bounded.Generate(query, recent, past, newSearch, startLabel, message => output.WriteLine($"  · {message}"))
                            : apocrypha!.Generate(query, recent, past, newSearch, startLabel);
                    var presented = startLabel is null ? hypothesis : $"{startLabel} {hypothesis}";
                    var creativeStreamed = provisionalDisplay?.Finish() == true;
                    if (creativeStreamed)
                        output.WriteLine("  · state=validate valid=true");
                    else
                    {
                        output.WriteLine();
                        output.WriteLine(presented);
                        output.WriteLine();
                    }
                    context.RecordExchange(request.Name, query, presented);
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
                }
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
