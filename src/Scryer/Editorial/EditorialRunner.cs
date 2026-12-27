using System.Collections.Immutable;
using Scryer;

namespace Scryer.Editorial;

// Experimental orchestration only: does not call Shell, SessionContext, color,
// provider settings or logging. The host owns injected adapter lifetimes.
public sealed class EditorialRunner
{
    private readonly IEditorialSources sources;
    private readonly IEditorialGeneration generation;
    private readonly SourceGraph graph;
    private readonly EditorialPolicy policy;
    private readonly EditorialProjectionBuilder projectionBuilder;
    private ImmutableList<EditorialPacket> packets = [];
    private int busy;
    private int recovery;

    public EditorialRunner(IEditorialSources sources, IEditorialGeneration generation, EditorialPolicy? policy = null)
    {
        this.sources = sources ?? throw new ArgumentNullException(nameof(sources));
        this.generation = generation ?? throw new ArgumentNullException(nameof(generation));
        this.policy = policy ?? new();
        this.policy.Validate();
        graph = sources.Graph;
        EditorialGraphs.Validate(graph, sources.PackageId);
        projectionBuilder = new(sources, graph, this.policy);
    }

    public ImmutableArray<EditorialPacket> Packets => Volatile.Read(ref packets).ToImmutableArray();
    internal SourceGraph SourceGraph => graph;
    public ImmutableArray<EditorialPacket> Recent => Packets.TakeLast(policy.RecentPackets).ToImmutableArray();
    public ImmutableArray<EditorialChat> Chat => Recent.Select(p => new EditorialChat(p.Turn, p.Query, p.Responses)).ToImmutableArray();
    public EditorialResearch Research => EditorialGraphs.Research(Recent);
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
        var recent = Recent;
        if (recent.IsEmpty || !recent.Any(packet => packet.Query.Length > 0)) return null;
        var current = SelectionIdentity ?? "unbound";
        var previous = recent[^1].ProviderSelection ?? "unbound";
        if (previous == current) return null;
        return new(Guid.Empty, recent.Select(packet => packet.ProviderSelection ?? "unbound")
            .Distinct(StringComparer.Ordinal).ToImmutableArray(), current);
    }
    private EditorialPacket Current => packets[^1];
    private void Save(EditorialPacket packet)
    {
        Volatile.Write(ref packets, packets.SetItem(packets.Count - 1, packet));
        PacketUpdated?.Invoke(packet);
    }
    private void Stage(EditorialStage stage, StageStatus status, string reason, string? diagnosticReference = null) =>
        Save(Current with { Stages = Current.Stages.Select(s => s.Stage == stage
            ? new StageOutcome(stage, status, reason, diagnosticReference) : s).ToImmutableArray() });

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
        try
        {
            var identity = (generation as IEditorialSelectionIdentity)?.SelectionIdentity;
            if (identity is { Length: > 512 } || (identity is not null &&
                (!EditorialText.Safe(identity, 512) || identity.IndexOfAny(['\r', '\n', '\t']) >= 0)))
                throw new EditorialException(EditorialFailure.Provider);
            var recent = Recent;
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
            Volatile.Write(ref packets, packets.Add(new EditorialPacket(packets.Count + 1, query, sources.PackageId, policy)
            {
                ProviderSelection = identity,
                ContextTransferConfirmed = !transferFrom.IsEmpty && confirmContextTransfer,
                ContextTransferFrom = transferFrom
            }));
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
            return Current;
        }
        finally { Volatile.Write(ref busy, 0); }
    }

    private string Skip(EditorialStage stage, string reason) { Stage(stage, StageStatus.Skipped, reason); return reason; }

    private EditorialProjection Project(EditorialStage stage, IEnumerable<SourceKey> keys, CancellationToken token)
    {
        var history = Recent.SkipLast(1).Select(p => new EditorialChat(p.Turn, p.Query, p.Responses)).ToImmutableArray();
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
            answer = await incremental.ComposeIncrementallyAsync(stage, projection.Request, fragment =>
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
                    ResponseProgress?.Invoke(stage, snapshot);
            }, token).ConfigureAwait(false);
        }
        else answer = await generation.ComposeAsync(stage, projection.Request, token).ConfigureAwait(false);
        Guard(token); // A late cancellation never accepts generated output.
        EditorialProjectionBuilder.ValidateAnswer(answer, projection, policy);
        Save(Current with
        {
            Responses = Current.Responses.Add(new(stage, answer.Text, answer.Citations)),
            Sufficient = stage == EditorialStage.Scry ? answer.Sufficient : Current.Sufficient,
            Interpretation = stage == EditorialStage.Scry ? answer.Interpretation : Current.Interpretation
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
                if (p.Offers.IsEmpty) return Skip(stage, "no_offers");
                var projection = Project(stage, p.Offers, token);
                if (projection.Sources.IsEmpty) return Skip(stage, "no_fitting_offers");
                Guard(token);
                var selection = await generation.SelectAsync(projection.Request, token).ConfigureAwait(false);
                Guard(token);
                EditorialProjectionBuilder.ValidateSelection(selection, projection, policy);
                var selected = selection.Handles.Select(h => projection.Sources.Single(e => e.Handle == h).Source).ToImmutableArray();
                var (direct, adjacent) = EditorialGraphs.Select(graph, selected);
                Save(Current with { Selected = selected, Direct = direct, Adjacent = adjacent,
                    FollowUp = selection.FollowUp, Hypothetical = selection.Hypothetical });
                return selected.IsEmpty ? "empty_selection" : "selection_validated";
            }
            case EditorialStage.Scry:
            {
                if (p.Selected.IsEmpty) return Skip(stage, "no_selected_evidence");
                var projection = Project(stage, p.Selected, token);
                if (projection.Sources.IsEmpty) throw new EditorialException(EditorialFailure.ContextBudget);
                await AnswerAsync(stage, projection, token).ConfigureAwait(false);
                return "answer_validated";
            }
            case EditorialStage.Apocrypha:
            {
                if (p.Selected.IsEmpty || p.Sufficient != Judgment.True)
                    return Skip(stage, "requires_accepted_sufficient_scry");
                var eligible = graph.Filter(n => n.Apocrypha == ApocryphaPermission.Allowed);
                var keys = eligible.Nodes.Select(n => n.Key).ToHashSet();
                var core = p.Selected.Where(keys.Contains).Select(EditorialGraphs.Article).ToHashSet();
                var neighbors = EditorialGraphs.Neighbors(eligible, core);
                if (neighbors.Count < policy.MinAdjacentArticles)
                    return Skip(stage, "eligible_connectivity_below_threshold");
                var sections = p.Selected.Where(keys.Contains).Concat(eligible.Nodes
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
                var research = Research;
                var decision = policy.Speculation(p, !research.DirectSections.IsEmpty);
                if (!decision.Run) return Skip(stage, decision.Reason);
                var projection = Project(stage, research.DirectSections, token);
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
            default: throw new InvalidOperationException("Unknown editorial stage.");
        }
    }
}
