using System.Collections.Immutable;
using System.Threading.Channels;
using Scryer.Editorial;

namespace Scryer;

// The factory supplies a fresh, exclusively owned shell with this session's sink.
// The host still owns provider choice, authorization and any package lifetime.
public sealed class RunningInquirySession : IInquirySession, IEditorialInquirySession, IEditorialMetricsSession, IEditorialExportSession, IApplicationVersionSession
{
    public string? ApplicationVersion =>
        typeof(Shell).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion
        ?? typeof(Shell).Assembly.GetName().Version?.ToString();
    private readonly object gate = new();
    private readonly Shell shell;
    private readonly List<ChannelWriter<InquirySnapshot>> writers = [];
    private InquirySnapshot state = new(0, InquiryActivity.Ready, [], []);
    private long turn;
    private bool projectionFinished;
    private RecordSelectionReference? selectedRecordReference;
    private bool draining;
    private TaskCompletionSource? activeCommand;
    private readonly EditorialRunner? editorialRunner;
    public EditorialMetricsSnapshot EditorialMetrics => editorialRunner?.Metrics ?? EditorialMetricsCollector.Disabled;
    public EditorialExportSnapshot ExportSnapshot => editorialRunner?.ExportSnapshot
        ?? new(3, []);
    private EditorialContextTransfer? pendingEditorialTransfer;
    private string? pendingEditorialQuestion;
    private ImmutableArray<EditorialOffer> offers = [];
    private ImmutableArray<(SourceKey Article, EditorialOffer Offer)> graphOffers = [];
    private readonly EditorialResearchGraphProjection researchGraph = new();
    private EditorialOfferId? pendingOfferTransfer;
    public EditorialCapabilityStatus EditorialAvailability
    {
        get
        {
            var runner = editorialRunner;
            if (runner is null) return EditorialCapabilityStatus.Unavailable;
            if (runner.RecoveryRequired) return EditorialCapabilityStatus.RecoveryRequired;
            try
            {
                return runner.SelectionIdentity is null
                    ? EditorialCapabilityStatus.Unavailable : EditorialCapabilityStatus.Available;
            }
            catch (ProviderSetupRecoveryException)
            {
                return EditorialCapabilityStatus.RecoveryRequired;
            }
            catch (Exception)
            {
                return EditorialCapabilityStatus.Unavailable;
            }
        }
    }

    public RunningInquirySession(Func<Action<HandoffUpdate>, Shell> createShell, EditorialRunner? editorialRunner = null,
        string? openingText = null)
    {
        ArgumentNullException.ThrowIfNull(createShell);
        shell = createShell(Observe);
        this.editorialRunner = editorialRunner;
        if (editorialRunner is not null)
        {
            if (openingText is not null)
            {
                var opening = editorialRunner.Initialize(openingText);
                var projection = ProjectEditorialTurn(opening).Turn;
                var response = opening.Responses.Single();
                state = state with
                {
                    EditorialTurn = projection,
                    Conversation = state.Conversation
                        .Add(new(0, null, opening.Query, Action: InquiryActionKind.EditorialTurn) { IsStaticOpening = true })
                        .Add(new(0, HandoffResponseId.Scry, response.Text, Action: InquiryActionKind.EditorialTurn)
                        {
                            IsStaticOpening = true,
                            EditorialOrigin = response.Origin,
                            Citations = EditorialTopicDisplay.Citations(editorialRunner.SourceGraph, opening, response),
                            EditorialCitations = EditorialTopicDisplay.StructuredCitations(editorialRunner.SourceGraph, opening, response, researchGraph)
                        })
                };
            }
            editorialRunner.PacketUpdated += ObserveEditorialPacket;
            editorialRunner.ResponseProgress += ObserveEditorialResponse;
            state = state with { ResearchGraph = researchGraph.Build(editorialRunner, graphOffers) };
        }
    }

    public InquiryView Attach()
    {
        lock (gate)
        {
            var channel = Channel.CreateBounded<InquirySnapshot>(128);
            writers.Add(channel.Writer);
            return new(state, channel.Reader, () =>
            {
                lock (gate)
                {
                    writers.Remove(channel.Writer);
                    channel.Writer.TryComplete();
                }
            });
        }
    }

    // False means busy; an accepted command completes after Ready is published.
    public Task<bool> SubmitInquiryAsync(string inquiry) => SubmitActionAsync(new(InquiryActionKind.Scry, inquiry));

    // Permanently stop accepting commands and wait until the accepted shell operation and
    // its final projection have finished. This does not cancel work, dispose resources,
    // or close views. Command failures are observed through the command task, not drain.
    public Task DrainAsync()
    {
        lock (gate)
        {
            draining = true;
            offers = [];
            graphOffers = [];
            if (state.EditorialTurn is { } current && !current.OracleOffers.IsDefaultOrEmpty)
                Publish(state with { EditorialTurn = current with { OracleOffers = [] } });
            return activeCommand?.Task ?? Task.CompletedTask;
        }
    }

    public Task<bool> SubmitActionAsync(InquiryAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (!Enum.IsDefined(action.Kind)) throw new ArgumentOutOfRangeException(nameof(action));
        if (action.Kind is InquiryActionKind.RecordSelection or InquiryActionKind.EditorialTurn)
            throw new ArgumentException("Use the dedicated typed session method.", nameof(action));
        return SubmitCore(action, null);
    }

    public Task<EditorialTurnSubmission> SubmitEditorialTurnAsync(string question,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default)
        => SubmitEditorialTurnCore(question, contextTransferConfirmation, cancellationToken, null);

    private Task<EditorialTurnSubmission> SubmitEditorialTurnCore(string question,
        Guid? contextTransferConfirmation, CancellationToken cancellationToken, EditorialOfferId? offerId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(question);
        var query = question.Trim();
        if (cancellationToken.IsCancellationRequested)
            return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.Cancelled));
        var runner = editorialRunner;
        if (runner is null)
            return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.Unavailable));
        EditorialContextTransfer? transfer;
        EditorialContextTransfer? approvedTransfer = null;
        try
        {
            if (runner.SelectionIdentity is null)
                return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.Unavailable));
            if (runner.RecoveryRequired)
                return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.RecoveryRequired));
            transfer = runner.RequiredContextTransfer();
        }
        catch (ProviderSetupRecoveryException)
        {
            return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.RecoveryRequired));
        }
        catch (Exception)
        {
            return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.Failed));
        }
        runner.ValidateQuestion(query);
        if (transfer is not null && contextTransferConfirmation is null)
        {
            lock (gate)
            {
                pendingEditorialTransfer = transfer with { ConfirmationId = Guid.NewGuid() };
                pendingEditorialQuestion = query;
                pendingOfferTransfer = offerId;
                transfer = pendingEditorialTransfer;
            }
            return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.ContextTransferRequired,
                ContextTransfer: transfer));
        }
        if (transfer is null && contextTransferConfirmation is null)
        {
            lock (gate)
            {
                pendingEditorialTransfer = null;
                pendingEditorialQuestion = null;
                pendingOfferTransfer = null;
            }
        }
        if (contextTransferConfirmation is not null)
        {
            lock (gate)
            {
                if (pendingEditorialTransfer is null ||
                    pendingEditorialTransfer.ConfirmationId != contextTransferConfirmation ||
                    pendingOfferTransfer != offerId ||
                    !string.Equals(pendingEditorialQuestion, query, StringComparison.Ordinal) ||
                    transfer is null || !pendingEditorialTransfer.From.SequenceEqual(transfer.From) ||
                    pendingEditorialTransfer.To != transfer.To)
                {
                    pendingEditorialTransfer = null;
                    pendingEditorialQuestion = null;
                    pendingOfferTransfer = null;
                    return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.InvalidConfirmation));
                }
                approvedTransfer = pendingEditorialTransfer;
                pendingEditorialTransfer = null;
                pendingEditorialQuestion = null;
                pendingOfferTransfer = null;
            }
        }

        long turn;
        lock (gate)
        {
            if (draining || state.Activity != InquiryActivity.Ready)
                return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.Busy));
            offers = [];
            graphOffers = [];
            activeCommand = new(TaskCreationOptions.RunContinuationsAsynchronously);
            turn = ++this.turn;
            selectedRecordReference = null;
            Publish(state with
            {
                Activity = InquiryActivity.EditorialTurn,
                Conversation = state.Conversation.Add(new(turn, null, query, Action: InquiryActionKind.EditorialTurn)),
                RelatedTopics = null,
                RecordSearch = null,
                EditorialTurn = new(turn, EditorialTurnStatus.Running,
                    Enum.GetValues<EditorialTurnStage>()
                        .Select(stage => new EditorialTurnStageOutcome(stage, EditorialTurnStageStatus.Pending,
                            "not_started")).ToImmutableArray(), [])
            });
        }

        return Task.Run(async () =>
        {
            EditorialTurnSubmission submission = new(EditorialTurnSubmissionStatus.Failed);
            EditorialPacket? completedPacket = null;
            try
            {
                var packet = await runner.RunWithBoundTransferAsync(query, approvedTransfer,
                    cancellationToken).ConfigureAwait(false);
                completedPacket = packet;
                submission = ProjectEditorialTurn(packet);
                lock (gate)
                {
                    var lines = state.Conversation;
                    foreach (var response in packet.Responses)
                    {
                        var id = response.Mode switch
                        {
                            EditorialStage.Scry => HandoffResponseId.Scry,
                            EditorialStage.Apocrypha => HandoffResponseId.Apocrypha,
                            EditorialStage.Speculate => HandoffResponseId.Speculation,
                            _ => throw new InvalidOperationException("Unexpected editorial response mode.")
                        };
                        lines = lines.Add(new(turn, id, response.Text, Action: InquiryActionKind.EditorialTurn)
                        {
                            Citations = EditorialTopicDisplay.Citations(runner.SourceGraph, packet, response),
                            EditorialCitations = EditorialTopicDisplay.StructuredCitations(runner.SourceGraph, packet, response, researchGraph),
                            EditorialOrigin = response.Origin
                        });
                    }
                    state = state with { Conversation = lines };
                }
            }
            catch (EditorialException error) when (error.Failure == EditorialFailure.ContextTransferRequired)
            {
                // The accepted turn already invalidated its offer. Do not hand
                // out an unregistered proposal or automatically retry.
                submission = new(EditorialTurnSubmissionStatus.InvalidConfirmation);
            }
            catch (EditorialException error) when (error.Failure == EditorialFailure.Recovery)
            {
                submission = new(EditorialTurnSubmissionStatus.RecoveryRequired);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                submission = new(EditorialTurnSubmissionStatus.Cancelled);
            }
            catch (Exception)
            {
                submission = new(EditorialTurnSubmissionStatus.Failed);
            }
            finally
            {
                lock (gate)
                {
                    try
                    {
                        var editorialTurn = state.EditorialTurn;
                        if (editorialTurn is { Status: EditorialTurnStatus.Running } &&
                            submission.Turn is null)
                        {
                            var terminal = submission.Status == EditorialTurnSubmissionStatus.Cancelled
                                ? EditorialTurnStatus.Cancelled : EditorialTurnStatus.Failed;
                            editorialTurn = editorialTurn with
                            {
                                Status = terminal,
                                Stages = editorialTurn.Stages.Select(stage => stage.Status is
                                    EditorialTurnStageStatus.Pending or EditorialTurnStageStatus.Running
                                        ? stage with
                                        {
                                            Status = terminal == EditorialTurnStatus.Cancelled
                                                ? EditorialTurnStageStatus.Cancelled
                                                : EditorialTurnStageStatus.Failed,
                                            Reason = terminal == EditorialTurnStatus.Cancelled
                                                ? "cancellation_requested" : "turn_failed"
                                        }
                                        : stage).ToImmutableArray()
                            };
                        }
                        if (!draining && editorialTurn is not null && submission.Turn is not null)
                        {
                            graphOffers = completedPacket is not null && completedPacket.Stages.Any(stage =>
                                stage.Stage == EditorialStage.Oracle && stage.Status == StageStatus.Succeeded)
                                ? completedPacket.Suggestions.Select(suggestion =>
                                {
                                    var label = EditorialTopicDisplay.Label(runner.SourceGraph, suggestion.Article);
                                    return (suggestion.Article, Offer: new EditorialOffer(new(Guid.NewGuid()), label)
                                        { Inquiry = $"Tell me about {label}" });
                                }).Where(item => item.Offer.Label != EditorialTopicDisplay.Unavailable &&
                                    IsOfferQuery(item.Offer.Inquiry)).ToImmutableArray()
                                : [];
                            offers = graphOffers.Select(item => item.Offer).ToImmutableArray();
                            editorialTurn = editorialTurn with { OracleOffers = offers };
                        }
                        if (submission.Turn is not null && editorialTurn is not null)
                            submission = submission with { Turn = editorialTurn };
                        Publish(state with { Activity = InquiryActivity.Ready, EditorialTurn = editorialTurn });
                    }
                    finally
                    {
                        activeCommand!.TrySetResult();
                        activeCommand = null;
                    }
                }
            }
            return submission;
        });
    }

    private bool IsOfferQuery(string label)
    {
        try { editorialRunner!.ValidateQuestion(label); return true; }
        catch (Exception) { return false; }
    }

    public Task<EditorialTurnSubmission> SelectEditorialOfferAsync(EditorialOfferId offerId,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            if (draining || state.Activity != InquiryActivity.Ready)
                return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.Busy));
            var offer = offers.FirstOrDefault(item => item.Id == offerId);
            if (offer is null)
                return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.StaleOffer));
            if (contextTransferConfirmation is not null && pendingOfferTransfer != offerId)
                return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.InvalidConfirmation));
            return SubmitEditorialTurnCore(offer.Inquiry, contextTransferConfirmation, cancellationToken, offerId);
        }
    }

    private void ObserveEditorialPacket(EditorialPacket packet)
    {
        lock (gate)
        {
            var projected = ProjectEditorialTurn(packet, state.EditorialTurn).Turn;
            if (projected is not null) Publish(state with { EditorialTurn = projected });
        }
    }

    private void ObserveEditorialResponse(EditorialStage stage, string text)
    {
        lock (gate)
        {
            if (state.Activity != InquiryActivity.EditorialTurn || state.EditorialTurn is not { } turn) return;
            var mode = stage == EditorialStage.NullReading ? EditorialResponseMode.Scry :
                Enum.Parse<EditorialResponseMode>(stage.ToString());
            var response = new EditorialTurnResponse(mode, text, [], EditorialTurnResponseStatus.Provisional)
                { Origin = stage == EditorialStage.NullReading ? EditorialResponseOrigin.NullReading : EditorialResponseOrigin.Generated };
            var existing = -1;
            for (var i = 0; i < turn.Responses.Length; i++)
                if (turn.Responses[i].Mode == mode) { existing = i; break; }
            var responses = existing < 0 ? turn.Responses.Add(response) : turn.Responses.SetItem(existing, response);
            Publish(state with { EditorialTurn = turn with { Responses = responses } });
        }
    }

    private EditorialTurnSubmission ProjectEditorialTurn(EditorialPacket packet, EditorialTurnView? prior = null)
    {
        var stages = packet.Stages.Select(stage => new EditorialTurnStageOutcome(
            Enum.Parse<EditorialTurnStage>(stage.Stage.ToString()),
            Enum.Parse<EditorialTurnStageStatus>(stage.Status.ToString()), stage.Reason,
            stage.DiagnosticReference)).ToImmutableArray();
        var accepted = packet.Responses.Select(response => new EditorialTurnResponse(
            Enum.Parse<EditorialResponseMode>(response.Mode.ToString()), response.Text,
            EditorialTopicDisplay.Citations(editorialRunner!.SourceGraph, packet, response),
            EditorialTurnResponseStatus.Accepted)
            {
                EditorialCitations = EditorialTopicDisplay.StructuredCitations(editorialRunner!.SourceGraph, packet, response, researchGraph),
                Origin = response.Origin
            }).ToImmutableArray();
        var acceptedModes = accepted.Select(response => response.Mode).ToHashSet();
        var status = Enum.Parse<EditorialTurnStatus>(packet.Status.ToString());
        var responses = (prior?.Responses ?? []).Where(response => !acceptedModes.Contains(response.Mode))
            .Select(response => status == EditorialTurnStatus.Running ? response :
                response with { Status = EditorialTurnResponseStatus.Interrupted })
            .Concat(accepted).ToImmutableArray();
        var submissionStatus = status switch
        {
            EditorialTurnStatus.Completed => EditorialTurnSubmissionStatus.Completed,
            EditorialTurnStatus.Partial => EditorialTurnSubmissionStatus.Partial,
            EditorialTurnStatus.Cancelled => EditorialTurnSubmissionStatus.Cancelled,
            _ => EditorialTurnSubmissionStatus.Failed
        };
        var topics = packet.Stages.Any(stage => stage.Stage == EditorialStage.Oracle &&
            stage.Status == StageStatus.Succeeded)
            ? EditorialTopicDisplay.Suggestions(editorialRunner!.SourceGraph, packet) : [];
        return new(submissionStatus, new EditorialTurnView(packet.Turn, status, stages, responses)
        {
            OracleTopics = topics,
            IsStaticOpening = packet.IsStaticOpening
        });
    }

    private Task<bool> SubmitCore(InquiryAction action, string? selectedRecord,
        RecordSelectionReference? selectionReference = null)
    {
        if (action.Kind == InquiryActionKind.Scry) ArgumentException.ThrowIfNullOrWhiteSpace(action.Query);
        var query = action.Query?.Trim() ?? "";
        lock (gate)
        {
            if (draining || state.Activity != InquiryActivity.Ready) return Task.FromResult(false);
            offers = [];
            graphOffers = [];
            activeCommand = new(TaskCreationOptions.RunContinuationsAsynchronously);
            turn++;
            selectedRecordReference = selectionReference;
            projectionFinished = false;
            Publish(state with { Activity = InquiryActivity.Searching,
                Conversation = state.Conversation.Add(new(turn, null, query, Action: action.Kind)),
                RelatedTopics = null, RecordSearch = null,
                EditorialTurn = state.EditorialTurn is { } current
                    ? current with { OracleOffers = [] } : null });
        }
        return Task.Run(() =>
        {
            var failed = false;
            try
            {
                shell.ExecuteAction(action.Kind, selectedRecord ?? query);
                if (!projectionFinished)
                    throw new NotSupportedException("This inquiry took a path not fully supported by the display API.");
                return true;
            }
            catch
            {
                failed = true;
                throw;
            }
            finally
            {
                lock (gate)
                {
                    try
                    {
                        var lines = state.Conversation;
                        for (var i = 0; i < lines.Count; i++)
                        {
                            var line = lines[i];
                            if (line.TurnId != turn || line.Status != InquiryResponseStatus.Provisional) continue;
                            lines = lines.SetItem(i, line with { Text = "The response could not complete. Please try again.",
                                IsError = true, Status = InquiryResponseStatus.Interrupted,
                                ScryError = line.ResponseId == HandoffResponseId.Scry ? ScryErrorKind.LookupFailed : null });
                        }
                        if (failed)
                        {
                            var id = state.Activity switch
                            {
                                InquiryActivity.Oracle => HandoffResponseId.Oracle,
                                InquiryActivity.Speculation => HandoffResponseId.Speculation,
                                InquiryActivity.Apocrypha => HandoffResponseId.Apocrypha,
                                _ => action.Kind switch
                                {
                                    InquiryActionKind.Scry => HandoffResponseId.Scry,
                                    InquiryActionKind.Oracle => HandoffResponseId.Oracle,
                                    InquiryActionKind.Speculation => HandoffResponseId.Speculation,
                                    InquiryActionKind.Apocrypha => HandoffResponseId.Apocrypha,
                                    InquiryActionKind.RecordSelection => HandoffResponseId.Record,
                                    _ => (HandoffResponseId?)null
                                }
                            };
                            if (id is not null && !lines.Any(x => x.TurnId == turn && x.ResponseId == id))
                                lines = lines.Add(new(turn, id, "The response could not complete. Please try again.",
                                    true, id == HandoffResponseId.Scry ? ScryErrorKind.LookupFailed : null,
                                    InquiryResponseStatus.Interrupted));
                            if (action.Kind == InquiryActionKind.Scour && state.RecordSearch is null)
                            {
                                var report = new RecordSearchReport(turn, RecordSearchStatus.Failed, [], false);
                                state = state with { RecordSearch = report };
                                lines = lines.Add(new(turn, HandoffResponseId.RecordSearch, "", true,
                                    Status: InquiryResponseStatus.Interrupted, RecordSearch: report));
                            }
                        }
                        state = state with { Conversation = lines };
                        Publish(state with { Activity = InquiryActivity.Ready });
                    }
                    finally
                    {
                        activeCommand!.TrySetResult();
                        activeCommand = null;
                    }
                }
            }
        });
    }

    public Task<bool> SelectRecordAsync(long menuId, int number)
    {
        lock (gate)
        {
            if (draining || state.Activity != InquiryActivity.Ready || state.RecordSearch?.MenuId != menuId)
                return Task.FromResult(false);
            var valid = shell.TryConsumeRecord(menuId, number, out var id);
            if (!valid)
            {
                Publish(state with { RecordSearch = null });
                return Task.FromResult(false);
            }
            return SubmitCore(new(InquiryActionKind.RecordSelection, $"Record {number}"), id,
                new RecordSelectionReference(menuId, number));
        }
    }

    // A stale ID cannot invalidate a newer offer; an invalid index consumes the matching offer.
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number)
    {
        lock (gate)
        {
            if (draining || state.Activity != InquiryActivity.Ready || state.RelatedTopics?.Id != menuId)
                return Task.FromResult(false);
            var valid = shell.TryConsumeRelated(menuId, number, out var title);
            if (!valid)
            {
                Publish(state with { RelatedTopics = null });
                return Task.FromResult(false);
            }
            return SubmitInquiryAsync(title);
        }
    }

    private void Observe(HandoffUpdate update)
    {
        lock (gate)
        {
            void SetResponse(InquiryLine line)
            {
                var index = state.Conversation.FindLastIndex(x => x.TurnId == line.TurnId &&
                    x.ResponseId == line.ResponseId);
                Publish(state with { Conversation = index < 0
                    ? state.Conversation.Add(line) : state.Conversation.SetItem(index, line) });
            }
            switch (update)
            {
                case HandoffUpdate.RecordSearchCompleted search:
                    Publish(state with { RecordSearch = search.Report,
                        Conversation = state.Conversation.Add(new(search.TurnId, HandoffResponseId.RecordSearch, "",
                            search.Report.Status != RecordSearchStatus.Success, RecordSearch: search.Report)) });
                    break;
                case HandoffUpdate.RecordOutcome record:
                    SetResponse(new(record.TurnId, HandoffResponseId.Record,
                        record.Body ?? "Record unavailable.", record.Body is null,
                        Status: record.Body is null ? InquiryResponseStatus.Interrupted : InquiryResponseStatus.Accepted)
                        { RecordSelection = record.Body is null ? null : selectedRecordReference });
                    break;
                case HandoffUpdate.RelatedOffered offer:
                    Publish(state with { RelatedTopics = new(offer.Id, offer.TurnId, offer.Titles) });
                    break;
                case HandoffUpdate.Fragment fragment:
                    var existing = state.Conversation.LastOrDefault(x => x.TurnId == fragment.TurnId &&
                        x.ResponseId == fragment.ResponseId && x.Status == InquiryResponseStatus.Provisional);
                    SetResponse(new(fragment.TurnId, fragment.ResponseId, (existing?.Text ?? "") + fragment.Text,
                        Status: InquiryResponseStatus.Provisional));
                    break;
                case HandoffUpdate.Diagnostic diagnostic:
                    Publish(state with { Diagnostics = state.Diagnostics.Add(new(diagnostic.TurnId, diagnostic.Kind)) });
                    break;
                case HandoffUpdate.StageReached stage:
                    Publish(state with { Stages = state.Stages.Add(new(stage.TurnId, stage.Stage)) });
                    break;
                case HandoffUpdate.ScryError e:
                    var message = e.Kind == ScryErrorKind.Rejected
                        ? "The scry response did not pass validation. Please try again."
                        : "The scry could not complete. Please try again.";
                    SetResponse(new(e.TurnId, HandoffResponseId.Scry, message, true, e.Kind,
                        e.Kind == ScryErrorKind.Rejected ? InquiryResponseStatus.Rejected : InquiryResponseStatus.Interrupted));
                    break;
                case HandoffUpdate.ScryResult s:
                    SetResponse(new(s.TurnId, s.ResponseId, s.Text));
                    break;
                case HandoffUpdate.Fallback f:
                    Publish(state with { Trace = state.Trace.Add(new(f.TurnId, f.Reason)) });
                    break;
                case HandoffUpdate.OracleStarted:
                    Publish(state with { Activity = InquiryActivity.Oracle });
                    break;
                case HandoffUpdate.OracleOutcome o:
                    SetResponse(new(o.TurnId, o.ResponseId,
                        o.IsError ? "The oracle could not complete. Please try again." : o.Text,
                        o.IsError, Status: o.Status));
                    break;
                case HandoffUpdate.CreativeStarted c:
                    Publish(state with { Activity = c.ResponseId == HandoffResponseId.Speculation
                        ? InquiryActivity.Speculation : InquiryActivity.Apocrypha });
                    break;
                case HandoffUpdate.CreativeOutcome c:
                    SetResponse(new(c.TurnId, c.ResponseId,
                        c.Text ?? "The creative response could not be completed. Please try again.", c.Text is null,
                        Status: c.Text is null && c.Status == InquiryResponseStatus.Accepted
                            ? InquiryResponseStatus.Interrupted : c.Status));
                    break;
                case HandoffUpdate.Ready:
                    projectionFinished = true;
                    break;
            }
        }
    }

    // Caller holds gate. Never block the command on a view or silently skip a revision.
    private void Publish(InquirySnapshot next)
    {
        state = next with { Revision = state.Revision + 1,
            ResearchGraph = editorialRunner is null ? null : researchGraph.Build(editorialRunner, graphOffers) };
        for (var i = writers.Count - 1; i >= 0; i--)
        {
            if (writers[i].TryWrite(state)) continue;
            writers[i].TryComplete(new InvalidOperationException("Display subscription fell behind. Attach again."));
            writers.RemoveAt(i);
        }
    }
}
