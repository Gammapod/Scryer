using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Automation;
using Scryer;

namespace Scryer.Desktop.View;

public static class EditorialResponsePresentation
{
    // The host projection can reorder accepted and provisional responses.
    // Preserve the workflow's response-stage order for display and reveal.
    public static int RevealOrder(EditorialResponseMode mode) => mode switch
    {
        EditorialResponseMode.Scry => 0,
        EditorialResponseMode.Apocrypha => 1,
        EditorialResponseMode.Speculate => 2,
        _ => 3
    };

    // A Button keeps keyboard and automation activation while presenting an
    // in-terminal link rather than opening an external URL.
    public static Button OracleLink(EditorialOffer offer, int number, InterfaceTheme theme, bool enabled,
        Func<EditorialOfferId, Task> activate, bool showInquiry = false)
    {
        var foreground = theme.Accent;
        var link = new Button
        {
            Content = new TextBlock
            {
                Text = showInquiry ? offer.Inquiry : $"{number}. {offer.Label}",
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
        SetInquiryHint(link, offer.Inquiry, theme);
        link.Click += async (_, _) => await activate(offer.Id);
        return link;
    }

    public sealed record CitationGroup(string? ArticleTitle, List<EditorialCitation> Citations);

    public static IReadOnlyList<CitationGroup> CitationGroups(IEnumerable<EditorialCitation> citations)
    {
        var groups = new List<CitationGroup>();
        var byArticle = new Dictionary<EditorialResearchNodeId, CitationGroup>();
        foreach (var citation in citations)
        {
            if (string.IsNullOrWhiteSpace(citation.ArticleTitle) ||
                string.IsNullOrWhiteSpace(citation.SubsectionTitle))
            {
                groups.Add(new(null, [citation]));
                continue;
            }
            // Unknown identities cannot safely be merged, even if titles match.
            if (citation.ArticleId is not EditorialResearchNodeId id)
            {
                groups.Add(new(citation.ArticleTitle, [citation]));
                continue;
            }
            if (!byArticle.TryGetValue(id, out var group))
            {
                group = new(citation.ArticleTitle, []);
                byArticle.Add(id, group);
                groups.Add(group);
            }
            group.Citations.Add(citation);
        }
        return groups;
    }

    public static string? CitationInquiry(EditorialCitation citation) =>
        string.IsNullOrWhiteSpace(citation.ArticleTitle) || string.IsNullOrWhiteSpace(citation.SubsectionTitle)
            ? null
            : string.Equals(citation.ArticleTitle, citation.SubsectionTitle, StringComparison.Ordinal)
                ? ResearchNodePresentation.SearchInquiry(citation.ArticleTitle)
                : $"Tell me more about {citation.ArticleTitle}: {citation.SubsectionTitle}";

    public static Button CitationLink(EditorialCitation citation, string display, InterfaceTheme theme,
        bool enabled, Func<string, Task> activate, bool bracketDisplay = true)
    {
        var query = CitationInquiry(citation) ?? throw new ArgumentException("Citation titles are unavailable.", nameof(citation));
        var foreground = theme.Accent;
        var link = new Button
        {
            Content = new TextBlock { Text = bracketDisplay ? $"[{display}]" : display, Foreground = foreground,
                TextDecorations = TextDecorations.Underline, TextWrapping = TextWrapping.Wrap },
            Foreground = foreground, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Padding = new Thickness(2, 3),
            Margin = new Thickness(0, 0, 4, 0),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            IsEnabled = enabled, Opacity = enabled ? 1.0 : 0.6
        };
        SetInquiryHint(link, query, theme);
        link.Click += async (_, _) => await activate(query);
        return link;
    }

    private static void SetInquiryHint(Button link, string inquiry, InterfaceTheme theme)
    {
        if (string.IsNullOrEmpty(inquiry)) return;
        var hint = $"Ask: {inquiry}";
        ToolTip.SetTip(link, new ToolTip
        {
            Content = new TextBlock { Text = hint, Foreground = theme.Text,
                FontFamily = theme.Font, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
            Background = theme.Terminal, BorderBrush = theme.Accent,
            BorderThickness = new Thickness(1), Padding = new Thickness(8, 5)
        });
        AutomationProperties.SetName(link, hint);
        link.GotFocus += (_, _) => ToolTip.SetIsOpen(link, true);
        link.LostFocus += (_, _) => ToolTip.SetIsOpen(link, false);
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

    public static string Label(EditorialResponseMode mode, EditorialTurnResponseStatus status,
        EditorialResponseOrigin origin = EditorialResponseOrigin.Unknown) =>
        $"[{(origin == EditorialResponseOrigin.NullReading ? "NULL READING" : mode.ToString().ToUpperInvariant())}]{StatusLabel(status)}";

    public static string StatusLabel(EditorialTurnResponseStatus status) => status switch
    {
        EditorialTurnResponseStatus.Provisional => " · UNVALIDATED",
        EditorialTurnResponseStatus.Accepted => "",
        EditorialTurnResponseStatus.Interrupted => " · INTERRUPTED",
        _ => $" · {status.ToString().ToUpperInvariant()}"
    };

    public static string TranscriptLabel(HandoffResponseId response, InquiryResponseStatus status, bool isError,
        EditorialResponseOrigin? origin = null)
    {
        var name = origin == EditorialResponseOrigin.NullReading ? "NULL READING" :
            response == HandoffResponseId.Speculation ? "SPECULATE" : response.ToString().ToUpperInvariant();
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
