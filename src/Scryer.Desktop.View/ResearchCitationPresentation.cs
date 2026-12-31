using Scryer;

namespace Scryer.Desktop.View;

public static class ResearchCitationPresentation
{
    // Resolve only within the same revision, never by a title or a guessed index.
    public static EditorialCitation? Resolve(InquirySnapshot snapshot, EditorialResearchGraphNode node,
        EditorialResearchCitationReference reference)
    {
        IReadOnlyList<EditorialCitation>? citations = null;
        var current = snapshot.EditorialTurn;
        if (current?.Turn == reference.Turn)
        {
            var matches = current.Responses.Where(r => r.Mode == reference.Mode &&
                r.Status == EditorialTurnResponseStatus.Accepted).ToArray();
            if (matches.Length > 1) return null;
            if (matches.Length == 1) citations = matches[0].EditorialCitations;
        }
        if (citations is null)
        {
            var responseId = reference.Mode switch
            {
                EditorialResponseMode.Scry => HandoffResponseId.Scry,
                EditorialResponseMode.Apocrypha => HandoffResponseId.Apocrypha,
                EditorialResponseMode.Speculate => HandoffResponseId.Speculation,
                _ => (HandoffResponseId?)null
            };
            if (responseId is null) return null;
            var matches = snapshot.Transcript.Where(line => line.TurnId == reference.Turn &&
                line.ResponseId == responseId && line.Status == InquiryResponseStatus.Accepted &&
                !line.IsError && line.EditorialOrigin is not null).ToArray();
            if (matches.Length != 1) return null;
            citations = matches[0].EditorialCitations;
        }
        if (reference.CitationIndex < 0 || reference.CitationIndex >= citations.Count) return null;
        var citation = citations[reference.CitationIndex];
        return citation.ArticleId == node.Id ? citation : null;
    }
}
