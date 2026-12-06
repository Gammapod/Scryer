namespace Scryer;

public enum ScryState { Search, Assess, Compose, Validate, Done }

// In-memory workflow data stays outside model context unless explicitly selected.
public sealed record ScrySearchResult(IReadOnlyList<SearchHit> Candidates)
{
    public int Count => Candidates.Count;
    public double? TopScore => Count == 0 ? null : Candidates[0].Score;
    public int LinkCount => Candidates.Sum(hit => hit.Section.Links.Length);
}

public static class ScryWorkflow
{
    public const int EvidenceLimit = 3;
    public const int ArticleCharacterLimit = 24000;
    public static string PromptName(bool deep) => deep ? "scry-deep" : "scry-shallow";

    public static string Execute(IKnowledgeSearch searchKnowledge, IEntryComposer composer,
        string inquiry, bool deep, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>>? captureEvidence = null)
    {
        var state = ScryState.Search;
        ScrySearchResult? search = null;
        CompositionEvidence[] evidence = [];
        string answer = "";
        while (state != ScryState.Done)
        {
            switch (state)
            {
                case ScryState.Search:
                    trace("state=search");
                    search = new(searchKnowledge.Search(inquiry));
                    state = ScryState.Assess;
                    break;
                case ScryState.Assess:
                    trace($"state=assess candidates={search!.Count} links={search.LinkCount} top-score={(search.TopScore?.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) ?? "none")}");
                    if (search.Count == 0)
                    {
                        answer = "No matching material was found in the experimental corpus.";
                        state = ScryState.Done;
                    }
                    else
                    {
                        var selected = search.Candidates.Take(EvidenceLimit).ToArray();
                        var proposal = DepthExperiment.Evaluate(selected.Select(hit =>
                            new InquirySection(hit.Section.Path, hit.Section.Heading, hit.Score, hit.Salience, hit.InvalidSalience)).ToArray());
                        deep = deep || proposal.Profile == "deep";
                        evidence = proposal.Evidence.Select(item => item.Heading is null
                            ? searchKnowledge.GetArticle(item.Path)
                            : selected.Where(hit => hit.Section.Path == item.Path && hit.Section.Heading == item.Heading)
                                .Select(hit => new CompositionEvidence(hit.Section.Title, hit.Section.Heading, hit.Section.Text)).First())
                            .ToArray();
                        state = ScryState.Compose;
                    }
                    break;
                case ScryState.Compose:
                    trace($"state=compose prompt={PromptName(deep)} evidence={evidence.Length} profile={(deep ? "deep" : "shallow")}");
                    answer = composer.Compose(inquiry, deep, evidence).Trim();
                    state = ScryState.Validate;
                    break;
                case ScryState.Validate:
                    trace("state=validate");
                    if (answer.Length == 0 || answer.Length > (deep ? 3000 : 1200) ||
                        evidence.Any(s => s.Text.Length > 0 && answer.Contains(s.Text, StringComparison.OrdinalIgnoreCase)) ||
                        search!.Candidates.Take(EvidenceLimit).Any(hit => hit.Section.Text.Trim().Length > 0 &&
                            answer.Contains(hit.Section.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
                        answer = "The scry could not produce an acceptable entry. Please try again.";
                    state = ScryState.Done;
                    break;
                default:
                    throw new ScryException("Invalid scry workflow state.");
            }
        }
        captureEvidence?.Invoke(evidence);
        return answer;
    }
}
