using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Scryer;

namespace Scryer.Desktop.View;

public static class EditorialResponsePresentation
{
    // A Button keeps keyboard and automation activation while presenting an
    // in-terminal link rather than opening an external URL.
    public static Button OracleLink(EditorialOffer offer, int number, IBrush foreground, bool enabled,
        Func<EditorialOfferId, Task> activate)
    {
        var link = new Button
        {
            Content = new TextBlock
            {
                Text = $"{number}. {offer.Label}",
                Foreground = foreground,
                TextDecorations = TextDecorations.Underline,
                TextWrapping = TextWrapping.Wrap
            },
            Foreground = foreground,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(2, 3),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            IsEnabled = enabled,
            Opacity = enabled ? 1.0 : 0.6
        };
        link.Click += async (_, _) => await activate(offer.Id);
        return link;
    }

    public static string? OracleOfferMessage(EditorialTurnSubmissionStatus status) => status switch
    {
        EditorialTurnSubmissionStatus.StaleOffer => "This offer is no longer available.",
        EditorialTurnSubmissionStatus.Busy => "Session is busy; please try again when ready.",
        EditorialTurnSubmissionStatus.Unavailable => "Editorial turns are unavailable.",
        EditorialTurnSubmissionStatus.RecoveryRequired => "Provider recovery is required.",
        EditorialTurnSubmissionStatus.InvalidConfirmation => "Context confirmation expired or no longer matches.",
        EditorialTurnSubmissionStatus.Failed => "Editorial turn failed; no automatic retry.",
        EditorialTurnSubmissionStatus.Cancelled => "Editorial turn cancelled.",
        EditorialTurnSubmissionStatus.ContextTransferRequired => "Context transfer confirmation is required.",
        _ => null
    };

    public static bool OracleOffersEnabled(bool streamFailed, bool submitting, InquiryActivity? activity,
        EditorialCapabilityStatus capability) =>
        !streamFailed && !submitting && activity == InquiryActivity.Ready &&
        capability == EditorialCapabilityStatus.Available;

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

    public static string? TranscriptCitations(InquiryLine line, EditorialTurnView? turn) =>
        line.Status == InquiryResponseStatus.Accepted && !line.IsError &&
        !RepresentedByProjection(line, turn) && !line.Citations.IsDefaultOrEmpty
            ? "Citations: " + string.Join(", ", line.Citations)
            : null;

    public static string? ResponseCitations(EditorialTurnResponse response) =>
        response.Status == EditorialTurnResponseStatus.Accepted && !response.Citations.IsDefaultOrEmpty
            ? "Citations: " + string.Join(", ", response.Citations)
            : null;

    public static string Label(EditorialResponseMode mode, EditorialTurnResponseStatus status) =>
        $"[{mode.ToString().ToUpperInvariant()}]{StatusLabel(status)}";

    public static string StatusLabel(EditorialTurnResponseStatus status) => status switch
    {
        EditorialTurnResponseStatus.Provisional => " · UNVALIDATED",
        EditorialTurnResponseStatus.Accepted => "",
        EditorialTurnResponseStatus.Interrupted => " · INTERRUPTED",
        _ => $" · {status.ToString().ToUpperInvariant()}"
    };

    public static string TranscriptLabel(HandoffResponseId response, InquiryResponseStatus status, bool isError)
    {
        var name = response == HandoffResponseId.Speculation ? "SPECULATE" : response.ToString().ToUpperInvariant();
        var suffix = status switch
        {
            InquiryResponseStatus.Provisional => " · UNVALIDATED",
            InquiryResponseStatus.Rejected => " · REJECTED",
            InquiryResponseStatus.Interrupted => " · INTERRUPTED",
            _ when isError => " · ERROR",
            _ => ""
        };
        return $"[{name}]{suffix}";
    }

    public static IBrush StatusBrush(EditorialTurnResponseStatus status, InterfaceTheme theme) => status switch
    {
        EditorialTurnResponseStatus.Provisional => theme.Provisional,
        EditorialTurnResponseStatus.Interrupted => theme.Error,
        _ => theme.Accent
    };
}
