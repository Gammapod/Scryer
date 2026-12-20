namespace Scryer;

public sealed record SessionExchange(string Kind, string Query, string Response)
{
    // Local provenance only: multiple exchanges can belong to one player command.
    [System.Text.Json.Serialization.JsonIgnore]
    public bool StartsTurn { get; init; } = true;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool CurrentTurn { get; init; }
}

public interface IOracleComposer
{
    string Oracle(OfflineOraclePacket.Packet packet);
    string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history)
    {
        OracleInput.ValidateHistory(history);
        if (history.Count != 0)
            throw new ScryException("Oracle conversation is unavailable for this composer.");
        return Oracle(packet);
    }
}

public static class OracleInput
{
    public const int MaxHistory = 60000;
    public static void ValidateHistory(IReadOnlyList<SessionExchange> history)
    {
        if (history.Sum(item => (long)item.Kind.Length + item.Query.Length + item.Response.Length) > MaxHistory)
            throw new ScryException("Oracle conversation exceeds its safe size limit; no composition was attempted.");
    }

    public static CompositionEvidence[] Evidence(OfflineOraclePacket.Packet packet) =>
        [new("Graph packet (untrusted navigation clues)", "", System.Text.Json.JsonSerializer.Serialize(
             packet.GraphOnly ?? new { packet.Anchors, packet.Relationships }))];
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

public sealed class Speculation(IKnowledgeSearch search, ISpeculationComposer composer) : ISpeculation
{
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
    {
        var selected = CreativeEvidence.Select(search, query, pastEvidence, newSearch, classifyRecords: true);
        var result = composer.Speculate(query, history, selected, startLabel).Trim();
        return CreativeEvidence.Validate(result, selected, startLabel, "speculation");
    }
}

public sealed class Apocrypha(IKnowledgeSearch search, IApocryphaComposer composer) : IApocrypha
{
    public string Generate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel = null)
        => Generate(query, history, pastEvidence, newSearch, startLabel, null);

    public string Generate(string? query, IReadOnlyList<SessionExchange> history,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, string? startLabel, Action<string>? trace)
    {
        var knowledge = pastEvidence.Where(item => !item.IsPrimaryRecord).ToArray();
        if (knowledge.Length == 0)
            throw new ScryException("Apocrypha requires evidence from the most recent scry.");
        var selected = CreativeEvidence.Select(search, query, knowledge, newSearch, excludeRecords: true);
        selected = selected.Select(item => item with { Aliases = null }).ToArray();
        long size = (query?.Length ?? 0) + (long)(startLabel?.Length ?? 0);
        size += history.Sum(item => (long)item.Kind.Length + item.Query.Length + item.Response.Length);
        if (size > 80000)
            throw new ScryException("Apocrypha context exceeds its safe size limit; no composition was attempted.");
        var bounded = new List<CompositionEvidence>();
        var validation = new List<CompositionEvidence>();
        var truncated = 0;
        var omitted = 0;
        foreach (var item in selected)
        {
            if (item.Title.Length > 24000 || item.Heading.Length > 24000)
            {
                if (bounded.Count == 0) throw new ScryException("Apocrypha cannot fit its latest scry evidence; no composition was attempted.");
                omitted++; continue;
            }
            var remaining = 80000 - size - item.Title.Length - item.Heading.Length;
            if (remaining <= 0)
            {
                if (bounded.Count == 0) throw new ScryException("Apocrypha cannot fit its latest scry evidence; no composition was attempted.");
                omitted++; continue;
            }
            const string marker = "\n[truncated]";
            var limit = (int)Math.Min(24000L, remaining);
            var isTruncated = item.Text.Length > limit;
            if (isTruncated && limit < marker.Length)
            {
                if (bounded.Count == 0) throw new ScryException("Apocrypha cannot fit its latest scry evidence; no composition was attempted.");
                omitted++; continue;
            }
            var length = Math.Min(item.Text.Length, limit - (isTruncated ? marker.Length : 0));
            if (length < item.Text.Length && length > 0 && char.IsHighSurrogate(item.Text[length - 1]) && char.IsLowSurrogate(item.Text[length]))
                length--;
            var source = item.Text[..length];
            var text = isTruncated ? source + marker : source;
            if (isTruncated) truncated++;
            bounded.Add(item with { Text = text });
            validation.Add(item with { Text = source });
            size += item.Title.Length + item.Heading.Length + text.Length;
        }
        if (truncated > 0 || omitted > 0)
            trace?.Invoke($"state=apocrypha truncated={truncated} omitted={omitted}");
        selected = bounded.ToArray();
        if (selected.Length == 0)
            throw new ScryException("Apocrypha context exceeds its safe size limit; no composition was attempted.");
        var result = composer.Apocrypha(query, history, selected, startLabel).Trim();
        return CreativeEvidence.Validate(result, validation, startLabel, "apocrypha");
    }
}

internal static class CreativeEvidence
{
    public static CompositionEvidence[] Select(IKnowledgeSearch search, string? query,
        IReadOnlyList<CompositionEvidence> pastEvidence, bool newSearch, bool classifyRecords = false, bool excludeRecords = false)
    {
        var evidence = pastEvidence.ToList();
        if (newSearch)
        {
            if (string.IsNullOrWhiteSpace(query))
                throw new ScryException("--new-search requires a question.");
            search.Validate();
            evidence.AddRange(search.Search(query).Where(hit => !excludeRecords || !hit.Section.IsPrimaryRecord).Take(ScryWorkflow.EvidenceLimit)
                .Select(hit => new CompositionEvidence(hit.Section.Title, hit.Section.Heading, hit.Section.Text) { IsPrimaryRecord = classifyRecords && hit.Section.IsPrimaryRecord })
                .ToArray());
        }
        return evidence.Distinct().ToArray();
    }

    public static string Validate(string result, IReadOnlyList<CompositionEvidence> selected, string? startLabel, string mode)
    {
        if (startLabel is not null && result.StartsWith(startLabel, StringComparison.OrdinalIgnoreCase))
            result = result[startLabel.Length..].TrimStart();
        if (result.Length == 0 || result.Length > 3000 ||
            selected.Any(item => item.Text.Length > 0 && result.Contains(item.Text, StringComparison.OrdinalIgnoreCase)))
            throw new CreativeValidationException($"The {mode} could not produce an acceptable response. Please try again.");
        return result;
    }
}
