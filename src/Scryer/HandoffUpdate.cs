namespace Scryer;

// Synchronous display feed for accepted scry answers and early oracle handoffs.
// Response IDs are scoped to a turn; these are not provider history or evidence.
public abstract record HandoffUpdate(long TurnId)
{
    public sealed record Inquiry(long TurnId, string Query) : HandoffUpdate(TurnId);
    public sealed record StageReached(long TurnId, ScryStage Stage) : HandoffUpdate(TurnId);
    public sealed record Fragment(long TurnId, HandoffResponseId ResponseId, string Text) : HandoffUpdate(TurnId);
    public sealed record Diagnostic(long TurnId, InquiryDiagnosticKind Kind) : HandoffUpdate(TurnId);
    public sealed record RelatedOffered(long TurnId, long Id, System.Collections.Immutable.ImmutableArray<string> Titles) : HandoffUpdate(TurnId);
    public sealed record RecordSearchCompleted(long TurnId, RecordSearchReport Report) : HandoffUpdate(TurnId);
    public sealed record RecordOutcome(long TurnId, string? Body) : HandoffUpdate(TurnId);
    public sealed record ScryResult(long TurnId, string Text) : HandoffUpdate(TurnId)
    {
        public HandoffResponseId ResponseId => HandoffResponseId.Scry;
    }
    public sealed record Fallback(long TurnId, FallbackReason Reason) : HandoffUpdate(TurnId);
    // No provider draft, exception or source text in the observable failure.
    public sealed record ScryError(long TurnId, ScryErrorKind Kind) : HandoffUpdate(TurnId);
    public sealed record OracleStarted(long TurnId) : HandoffUpdate(TurnId)
    {
        public HandoffResponseId ResponseId => HandoffResponseId.Oracle;
    }
    public sealed record OracleOutcome(long TurnId, string Text, bool IsError,
        InquiryResponseStatus Status = InquiryResponseStatus.Accepted) : HandoffUpdate(TurnId)
    {
        public HandoffResponseId ResponseId => HandoffResponseId.Oracle;
    }
    public sealed record CreativeStarted(long TurnId, HandoffResponseId ResponseId) : HandoffUpdate(TurnId);
    public sealed record CreativeOutcome(long TurnId, HandoffResponseId ResponseId, string? Text,
        InquiryResponseStatus Status = InquiryResponseStatus.Accepted) : HandoffUpdate(TurnId);
    public sealed record Ready(long TurnId) : HandoffUpdate(TurnId);
}

internal sealed class HandoffPresentation(TextWriter terminal, Action<HandoffUpdate>? observe)
{
    public void Notify(HandoffUpdate update) => observe?.Invoke(update);
    public void ScryError(long turnId, ScryErrorKind kind, string cliMessage)
    {
        if (kind == ScryErrorKind.Rejected) terminal.WriteLine();
        terminal.WriteLine(cliMessage);
        if (kind == ScryErrorKind.Rejected) terminal.WriteLine();
        observe?.Invoke(new HandoffUpdate.ScryError(turnId, kind));
    }

    public void Publish(HandoffUpdate update, bool alreadyDisplayed = false, string? cliMessage = null)
    {
        switch (update)
        {
            case HandoffUpdate.ScryResult result:
                if (!alreadyDisplayed)
                {
                    terminal.WriteLine();
                    terminal.WriteLine(result.Text);
                }
                terminal.WriteLine();
                break;
            case HandoffUpdate.OracleStarted:
                terminal.WriteLine("[ORACLE] (automatic)");
                break;
            case HandoffUpdate.OracleOutcome outcome when !alreadyDisplayed:
                terminal.WriteLine(outcome.Text);
                break;
            case HandoffUpdate.CreativeOutcome { Text: not null } creative when !alreadyDisplayed:
                terminal.WriteLine();
                terminal.WriteLine(creative.Text);
                terminal.WriteLine();
                break;
            case HandoffUpdate.Diagnostic { Kind: InquiryDiagnosticKind.ApocryphaRelationshipFailure }:
                terminal.WriteLine(cliMessage ?? "Apocrypha could not check evidence relationships.");
                break;
        }
        observe?.Invoke(update);
    }
}
