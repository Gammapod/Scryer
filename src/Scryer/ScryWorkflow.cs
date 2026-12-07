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
        string inquiry, bool deep, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>>? captureEvidence = null,
        SqliteKnowledgeSearch? edgeSearch = null, IEdgeWalkComposer? edgeComposer = null, Action<string>? researchTrace = null,
        IStartSelector? startSelector = null)
    {
        var state = ScryState.Search;
        ScrySearchResult? search = null;
        CompositionEvidence[] evidence = [];
        string answer = "";
        string[] selectedPaths = [];
        SearchHit[] selectedHits = [];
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
                        if (edgeSearch is not null && edgeComposer is not null)
                            researchTrace?.Invoke("research stop=no-match");
                        answer = "No matching material was found in the experimental corpus.";
                        state = ScryState.Done;
                    }
                    else
                    {
                        if (startSelector is not null)
                            trace($"state=select-starts candidates={Math.Min(search.Count, StartSelection.CandidateLimit)}");
                        var selected = startSelector is null ? search.Candidates.Take(EvidenceLimit).ToArray() :
                            StartSelection.Choose(inquiry, search.Candidates, startSelector, researchTrace);
                        if (selected.Length == 0)
                        {
                            researchTrace?.Invoke("research stop=no-selected-starts");
                            answer = "No suitable starting material was selected for this inquiry.";
                            state = ScryState.Done;
                            break;
                        }
                        selectedHits = selected;
                        selectedPaths = selected.Select(hit => hit.Section.Path).Distinct(StringComparer.Ordinal).ToArray();
                        var proposal = DepthExperiment.Evaluate(selected.Select(hit =>
                            new InquirySection(hit.Section.Path, hit.Section.Heading, hit.Score, hit.Salience, hit.InvalidSalience)).ToArray());
                        deep = deep || proposal.Profile == "deep";
                        evidence = edgeSearch is not null && edgeComposer is not null
                            ? selected.Select(hit => new CompositionEvidence(hit.Section.Title, hit.Section.Heading, hit.Section.Text)).ToArray()
                            : proposal.Evidence.Select(item => item.Heading is null
                            ? searchKnowledge.GetArticle(item.Path)
                            : selected.Where(hit => hit.Section.Path == item.Path && hit.Section.Heading == item.Heading)
                                .Select(hit => new CompositionEvidence(hit.Section.Title, hit.Section.Heading, hit.Section.Text)).First())
                            .ToArray();
                        state = ScryState.Compose;
                    }
                    break;
                case ScryState.Compose:
                    trace($"state=compose prompt={(edgeSearch is not null && edgeComposer is not null ? "scry-edge-walk" : PromptName(deep))} evidence={evidence.Length} profile={(deep ? "deep" : "shallow")}");
                    if (edgeSearch is not null && edgeComposer is not null)
                    {
                        var result = EdgeWalk.Run(inquiry, deep, evidence, selectedPaths, edgeSearch.GetArticle, edgeSearch.GetEdges, edgeComposer.Decide, trace, edgeSearch.GetArticleId, researchTrace);
                        evidence = result.Evidence.ToArray();
                        answer = result.Entry.Trim();
                    }
                    else answer = composer.Compose(inquiry, deep, evidence).Trim();
                    state = ScryState.Validate;
                    break;
                case ScryState.Validate:
                    trace("state=validate");
                    if (answer.Length == 0 || answer.Length > (deep ? 3000 : 1200) ||
                        evidence.Any(s => s.Text.Length > 0 && answer.Contains(s.Text, StringComparison.OrdinalIgnoreCase)) ||
                        selectedHits.Any(hit => hit.Section.Text.Trim().Length > 0 &&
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
