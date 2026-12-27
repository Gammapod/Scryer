using Avalonia.Media;
using Scryer;

namespace Scryer.Desktop.View;

public static class EditorialResponsePresentation
{
    // The latest editorial turn is also retained in transcript history. Render
    // its projected response once, without suppressing earlier historical turns.
    public static bool RepresentedByProjection(InquiryLine line, EditorialTurnView? turn) =>
        turn is not null && line.TurnId == turn.Turn && line.Status == InquiryResponseStatus.Accepted &&
        !line.IsError && turn.Responses.Any(response =>
            response.Status == EditorialTurnResponseStatus.Accepted &&
            line.ResponseId == (response.Mode switch
            {
                EditorialResponseMode.Scry => HandoffResponseId.Scry,
                EditorialResponseMode.Apocrypha => HandoffResponseId.Apocrypha,
                EditorialResponseMode.Speculate => HandoffResponseId.Speculation,
                _ => (HandoffResponseId?)null
            }));

    public static string Label(EditorialResponseMode mode, EditorialTurnResponseStatus status) =>
        $"EDITORIAL / {mode} — {StatusLabel(status)}";

    public static string StatusLabel(EditorialTurnResponseStatus status) => status switch
    {
        EditorialTurnResponseStatus.Provisional => "LIVE / PROVISIONAL",
        EditorialTurnResponseStatus.Accepted => "ACCEPTED",
        EditorialTurnResponseStatus.Interrupted => "INTERRUPTED",
        _ => status.ToString().ToUpperInvariant()
    };

    public static IBrush StatusBrush(EditorialTurnResponseStatus status, InterfaceTheme theme) => status switch
    {
        EditorialTurnResponseStatus.Provisional => theme.Provisional,
        EditorialTurnResponseStatus.Interrupted => theme.Error,
        _ => theme.Accent
    };
}
