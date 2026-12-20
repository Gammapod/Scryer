namespace Scryer;

// Projections share the same player-command window, including automatic work.
internal sealed class SessionContext
{
    private readonly List<Turn> turns = [];
    private Turn Current => turns[^1];

    public void BeginTurn()
    {
        turns.Add(new Turn());
        if (turns.Count <= 10) return;
        if (turns[0].Trail.Count > 0) TrailOmitted = true;
        turns.RemoveAt(0);
    }

    public IReadOnlyList<OracleTrailPreview.ScryRecord> Trail => turns.SelectMany(t => t.Trail).ToArray();
    public bool TrailOmitted { get; private set; }
    public void RecordTrail(string query, string outcome, bool? sufficient, IReadOnlyList<LocalEvidence> items) =>
        Current.Trail.Add(OracleTrailPreview.Capture(query, outcome, sufficient, items));

    private IEnumerable<SessionExchange> Exchanges => turns.SelectMany(t => t.Exchanges);
    public IReadOnlyList<(string Kind, string Query)> InvestigationPrompts =>
        Exchanges.Select(e => (e.Kind, e.Query)).ToArray();
    public IReadOnlyList<string> ToldResponses => Exchanges.Select(e => e.Response).ToArray();
    public IReadOnlyList<IReadOnlyList<LocalEvidence>> SelectedEvidence => turns.SelectMany(t => t.Evidence).ToArray();
    // Null means no scry was executed in this turn; false also records failed attempts.
    public bool LatestScryQualifies => turns.Where(t => t.ScryQualifies.HasValue)
        .Select(t => t.ScryQualifies!.Value).LastOrDefault();
    public void RecordScryAttempt(bool qualifies) => Current.ScryQualifies = qualifies;
    // Keep read evidence independent of validated scry evidence and refresh it on reread.
    public IReadOnlyList<LocalEvidence> RecentReads => turns.SelectMany(t => t.Reads)
        .Reverse().DistinctBy(item => item.Path, StringComparer.Ordinal).Reverse().ToArray();
    public LocalEvidence[] AuguryEvidence() => SelectedEvidence.SelectMany(items => items).Concat(RecentReads).ToArray();
    public CompositionEvidence[] SpeculationEvidence() => SelectedEvidence.SelectMany(items => items).Concat(RecentReads)
        .Select(item => item.Evidence with { IsPrimaryRecord = item.IsPrimaryRecord }).ToArray();
    public bool HasExchanges => Exchanges.Any();
    public string LatestQuery => Exchanges.Last().Query;
    public SessionExchange[] RecentExchanges() => turns.SelectMany(t =>
        t.Exchanges.Select(e => e with { CurrentTurn = ReferenceEquals(t, Current) })).ToArray();
    public CompositionEvidence[] PastEvidence() =>
        SelectedEvidence.SelectMany(items => items).Select(item => item.Evidence).ToArray();
    public void RecordExchange(string kind, string query, string response) =>
        Current.Exchanges.Add(new SessionExchange(kind, query, response) { StartsTurn = Current.Exchanges.Count == 0 });
    public void RecordEvidence(IReadOnlyList<LocalEvidence> selected) => Current.Evidence.Add(selected);
    public void RecordRead(LocalEvidence item) => Current.Reads.Add(item);

    private sealed class Turn
    {
        public bool? ScryQualifies { get; set; }
        public List<SessionExchange> Exchanges { get; } = [];
        public List<IReadOnlyList<LocalEvidence>> Evidence { get; } = [];
        public List<LocalEvidence> Reads { get; } = [];
        public List<OracleTrailPreview.ScryRecord> Trail { get; } = [];
    }
}
