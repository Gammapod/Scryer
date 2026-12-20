using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Scryer;

public class ScryException(string message) : Exception(message);
internal sealed class CreativeValidationException(string message) : ScryException(message);

public interface IEntryComposer : IStartSelector, IEdgeWalkComposer { }

public interface IEvidenceLookup : ILookup
{
    string Lookup(string inquiry, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence,
        Action<string>? researchTrace = null);
}

// Source paths stay local and are never part of the composer contract.
public sealed record LocalEvidence(CompositionEvidence Evidence, string? Path)
{
    public bool IsPrimaryRecord { get; init; }
}
public interface IEvidenceRelationships
{
    IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates);
}
// Invocation-only article expansion. Paths never enter the composer contract.
public interface IApocryphaNeighbors
{
    ApocryphaNeighbors FetchNeighbors(IReadOnlyCollection<string> anchors);
}
public sealed record ApocryphaNeighbors(IReadOnlyList<LocalEvidence> Items, int Omitted);
// Optional local-only ranking for workflows that do not already have search hits.
public interface ILocalRankedSearch
{
    IReadOnlyList<SearchHit> SearchRanked(string inquiry);
}
public interface ILocalEvidenceLookup : IEvidenceLookup, IEvidenceRelationships
{
    string LookupLocal(string inquiry, Action<string> trace, Action<IReadOnlyList<LocalEvidence>> captureEvidence, Action<string>? researchTrace = null);
    bool DirectlyRelated(string left, string right);
    IReadOnlySet<string> IEvidenceRelationships.RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
        => candidates.Where(candidate => anchors.Any(anchor => DirectlyRelated(candidate, anchor))).ToHashSet(StringComparer.Ordinal);
}

public sealed record ScryOutcome(string Text, bool? SufficientEvidence, bool NoMatch = false);
public sealed record ValidatedScryOutcome(string Text, bool Accepted, bool? SufficientEvidence,
    bool NoMatch, IReadOnlyList<LocalEvidence> Evidence, bool EmptySelection = false,
    IReadOnlyList<SearchHit>? RankedHits = null);
public interface IScryOutcomeLookup : ILookup
{
    ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null);
}
public interface IAssessedLookup : IEvidenceLookup
{
    ScryOutcome LookupWithAssessment(string inquiry, Action<string> trace,
        Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace = null);
}

public interface IEdgeWalkGraph
{
    void Validate() { }
    bool HasCompleteEdges => false;
    CompositionEvidence GetApocryphaArticle(string path) => GetArticle(path);
    CompositionEvidence GetArticle(string path);
    IReadOnlyList<EdgeWalkLink> GetEdges(string path);
    IReadOnlyList<EdgeWalkLink> GetAllEdges(string path) => GetEdges(path);
    IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
    {
        var wanted = candidates.ToHashSet(StringComparer.Ordinal);
        return anchors.SelectMany(GetAllEdges).SelectMany(edge =>
            anchors.Contains(edge.SubjectPath) && wanted.Contains(edge.ObjectPath) ? new[] { edge.ObjectPath } :
            anchors.Contains(edge.ObjectPath) && wanted.Contains(edge.SubjectPath) ? new[] { edge.SubjectPath } : [])
            .ToHashSet(StringComparer.Ordinal);
    }
    string? GetArticleId(string path) => null;
    string[] GetAliases(string path) => [];
}

public sealed class ScryLookup : IAssessedLookup, ILocalEvidenceLookup, IScryOutcomeLookup, IOptionsScryLookup, ISessionScryLookup, ILocalSessionScryLookup, ILocalRankedSearch, IApocryphaNeighbors
{
    private readonly IKnowledgeSearch search;
    private readonly IEntryComposer composer;
    private readonly IEdgeWalkGraph? graph;
    private readonly Action<string>? timingTrace;

    public ScryLookup(IKnowledgeSearch search, IEntryComposer composer, IEdgeWalkGraph? graph = null, Action<string>? timingTrace = null)
    {
        this.search = search;
        this.composer = composer;
        this.timingTrace = timingTrace;
        this.graph = graph ?? search as IEdgeWalkGraph ??
            (search is SqliteKnowledgeSearch sqlite ? new SqliteEdgeWalkGraph(sqlite) : null);
    }

    public string Lookup(string inquiry) => Lookup(inquiry, _ => { }, _ => { });

    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null)
        => LookupOutcome(inquiry, new(), trace, researchTrace);

    public ValidatedScryOutcome LookupOutcome(string inquiry, ScryOptions options, Action<string> trace, Action<string>? researchTrace = null)
        => LookupOutcome(inquiry, options, [], [], trace, researchTrace);

    public ValidatedScryOutcome LookupOutcome(string inquiry, ScryOptions options, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, Action<string> trace, Action<string>? researchTrace = null)
        => LookupOutcomeLocal(inquiry, options, history, pastEvidence.Select(e => new LocalEvidence(e, null) { IsPrimaryRecord = e.IsPrimaryRecord }).ToArray(), trace, researchTrace);

    public ValidatedScryOutcome LookupOutcomeLocal(string inquiry, ScryOptions options, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<LocalEvidence> pastEvidence, Action<string> trace, Action<string>? researchTrace = null)
    {
        void Emit(object value)
        {
            if (researchTrace is null) return;
            try { researchTrace(JsonSerializer.Serialize(value)); } catch { /* Diagnostics must not affect the workflow. */ }
        }
        try { return LookupOutcomeCore(inquiry, options, history, pastEvidence, trace, researchTrace is null ? null : Emit); }
        catch
        {
            Emit(new { @event = "failure" });
            throw;
        }
    }

    private ValidatedScryOutcome LookupOutcomeCore(string inquiry, ScryOptions options, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<LocalEvidence> pastEvidence, Action<string> trace, Action<object>? researchTrace)
    {
        T Timed<T>(string stage, Func<T> action)
        {
            if (timingTrace is null) return action();
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            var status = "failure";
            try
            {
                var value = action();
                status = "success";
                return value;
            }
            finally
            {
                var milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                try { timingTrace(JsonSerializer.Serialize(new { stage, milliseconds, status })); } catch { }
            }
        }
        static string Limit(string value, int max)
        {
            const string marker = "[truncated]";
            if (value.Length <= max) return value;
            var length = max - marker.Length;
            if (length > 0 && char.IsHighSurrogate(value[length - 1]) && char.IsLowSurrogate(value[length])) length--;
            return value[..length] + marker;
        }
        var recent = ScryContext.History(history.Select(e => e with { Kind = Limit(e.Kind, 32), Query = Limit(e.Query, 2000), Response = Limit(e.Response, 3000) }).ToArray(),
            Math.Min(60000, EdgeWalk.MaxContext - inquiry.Length));
        var historyTruncated = !history.SequenceEqual(recent);
        var budget = EdgeWalk.MaxContext - inquiry.Length - recent.Sum(e => e.Kind.Length + e.Query.Length + e.Response.Length);
        CompositionEvidence[] Combine(IReadOnlyList<CompositionEvidence> current, out CompositionEvidence[] originals)
        {
            var seen = current.Select(e => (e.Title, e.Heading, e.Text, e.IsPrimaryRecord)).ToHashSet();
            var prior = pastEvidence.Select(e => e.Evidence with { IsPrimaryRecord = e.IsPrimaryRecord }).Where(e => seen.Add((e.Title, e.Heading, e.Text, e.IsPrimaryRecord))).ToArray();
            originals = current.Concat(prior).ToArray();
            return ScryContext.Evidence(originals, budget);
        }
        if (options.OneCall && options.Snippets) throw new ScryException("--snippets cannot be combined with --one-call: one-call has no selection.");
        search.Validate();
        void TraceRankings(IReadOnlyList<SearchHit> ranked)
        {
            researchTrace?.Invoke(new { @event = "rankings", hits = ranked.Select((h, i) => new {
                rank = i + 1, title = h.Section.Title, heading = h.Section.Heading, path = h.Section.Path,
                score = h.Score.ToString("R", System.Globalization.CultureInfo.InvariantCulture), reasons = h.Reasons
            }).ToArray() });
        }
        if (options.OneCall)
        {
            if (inquiry.Length > EdgeWalk.MaxInquiry) throw new ScryException("Inquiry exceeds the 2,000 character limit.");
            trace("state=search");
            var rankedHits = search.Search(inquiry);
            TraceRankings(rankedHits);
            var hits = rankedHits.Take(ScryWorkflow.EvidenceLimit).ToArray();
            trace($"state=assess candidates={hits.Length}");
            if (hits.Length == 0) { researchTrace?.Invoke(new { @event = "stop", reason = "no_match" }); return new("No matching material was found in the experimental corpus.", false, null, true, []); }
            var originalEvidence = hits.Select(h => new CompositionEvidence(h.Section.Title, h.Section.Heading, h.Section.Text,
                options.Alias ? h.Section.Aliases : null) { IsPrimaryRecord = h.Section.IsPrimaryRecord }).ToArray();
            var combined = Combine(originalEvidence, out var combinedOriginals);
            var evidence = combined.Take(originalEvidence.Length).ToArray();
            if (historyTruncated || ScryContext.Changed(combinedOriginals, combined)) trace("context=truncated stage=synthesis");
            trace($"state=compose prompt=scry-one-call evidence={evidence.Length}");
            var oneCallComposer = composer as ISingleScryComposer ?? throw new ScryException("One-call scry is unavailable for the selected provider.");
            researchTrace?.Invoke(new { @event = "synthesis_evidence", evidence = combined.Select(SingleScryProtocol.Project).ToArray() });
            var response = oneCallComposer.ComposeScry(inquiry, combined, recent);
            researchTrace?.Invoke(new { @event = "assessment", sufficient_evidence = response.SufficientEvidence });
            if (response.EvidenceIds is null || response.EvidenceIds.Any(id => id < 1 || id > combined.Length))
                throw new ScryException("One-call scry returned invalid evidence IDs.");
            var answer = response.Entry.Trim();
            var valid = answer.Length is > 0 and <= 3000 && !evidence.Where((e, i) =>
                ScryContext.CopiesSource(answer, originalEvidence[i].Text, e.Text) ||
                (e.Text.Trim().Length > 0 && answer.Contains(e.Text.Trim(), StringComparison.OrdinalIgnoreCase))).Any()
                && !combined.Where((e, i) => i >= evidence.Length && ScryContext.CopiesSource(answer, combinedOriginals[i].Text, e.Text)).Any();
            trace($"state=validate valid={valid.ToString().ToLowerInvariant()}");
            return new(valid ? answer : "The scry could not produce an acceptable entry. Please try again.", valid,
                valid ? response.SufficientEvidence : null, false,
                hits.Zip(evidence, (h, e) => new LocalEvidence(e, h.Section.Path) { IsPrimaryRecord = h.Section.IsPrimaryRecord }).ToArray(), RankedHits: rankedHits);
        }
        if (inquiry.Length > EdgeWalk.MaxInquiry) throw new ScryException("Inquiry exceeds the 2,000 character limit.");
        trace("state=search");
        var ranked = search.Search(inquiry);
        TraceRankings(ranked);
        var preparation = Timed("preparation", () => TwoCallAugury.Prepare(inquiry, ranked, search, options.Snippets, history, pastEvidence, trace, researchTrace));
        var (candidates, contexts, historical, originalOffers, preparedRequest, offers) = preparation;
        if (offers.Length == 0) { researchTrace?.Invoke(new { @event = "stop", reason = "no_match" }); return new("No matching material was found in the experimental corpus.", false, null, true, []); }
        var request = preparedRequest!;
        var selectorHistoryChanged = history.Count > 0 && !history
            .Select(e => new SelectorQuery(e.Kind, e.Query, e.Kind == "scry" ? e.Response : null)).SequenceEqual(request.RecentQueries!);
        if (selectorHistoryChanged || ScryContext.Changed(originalOffers, offers)) trace("context=truncated stage=selection");
        trace($"state=select-starts candidates={offers.Length}");
        var selector = composer as ITwoCallSelector ?? throw new ScryException("Two-call selection is unavailable for the selected provider.");
        researchTrace?.Invoke(new { @event = "selector_request", mode = options.Snippets ? "snippets" : "prefix", instructions = TwoCall.Instructions, input = TwoCall.Input(request), schema = TwoCall.Schema });
        var selected = Timed("selection", () => selector.SelectTwoCall(request));
        Timed("validation", () => {
            preparation.ValidateSelection(selected);
            return true;
        });
        researchTrace?.Invoke(new { @event = "selected", handles = selected });
        if (selected.Count == 0) { researchTrace?.Invoke(new { @event = "stop", reason = "empty_selection" }); return new("No suitable starting material was selected for this inquiry.", false, null, false, [], EmptySelection: true); }
        var selectedIndexes = preparation.SelectedIndexes(selected);
        var localEvidence = new List<LocalEvidence>();
        foreach (var index in selectedIndexes)
        {
            if (index >= candidates.Length) { var item = historical[index - candidates.Length]; localEvidence.Add(item with { Evidence = item.Evidence with { IsPrimaryRecord = item.IsPrimaryRecord } }); continue; }
            var hit = candidates[index];
            localEvidence.Add(new LocalEvidence(new CompositionEvidence(hit.Section.Title, hit.Section.Heading, hit.Section.Text,
                hit.Section.Aliases) { IsPrimaryRecord = hit.Section.IsPrimaryRecord }, hit.Section.Path) { IsPrimaryRecord = hit.Section.IsPrimaryRecord });
        }
        foreach (var index in selectedIndexes.Where(index => index < candidates.Length))
        {
            var hit = candidates[index];
            var introduction = contexts[index];
            if (introduction is null || localEvidence.Any(e => e.Path == hit.Section.Path &&
                e.Evidence.Text.Trim() == introduction.Text.Trim())) continue;
            localEvidence.Add(new(introduction with { IsPrimaryRecord = hit.Section.IsPrimaryRecord }, hit.Section.Path) { IsPrimaryRecord = hit.Section.IsPrimaryRecord });
        }
        var originalSelectedEvidence = localEvidence.Select(e => e.Evidence).ToArray();
        var selectedEvidence = ScryContext.Evidence(originalSelectedEvidence, budget);
        if (historyTruncated || ScryContext.Changed(originalSelectedEvidence, selectedEvidence)) trace("context=truncated stage=synthesis");
        localEvidence = localEvidence.Select((e, i) => e with { Evidence = selectedEvidence[i] }).ToList();
        trace($"state=compose prompt=scry-one-call evidence={selectedEvidence.Length}");
        var synthesizer = composer as ISingleScryComposer ?? throw new ScryException("Two-call synthesis is unavailable for the selected provider.");
        researchTrace?.Invoke(new { @event = "synthesis_evidence", evidence = selectedEvidence.Select(SingleScryProtocol.Project).ToArray() });
        var composed = synthesizer.ComposeScry(inquiry, selectedEvidence, recent);
        researchTrace?.Invoke(new { @event = "assessment", sufficient_evidence = composed.SufficientEvidence });
        if (composed.EvidenceIds is null || composed.EvidenceIds.Any(id => id < 1 || id > selectedEvidence.Length))
            throw new ScryException("Two-call scry returned invalid evidence IDs.");
        var entry = composed.Entry.Trim();
        var accepted = entry.Length is > 0 and <= 3000 && !selectedEvidence.Where((e, i) =>
            ScryContext.CopiesSource(entry, originalSelectedEvidence[i].Text, e.Text) ||
            (e.Text.Trim().Length > 0 && entry.Contains(e.Text.Trim(), StringComparison.OrdinalIgnoreCase))).Any();
        trace($"state=validate valid={accepted.ToString().ToLowerInvariant()}");
        return new(accepted ? entry : "The scry could not produce an acceptable entry. Please try again.", accepted,
            accepted ? composed.SufficientEvidence : null, false,
            localEvidence.ToArray(), RankedHits: ranked);
    }

    public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
        => graph?.RelatedPaths(anchors, candidates) ?? new HashSet<string>(StringComparer.Ordinal);

    public ApocryphaNeighbors FetchNeighbors(IReadOnlyCollection<string> anchors)
    {
        if (graph is null) throw new ScryException("Apocrypha neighbor retrieval is unavailable.");
        if (!graph.HasCompleteEdges) throw new ScryException("Apocrypha neighbor retrieval is unavailable for this graph.");
        graph.Validate();
        var anchorSet = anchors.ToHashSet(StringComparer.Ordinal);
        var paths = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var anchor in anchorSet.OrderBy(p => p, StringComparer.Ordinal))
            foreach (var edge in graph.GetAllEdges(anchor))
            {
                if (edge.SubjectPath == anchor && !anchorSet.Contains(edge.ObjectPath)) paths.Add(edge.ObjectPath);
                if (edge.ObjectPath == anchor && !anchorSet.Contains(edge.SubjectPath)) paths.Add(edge.SubjectPath);
            }
        var result = new List<LocalEvidence>();
        foreach (var path in paths.Take(3))
        {
            var article = graph.GetApocryphaArticle(path);
            if (article.IsPrimaryRecord) throw new ScryException("Apocrypha neighbor retrieval failed.");
            result.Add(new(article with { Title = "Neighboring knowledge", Heading = "One-hop neighboring knowledge article", Aliases = null }, path));
        }
        return new(result, Math.Max(0, paths.Count - 3));
    }

    public IReadOnlyList<SearchHit> SearchRanked(string inquiry)
    {
        search.Validate();
        return search.Search(inquiry);
    }

    public string LookupLocal(string inquiry, Action<string> trace, Action<IReadOnlyList<LocalEvidence>> captureEvidence, Action<string>? researchTrace = null)
    {
        return LookupCore(inquiry, trace, _ => { }, researchTrace, captureEvidence).Text;
    }

    public ScryOutcome LookupLocalWithAssessment(string inquiry, Action<string> trace,
        Action<IReadOnlyList<LocalEvidence>> captureEvidence, Action<string>? researchTrace = null)
    {
        return LookupCore(inquiry, trace, _ => { }, researchTrace, captureEvidence);
    }

    public bool DirectlyRelated(string left, string right)
    {
        if (graph is null) return false;
        return graph.GetAllEdges(left).Any(edge =>
            (edge.SubjectPath == left && edge.ObjectPath == right) ||
            (edge.SubjectPath == right && edge.ObjectPath == left));
    }

    public string Lookup(string inquiry, Action<string> trace,
        Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace = null)
        => LookupWithAssessment(inquiry, trace, captureEvidence, researchTrace).Text;

    public ScryOutcome LookupWithAssessment(string inquiry, Action<string> trace,
        Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace = null)
        => LookupCore(inquiry, trace, captureEvidence, researchTrace, null);

    private ScryOutcome LookupCore(string inquiry, Action<string> trace,
        Action<IReadOnlyList<CompositionEvidence>> captureEvidence, Action<string>? researchTrace,
        Action<IReadOnlyList<LocalEvidence>>? localCapture)
    {
        var outcome = LookupOutcome(inquiry, trace, researchTrace);
        captureEvidence(outcome.Evidence.Select(item => item.Evidence).ToArray());
        localCapture?.Invoke(outcome.Evidence);
        return new(outcome.Text, outcome.SufficientEvidence, outcome.NoMatch);
    }

    private sealed class SqliteEdgeWalkGraph(SqliteKnowledgeSearch search) : IEdgeWalkGraph
    {
        public bool HasCompleteEdges => true;
        public CompositionEvidence GetApocryphaArticle(string path) => search.GetApocryphaArticle(path);
        public void Validate() => _ = search.GetEdges("");
        public CompositionEvidence GetArticle(string path) => search.GetArticle(path);
        public IReadOnlyList<EdgeWalkLink> GetEdges(string path) => search.GetEdges(path);
        public IReadOnlyList<EdgeWalkLink> GetAllEdges(string path) => search.GetAllEdges(path);
        public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
            => search.RelatedPaths(anchors, candidates);
        public string? GetArticleId(string path) => search.GetArticleId(path);
        public string[] GetAliases(string path) => search.GetAliases(path);
    }
}

public sealed class OpenRouterComposer(string? apiKey, HttpClient client, TextWriter? diagnostics = null, string model = "openrouter/free", Func<bool>? requestLowReasoning = null) : IEntryComposer, ISpeculationComposer, IApocryphaComposer, IOracleComposer, IEdgeWalkComposer, IStartSelector, ISingleScryComposer, ITwoCallSelector
{
    public string? ApiKey { get; set; } = apiKey;
    private string SerializeRequest(object body)
    {
        if (requestLowReasoning?.Invoke() != true) return JsonSerializer.Serialize(body);
        var node = System.Text.Json.JsonSerializer.SerializeToNode(body)!.AsObject();
        node["reasoning"] = new System.Text.Json.Nodes.JsonObject { ["effort"] = "low" };
        return node.ToJsonString();
    }
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        if (string.IsNullOrWhiteSpace(ApiKey)) throw new ScryException("Connect OpenRouter to enable two-call selection.");
        try
        {
            var body = new { model, provider = model == "openrouter/free"
                    ? (object)new { require_parameters = true } : new { require_parameters = true, allow_fallbacks = false },
                messages = new[] { new { role = "system", content = TwoCall.Instructions }, new { role = "user", content = TwoCall.Input(request) } },
                response_format = new { type = "json_schema", json_schema = new { name = "two_call_selection", strict = true, schema = TwoCall.Schema } },
                max_tokens = 1024 };
            using var message = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
            message.Content = new StringContent(SerializeRequest(body), Encoding.UTF8, "application/json");
            using var response = client.SendAsync(message).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode) throw new ScryException($"Two-call selection unavailable (HTTP {(int)response.StatusCode}).");
            response.Content.LoadIntoBufferAsync(65536).GetAwaiter().GetResult();
            using var envelope = JsonDocument.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            var choice = envelope.RootElement.GetProperty("choices")[0];
            if (choice.TryGetProperty("finish_reason", out var finish) && finish.GetString() == "length") throw new JsonException();
            return TwoCall.Parse(choice.GetProperty("message").GetProperty("content").GetString() ?? "");
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or FormatException)
        { throw new ScryException("OpenRouter two-call selection unavailable or returned an invalid response."); }
    }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
        => ComposeScry(inquiry, evidence, []);
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange> history)
    {
        if (string.IsNullOrWhiteSpace(ApiKey)) throw new ScryException("Connect OpenRouter to enable scry composition.");
        try
        {
            var input = JsonSerializer.Serialize(new { inquiry, interface_context = InterfaceContext.GreetingContext, knowledge_evidence = SingleScryProtocol.Group(evidence, false), record_evidence = SingleScryProtocol.Group(evidence, true) });
            var body = new { model, provider = model == "openrouter/free"
                    ? (object)new { require_parameters = true } : new { require_parameters = true, allow_fallbacks = false },
                messages = CompositionConversation.Messages(history, input, SingleScryProtocol.Instructions(evidence)),
                response_format = new { type = "json_schema", json_schema = new { name = "single_scry", strict = true, schema = SingleScryProtocol.Schema } },
                max_tokens = 3072 };
            using var message = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
            message.Content = new StringContent(SerializeRequest(body), Encoding.UTF8, "application/json");
            using var response = client.SendAsync(message).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode) throw new ScryException($"One-call scry unavailable (HTTP {(int)response.StatusCode}).");
            response.Content.LoadIntoBufferAsync(65536).GetAwaiter().GetResult();
            using var envelope = JsonDocument.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            var choice = envelope.RootElement.GetProperty("choices")[0];
            if (choice.TryGetProperty("finish_reason", out var finish) && finish.GetString() == "length") throw new JsonException();
            return SingleScryProtocol.Parse(choice.GetProperty("message").GetProperty("content").GetString() ?? "", evidence.Count);
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or FormatException)
        { throw new ScryException("OpenRouter one-call scry unavailable or returned an invalid response."); }
    }
    public IReadOnlyList<string> Select(StartSelectionRequest request)
    {
        if (string.IsNullOrWhiteSpace(ApiKey))
            throw new ScryException("Use connect or set OPENROUTER_API_KEY to enable scry composition.");
        try
        {
            var body = new {
                model,
                provider = model == "openrouter/free"
                    ? (object)new { require_parameters = true }
                    : new { require_parameters = true, allow_fallbacks = false },
                messages = new[] {
                    new { role = "system", content = StartSelectionProtocol.Instructions },
                    new { role = "user", content = StartSelectionProtocol.Input(request) }
                },
                response_format = new { type = "json_schema", json_schema = new {
                    name = "start_selection", strict = true, schema = StartSelectionProtocol.Schema
                } },
                max_tokens = 1024
            };
            using var message = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
            message.Content = new StringContent(SerializeRequest(body), Encoding.UTF8, "application/json");
            using var response = client.SendAsync(message).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode) throw new ScryException($"Start selection unavailable (HTTP {(int)response.StatusCode}).");
            response.Content.LoadIntoBufferAsync(65536).GetAwaiter().GetResult();
            using var envelope = JsonDocument.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            var choice = envelope.RootElement.GetProperty("choices")[0];
            if (choice.TryGetProperty("finish_reason", out var finish) && finish.GetString() == "length") throw new JsonException();
            return StartSelectionProtocol.Parse(choice.GetProperty("message").GetProperty("content").GetString() ?? "");
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException or
            UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or FormatException)
        {
            throw new ScryException("OpenRouter start selection unavailable or returned an invalid response.");
        }
    }
    public EdgeWalkResponse Decide(EdgeWalkRequest walk)
    {
        if (string.IsNullOrWhiteSpace(ApiKey))
            throw new ScryException("Use connect or set OPENROUTER_API_KEY to enable scry composition.");
        try
        {
            var input = JsonSerializer.Serialize(new {
                inquiry = walk.Inquiry,
                evidence = walk.Evidence.Select(SingleScryProtocol.Project),
                offers = walk.Offers.Select(o => new { handle = o.Handle, subject = o.Subject, predicate = o.Predicate, @object = o.Object, time = o.Time })
            });
            var body = new {
                model, provider = new { require_parameters = true, allow_fallbacks = false },
                messages = new[] { new { role = "system", content = PromptFiles.Instructions("scry-edge-walk") + SingleScryProtocol.AliasInstructions(walk.Evidence) }, new { role = "user", content = input } },
                response_format = new { type = "json_schema", json_schema = new { name = "edge_walk", strict = true,
                    schema = new { type = "object", properties = new {
                        handle = new { type = new[] { "string", "null" } }, entry = new { type = new[] { "string", "null" } },
                        evidence_ids = new { type = "array", items = new { type = "integer" } },
                        sufficient_evidence = new { type = new[] { "boolean", "null" } }
                    }, required = new[] { "handle", "entry", "evidence_ids", "sufficient_evidence" }, additionalProperties = false } } },
                max_tokens = 3072
            };
            using var message = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
            message.Content = new StringContent(SerializeRequest(body), Encoding.UTF8, "application/json");
            using var response = client.SendAsync(message).GetAwaiter().GetResult();
            if (!response.IsSuccessStatusCode) throw new ScryException($"Edge walk unavailable (HTTP {(int)response.StatusCode}).");
            response.Content.LoadIntoBufferAsync(65536).GetAwaiter().GetResult();
            using var envelope = JsonDocument.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            var choice = envelope.RootElement.GetProperty("choices")[0];
            if (choice.TryGetProperty("finish_reason", out var finish) && finish.GetString() == "length") throw new JsonException();
            using var json = JsonDocument.Parse(choice.GetProperty("message").GetProperty("content").GetString() ?? "");
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != 4) throw new JsonException();
            var handle = root.GetProperty("handle");
            var entry = root.GetProperty("entry");
            var sufficient = root.GetProperty("sufficient_evidence");
            if (handle.ValueKind is not (JsonValueKind.Null or JsonValueKind.String) ||
                entry.ValueKind is not (JsonValueKind.Null or JsonValueKind.String) ||
                sufficient.ValueKind is not (JsonValueKind.Null or JsonValueKind.True or JsonValueKind.False)) throw new JsonException();
            if (handle.ValueKind == JsonValueKind.Null
                ? entry.ValueKind != JsonValueKind.String || sufficient.ValueKind == JsonValueKind.Null
                : entry.ValueKind != JsonValueKind.Null || sufficient.ValueKind != JsonValueKind.Null)
                throw new JsonException();
            return new(handle.GetString(), entry.GetString(), root.GetProperty("evidence_ids").EnumerateArray().Select(x => x.GetInt32()).ToArray(),
                sufficient.ValueKind == JsonValueKind.Null ? null : sufficient.GetBoolean());
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException or
            UnauthorizedAccessException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or FormatException)
        {
            throw new ScryException("OpenRouter edge walk unavailable or returned an invalid response.");
        }
    }
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null)
        => Send("speculate", query ?? "", evidence, history, startLabel);

    public string Apocrypha(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null)
        => Send("apocrypha", query ?? "", evidence, history, startLabel);

    public string Oracle(OfflineOraclePacket.Packet packet) =>
        Send("oracle", packet.Query, OracleInput.Evidence(packet), [], null);

    private string Send(string task, string inquiry, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange> history, string? startLabel)
    {
        var apiKey = ApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ScryException("Use connect or set OPENROUTER_API_KEY to enable scry composition.");
        string instructions;
        try
        {
            instructions = PromptFiles.Instructions(task);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ScryException("Scry prompt files are unavailable. Rebuild or restore the application resources.");
        }
        // Treat both inquiry and source text as data. This is not a semantic
        // grounding or prompt-injection guarantee.
        var projected = evidence.Select((item, index) => new { id = index + 1, title = item.Title, heading = item.Heading, text = item.Text });
        var input = JsonSerializer.Serialize(task == "speculate"
            ? (object)new { inquiry, start_label = startLabel, knowledge_evidence = SingleScryProtocol.Group(evidence, false, false), record_evidence = SingleScryProtocol.Group(evidence, true, false) }
            : task == "oracle"
            ? (object)new { inquiry, interface_context = InterfaceContext.GreetingContext, history = Array.Empty<SessionExchange>(), start_label = startLabel, evidence = projected }
            : new { inquiry, start_label = startLabel, evidence = projected });
        var body = new
        {
            model,
            provider = model == "openrouter/free"
                ? (object)new { require_parameters = true }
                : new { require_parameters = true, allow_fallbacks = false },
            messages = task == "oracle"
                ? new object[] { new { role = "system", content = instructions }, new { role = "user", content = input } }
                : CompositionConversation.Messages(history, input, instructions),
            response_format = new
            {
                type = "json_schema",
                json_schema = new
                {
                    name = "entry",
                    strict = true,
                    schema = new
                    {
                        type = "object",
                        properties = new { entry = new { type = "string" }, evidence_ids = new { type = "array", items = new { type = "integer" } } },
                        required = new[] { "entry", "evidence_ids" },
                        additionalProperties = false
                    }
                }
            },
            // Reasoning tokens share this budget with the final structured output.
            max_tokens = 2048
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        request.Content = new StringContent(SerializeRequest(body), Encoding.UTF8, "application/json");
        try
        {
            using var response = client.SendAsync(request).GetAwaiter().GetResult();
            var responseBody = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (diagnostics is not null && task != "oracle")
            {
                diagnostics.WriteLine($"[composition diagnostics] HTTP {(int)response.StatusCode}; response body follows (may contain sensitive setting data):");
                diagnostics.WriteLine(responseBody.Length <= 32768 ? responseBody : responseBody[..32768] + "\n[truncated]");
            }
            if (!response.IsSuccessStatusCode)
                throw new ScryException($"Scry composition unavailable (HTTP {(int)response.StatusCode}).");
            using var envelope = JsonDocument.Parse(responseBody);
            var choice = envelope.RootElement.GetProperty("choices")[0];
            if (choice.TryGetProperty("finish_reason", out var finish) &&
                finish.ValueKind == JsonValueKind.String && finish.GetString() == "length")
                throw new ScryException("The model reached its token limit before completing the entry. Please try again.");
            var content = choice.GetProperty("message").GetProperty("content").GetString();
            using var result = JsonDocument.Parse(content ?? "");
            var ids = result.RootElement.GetProperty("evidence_ids").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            if (ids.Any(id => id < 1 || id > evidence.Count)) throw new JsonException();
            return result.RootElement.GetProperty("entry").GetString() ?? throw new JsonException();
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException or FormatException)
        {
            diagnostics?.WriteLine($"[composition diagnostics] Failure type: {e.GetType().Name}");
            throw new ScryException("Scry composition unavailable or returned an invalid response.");
        }
    }
}
