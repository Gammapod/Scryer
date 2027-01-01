using Scryer;

namespace Scryer.Desktop.View;

public sealed record ResearchCitationItem(string Text, EditorialCitation? Citation);

public static class ResearchCitationPresentation
{
    // Collapse identical actions for this node, preserving first-seen order.
    // Only host-resolved occurrences for this exact node can become actions.
    public static IReadOnlyList<ResearchCitationItem> Items(EditorialResearchGraphNode node)
    {
        var items = new List<ResearchCitationItem>();
        var inquiries = new HashSet<string>(StringComparer.Ordinal);
        var plainLabels = new HashSet<string>(StringComparer.Ordinal);
        var unavailable = false;
        if (node.ResolvedCitations.IsDefaultOrEmpty) return items;
        foreach (var citation in node.ResolvedCitations)
        {
            if (citation.ArticleId != node.Id)
            {
                if (!unavailable) items.Add(new("Citation unavailable.", null));
                unavailable = true;
            }
            else if (EditorialResponsePresentation.CitationInquiry(citation) is { } inquiry)
            {
                if (inquiries.Add(inquiry)) items.Add(new(inquiry, citation));
            }
            else if (plainLabels.Add(citation.Label))
                items.Add(new(citation.Label, null));
        }
        return items;
    }
}
