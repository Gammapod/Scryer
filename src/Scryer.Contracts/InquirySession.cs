using System.Collections.Immutable;
using System.Threading.Channels;

namespace Scryer;

// Frontend-facing contracts; runtime behavior remains application-owned.
public enum InquiryActivity { Ready, Searching, Oracle, Speculation, Apocrypha }
public enum InquiryResponseStatus { Accepted, Provisional, Rejected, Interrupted }
public enum InquiryActionKind { Scry, Oracle, Speculation, Apocrypha, Scour, RecordSelection }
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
    public RecordSelectionReference? RecordSelection { get; init; }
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
}

public interface IInquirySession
{
    InquiryView Attach();
    Task<bool> SubmitInquiryAsync(string inquiry);
    Task<bool> SubmitActionAsync(InquiryAction action);
    Task<bool> SelectRecordAsync(long menuId, int number);
    Task<bool> SelectRelatedTopicAsync(long menuId, int number);
}

public sealed class InquiryView(InquirySnapshot initial, ChannelReader<InquirySnapshot> updates, Action detach) : IDisposable
{
    public InquirySnapshot Initial { get; } = initial;
    public ChannelReader<InquirySnapshot> Updates { get; } = updates;
    public void Dispose() => detach();
}
