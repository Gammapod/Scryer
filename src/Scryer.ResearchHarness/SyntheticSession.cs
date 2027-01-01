using System.Collections.Immutable;
using System.Threading.Channels;
using Scryer;

// A deliberately scripted contract fixture, not a runner or a provider.
internal sealed class SyntheticSession : IInquirySession, IEditorialInquirySession, IDisposable
{
    public static readonly EditorialResearchNodeId A = new(Guid.Parse("00000000-0000-0000-0000-000000000001"));
    public static readonly EditorialResearchNodeId B = new(Guid.Parse("00000000-0000-0000-0000-000000000002"));
    private static readonly EditorialResearchEdgeId Edge = new(Guid.Parse("00000000-0000-0000-0000-000000000101"));
    public static readonly EditorialOfferId Offer = new(Guid.Parse("00000000-0000-0000-0000-000000000201"));
    private readonly List<Channel<InquirySnapshot>> subscribers = [];
    private long revision;
    private int stage;
    private bool disposed;
    public string? LastQuestion { get; private set; }
    public EditorialOfferId? LastOffer { get; private set; }

    public string Description => stage switch
    {
        0 => "0: duplicate titles, accepted citation and current offer",
        1 => "1: retained citation changed, offer expired",
        2 => "2: B departed",
        _ => "3: B reentered with the same opaque identity"
    };

    public EditorialCapabilityStatus EditorialAvailability => EditorialCapabilityStatus.Available;

    public InquiryView Attach()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var channel = Channel.CreateUnbounded<InquirySnapshot>();
        subscribers.Add(channel);
        return new InquiryView(Snapshot(), channel.Reader, () =>
        {
            subscribers.Remove(channel);
            channel.Writer.TryComplete();
        });
    }

    public void Next()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        stage = (stage + 1) % 4;
        revision++;
        var snapshot = Snapshot();
        foreach (var subscriber in subscribers.ToArray()) subscriber.Writer.TryWrite(snapshot);
    }

    private InquirySnapshot Snapshot()
    {
        var citation = new EditorialCitation(stage == 1 ? "Synthetic revised section" : "Synthetic first section",
            stage == 1 ? "Revised section" : "First section") { ArticleId = A, ArticleTitle = "Same synthetic title" };
        var a = new EditorialResearchGraphNode(A, "Same synthetic title", true, false, false, [])
            { ResolvedCitations = [citation] };
        var b = new EditorialResearchGraphNode(B, "Same synthetic title", false, false, stage == 0,
            stage == 0 ? [Offer] : []);
        var graph = new EditorialResearchGraphSnapshot(stage == 2 ? [a] : [a, b],
            stage == 2 ? [] : [new EditorialResearchGraphEdge(Edge, A, B, "related")], false);
        var turn = new EditorialTurnView(1, EditorialTurnStatus.Completed, [], [])
        {
            OracleOffers = stage == 0 ? [new EditorialOffer(Offer, "Synthetic offer")
                { Inquiry = "Tell me about Synthetic offer" }] : []
        };
        return new InquirySnapshot(revision, InquiryActivity.Ready, ImmutableList<InquiryLine>.Empty, [])
            { ResearchGraph = graph, EditorialTurn = turn };
    }

    public Task<bool> SubmitInquiryAsync(string inquiry) => Task.FromResult(false);
    public Task<bool> SubmitActionAsync(InquiryAction action) => Task.FromResult(false);
    public Task<bool> SelectRecordAsync(long menuId, int number) => Task.FromResult(false);
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number) => Task.FromResult(false);
    public Task<EditorialTurnSubmission> SubmitEditorialTurnAsync(string question,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default) =>
        RecordQuestion(question);
    public Task<EditorialTurnSubmission> SelectEditorialOfferAsync(EditorialOfferId offerId,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default) =>
        RecordOffer(offerId);

    private Task<EditorialTurnSubmission> RecordQuestion(string question)
    {
        LastQuestion = question;
        return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.Unavailable));
    }

    private Task<EditorialTurnSubmission> RecordOffer(EditorialOfferId offerId)
    {
        LastOffer = offerId;
        return Task.FromResult(new EditorialTurnSubmission(stage == 0 && offerId == Offer
            ? EditorialTurnSubmissionStatus.Unavailable : EditorialTurnSubmissionStatus.StaleOffer));
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var subscriber in subscribers) subscriber.Writer.TryComplete();
        subscribers.Clear();
    }
}
