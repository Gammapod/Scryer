using System.Text.RegularExpressions;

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
    Func<IReadOnlyList<SqliteKnowledgePackage.DiscoveryRequirement>>? discoveryRequirements = null,
    HashSet<string>? sessionUnlocked = null, Dictionary<string, string>? sessionSelectedArticles = null)
{
    private readonly SessionContext context = new();
    private readonly ColorPolicy color = new(colorRoll);
    private readonly HashSet<string> encountered = new(StringComparer.Ordinal);
    private readonly HashSet<string> unlocked = sessionUnlocked ?? new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> selectedArticles = sessionSelectedArticles ?? new(StringComparer.Ordinal);
    private string[] relatedTopics = [];

    public bool Execute(string input)
    {
        var options = relatedTopics;
        relatedTopics = [];
        input = input.Trim();
        if (options.Length > 0 && input.Length > 0 && input.All(c => c is >= '0' and <= '9'))
        {
            if (!int.TryParse(input, out var choice) || choice < 1 || choice > options.Length)
            {
                output.WriteLine($"Choose a related topic from 1 to {options.Length}.");
                return true;
            }
            return Run(new("scry", options[choice - 1]), 0, literalInquiry: true);
        }
        if (input.Length == 0) return true;
        var split = input.IndexOf(' ');
        var name = (split < 0 ? input : input[..split]).ToLowerInvariant();
        var args = split < 0 ? "" : input[(split + 1)..].Trim();
        if (name is "help" or "scry" or "speculate" or "apocrypha" or "oracle" or "exit" or "connect" or "disconnect" or "preview-oracle" or "discover" or "research")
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
        CompositionEvidence[]? selectedApocrypha = null, bool automatic = false)
    {
        var argument = request.Argument.Trim();
        if (request.Name is "help" or "connect" or "disconnect" or "exit")
            output.WriteLine($"[{request.Name.ToUpperInvariant()}]");
        switch (request.Name)
        {
            case "help":
                if (argument.Length != 0) { output.WriteLine("Usage: help"); break; }
                output.WriteLine("Commands: help, scry [--one-call|--snippets] [--alias] <inquiry>, research, scry --help, speculate [question] [--new-search] [--start-label <label>], apocrypha [question] [--new-search] [--start-label <label>], oracle [query], preview-oracle, discover, connect <openrouter|chatgpt>, disconnect <openrouter|chatgpt> [--forget], exit");
                break;
            case "research":
                if (argument.Length != 0) { output.WriteLine("Usage: research"); break; }
                output.WriteLine("[RESEARCH] Selected evidence articles:");
                foreach (var item in selectedArticles)
                    output.WriteLine($"  · {System.Text.Json.JsonSerializer.Serialize(item.Value)} ({System.Text.Json.JsonSerializer.Serialize(item.Key)})");
                if (selectedArticles.Count == 0) output.WriteLine("  (none)");
                output.WriteLine("Unlisted articles unlocked (not necessarily selected):");
                try
                {
                    if (discoveryRequirements is null) { output.WriteLine("  (unavailable)"); break; }
                    var items = discoveryRequirements().Where(r => unlocked.Contains(r.Path)).ToArray();
                    foreach (var item in items) output.WriteLine($"  · {System.Text.Json.JsonSerializer.Serialize(item.Id)}");
                    if (items.Length == 0) output.WriteLine("  (none)");
                }
                catch (ScryException e) { output.WriteLine(e.Message); }
                break;
            case "discover":
                if (argument.Length != 0) { output.WriteLine("Usage: discover"); break; }
                output.WriteLine("[DISCOVER] local session status; article IDs may reveal setting information");
                try
                {
                    if (discoveryRequirements is null) { output.WriteLine("Discovery is unavailable."); break; }
                    foreach (var item in discoveryRequirements())
                        output.WriteLine($"  · {System.Text.Json.JsonSerializer.Serialize(item.Id)}: " +
                            (unlocked.Contains(item.Path) ? "unlocked" : !item.Valid || item.Prerequisites.Count == 0 ? "invalid" :
                            $"locked ({item.Prerequisites.Count(encountered.Contains)}/{item.Prerequisites.Count})"));
                }
                catch (ScryException e) { output.WriteLine(e.Message); }
                break;
            case "oracle":
                if (automatic) output.WriteLine("[ORACLE] (automatic)");
                if (!literalInquiry && argument.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(x => x.StartsWith("--", StringComparison.Ordinal)))
                { output.WriteLine("Usage: oracle [query]"); break; }
                if (oraclePreview is null || oracle is null) { output.WriteLine("Oracle is unavailable."); break; }
                try
                {
                    var query = literalInquiry ? request.Argument : argument.Length > 0 ? argument.Trim('"', '\'') : context.HasExchanges ? context.LatestQuery : "What is Orr?";
                    if (query.Length > OfflineOraclePacket.MaxQuery) throw new ScryException("Oracle query exceeds 2,000 characters.");
                    var paths = context.SelectedEvidence.SelectMany(items => items).Select(item => item.Path).OfType<string>().ToArray();
                    var packet = OfflineOraclePacket.AddPreviews(oraclePreview(query, paths), context.SelectedEvidence.SelectMany(items => items).ToArray());
                    if (improvePreview is not null) packet = improvePreview(packet);
                    if (trailPreview is not null) packet = packet with { TrailReport = trailPreview(context.Trail, context.TrailOmitted) };
                    if (packet.Status != "ok" || packet.Anchors.Count == 0)
                    { output.WriteLine($"Oracle graph unavailable ({packet.Status})."); break; }
                    if (packet.TrailReport is { Status: not "ok" } report)
                    { output.WriteLine($"Oracle graph unavailable ({report.Status})."); break; }
                    var streamedOracle = false;
                    var oracleText = new System.Text.StringBuilder();
                    if (!automatic) output.WriteLine("[ORACLE]");
                    CompositionStreaming.Sink = text => {
                        if (!streamedOracle) { output.WriteLine(); streamedOracle = true; }
                        oracleText.Append(text); output.Write(text); output.Flush();
                    };
                    string answer;
                    try { answer = oracle.Oracle(packet).Trim(); }
                    finally { CompositionStreaming.Sink = null; if (streamedOracle) output.WriteLine(); }
                    if (answer.Length == 0 || answer.Length > 3000)
                        throw new ScryException("The oracle could not produce an acceptable response. Please try again.");
                    if (!streamedOracle || oracleText.ToString().Trim() != answer) output.WriteLine(answer);
                    context.RecordExchange("oracle", query, answer);
                    ShowOracleRelatedTopics(query, packet);
                }
                catch (ScryException e) { output.WriteLine(e.Message); }
                break;
            case "preview-oracle":
                if (argument.Length != 0) { output.WriteLine("Usage: preview-oracle"); break; }
                if (oraclePreview is null) { output.WriteLine("Oracle preview is unavailable."); break; }
                output.WriteLine("WARNING: OFFLINE preview exposes recent queries, source excerpts and compiled graph identities and relationships; review before sharing. No provider call or answer.");
                try
                {
                    var paths = context.SelectedEvidence.SelectMany(items => items).Select(item => item.Path).OfType<string>().ToArray();
                    var packet = OfflineOraclePacket.AddPreviews(oraclePreview(context.HasExchanges ? context.LatestQuery : "", paths), context.SelectedEvidence.SelectMany(items => items).ToArray());
                    if (improvePreview is not null) packet = improvePreview(packet);
                    if (trailPreview is not null)
                        output.WriteLine(System.Text.Json.JsonSerializer.Serialize(OracleTrailPreview.Display(trailPreview(context.Trail, context.TrailOmitted), packet),
                            new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
                    else output.WriteLine(System.Text.Json.JsonSerializer.Serialize(packet));
                }
                catch (ScryException e) { output.WriteLine(e.Message); }
                break;
            case "connect":
            case "disconnect":
                var connectionArgs = argument.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (connectionArgs.Length is < 1 or > 2 ||
                    connectionArgs[0] is not ("openrouter" or "chatgpt") ||
                    (connectionArgs.Length == 2 && (request.Name != "disconnect" || connectionArgs[1] != "--forget")))
                    output.WriteLine($"Usage: {request.Name} <openrouter|chatgpt>" + (request.Name == "disconnect" ? " [--forget]" : ""));
                else if (providerConnection is null)
                    output.WriteLine("Provider connection management is unavailable.");
                else
                {
                    if (request.Name == "connect") output.WriteLine("Connecting to Aethernet...");
                    output.WriteLine(providerConnection(request.Name, connectionArgs[0], connectionArgs.Length == 2));
                }
                break;
            case "scry":
                if (!literalInquiry && depth == 0 && argument == "--help")
                {
                    output.WriteLine("Usage: scry [--one-call|--snippets] [--alias] <inquiry>");
                    break;
                }
                var scryOptions = new ScryOptions();
                if (!literalInquiry && depth == 0 &&
                    argument.Length > 0)
                {
                    var tokens = Regex.Matches(argument, "\"[^\"]*\"|'[^']*'|\\S+").Select(m => m.Value).ToArray();
                    var one = false;
                    var alias = false;
                    var snippets = false;
                    var invalid = false;
                    var words = new List<string>();
                    foreach (var token in tokens)
                    {
                        if (token == "--one-call" && !one) one = true;
                        else if (token == "--alias" && !alias) alias = true;
                        else if (token == "--snippets" && !snippets) snippets = true;
                        else if (token.StartsWith("--", StringComparison.Ordinal) || (words.Count == 0 && token.StartsWith('-'))) invalid = true;
                        else words.Add(token);
                    }
                    if (invalid) { output.WriteLine("Unknown option. Try scry --help."); break; }
                    if (one && snippets) { output.WriteLine("--snippets cannot be combined with --one-call: one-call has no selection."); break; }
                    argument = string.Join(" ", words);
                    scryOptions = new(one, alias, snippets);
                }
                if (!literalInquiry) argument = argument.Trim('"', '\'');
                if (string.IsNullOrWhiteSpace(argument))
                {
                    output.WriteLine("An inquiry is required. Try scry --help.");
                    break;
                }
                string result;
                var scryHeading = false;
                var streamedScry = false;
                var scryText = new System.Text.StringBuilder();
                var streamingLine = false;
                void LookupTrace(string detail)
                {
                    if (streamingLine) { output.WriteLine(); streamingLine = false; }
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
                var explicitlyValidated = false;
                IReadOnlyList<SearchHit>? rankedHits = null;
                try
                {
                    CompositionStreaming.Sink = text => {
                        if (!streamedScry) { output.WriteLine(); streamedScry = true; }
                        streamingLine = true; scryText.Append(text); output.Write(text); output.Flush();
                    };
                    if (lookup is ISessionScryLookup sessionLookup)
                    {
                        var recent = context.RecentExchanges();
                        var past = PastEvidence();
                        var outcome = sessionLookup.LookupOutcome(argument, scryOptions, recent, past, LookupTrace, researchTrace);
                        result = outcome.Text;
                        sufficientEvidence = outcome.SufficientEvidence;
                        noMatch = outcome.NoMatch;
                        emptySelection = outcome.EmptySelection;
                        accepted = outcome.Accepted;
                        explicitlyValidated = outcome.Accepted;
                        rankedHits = outcome.RankedHits;
                        usedLocalEvidence = outcome.Evidence.ToArray();
                        usedEvidence = usedLocalEvidence.Select(e => e.Evidence).ToArray();
                    }
                    else if (scryOptions.OneCall || scryOptions.Alias || scryOptions.Snippets)
                    {
                        var optionsLookup = lookup as IOptionsScryLookup ?? throw new ScryException("Scry options are unavailable for this knowledge source.");
                        var outcome = optionsLookup.LookupOutcome(argument, scryOptions, LookupTrace, researchTrace);
                        result = outcome.Text;
                        sufficientEvidence = outcome.SufficientEvidence;
                        noMatch = outcome.NoMatch;
                        emptySelection = outcome.EmptySelection;
                        accepted = outcome.Accepted;
                        explicitlyValidated = outcome.Accepted;
                        rankedHits = outcome.RankedHits;
                        usedLocalEvidence = outcome.Evidence.ToArray();
                        usedEvidence = usedLocalEvidence.Select(e => e.Evidence).ToArray();
                    }
                    else if (lookup is IScryOutcomeLookup outcomeLookup)
                    {
                        var outcome = outcomeLookup.LookupOutcome(argument, LookupTrace, researchTrace);
                        result = outcome.Text;
                        sufficientEvidence = outcome.SufficientEvidence;
                        noMatch = outcome.NoMatch;
                        emptySelection = outcome.EmptySelection;
                        accepted = outcome.Accepted;
                        explicitlyValidated = outcome.Accepted;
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
                    if (streamingLine) { output.WriteLine(); streamingLine = false; }
                    context.RecordTrail(argument, "failure", null, []);
                    output.WriteLine(e.Message);
                    break;
                }
                finally { CompositionStreaming.Sink = null; }
                context.RecordExchange("scry", argument, result);
                context.RecordTrail(argument, noMatch ? "no_match" : emptySelection ? "empty_selection" :
                    accepted ? "validated" : "rejected", accepted ? sufficientEvidence : null,
                    accepted ? (usedLocalEvidence.Count > 0 ? usedLocalEvidence :
                        usedEvidence.Select(e => new LocalEvidence(e, null)).ToArray()) : []);
                if (accepted)
                {
                    context.RecordEvidence(usedLocalEvidence.Count > 0 ? usedLocalEvidence : usedEvidence.Select(e => new LocalEvidence(e, null)).ToArray());
                    foreach (var item in usedLocalEvidence)
                        if (!string.IsNullOrEmpty(item.Path)) selectedArticles.TryAdd(item.Path, item.Evidence.Title);
                }
                if (explicitlyValidated && !noMatch && !emptySelection)
                    Discover(usedLocalEvidence);
                if (!scryHeading) output.WriteLine($"[SCRY] {Quote(argument)}");
                if (!streamedScry || !accepted || scryText.ToString().Trim() != result)
                {
                    output.WriteLine();
                    output.WriteLine(result);
                }
                output.WriteLine();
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
                    if (accepted && usedEvidence.Count > 0 && apocrypha is not null)
                    {
                        try { selected = SelectApocryphaEvidence(); }
                        catch (ScryException e) { selectionError = e; }
                    }
                    var sufficiency = sufficientEvidence.HasValue ? (sufficientEvidence.Value ? "true" : "false") : "unavailable";
                    var evidenceCount = selectionError is not null ? "error" : selected is null ? "unavailable" : selected.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    output.WriteLine($"  · state=color speculation={color.SpeculationChance}% apocrypha={color.ApocryphaChance}% sufficient={sufficiency} apocrypha-evidence={evidenceCount}");
                    if (color.CheckSpeculation(noMatch, sufficientEvidence))
                        Run(new("speculate", ""), depth + 1, automatic: true);
                    if (selectionError is not null) output.WriteLine(selectionError.Message);
                    else if (selected is not null && color.CheckApocrypha(selected.Length))
                        Run(new("apocrypha", ""), depth + 1, selectedApocrypha: selected, automatic: true);
                }
                if (accepted && rankedHits is not null)
                    ShowRelatedTopics(rankedHits, usedLocalEvidence);
                break;
            case "apocrypha":
            case "speculate":
                var question = argument;
                var newSearch = false;
                string? startLabel = null;
                if (!inferredSpeculation && !TrySpeculationArguments(argument, out question, out newSearch, out startLabel))
                {
                    output.WriteLine($"[{request.Name.ToUpperInvariant()}] (explicit)");
                    output.WriteLine($"Usage: {request.Name} [question] [--new-search] [--start-label <label>] (new search requires a question).");
                    break;
                }
                var origin = automatic ? "automatic" : inferredSpeculation ? "inferred" : "explicit";
                output.WriteLine($"[{request.Name.ToUpperInvariant()}] ({origin})" +
                    (question.Length == 0 ? "" : $" {Quote(question)}"));
                if (newSearch && question.Length == 0)
                {
                    output.WriteLine("--new-search requires a speculation question.");
                    break;
                }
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
                    var past = PastEvidence();
                    if (request.Name == "apocrypha")
                    {
                        past = selectedApocrypha ?? SelectApocryphaEvidence();
                    }
                    var query = question.Length == 0 ? context.LatestQuery : question;
                    var streamedCreative = false;
                    var creativeText = new System.Text.StringBuilder();
                    CompositionStreaming.Sink = startLabel is not null ? null : text => {
                        if (!streamedCreative) {
                            output.WriteLine();
                            streamedCreative = true;
                        }
                        creativeText.Append(text); output.Write(text); output.Flush();
                    };
                    string hypothesis;
                    try {
                        hypothesis = request.Name == "speculate"
                            ? speculation!.Speculate(query, recent, past, newSearch, startLabel)
                            : apocrypha!.Generate(query, recent, past, newSearch, startLabel);
                    }
                    finally { CompositionStreaming.Sink = null; if (streamedCreative) output.WriteLine(); }
                    var presented = startLabel is null ? hypothesis : $"{startLabel} {hypothesis}";
                    if (!streamedCreative || creativeText.ToString().Trim() != presented) { output.WriteLine(); output.WriteLine(presented); }
                    output.WriteLine();
                    context.RecordExchange(request.Name, query, presented);
                    if (request.Name == "speculate")
                    {
                        color.SpeculationSucceeded();
                    }
                    else color.ApocryphaSucceeded();
                }
                catch (ScryException e) { output.WriteLine(e.Message); }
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

    private CompositionEvidence[] PastEvidence() => context.PastEvidence();

    private void Discover(IReadOnlyList<LocalEvidence> evidence)
    {
        foreach (var path in evidence.Select(e => e.Path).OfType<string>())
            if (path.Length > 0) encountered.Add(path);
        if (discoveryRequirements is null) return;
        try
        {
            var newlyUnlocked = discoveryRequirements().Where(item => item.Valid && item.Prerequisites.Count > 0 &&
                item.Prerequisites.All(encountered.Contains) && unlocked.Add(item.Path)).ToArray();
            output.WriteLine($"  · state=discover encountered={encountered.Count} newly-unlocked={newlyUnlocked.Length} total-unlocked={unlocked.Count}");
        }
        catch (ScryException e) { output.WriteLine($"  · state=discover unavailable: {e.Message}"); }
    }

    private void ShowRelatedTopics(IReadOnlyList<SearchHit> ranked, IEnumerable<string> anchorPaths)
    {
        try
        {
            if (lookup is not IEvidenceRelationships graph) return;
            var anchors = anchorPaths.ToHashSet(StringComparer.Ordinal);
            if (anchors.Count == 0) return;
            var candidates = ranked.Where(h => !anchors.Contains(h.Section.Path)).ToArray();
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
        if (validatedEvidence.Count == 0 || validatedEvidence[^1].Count == 0)
            throw new ScryException("Apocrypha requires evidence from the most recent scry.");
        var latest = validatedEvidence[^1];
        var earlier = new List<CompositionEvidence>();
        try
        {
            var anchors = latest.Select(item => item.Path).OfType<string>().ToHashSet(StringComparer.Ordinal);
            var candidates = validatedEvidence.Take(validatedEvidence.Count - 1).SelectMany(items => items).ToArray();
            var paths = candidates.Select(item => item.Path).OfType<string>().Where(path => !anchors.Contains(path)).Distinct(StringComparer.Ordinal).ToArray();
            var related = lookup is IEvidenceRelationships graphLookup && anchors.Count > 0 && paths.Length > 0
                ? graphLookup.RelatedPaths(anchors, paths) : new HashSet<string>(StringComparer.Ordinal);
            earlier.AddRange(candidates.Where(item => item.Path is not null && (anchors.Contains(item.Path) || related.Contains(item.Path))).Select(item => item.Evidence));
        }
        catch (Exception)
        {
            throw new ScryException("Apocrypha could not check evidence relationships.");
        }
        return earlier.Concat(latest.Select(item => item.Evidence)).Distinct().ToArray();
    }

    private static string Quote(string value) => $"\"{value.Replace("\"", "\\\"")}\"";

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
            else if (token == "--new-search" && !newSearch) newSearch = true;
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
