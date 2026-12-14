namespace Scryer;

public sealed record SessionExchange(string Kind, string Query, string Response);

public interface IOracleComposer
{
    string Oracle(OfflineOraclePacket.Packet packet);
}

public static class OracleInput
{
    public static CompositionEvidence[] Evidence(OfflineOraclePacket.Packet packet) =>
        [new("Graph packet (untrusted structured research report)", "", System.Text.Json.JsonSerializer.Serialize(
             packet.TrailReport is null ? (object)(packet with { Previews = [] }) : OracleTrailPreview.ProviderReport(packet.TrailReport))),
         new("Untrusted source previews", "", System.Text.Json.JsonSerializer.Serialize(new { packet.Previews, packet.PreviewsOmitted }))];
}

public interface ISpeculationComposer
{
    string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null);
}

public interface ISpeculation
{
    string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null);
}

public interface IApocryphaComposer
{
    string Apocrypha(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null);
}

public interface IApocrypha
{
    string Generate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null);
}

public sealed class Speculation(IKnowledgeSearch search, ISpeculationComposer composer, Action<IReadOnlyList<SearchHit>>? capture = null) : ISpeculation
{
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
    {
        var selected = CreativeEvidence.Select(search, query, pastEvidence, newSearch, out var hits);
        capture?.Invoke(hits);
        var result = composer.Speculate(query, history, selected, startLabel).Trim();
        var validated = CreativeEvidence.Validate(result, selected, startLabel, "speculation");
        return validated;
    }
}

public sealed class Apocrypha(IKnowledgeSearch search, IApocryphaComposer composer, Action<IReadOnlyList<SearchHit>>? capture = null) : IApocrypha
{
    public string Generate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
    {
        if (pastEvidence.Count == 0)
            throw new ScryException("Apocrypha requires evidence from the most recent scry.");
        var selected = CreativeEvidence.Select(search, query, pastEvidence, newSearch, out var hits);
        capture?.Invoke(hits);
        var result = composer.Apocrypha(query, history, selected, startLabel).Trim();
        var validated = CreativeEvidence.Validate(result, selected, startLabel, "apocrypha");
        return validated;
    }
}

internal static class CreativeEvidence
{
    public static CompositionEvidence[] Select(IKnowledgeSearch search, string? query,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, out IReadOnlyList<SearchHit> hits)
    {
        var evidence = pastEvidence.ToList();
        hits = [];
        if (newSearch)
        {
            if (string.IsNullOrWhiteSpace(query))
                throw new ScryException("--new-search requires a question.");
            search.Validate();
            var supplied = new List<SearchHit>();
            var seen = evidence.ToHashSet();
            foreach (var hit in search.Search(query).Take(ScryWorkflow.EvidenceLimit))
            {
                var item = new CompositionEvidence(hit.Section.Title, hit.Section.Heading, hit.Section.Text);
                if (!seen.Add(item)) continue;
                evidence.Add(item);
                supplied.Add(hit);
            }
            hits = supplied;
        }
        return evidence.Distinct().ToArray();
    }

    public static string Validate(string result, IReadOnlyList<CompositionEvidence> selected, string? startLabel, string mode)
    {
        if (startLabel is not null && result.StartsWith(startLabel, StringComparison.OrdinalIgnoreCase))
            result = result[startLabel.Length..].TrimStart();
        if (result.Length == 0 || result.Length > 3000 ||
            selected.Any(item => item.Text.Length > 0 && result.Contains(item.Text, StringComparison.OrdinalIgnoreCase)))
            throw new ScryException($"The {mode} could not produce an acceptable response. Please try again.");
        return result;
    }
}
