using System.Collections.Immutable;
using System.Threading.Channels;
using Scryer;

// Scripted presentation fixture only: no retrieval, provider, or generated content.
internal sealed class SyntheticSession : IInquirySession, IEditorialInquirySession, IProviderSettingsSession
{
    private readonly object gate = new();
    private readonly List<Channel<InquirySnapshot>> listeners = [];
    private readonly TimeSpan stepDelay;
    private InquirySnapshot snapshot = new(0, InquiryActivity.Ready,
        ImmutableList.Create(new InquiryLine(0, HandoffResponseId.Scry,
            "Synthetic browser fixture: stream, fail, transfer, offer transfer, settings recovery, settings reset. Provider settings and accounts are simulated; no provider, credentials or vault are connected.")
        { IsStaticOpening = true, EditorialOrigin = EditorialResponseOrigin.StaticOpening }), []);
    private EditorialOffer? activeOffer;
    private (Guid Id, string Question, EditorialOfferId? OfferId)? pendingTransfer;
    private long turn;
    private bool busy;
    private readonly SyntheticProviderSettings settings;

    internal SyntheticSession(TimeSpan? stepDelay = null)
    {
        this.stepDelay = stepDelay ?? TimeSpan.FromMilliseconds(1000);
        settings = new SyntheticProviderSettings(gate, () => busy, this.stepDelay);
    }
    public IProviderSettingsCapabilities ProviderSettings => settings;
    public EditorialCapabilityStatus EditorialAvailability => EditorialCapabilityStatus.Available;
    public InquiryView Attach()
    {
        lock (gate)
        {
            var channel = Channel.CreateUnbounded<InquirySnapshot>();
            listeners.Add(channel);
            return new InquiryView(snapshot, channel.Reader, () =>
            {
                lock (gate) { listeners.Remove(channel); channel.Writer.TryComplete(); }
            });
        }
    }
    public Task<bool> SubmitInquiryAsync(string inquiry) => Task.FromResult(false);
    public Task<bool> SubmitActionAsync(InquiryAction action) => Task.FromResult(false);
    public Task<bool> SelectRecordAsync(long menuId, int number) => Task.FromResult(false);
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number) => Task.FromResult(false);

    public Task<EditorialTurnSubmission> SubmitEditorialTurnAsync(string question,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            if (cancellationToken.IsCancellationRequested) return Result(EditorialTurnSubmissionStatus.Cancelled);
            if (busy || settings.Busy) return Result(EditorialTurnSubmissionStatus.Busy);
            if (string.IsNullOrWhiteSpace(question)) return Result(EditorialTurnSubmissionStatus.Failed);
            if (contextTransferConfirmation is not null)
            {
                var pending = pendingTransfer;
                pendingTransfer = null;
                if (pending is null || pending.Value.Id != contextTransferConfirmation ||
                    pending.Value.Question != question || pending.Value.OfferId is not null)
                    return Result(EditorialTurnSubmissionStatus.InvalidConfirmation);
                return Start(question, cancellationToken);
            }
            pendingTransfer = null;
            if (question.Trim().Equals("settings recovery", StringComparison.OrdinalIgnoreCase))
                settings.SetFixtureRecovery(true);
            else if (question.Trim().Equals("settings reset", StringComparison.OrdinalIgnoreCase))
                settings.SetFixtureRecovery(false);
            if (question.Trim().Equals("transfer", StringComparison.OrdinalIgnoreCase))
                return RequireTransfer(question, null);
            return Start(question, cancellationToken);
        }
    }

    public Task<EditorialTurnSubmission> SelectEditorialOfferAsync(EditorialOfferId offerId,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            if (cancellationToken.IsCancellationRequested) return Result(EditorialTurnSubmissionStatus.Cancelled);
            if (busy || settings.Busy) return Result(EditorialTurnSubmissionStatus.Busy);
            if (activeOffer is null || activeOffer.Id != offerId) return Result(EditorialTurnSubmissionStatus.StaleOffer);
            if (contextTransferConfirmation is not null)
            {
                var pending = pendingTransfer;
                pendingTransfer = null;
                if (pending is null || pending.Value.Id != contextTransferConfirmation ||
                    pending.Value.OfferId != offerId || pending.Value.Question != activeOffer.Inquiry)
                    return Result(EditorialTurnSubmissionStatus.InvalidConfirmation);
                return Start(activeOffer.Inquiry, cancellationToken);
            }
            pendingTransfer = null;
            if (activeOffer.Label == "Synthetic transfer")
                return RequireTransfer(activeOffer.Inquiry, offerId);
            return Start(activeOffer.Inquiry, cancellationToken);
        }
    }

    private Task<EditorialTurnSubmission> RequireTransfer(string question, EditorialOfferId? offerId)
    {
        var id = Guid.NewGuid();
        pendingTransfer = (id, question, offerId);
        return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.ContextTransferRequired,
            ContextTransfer: new EditorialContextTransfer(id, ["fixture/source-model"], "fixture/destination-model")));
    }

    // Called under gate: expires any prior offer at acceptance, before publishing progress.
    private Task<EditorialTurnSubmission> Start(string question, CancellationToken cancellationToken)
    {
        busy = true;
        activeOffer = null;
        pendingTransfer = null;
        var id = ++turn;
        var lines = snapshot.Conversation.Add(new InquiryLine(id, null, question, Action: InquiryActionKind.EditorialTurn));
        Publish(InquiryActivity.EditorialTurn, lines, Projection(id, EditorialTurnStatus.Running,
            EditorialTurnResponseStatus.Provisional, "Synthetic response begins", EditorialTurnStageStatus.Running));
        return CompleteAsync(id, lines, question.Trim().Equals("fail", StringComparison.OrdinalIgnoreCase),
            question.Trim().Equals("offer transfer", StringComparison.OrdinalIgnoreCase), cancellationToken);
    }

    private async Task<EditorialTurnSubmission> CompleteAsync(long id, ImmutableList<InquiryLine> lines, bool fail,
        bool transferOffer, CancellationToken token)
    {
        try
        {
            await Task.Delay(stepDelay, token);
            lock (gate) Publish(InquiryActivity.EditorialTurn, lines, Projection(id, EditorialTurnStatus.Running,
                EditorialTurnResponseStatus.Provisional, "Synthetic response begins and grows cumulatively.", EditorialTurnStageStatus.Running));
            await Task.Delay(stepDelay, token);
            lock (gate)
            {
                if (fail) return FinishInterrupted(id, lines, false);
                const string text = "Synthetic response begins and grows cumulatively. This accepted response is scripted, not evidence.";
                var citation = new EditorialCitation("Imaginary handbook: Clockwork garden", "Clockwork garden") { ArticleTitle = "Imaginary handbook" };
                var response = new EditorialTurnResponse(EditorialResponseMode.Scry, text, [citation.Label])
                    { Origin = EditorialResponseOrigin.Generated, EditorialCitations = [citation] };
                activeOffer = transferOffer
                    ? new EditorialOffer(new EditorialOfferId(Guid.NewGuid()), "Synthetic transfer") { Inquiry = "Tell me about Synthetic transfer" }
                    : new EditorialOffer(new EditorialOfferId(Guid.NewGuid()), "Clockwork garden") { Inquiry = "Tell me about Clockwork garden" };
                var view = new EditorialTurnView(id, EditorialTurnStatus.Completed,
                    [new(EditorialTurnStage.Scry, EditorialTurnStageStatus.Succeeded, "")], [response])
                    { OracleOffers = [activeOffer], OracleTopics = [activeOffer.Label] };
                lines = lines.Add(new InquiryLine(id, HandoffResponseId.Scry, text)
                    { EditorialOrigin = EditorialResponseOrigin.Generated, Citations = [citation.Label], EditorialCitations = [citation] });
                busy = false;
                Publish(InquiryActivity.Ready, lines, view);
                return new(EditorialTurnSubmissionStatus.Completed, view);
            }
        }
        catch (OperationCanceledException)
        {
            lock (gate) return FinishInterrupted(id, lines, true);
        }
    }

    private EditorialTurnSubmission FinishInterrupted(long id, ImmutableList<InquiryLine> lines, bool cancelled)
    {
        var current = snapshot.EditorialTurn?.Responses.FirstOrDefault()?.Text ?? "Synthetic response begins";
        var view = Projection(id, cancelled ? EditorialTurnStatus.Cancelled : EditorialTurnStatus.Failed,
            EditorialTurnResponseStatus.Interrupted, current,
            cancelled ? EditorialTurnStageStatus.Cancelled : EditorialTurnStageStatus.Failed);
        busy = false;
        Publish(InquiryActivity.Ready, lines, view);
        return new(cancelled ? EditorialTurnSubmissionStatus.Cancelled : EditorialTurnSubmissionStatus.Failed, view);
    }

    private static EditorialTurnView Projection(long id, EditorialTurnStatus status, EditorialTurnResponseStatus responseStatus,
        string text, EditorialTurnStageStatus stageStatus) => new(id, status,
        [new(EditorialTurnStage.Scry, stageStatus, stageStatus == EditorialTurnStageStatus.Failed ? "invalid_proposal" : "")],
        [new EditorialTurnResponse(EditorialResponseMode.Scry, text, [], responseStatus) { Origin = EditorialResponseOrigin.Generated }]);

    // All publishing and attachment operations share the gate: initial and subsequent updates are ordered.
    private void Publish(InquiryActivity activity, ImmutableList<InquiryLine> lines, EditorialTurnView view)
    {
        snapshot = new InquirySnapshot(snapshot.Revision + 1, activity, lines, []) { EditorialTurn = view };
        foreach (var listener in listeners) listener.Writer.TryWrite(snapshot);
    }
    private static Task<EditorialTurnSubmission> Result(EditorialTurnSubmissionStatus status) => Task.FromResult(new EditorialTurnSubmission(status));
}
