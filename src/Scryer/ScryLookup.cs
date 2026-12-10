using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Scryer;

public sealed class ScryException(string message) : Exception(message);

public interface IEntryComposer : IStartSelector, IEdgeWalkComposer { }

public interface IEvidenceLookup : ILookup
{
    string Lookup(string inquiry, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>> captureEvidence,
        Action<string>? researchTrace = null);
}

// Source paths stay local and are never part of the composer contract.
public sealed record LocalEvidence(CompositionEvidence Evidence, string? Path);
public interface IEvidenceRelationships
{
    IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates);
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
    bool NoMatch, IReadOnlyList<LocalEvidence> Evidence);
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

public sealed class ScryLookup : IAssessedLookup, ILocalEvidenceLookup, IScryOutcomeLookup, IOptionsScryLookup
{
    private readonly IKnowledgeSearch search;
    private readonly IEntryComposer composer;
    private readonly IEdgeWalkGraph? graph;
    private readonly ITwoCallSelector? twoCallSelector;

    public ScryLookup(IKnowledgeSearch search, IEntryComposer composer, IEdgeWalkGraph? graph = null, ITwoCallSelector? twoCallSelector = null)
    {
        this.search = search;
        this.composer = composer;
        this.twoCallSelector = twoCallSelector;
        this.graph = graph ?? search as IEdgeWalkGraph ??
            (search is SqliteKnowledgeSearch sqlite ? new SqliteEdgeWalkGraph(sqlite) : null);
    }

    public string Lookup(string inquiry) => Lookup(inquiry, _ => { }, _ => { });

    public ValidatedScryOutcome LookupOutcome(string inquiry, Action<string> trace, Action<string>? researchTrace = null)
        => LookupOutcome(inquiry, new(), trace, researchTrace);

    public ValidatedScryOutcome LookupOutcome(string inquiry, ScryOptions options, Action<string> trace, Action<string>? researchTrace = null)
    {
        IReadOnlyList<LocalEvidence> local = [];
        search.Validate();
        if (options.GraphView && !options.TwoCall)
            throw new ScryException("--graph-view requires --two-call.");
        if (options.OneCall && options.TwoCall)
            throw new ScryException("Choose either --one-call or --two-call.");
        if (options.TwoCall)
        {
            if (inquiry.Length > EdgeWalk.MaxInquiry) throw new ScryException("Inquiry exceeds the 2,000 character limit.");
            trace("state=search");
            var hits = search.Search(inquiry);
            if (hits.Count == 0) return new("No matching material was found in the experimental corpus.", false, null, true, []);
            var candidates = TwoCall.Candidates(search, inquiry, hits);
            var contexts = candidates.Select(search.GetArticleContext).ToArray();
            if (contexts.Any(c => c is not null &&
                (c.Text.Length > TwoCall.ContextLimit || c.Title.Length > EdgeWalk.MaxField || c.Heading.Length > EdgeWalk.MaxField)))
                throw new ScryException("Article introduction exceeds the two-call context limit.");
            var offers = candidates.Select((hit, i) => new TwoCallCandidate($"c{i + 1}", hit.Section.Title, hit.Section.Heading,
                TwoCall.Excerpt(hit.Section.Text), contexts[i] is null ? null : TwoCall.Excerpt(contexts[i]!.Text),
                options.Alias ? hit.Section.Aliases : null)).ToArray();
            if (offers.Any(o => o.Title.Length > EdgeWalk.MaxField || o.Heading.Length > EdgeWalk.MaxField) ||
                inquiry.Length + offers.Sum(o => (long)o.Title.Length + o.Heading.Length + o.Excerpt.Length +
                    (o.Context?.Length ?? 0) + (o.Aliases?.Sum(a => (long)a.Length) ?? 0)) > EdgeWalk.MaxContext)
                throw new ScryException("Two-call candidate context exceeds the limit.");
            var graph = options.GraphView ? TwoCall.ProjectGraph(candidates, offers, search.GetCandidateLinks(candidates)) : null;
            var request = new TwoCallRequest(inquiry, offers, graph);
            if (graph is not null && TwoCall.Input(request).Length > EdgeWalk.MaxContext)
                throw new ScryException("Two-call graph context exceeds the limit.");
            trace($"state=select-two-call candidates={offers.Length}");
            if (graph is not null) trace($"state=graph-view nodes={graph.Nodes.Count} edges={graph.Edges.Count}");
            if (researchTrace is not null)
            {
                foreach (var offer in offers)
                    researchTrace($"research two-offer={offer.Handle} title={JsonSerializer.Serialize(offer.Title)} heading={JsonSerializer.Serialize(offer.Heading)} introduction={(offer.Context is null ? "no" : "yes")}");
                if (graph is not null)
                {
                    foreach (var node in graph.Nodes)
                        researchTrace($"research graph-node={node.Handle} sections={string.Join(",", node.Sections.Select(s => s.Handle))}");
                    foreach (var edge in graph.Edges)
                        researchTrace($"research graph-edge from={edge.From} to={edge.To} kind={edge.Kind} predicate={JsonSerializer.Serialize(edge.Predicate)} time={JsonSerializer.Serialize(edge.Time)} sources={string.Join(",", edge.SourceHandles)}");
                }
            }
            var choices = (twoCallSelector ?? composer as ITwoCallSelector ?? throw new ScryException("Two-call selection is unavailable for the selected provider."))
                .SelectTwoCall(request);
            if (choices is null || choices.Count > ScryWorkflow.EvidenceLimit ||
                choices.Any(choice => choice is null || !offers.Any(o => o.Handle == choice)) ||
                choices.Distinct(StringComparer.Ordinal).Count() != choices.Count)
                throw new ScryException("Two-call selection returned unavailable or duplicate handles.");
            if (researchTrace is not null)
                foreach (var choice in choices) researchTrace($"research two-selected={choice}");
            if (choices.Count == 0) return new("No suitable starting material was selected for this inquiry.", false, null, false, []);
            var evidence = new List<CompositionEvidence>();
            var twoLocal = new List<LocalEvidence>();
            foreach (var choice in choices)
            {
                var index = Array.FindIndex(offers, o => o.Handle == choice);
                var hit = candidates[index];
                if (contexts[index] is { } context && !twoLocal.Any(e => e.Path == hit.Section.Path && e.Evidence == context))
                { evidence.Add(context); twoLocal.Add(new(context, hit.Section.Path)); }
                var selected = new CompositionEvidence(hit.Section.Title, hit.Section.Heading, hit.Section.Text,
                    options.Alias ? hit.Section.Aliases : null);
                evidence.Add(selected);
                twoLocal.Add(new(selected, hit.Section.Path));
            }
            if (evidence.Any(e => e.Text.Length > ScryWorkflow.ArticleCharacterLimit) ||
                inquiry.Length + evidence.Sum(e => (long)e.Title.Length + e.Heading.Length + e.Text.Length +
                    (e.Aliases?.Sum(a => (long)a.Length) ?? 0)) > EdgeWalk.MaxContext)
                throw new ScryException("Two-call evidence or context exceeds the limit.");
            trace($"state=compose prompt=scry-one-call evidence={evidence.Count}");
            var response = (composer as ISingleScryComposer ?? throw new ScryException("Two-call synthesis is unavailable for the selected provider."))
                .ComposeScry(inquiry, evidence);
            if (response.EvidenceIds is null || response.EvidenceIds.Any(id => id < 1 || id > evidence.Count))
                throw new ScryException("Two-call scry returned invalid evidence IDs.");
            var answer = response.Entry.Trim();
            var valid = answer.Length is > 0 and <= 3000 && !evidence.Any(e => e.Text.Trim().Length > 0 &&
                answer.Contains(e.Text.Trim(), StringComparison.OrdinalIgnoreCase));
            trace("state=validate");
            return new(valid ? answer : "The scry could not produce an acceptable entry. Please try again.", valid,
                valid ? response.SufficientEvidence : null, false, twoLocal.ToArray());
        }
        if (options.OneCall)
        {
            trace("state=search");
            var hits = search.Search(inquiry).Take(ScryWorkflow.EvidenceLimit).ToArray();
            trace($"state=assess candidates={hits.Length}");
            if (hits.Length == 0) return new("No matching material was found in the experimental corpus.", false, null, true, []);
            if (inquiry.Length > EdgeWalk.MaxInquiry) throw new ScryException("Inquiry exceeds the 2,000 character limit.");
            var evidence = hits.Select(h => new CompositionEvidence(h.Section.Title, h.Section.Heading, h.Section.Text,
                options.Alias ? h.Section.Aliases : null)).ToArray();
            if (evidence.Any(e => e.Text.Length > ScryWorkflow.ArticleCharacterLimit) ||
                inquiry.Length + evidence.Sum(e => (long)e.Title.Length + e.Heading.Length + e.Text.Length +
                    (e.Aliases?.Sum(a => (long)a.Length) ?? 0)) > EdgeWalk.MaxContext)
                throw new ScryException("Scry evidence or context exceeds the limit.");
            trace($"state=compose prompt=scry-one-call evidence={evidence.Length}");
            var response = (composer as ISingleScryComposer ?? throw new ScryException("One-call scry is unavailable for the selected provider."))
                .ComposeScry(inquiry, evidence);
            if (response.EvidenceIds is null || response.EvidenceIds.Any(id => id < 1 || id > evidence.Length))
                throw new ScryException("One-call scry returned invalid evidence IDs.");
            var answer = response.Entry.Trim();
            var valid = answer.Length is > 0 and <= 3000 && !evidence.Any(e => e.Text.Trim().Length > 0 &&
                answer.Contains(e.Text.Trim(), StringComparison.OrdinalIgnoreCase));
            trace("state=validate");
            return new(valid ? answer : "The scry could not produce an acceptable entry. Please try again.", valid,
                valid ? response.SufficientEvidence : null, false,
                hits.Zip(evidence, (h, e) => new LocalEvidence(e, h.Section.Path)).ToArray());
        }
        var activeGraph = graph ?? throw new ScryException("Edge walk is unavailable for this knowledge source.");
        activeGraph.Validate();
        bool? assessment = null;
        var noMatch = false;
        var accepted = false;
        var text = ScryWorkflow.Execute(search, composer, activeGraph, inquiry, trace, researchTrace: researchTrace,
            captureAssessment: value => assessment = value, captureNoMatch: () => noMatch = true,
            captureLocal: items => local = items.ToArray(), captureAccepted: value => accepted = value, includeAliases: options.Alias);
        return new(text, accepted, assessment, noMatch, local);
    }

    public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
        => graph?.RelatedPaths(anchors, candidates) ?? new HashSet<string>(StringComparer.Ordinal);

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

    public sealed class SqliteEdgeWalkGraph(SqliteKnowledgeSearch search) : IEdgeWalkGraph
    {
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

public sealed class OpenRouterComposer(string? apiKey, HttpClient client, TextWriter? diagnostics = null, string model = "openrouter/free") : IEntryComposer, ISpeculationComposer, IApocryphaComposer, IEdgeWalkComposer, IStartSelector, ISingleScryComposer, ITwoCallSelector
{
    public string? ApiKey { get; set; } = apiKey;
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        if (string.IsNullOrWhiteSpace(ApiKey)) throw new ScryException("Connect OpenRouter to enable two-call selection.");
        try
        {
            var body = new { model, provider = model == "openrouter/free"
                    ? (object)new { require_parameters = true } : new { require_parameters = true, allow_fallbacks = false },
                messages = new[] { new { role = "system", content = TwoCall.InstructionsFor(request) }, new { role = "user", content = TwoCall.Input(request) } },
                response_format = new { type = "json_schema", json_schema = new { name = "two_call_selection", strict = true, schema = TwoCall.Schema } },
                max_tokens = 1024 };
            using var message = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
            message.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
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
    {
        if (string.IsNullOrWhiteSpace(ApiKey)) throw new ScryException("Connect OpenRouter to enable scry composition.");
        try
        {
            var input = JsonSerializer.Serialize(new { inquiry, evidence = evidence.Select(SingleScryProtocol.Project) });
            var body = new { model, provider = model == "openrouter/free"
                    ? (object)new { require_parameters = true } : new { require_parameters = true, allow_fallbacks = false },
                messages = new[] { new { role = "system", content = SingleScryProtocol.Instructions(evidence) }, new { role = "user", content = input } },
                response_format = new { type = "json_schema", json_schema = new { name = "single_scry", strict = true, schema = SingleScryProtocol.Schema } },
                max_tokens = 3072 };
            using var message = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/chat/completions");
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
            message.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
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
            throw new ScryException("Connect OpenRouter with connect openrouter or set OPENROUTER_API_KEY to enable scry composition.");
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
            message.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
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
            throw new ScryException("Connect OpenRouter with connect openrouter or set OPENROUTER_API_KEY to enable scry composition.");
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
            message.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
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

    private string Send(string task, string inquiry, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange> history, string? startLabel)
    {
        var apiKey = ApiKey;
        if (string.IsNullOrWhiteSpace(apiKey))
            throw new ScryException("Connect OpenRouter with connect openrouter or set OPENROUTER_API_KEY to enable scry composition.");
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
        var input = JsonSerializer.Serialize(new
        {
            inquiry,
            history,
            start_label = startLabel,
            evidence = evidence.Select((item, index) => new { id = index + 1, title = item.Title, heading = item.Heading, text = item.Text })
        });
        var body = new
        {
            model,
            provider = model == "openrouter/free"
                ? (object)new { require_parameters = true }
                : new { require_parameters = true, allow_fallbacks = false },
            messages = new object[]
            {
                new { role = "system", content = instructions },
                new { role = "user", content = input }
            },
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
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        try
        {
            using var response = client.SendAsync(request).GetAwaiter().GetResult();
            var responseBody = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (diagnostics is not null)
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
