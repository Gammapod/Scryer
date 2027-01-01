using System.Collections.Immutable;
using System.Threading.Channels;

namespace Scryer;

// Frontend-facing contracts; runtime behavior remains application-owned.
public enum InquiryActivity { Ready, Searching, Oracle, Speculation, Apocrypha, EditorialTurn }
public enum InquiryResponseStatus { Accepted, Provisional, Rejected, Interrupted }
public enum InquiryActionKind { Scry, Oracle, Speculation, Apocrypha, Scour, RecordSelection, EditorialTurn }
public enum HandoffResponseId { Scry, Oracle, Speculation, Apocrypha, Record, RecordSearch }
public enum ScryErrorKind { Rejected, LookupFailed }
public enum ScryStage { Search, Selection, Composition, Validation }
public enum InquiryDiagnosticKind { ApocryphaRelationshipFailure }
public enum FallbackReason { NoMatch, EmptySelection }
public enum ScourColumn { Id, Title, Type, Sender }
public enum RecordSearchStatus { Success, InvalidQuery, Unavailable, Failed }

public sealed record InquiryAction(InquiryActionKind Kind, string? Query = null);
public sealed record RelatedTopicMenu(long Id, long TurnId, ImmutableArray<string> Titles);
public sealed record RecordSearchCell(ScourColumn Column, string Value);
public sealed record RecordSearchRow(ImmutableArray<RecordSearchCell> Cells, bool Locked);
public sealed record RecordSearchReport(long TurnId, RecordSearchStatus Status, ImmutableArray<RecordSearchRow> Rows,
    bool More, bool UnsafeMetadataOmitted = false, long? MenuId = null);
public sealed record RecordSelectionReference(long MenuId, int Number);
public sealed record InquiryLine(long TurnId, HandoffResponseId? ResponseId, string Text, bool IsError = false,
    ScryErrorKind? ScryError = null, InquiryResponseStatus Status = InquiryResponseStatus.Accepted,
    InquiryActionKind? Action = null, RecordSearchReport? RecordSearch = null)
{
    public bool IsStaticOpening { get; init; }
    // Null for non-editorial transcript entries.
    public EditorialResponseOrigin? EditorialOrigin { get; init; }
    public RecordSelectionReference? RecordSelection { get; init; }
    // Accepted editorial citation labels, retained with their transcript entry.
    public ImmutableArray<string> Citations { get; init; } = [];
    // Null subsection title means the source could not be safely resolved.
    public ImmutableArray<EditorialCitation> EditorialCitations { get; init; } = [];
}
public sealed record InquiryFallback(long TurnId, FallbackReason Reason);
public sealed record InquiryStage(long TurnId, ScryStage Stage);
public sealed record InquiryDiagnostic(long TurnId, InquiryDiagnosticKind Kind);
public sealed record InquirySnapshot(long Revision, InquiryActivity Activity,
    ImmutableList<InquiryLine> Conversation, ImmutableArray<InquiryFallback> Trace)
{
    public ImmutableList<InquiryLine> Transcript => Conversation;
    public ImmutableArray<InquiryStage> Stages { get; init; } = [];
    public ImmutableArray<InquiryDiagnostic> Diagnostics { get; init; } = [];
    public RelatedTopicMenu? RelatedTopics { get; init; }
    public RecordSearchReport? RecordSearch { get; init; }
    public EditorialTurnView? EditorialTurn { get; init; }
    // Null when this session has no editorial runner.
    public EditorialResearchGraphSnapshot? ResearchGraph { get; init; }
}

public interface IInquirySession
{
    InquiryView Attach();
    Task<bool> SubmitInquiryAsync(string inquiry);
    Task<bool> SubmitActionAsync(InquiryAction action);
    Task<bool> SelectRecordAsync(long menuId, int number);
    Task<bool> SelectRelatedTopicAsync(long menuId, int number);
}

// Optional capability: an ordinary inquiry session does not imply a configured
// editorial provider. The host owns startup approval and provider selection.
public interface IEditorialInquirySession
{
    EditorialCapabilityStatus EditorialAvailability { get; }
    Task<EditorialTurnSubmission> SubmitEditorialTurnAsync(string question,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default);
    Task<EditorialTurnSubmission> SelectEditorialOfferAsync(EditorialOfferId offerId,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default);
}

public readonly record struct EditorialOfferId(Guid Value);
public readonly record struct EditorialResearchNodeId(Guid Value);
public readonly record struct EditorialResearchEdgeId(Guid Value);
public sealed record EditorialResearchGraphNode(EditorialResearchNodeId Id, string Title,
    bool Cited, bool StartingResearch, bool Suggested, ImmutableArray<EditorialOfferId> OfferIds)
{
    // Occurrences in the graph's rolling packet window, including static opening.
    // Legacy runner-local references must not be joined to session transcript turns.
    public ImmutableArray<EditorialResearchCitationReference> Citations { get; init; } = [];
    // Accepted, uniquely resolved display occurrences in packet/response/citation order.
    public ImmutableArray<EditorialCitation> ResolvedCitations { get; init; } = [];
    // Created runner packets since the most recent accepted non-opening citation;
    // null means unavailable, including when later citation identity is ambiguous.
    public int? CitationRecencyPackets { get; init; }
}
public sealed record EditorialResearchCitationReference(long Turn, EditorialResponseMode Mode, int CitationIndex);
public sealed record EditorialResearchGraphEdge(EditorialResearchEdgeId Id, EditorialResearchNodeId From,
    EditorialResearchNodeId To, string? Kind);
public sealed record EditorialResearchGraphSnapshot(ImmutableArray<EditorialResearchGraphNode> Nodes,
    ImmutableArray<EditorialResearchGraphEdge> Edges, bool Truncated);
public sealed record EditorialOffer(EditorialOfferId Id, string Label)
{
    // Exact host-owned inquiry submitted when this offer is selected.
    public string Inquiry { get; init; } = "";
}
public sealed record EditorialCitation(string Label, string? SubsectionTitle)
{
    // Presentation title, not a source identity; null when resolution is unavailable.
    public string? ArticleTitle { get; init; }
    // Opaque session-local article identity; null when resolution is unsafe or unavailable.
    public EditorialResearchNodeId? ArticleId { get; init; }
}
public enum EditorialCapabilityStatus { Available, Unavailable, RecoveryRequired }
public enum EditorialTurnStage { Dowsing, Augury, Scry, Apocrypha, Speculate, Oracle, NullReading }
public enum EditorialTurnStageStatus { Pending, Running, Succeeded, Skipped, Failed, Cancelled }
public enum EditorialTurnStatus { Running, Completed, Partial, Failed, Cancelled }
public enum EditorialTurnSubmissionStatus
{
    Completed, Partial, Failed, Cancelled, Busy, ContextTransferRequired,
    Unavailable, RecoveryRequired, InvalidConfirmation, StaleOffer
}
public enum EditorialResponseMode { Scry, Apocrypha, Speculate }
public enum EditorialTurnResponseStatus { Provisional, Accepted, Interrupted }
// Unknown is the safe default for older or externally constructed responses.
public enum EditorialResponseOrigin { Unknown, Generated, NullReading, StaticOpening }
public sealed record EditorialTurnStageOutcome(EditorialTurnStage Stage, EditorialTurnStageStatus Status,
    string Reason, string? DiagnosticReference = null);
public sealed record EditorialTurnResponse(EditorialResponseMode Mode, string Text, ImmutableArray<string> Citations,
    EditorialTurnResponseStatus Status = EditorialTurnResponseStatus.Accepted)
{
    public ImmutableArray<EditorialCitation> EditorialCitations { get; init; } = [];
    public EditorialResponseOrigin Origin { get; init; } = EditorialResponseOrigin.Unknown;
}
public sealed record EditorialContextTransfer(Guid ConfirmationId, ImmutableArray<string> From, string To);
public sealed record EditorialTurnView(long Turn, EditorialTurnStatus Status,
    ImmutableArray<EditorialTurnStageOutcome> Stages, ImmutableArray<EditorialTurnResponse> Responses)
{
    public bool IsStaticOpening { get; init; }
    // Display labels are not source identities or evidence.
    public ImmutableArray<string> OracleTopics { get; init; } = [];
    public ImmutableArray<EditorialOffer> OracleOffers { get; init; } = [];
}
public sealed record EditorialTurnSubmission(EditorialTurnSubmissionStatus Status,
    EditorialTurnView? Turn = null, EditorialContextTransfer? ContextTransfer = null);

public sealed class InquiryView(InquirySnapshot initial, ChannelReader<InquirySnapshot> updates, Action detach) : IDisposable
{
    public InquirySnapshot Initial { get; } = initial;
    public ChannelReader<InquirySnapshot> Updates { get; } = updates;
    public void Dispose() => detach();
}
