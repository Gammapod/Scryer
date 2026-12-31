using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Scryer;

namespace Scryer.Editorial;

// Experimental orchestration; the host owns injected adapter lifetimes.
public sealed class EditorialRunner
{
    public const int MaxStaticOpening = 32 * 1024;
    private readonly IEditorialSources sources;
    private readonly IEditorialGeneration generation;
    private readonly SourceGraph graph;
    private readonly EditorialPolicy policy;
    private readonly EditorialProjectionBuilder projectionBuilder;
    private readonly Action<EditorialTimingEvent>? timing;
    private readonly EditorialMetricsCollector? metrics;
    private long timingStart;
    private int usageCall;
    private ImmutableList<EditorialPacket> packets = [];
    private int busy;
    private int recovery;
    private static readonly JsonSerializerOptions ExportOptions = CreateExportOptions();

    private static JsonSerializerOptions CreateExportOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(type =>
        {
            if (type.Type != typeof(EditorialPacket)) return;
            for (var i = type.Properties.Count - 1; i >= 0; i--)
                if (type.Properties[i].Name is "Direct" or "Adjacent") type.Properties.RemoveAt(i);
        });
        return new JsonSerializerOptions { TypeInfoResolver = resolver, Converters = { new JsonStringEnumConverter() } };
    }

    public EditorialRunner(IEditorialSources sources, IEditorialGeneration generation, EditorialPolicy? policy = null,
        Action<EditorialTimingEvent>? timing = null)
    {
        this.sources = sources ?? throw new ArgumentNullException(nameof(sources));
        this.generation = generation ?? throw new ArgumentNullException(nameof(generation));
        this.timing = timing ?? EditorialTiming.FromEnvironment();
        metrics = new EditorialMetricsCollector();
        this.policy = policy ?? new();
        this.policy.Validate();
        graph = sources.Graph;
        EditorialGraphs.Validate(graph, sources.PackageId);
        projectionBuilder = new(sources, graph, this.policy);
    }

    public ImmutableArray<EditorialPacket> Packets => Volatile.Read(ref packets).ToImmutableArray();
    public EditorialExportSnapshot ExportSnapshot
    {
        get
        {
            var captured = Volatile.Read(ref packets);
            return new(3, captured.Select(p => JsonSerializer.SerializeToElement(p, ExportOptions)).ToImmutableArray());
        }
    }
    public EditorialMetricsSnapshot Metrics
    {
        get
        {
            try { return metrics?.Snapshot(Packets.Where(p => p.Metrics is not null).Select(p => p.Metrics!)) ?? EditorialMetricsCollector.Disabled; }
            catch { return EditorialMetricsCollector.Disabled; }
        }
    }
    internal SourceGraph SourceGraph => graph;
    internal int RecentPacketLimit => policy.RecentPackets;
    public ImmutableArray<EditorialPacket> Recent => Packets.TakeLast(policy.RecentPackets).ToImmutableArray();
    public ImmutableArray<EditorialChat> Chat => Recent.Select(p =>
        new EditorialChat(p.Turn, p.Query, p.Responses) { IsStaticOpening = p.IsStaticOpening }).ToImmutableArray();
    public EditorialResearch Research => EditorialGraphs.Research(graph, Recent);
    public bool RecoveryRequired => Volatile.Read(ref recovery) != 0;
    internal void ValidateQuestion(string query)
    {
        if (!EditorialText.Safe(query, policy.MaxQuery))
            throw new ArgumentException("Invalid editorial query.", nameof(query));
    }
    internal event Action<EditorialPacket>? PacketUpdated;
    internal event Action<EditorialStage, string>? ResponseProgress;
    internal string? SelectionIdentity => (generation as IEditorialSelectionIdentity)?.SelectionIdentity;
    internal EditorialContextTransfer? RequiredContextTransfer()
    {
        var recent = Recent.Where(packet => !packet.IsStaticOpening).ToImmutableArray();
        if (recent.IsEmpty || !recent.Any(packet => packet.Query.Length > 0)) return null;
        var current = SelectionIdentity ?? "unbound";
        var previous = recent[^1].ProviderSelection ?? "unbound";
        if (previous == current) return null;
        return new(Guid.Empty, recent.Select(packet => packet.ProviderSelection ?? "unbound")
            .Distinct(StringComparer.Ordinal).ToImmutableArray(), current);
    }
    private EditorialPacket Current => packets[^1];

    // Host calls this once before accepting user turns. Repeated calls return the
    // same packet; a late call is rejected rather than inserting history retroactively.
    public EditorialPacket Initialize(string openingText)
    {
        if (!EditorialText.Safe(openingText, MaxStaticOpening))
            throw new ArgumentException($"Static opening text must be safe, nonempty, and at most {MaxStaticOpening} characters.", nameof(openingText));
        if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) throw new InvalidOperationException("Editorial runner is busy.");
        try
        {
            if (packets.Count > 0)
            {
                if (packets[0].IsStaticOpening) return packets[0];
                throw new InvalidOperationException("Editorial session has already started.");
            }
            var seeds = (sources as IEditorialStartingResearch)?.StartingResearch ?? [];
            if (seeds.IsDefault || seeds.Distinct().Count() != seeds.Length ||
                seeds.Any(key => key is null || key.Section is not null || !graph.Nodes.Any(n => n.Key == key)))
                throw new EditorialException(EditorialFailure.MissingSource);
            seeds = seeds.OrderBy(key => key.Article, StringComparer.Ordinal).ToImmutableArray();
            var (direct, adjacent) = EditorialGraphs.Select(graph, seeds);
            var projected = seeds.Select((key, index) => new ProjectedSource($"e{index + 1}", key, "", false)).ToImmutableArray();
            var response = new EditorialResponse(EditorialStage.Scry, openingText,
                projected.Select(source => source.Handle).ToImmutableArray()) { Origin = EditorialResponseOrigin.StaticOpening };
            var packet = new EditorialPacket(0, "initialize scryer.", sources.PackageId, policy)
            {
                IsStaticOpening = true,
                Status = TurnStatus.Completed,
                Stages = Enum.GetValues<EditorialStage>().Select(stage =>
                    new StageOutcome(stage, StageStatus.Skipped, "static_opening")).ToImmutableArray(),
                Selected = seeds, Direct = direct, Adjacent = adjacent,
                Responses = [response],
                Projections = [new EditorialProjection(EditorialStage.Scry,
                    new EditorialRequest("initialize scryer.", [], [], []), projected, [])]
            };
            Volatile.Write(ref packets, packets.Add(packet));
            PacketUpdated?.Invoke(packet);
            return packet;
        }
        finally { Volatile.Write(ref busy, 0); }
    }
    private void Save(EditorialPacket packet)
    {
        Volatile.Write(ref packets, packets.SetItem(packets.Count - 1, packet));
        PacketUpdated?.Invoke(packet);
    }
    private void Stage(EditorialStage stage, StageStatus status, string reason, string? diagnosticReference = null)
    {
        Save(Current with { Stages = Current.Stages.Select(s => s.Stage == stage
            ? new StageOutcome(stage, status, reason, diagnosticReference) : s).ToImmutableArray() });
        Trace(status == StageStatus.Running ? "stage_start" : "stage_end", stage, status);
    }

    private void Trace(string name, EditorialStage stage, StageStatus? outcome = null)
    {
        if (timing is null && metrics is null) return;
        try
        {
            var value = new EditorialTimingEvent(name, stage, outcome, System.Diagnostics.Stopwatch.GetElapsedTime(timingStart).TotalMilliseconds);
            try { metrics?.Event(value); } catch { }
            timing?.Invoke(value);
        }
        catch { /* Diagnostics must not affect the turn. */ }
    }

    private async Task<T> ModelCall<T>(EditorialStage stage, Func<Task<T>> call)
    {
        Trace("model_start", stage);
        var usage = EditorialUsage.Begin(Current.Turn, ++usageCall, stage, timingStart, metrics is not null);
        StageStatus outcome = StageStatus.Failed;
        try
        {
            var result = await call().ConfigureAwait(false);
            outcome = StageStatus.Succeeded;
            return result;
        }
        catch (OperationCanceledException) { outcome = StageStatus.Cancelled; throw; }
        finally { EditorialUsage.End(usage, outcome, metrics is null ? null : metrics.Call); Trace("model_end", stage, outcome); }
    }

    public Task<EditorialPacket> RunAsync(string query, CancellationToken cancellationToken = default,
        bool confirmContextTransfer = false) =>
        RunCoreAsync(query, cancellationToken, confirmContextTransfer, false, null);

    // Desktop approval is bound to the complete transfer observed by the user.
    // Recheck at runner start before creating a packet or searching sources.
    internal Task<EditorialPacket> RunWithBoundTransferAsync(string query,
        EditorialContextTransfer? approvedTransfer, CancellationToken cancellationToken = default) =>
        RunCoreAsync(query, cancellationToken, approvedTransfer is not null, true, approvedTransfer);

    private async Task<EditorialPacket> RunCoreAsync(string query, CancellationToken cancellationToken,
        bool confirmContextTransfer, bool bindTransfer, EditorialContextTransfer? approvedTransfer)
    {
        ValidateQuestion(query);
        if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) throw new InvalidOperationException("Editorial runner is busy.");
        timingStart = System.Diagnostics.Stopwatch.GetTimestamp();
        usageCall = 0;
        EditorialTurnStatus? metricOutcome = null;
        try
        {
            var identity = (generation as IEditorialSelectionIdentity)?.SelectionIdentity;
            if (identity is { Length: > 512 } || (identity is not null &&
                (!EditorialText.Safe(identity, 512) || identity.IndexOfAny(['\r', '\n', '\t']) >= 0)))
                throw new EditorialException(EditorialFailure.Provider);
            var recent = Recent.Where(packet => !packet.IsStaticOpening).ToImmutableArray();
            var previousIdentity = recent.IsEmpty ? null : recent[^1].ProviderSelection ?? "unbound";
            var transferFrom = previousIdentity is not null && previousIdentity != (identity ?? "unbound")
                ? recent.Select(p => p.ProviderSelection ?? "unbound").Distinct(StringComparer.Ordinal).ToImmutableArray()
                : ImmutableArray<string>.Empty;
            var hasPriorContext = recent.Any(p => p.Query.Length > 0);
            if (bindTransfer && (approvedTransfer is not null
                ? !hasPriorContext || transferFrom.IsEmpty ||
                    !approvedTransfer.From.SequenceEqual(transferFrom) ||
                    !string.Equals(approvedTransfer.To, identity ?? "unbound", StringComparison.Ordinal)
                : hasPriorContext && !transferFrom.IsEmpty))
                throw new EditorialException(EditorialFailure.ContextTransferRequired);
            if (hasPriorContext && transferFrom.Length > 0 && !confirmContextTransfer)
                throw new EditorialException(EditorialFailure.ContextTransferRequired);
            if (confirmContextTransfer && transferFrom.IsEmpty)
                throw new EditorialException(EditorialFailure.InvalidProposal);
            Volatile.Write(ref packets, packets.Add(new EditorialPacket(packets.Count(p => !p.IsStaticOpening) + 1, query, sources.PackageId, policy)
            {
                ProviderSelection = identity,
                ContextTransferConfirmed = !transferFrom.IsEmpty && confirmContextTransfer,
                ContextTransferFrom = transferFrom
            }));
            try { metrics?.Begin(Current.Turn, timingStart); } catch { }
            PacketUpdated?.Invoke(Current);
            var halted = RecoveryRequired;
            var cancelled = cancellationToken.IsCancellationRequested;
            foreach (var stage in Enum.GetValues<EditorialStage>())
            {
                cancelled |= cancellationToken.IsCancellationRequested;
                if (cancelled)
                {
                    Stage(stage, StageStatus.Cancelled, "cancellation_requested");
                    continue;
                }
                if (halted && stage is not (EditorialStage.Dowsing or EditorialStage.Oracle))
                {
                    Stage(stage, StageStatus.Skipped, RecoveryRequired ? "recovery_required" : "upstream_failure");
                    continue;
                }
                Stage(stage, StageStatus.Running, "entered");
                try
                {
                    var reason = await ExecuteAsync(stage, cancellationToken).ConfigureAwait(false);
                    if (Current.Stages.Single(s => s.Stage == stage).Status == StageStatus.Running)
                        Stage(stage, StageStatus.Succeeded, reason);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    cancelled = true;
                    Stage(stage, StageStatus.Cancelled, "cancellation_requested");
                }
                catch (Exception error)
                {
                    // Never retain exception text/provider response. Unknown cancellation
                    // without the caller's token is an adapter failure, not user intent.
                    var failure = error is EditorialException known ? known.Failure : EditorialFailure.Adapter;
                    if (failure == EditorialFailure.Recovery) Volatile.Write(ref recovery, 1);
                    halted = true;
                    var diagnosed = error as EditorialException;
                    var reason = diagnosed is
                        { Failure: EditorialFailure.Provider or EditorialFailure.InvalidProposal, DiagnosticCode: not null }
                        ? diagnosed.DiagnosticCode
                        : failure switch
                    {
                        EditorialFailure.InvalidProposal => "invalid_proposal",
                        EditorialFailure.MissingSource => "unresolved_source",
                        EditorialFailure.ContextBudget => "context_budget",
                        EditorialFailure.Provider => "provider_failure",
                        EditorialFailure.Safety => "safety_failure",
                        EditorialFailure.Recovery => "recovery_required",
                        EditorialFailure.ContextTransferRequired => "context_transfer_confirmation_required",
                        _ => "adapter_failure"
                    };
                    Stage(stage, StageStatus.Failed, reason!, diagnosed?.DiagnosticReference);
                }
            }
            var failed = Current.Stages.Any(s => s.Status == StageStatus.Failed || s.Reason == "recovery_required");
            Save(Current with { Status = RecoveryRequired ?
                Current.Responses.IsEmpty ? TurnStatus.Failed : TurnStatus.Partial :
                cancelled ? TurnStatus.Cancelled :
                failed ? Current.Responses.IsEmpty ? TurnStatus.Failed : TurnStatus.Partial : TurnStatus.Completed });
            metricOutcome = (EditorialTurnStatus)Current.Status;
            FinishMetrics(metricOutcome);
            return Current;
        }
        finally { FinishMetrics(null); Volatile.Write(ref busy, 0); }
    }

    private void FinishMetrics(EditorialTurnStatus? outcome)
    {
        try
        {
            var ended = metrics?.End(outcome);
            if (ended is not null)
                Volatile.Write(ref packets, packets.SetItem(packets.Count - 1, Current with { Metrics = ended }));
        }
        catch { /* Diagnostics must not affect the turn. */ }
    }

    private string Skip(EditorialStage stage, string reason) { Stage(stage, StageStatus.Skipped, reason); return reason; }

    private EditorialProjection Project(EditorialStage stage, IEnumerable<SourceKey> keys, CancellationToken token)
    {
        // Startup diagnostics and their local citation handles are display and
        // research context only, never model-facing conversation history.
        var history = Recent.SkipLast(1).Where(p => !p.IsStaticOpening)
            .Select(p => new EditorialChat(p.Turn, p.Query, p.Responses)).ToImmutableArray();
        var projection = projectionBuilder.Build(stage, Current, history, keys, token);
        Save(Current with { Projections = Current.Projections.Add(projection) });
        return projection;
    }

    private void Guard(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (RecoveryRequired) throw new EditorialException(EditorialFailure.Recovery);
        var currentIdentity = (generation as IEditorialSelectionIdentity)?.SelectionIdentity;
        if (currentIdentity != Current.ProviderSelection) throw new EditorialException(EditorialFailure.Provider);
    }

    private async Task AnswerAsync(EditorialStage stage, EditorialProjection projection, CancellationToken token)
    {
        Guard(token);
        AnswerProposal answer;
        if (generation is IIncrementalEditorialGeneration incremental)
        {
            var accumulated = new System.Text.StringBuilder();
            var first = 0;
            answer = await ModelCall(stage, () => incremental.ComposeIncrementallyAsync(stage, projection.Request, fragment =>
            {
                if (string.IsNullOrEmpty(fragment)) return;
                string snapshot;
                lock (accumulated)
                {
                    if (accumulated.Length + fragment.Length > policy.MaxResponse) return;
                    accumulated.Append(fragment);
                    snapshot = accumulated.ToString();
                }
                if (EditorialText.Safe(snapshot, policy.MaxResponse))
                {
                    if (Interlocked.Exchange(ref first, 1) == 0) Trace("first_displayable_fragment", stage);
                    ResponseProgress?.Invoke(stage, snapshot);
                }
            }, token)).ConfigureAwait(false);
        }
        else answer = await ModelCall(stage, () => generation.ComposeAsync(stage, projection.Request, token)).ConfigureAwait(false);
        Guard(token); // A late cancellation never accepts generated output.
        EditorialProjectionBuilder.ValidateAnswer(answer, projection, policy);
        if (stage == EditorialStage.NullReading && answer.EvidenceState != EditorialEvidenceState.None)
            throw new EditorialException(EditorialFailure.InvalidProposal);
        if (stage == EditorialStage.Scry && answer.EvidenceState is not (EditorialEvidenceState.Weak or EditorialEvidenceState.Partial or EditorialEvidenceState.Strong))
            throw new EditorialException(EditorialFailure.InvalidProposal);
        Save(Current with
        {
            Responses = Current.Responses.Add(new(stage == EditorialStage.NullReading ? EditorialStage.Scry : stage,
                answer.Text, answer.Citations) { Origin = stage == EditorialStage.NullReading ?
                    EditorialResponseOrigin.NullReading : EditorialResponseOrigin.Generated }),
            Sufficient = stage == EditorialStage.Scry ? answer.Sufficient : Current.Sufficient,
            Interpretation = stage == EditorialStage.Scry ? answer.Interpretation : Current.Interpretation,
            EvidenceState = stage == EditorialStage.Scry ? answer.EvidenceState : Current.EvidenceState
        });
    }

    private async Task<string> ExecuteAsync(EditorialStage stage, CancellationToken token)
    {
        var p = Current;
        switch (stage)
        {
            case EditorialStage.Dowsing:
            {
                var offers = sources.Search(p.Query, policy.MaxOffers);
                token.ThrowIfCancellationRequested();
                var keys = graph.Nodes.Where(n => n.Key.Section is not null).Select(n => n.Key).ToHashSet();
                if (offers.IsDefault || offers.Length > policy.MaxOffers || offers.Any(k => !keys.Contains(k)) ||
                    offers.Distinct().Count() != offers.Length) throw new EditorialException(EditorialFailure.MissingSource);
                Save(Current with { Offers = offers });
                return offers.IsEmpty ? "no_offers" : "package_search";
            }
            case EditorialStage.Augury:
            {
                var candidates = p.Offers.Concat(Research.DirectSections).Distinct().ToImmutableArray();
                if (candidates.IsEmpty)
                {
                    return Skip(stage, "no_offers");
                }
                var projection = Project(stage, candidates, token);
                if (projection.Sources.IsEmpty) throw new EditorialException(EditorialFailure.ContextBudget);
                Guard(token);
                var selection = await ModelCall(stage, () => generation.SelectAsync(projection.Request, token)).ConfigureAwait(false);
                Guard(token);
                EditorialProjectionBuilder.ValidateSelection(selection, projection, policy);
                var selected = selection.Handles.Select(h => projection.Sources.Single(e => e.Handle == h).Source).ToImmutableArray();
                var context = sources as IEditorialSectionContext;
                var expanded = selected.Concat(context is null ? [] : selected.SelectMany(key => context.ContextFor(key)))
                    .Distinct().ToImmutableArray();
                var valid = graph.Nodes.Select(n => n.Key).ToHashSet();
                if (expanded.Any(key => key.Section is null || !valid.Contains(key) ||
                    !selected.Any(s => EditorialGraphs.Article(s) == EditorialGraphs.Article(key))))
                    throw new EditorialException(EditorialFailure.MissingSource);
                var (direct, adjacent) = EditorialGraphs.Select(graph, expanded);
                Save(Current with { Selected = selected, DirectEvidence = expanded, Direct = direct, Adjacent = adjacent,
                    FollowUp = selection.FollowUp, Hypothetical = selection.Hypothetical, QuestionType = selection.QuestionType });
                return selected.IsEmpty ? "empty_selection" : "selection_validated";
            }
            case EditorialStage.Scry:
            {
                if (p.Selected.IsEmpty) return Skip(stage, "no_selected_evidence");
                var projection = Project(stage, p.DirectEvidence, token);
                if (projection.Sources.IsEmpty) throw new EditorialException(EditorialFailure.ContextBudget);
                await AnswerAsync(stage, projection, token).ConfigureAwait(false);
                return "answer_validated";
            }
            case EditorialStage.Apocrypha:
            {
                if (p.Selected.IsEmpty || p.EvidenceState is not (EditorialEvidenceState.Partial or EditorialEvidenceState.Strong))
                    return Skip(stage, "requires_partial_or_strong_scry");
                var eligible = graph.Filter(n => n.Apocrypha == ApocryphaPermission.Allowed);
                var keys = eligible.Nodes.Select(n => n.Key).ToHashSet();
                var core = p.Selected.Where(keys.Contains).Select(EditorialGraphs.Article).ToHashSet();
                var neighbors = EditorialGraphs.Neighbors(eligible, core);
                if (neighbors.Count < policy.MinAdjacentArticles)
                    return Skip(stage, "eligible_connectivity_below_threshold");
                var sections = p.DirectEvidence.Where(keys.Contains).Concat(eligible.Nodes
                    .Where(n => n.Key.Section is not null && neighbors.Contains(EditorialGraphs.Article(n.Key)))
                    .OrderBy(n => n.Key.Article, StringComparer.Ordinal).ThenBy(n => n.Key.Section).Select(n => n.Key));
                var projection = Project(stage, sections, token);
                var projectedArticles = projection.Sources.Select(e => EditorialGraphs.Article(e.Source)).ToHashSet();
                if (!projectedArticles.Overlaps(core) || !projectedArticles.Overlaps(neighbors))
                    return Skip(stage, "eligible_bodies_do_not_fit");
                await AnswerAsync(stage, projection, token).ConfigureAwait(false);
                return "eligible_connectivity_met";
            }
            case EditorialStage.Speculate:
            {
                var decision = policy.Speculation(p, !p.DirectEvidence.IsEmpty);
                if (!decision.Run) return Skip(stage, decision.Reason);
                var projection = Project(stage, p.DirectEvidence, token);
                if (projection.Sources.IsEmpty) return Skip(stage, "no_fitting_direct_research");
                await AnswerAsync(stage, projection, token).ConfigureAwait(false);
                return decision.Reason;
            }
            case EditorialStage.Oracle:
            {
                var research = Research;
                if (research.Graph.Nodes.IsEmpty) return Skip(stage, "no_research_graph");
                var suggestions = policy.RankOracle(graph, research);
                Save(Current with { Suggestions = suggestions });
                return suggestions.IsEmpty ? "no_adjacent_candidates" : "ranked_adjacent";
            }
            case EditorialStage.NullReading:
            {
                var augury = p.Stages.Single(s => s.Stage == EditorialStage.Augury);
                if (!((augury.Status == StageStatus.Skipped && augury.Reason == "no_offers") ||
                      (augury.Status == StageStatus.Succeeded && augury.Reason == "empty_selection")))
                    return Skip(stage, "not_null_reading");
                var labels = EditorialTopicDisplay.Suggestions(graph, p);
                var budget = (long)policy.MaxContext - p.Query.Length - augury.Reason.Length - labels.Sum(label => (long)label.Length);
                if (budget < 0) throw new EditorialException(EditorialFailure.ContextBudget);
                var titleBuilder = ImmutableArray.CreateBuilder<string>();
                foreach (var title in Recent.SkipLast(1).Reverse().SelectMany(packet => EditorialGraphs.CitedSources(packet))
                    .Select(key => EditorialTopicDisplay.Label(graph, key)).Distinct(StringComparer.Ordinal))
                    if (title.Length <= budget) { titleBuilder.Add(title); budget -= title.Length; }
                var historyBuilder = new List<EditorialChat>();
                foreach (var packet in Recent.SkipLast(1).Where(packet => !packet.IsStaticOpening).Reverse())
                {
                    var size = (long)packet.Query.Length + packet.Responses.Sum(response =>
                        (long)response.Mode.ToString().Length + response.Text.Length + response.Citations.Sum(c => (long)c.Length));
                    if (size > budget) break;
                    historyBuilder.Add(new EditorialChat(packet.Turn, packet.Query, packet.Responses));
                    budget -= size;
                }
                historyBuilder.Reverse();
                var request = new EditorialRequest(p.Query, historyBuilder.ToImmutableArray(), [], [])
                {
                    NullReason = augury.Reason, ResearchTitles = titleBuilder.ToImmutable(), OracleLabels = labels
                };
                // The same protocol budget applies to injected and provider-backed generators.
                _ = EditorialJsonProtocol.CreateRequest(stage, request, policy);
                var projection = new EditorialProjection(stage, request, [], []);
                await AnswerAsync(stage, projection, token).ConfigureAwait(false);
                return "answer_validated";
            }
            default: throw new InvalidOperationException("Unknown editorial stage.");
        }
    }
}
