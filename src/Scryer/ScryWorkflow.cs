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
    public static string Execute(IKnowledgeSearch searchKnowledge, IEntryComposer composer, IEdgeWalkGraph graph,
        string inquiry, Action<string> trace, Action<IReadOnlyList<CompositionEvidence>>? captureEvidence = null,
        Action<string>? researchTrace = null, Action<bool?>? captureAssessment = null, Action? captureNoMatch = null,
        Action<IReadOnlyList<LocalEvidence>>? captureLocal = null, Action<bool>? captureAccepted = null, bool includeAliases = false)
    {
        var state = ScryState.Search;
        ScrySearchResult? search = null;
        CompositionEvidence[] evidence = [];
        string answer = "";
        bool? sufficientEvidence = null;
        var accepted = false;
        string[] selectedPaths = [];
        SearchHit[] selectedHits = [];
        var local = new List<LocalEvidence>();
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
                        captureNoMatch?.Invoke();
                        researchTrace?.Invoke("research stop=no-match");
                        answer = "No matching material was found in the experimental corpus.";
                        state = ScryState.Done;
                    }
                    else
                    {
                        trace($"state=select-starts candidates={Math.Min(search.Count, StartSelection.CandidateLimit)}");
                        var selected = StartSelection.Choose(inquiry, search.Candidates, composer, researchTrace);
                        if (selected.Length == 0)
                        {
                            researchTrace?.Invoke("research stop=no-selected-starts");
                            answer = "No suitable starting material was selected for this inquiry.";
                            state = ScryState.Done;
                            break;
                        }
                        selectedHits = selected;
                        selectedPaths = selected.Select(hit => hit.Section.Path).Distinct(StringComparer.Ordinal).ToArray();
                        evidence = selected.Select(hit => new CompositionEvidence(hit.Section.Title, hit.Section.Heading, hit.Section.Text,
                            includeAliases ? hit.Section.Aliases : null)).ToArray();
                        local.AddRange(selected.Zip(evidence, (hit, item) => new LocalEvidence(item, hit.Section.Path)));
                        state = ScryState.Compose;
                    }
                    break;
                case ScryState.Compose:
                    trace($"state=compose prompt=scry-edge-walk evidence={evidence.Length}");
                    {
                        var result = EdgeWalk.Run(inquiry, evidence, selectedPaths, path => {
                            var article = graph.GetArticle(path);
                            return includeAliases ? article with { Aliases = graph.GetAliases(path) } : article;
                        }, graph.GetEdges, composer.Decide, trace, graph.GetArticleId, researchTrace,
                            (item, path) => local.Add(new(item, path)));
                        evidence = result.Evidence.ToArray();
                        answer = result.Entry.Trim();
                        sufficientEvidence = result.SufficientEvidence;
                    }
                    state = ScryState.Validate;
                    break;
                case ScryState.Validate:
                    if (answer.Length == 0 || answer.Length > 3000 ||
                        evidence.Any(s => s.Text.Length > 0 && answer.Contains(s.Text, StringComparison.OrdinalIgnoreCase)) ||
                        selectedHits.Any(hit => hit.Section.Text.Trim().Length > 0 &&
                            answer.Contains(hit.Section.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
                    {
                        answer = "The scry could not produce an acceptable entry. Please try again.";
                        sufficientEvidence = null;
                    }
                    else accepted = true;
                    trace($"state=validate valid={accepted.ToString().ToLowerInvariant()}");
                    state = ScryState.Done;
                    break;
                default:
                    throw new ScryException("Invalid scry workflow state.");
            }
        }
        captureEvidence?.Invoke(evidence);
        captureLocal?.Invoke(local);
        captureAssessment?.Invoke(sufficientEvidence);
        captureAccepted?.Invoke(accepted);
        return answer;
    }
}
