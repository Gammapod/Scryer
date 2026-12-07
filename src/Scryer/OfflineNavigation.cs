namespace Scryer;

// A deliberately isolated development experiment, not a provider protocol.
public sealed record NavigationOffer(string Handle, string Predicate, string Direction,
    string CurrentTitle, string CurrentId, string OtherTitle, string OtherId, string? Time);
public sealed record NavigationRequest(IReadOnlyList<string> Evidence, IReadOnlyList<NavigationOffer> Offers);
public sealed record NavigationResult(string Stop, IReadOnlyList<string> Trace, IReadOnlyList<string> Evidence);

public static class OfflineNavigation
{
    public const int MaxHops = 2;
    public const int MaxEvidence = 3;
    public const int MaxArticleCharacters = 24000;
    public const int MaxContextCharacters = 30000;
    public const int MaxOffers = 16;
    public const int MaxFieldCharacters = 256;

    public static NavigationResult Run(VaultCompilation vault, string startPath, Func<NavigationRequest, string?> decide)
        => Run(startPath, path => vault.Documents.SingleOrDefault(d => d.Path == path),
            path => (vault.Relationships ?? []).Where(edge =>
                edge.SubjectPath == path || edge.ObjectPath == path).ToArray(), decide);

    public static NavigationResult Run(string startPath, Func<string, VaultDocument?> readDocument,
        Func<string, IReadOnlyList<SemanticRelationship>> readRelationships,
        Func<NavigationRequest, string?> decide, bool traceSelectedMetadata = false,
        string finishedReason = "model finished")
    {
        var trace = new List<string>();
        var evidence = new List<string>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = startPath;
        string Stop(string reason) { trace.Add($"STOP: {reason}"); return reason; }
        for (var hop = 0; ; hop++)
        {
            if (!visited.Add(current)) return new(Stop("cycle"), trace, evidence);
            var document = readDocument(current);
            if (document is null) return new(Stop("missing article"), trace, evidence);
            string body;
            try { body = VaultCompiler.ArticleBody(document.Markdown); }
            catch (ScryException) { return new(Stop("invalid article"), trace, evidence); }
            if (body.Length > MaxArticleCharacters) return new(Stop("article limit"), trace, evidence);
            if (evidence.Count >= MaxEvidence) return new(Stop("evidence limit"), trace, evidence);
            if (evidence.Sum(e => e.Length) + body.Length > MaxContextCharacters)
                return new(Stop("context limit"), trace, evidence);
            evidence.Add(body);
            trace.Add($"READ: {current} | characters: {body.Length} | evidence: {evidence.Count}");
            if (hop >= MaxHops) return new(Stop("hop limit"), trace, evidence);
            var edges = readRelationships(current);
            if (edges.Count > MaxOffers)
                return new(Stop("offer limit"), trace, evidence);
            var offered = new List<(string Target, NavigationOffer Offer, SemanticRelationship Edge)>();
            foreach (var edge in edges)
            {
                var outgoing = edge.SubjectPath == current;
                var target = outgoing ? edge.ObjectPath : edge.SubjectPath;
                var other = readDocument(target);
                if (other is null) return new(Stop("missing relationship endpoint"), trace, evidence);
                var offer = new NavigationOffer($"h{hop + 1}-{offered.Count + 1}", edge.Predicate,
                    edge.SubjectPath == edge.ObjectPath ? "self" : outgoing ? "outgoing" : "incoming",
                    Path.GetFileNameWithoutExtension(document.Path), outgoing ? edge.SubjectId : edge.ObjectId,
                    Path.GetFileNameWithoutExtension(other.Path), outgoing ? edge.ObjectId : edge.SubjectId, edge.Time);
                if (Fields(offer).Any(field => field.Length > MaxFieldCharacters))
                    return new(Stop("offer limit"), trace, evidence);
                offered.Add((target, offer, edge));
            }
            if (evidence.Sum(e => e.Length) + offered.Sum(x => Fields(x.Offer).Sum(field => field.Length)) > MaxContextCharacters)
                return new(Stop("context limit"), trace, evidence);
            foreach (var item in offered) trace.Add($"OFFER: {System.Text.Json.JsonSerializer.Serialize(item.Offer)}");
            var choice = decide(new(evidence.ToArray(), offered.Select(x => x.Offer).ToArray()));
            if (choice is null) return new(Stop(finishedReason), trace, evidence);
            trace.Add($"REQUEST: {choice}");
            var selected = offered.FirstOrDefault(x => x.Offer.Handle == choice);
            if (selected.Offer is null) return new(Stop("unoffered handle"), trace, evidence);
            if (traceSelectedMetadata)
                trace.Add($"SELECTED METADATA (not evidence): {System.Text.Json.JsonSerializer.Serialize(selected.Edge)}");
            if (visited.Contains(selected.Target)) return new(Stop("cycle"), trace, evidence);
            current = selected.Target;
        }
    }

    private static IEnumerable<string> Fields(NavigationOffer offer) =>
        [offer.Handle, offer.Predicate, offer.Direction, offer.CurrentTitle, offer.CurrentId,
            offer.OtherTitle, offer.OtherId, offer.Time ?? ""];

    public static VaultCompilation SyntheticVault()
    {
        var documents = new[]
        {
            new VaultDocument("Beacon.md", "beacon", "# Beacon\nA coastal light."),
            new VaultDocument("Harbor.md", "harbor", "# Harbor\nA sheltered harbor."),
            new VaultDocument("Island.md", "island", "# Island\nAn island offshore."),
            new VaultDocument("Chronicle.md", "chronicle", "# Chronicle\nSource material, not automatically evidence.")
        };
        var sections = documents.Select(d => new KnowledgeSection(d.RecordId, d.RecordId, d.RecordId,
            d.Markdown, d.Path, [], [])).ToArray();
        var warnings = new List<string>();
        var relationships = new[]
        {
            new SemanticRelationship("beacon", "Beacon.md", "guides_to", "harbor", "Harbor.md",
                "at night", "synthetic", 1, [new RelationshipSource("chronicle", "Chronicle.md", null)]),
            new SemanticRelationship("island", "Island.md", "near", "harbor", "Harbor.md",
                null, "synthetic", 2, [new RelationshipSource("chronicle", "Chronicle.md", null)])
        };
        return new(documents, sections, warnings, [], relationships);
    }
}
