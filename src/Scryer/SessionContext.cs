namespace Scryer;

// Session-local views keep prompts, told responses and selected source evidence
// distinct; the public adapter contracts still receive the original projections.
internal sealed class SessionContext
{
    private readonly List<SessionExchange> exchanges = [];
    private readonly List<IReadOnlyList<LocalEvidence>> evidence = [];
    private readonly List<OracleTrailPreview.ScryRecord> trail = [];
    public IReadOnlyList<OracleTrailPreview.ScryRecord> Trail => trail;
    public bool TrailOmitted { get; private set; }
    public void RecordTrail(string query, string outcome, bool? sufficient, IReadOnlyList<LocalEvidence> items)
    {
        trail.Add(OracleTrailPreview.Capture(query, outcome, sufficient, items));
        if (trail.Count > 8) { trail.RemoveAt(0); TrailOmitted = true; }
    }

    public IReadOnlyList<(string Kind, string Query)> InvestigationPrompts =>
        exchanges.TakeLast(8).Select(e => (e.Kind, e.Query)).ToArray();
    public IReadOnlyList<string> ToldResponses =>
        exchanges.TakeLast(8).Select(e => e.Response).ToArray();
    public IReadOnlyList<IReadOnlyList<LocalEvidence>> SelectedEvidence => evidence;

    public bool HasExchanges => exchanges.Count > 0;
    public string LatestQuery => exchanges[^1].Query;
    public SessionExchange[] RecentExchanges()
    {
        var prompts = InvestigationPrompts;
        var responses = ToldResponses;
        return prompts.Select((p, i) => new SessionExchange(p.Kind, p.Query, responses[i])).ToArray();
    }
    public CompositionEvidence[] PastEvidence() =>
        evidence.SelectMany(items => items).Select(item => item.Evidence).ToArray();
    public void RecordExchange(string kind, string query, string response) =>
        exchanges.Add(new(kind, query, response));
    public void RecordEvidence(IReadOnlyList<LocalEvidence> selected)
    {
        evidence.Add(selected);
        if (evidence.Count > 8) evidence.RemoveAt(0);
    }
}
