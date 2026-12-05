namespace Scryer;

public sealed record SessionExchange(string Kind, string Query, string Response);

public interface ISpeculationComposer
{
    string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> evidence);
}

public interface ISpeculation
{
    string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch);
}

public sealed class Speculation(IKnowledgeSearch search, ISpeculationComposer composer) : ISpeculation
{
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch)
    {
        var evidence = pastEvidence.ToList();
        if (newSearch)
        {
            if (string.IsNullOrWhiteSpace(query))
                throw new ScryException("--new-search requires a speculation question.");
            search.Validate();
            evidence.AddRange(search.Search(query).Take(ScryWorkflow.EvidenceLimit)
                .Select(hit => new CompositionEvidence(hit.Section.Title, hit.Section.Heading, hit.Section.Text))
                .ToArray());
        }
        var selected = evidence.Distinct().ToArray();
        var result = composer.Speculate(query, history, selected).Trim();
        if (result.Length == 0 || result.Length > 3000 ||
            selected.Any(item => item.Text.Length > 0 && result.Contains(item.Text, StringComparison.OrdinalIgnoreCase)))
            throw new ScryException("The speculation could not produce an acceptable response. Please try again.");
        return result;
    }
}
