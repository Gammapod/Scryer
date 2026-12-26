namespace Scryer;

/// <summary>
/// Constructs the package-backed shell used by hosts. The caller owns the
/// package, record session, composer, output and their lifetimes, and must
/// select and authorize any live provider separately.
/// </summary>
public static class PackageWorkflow
{
    public static Shell CreateShell(string packagePath, TextWriter output, IIntentParser? parser,
        SelectedComposer composer, ScourStore.RecordSession? records,
        Func<string, string, bool, string>? providerConnection = null,
        Action<string>? researchTrace = null, Action<string>? timingTrace = null,
        ProvisionalDisplay? provisionalDisplay = null, Action<HandoffUpdate>? handoffUpdate = null,
        Action<string>? editorialTurn = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(composer);
        var search = new SqliteKnowledgeSearch(packagePath);
        IKnowledgeSearch scrySearch = records is null ? search :
            new RecordKnowledgeSearch(search, () => records.OpenedRecords()
                .Select(r => new PrimaryRecordSource(r.Descriptor.Id, r.Descriptor.Name, r.Descriptor.Type, r.Payload)).ToArray());
        return new Shell(output, parser,
            new ScryLookup(scrySearch, composer, new SqliteEdgeWalkGraph(search), timingTrace: timingTrace),
            new Speculation(search, composer), providerConnection, researchTrace,
            new Apocrypha(search, composer),
            oraclePreview: (query, paths) => OfflineOraclePacket.FromPackage(packagePath, query, paths),
            oracle: composer,
            trailPreview: (trail, omitted) => OracleTrailPreview.FromPackage(packagePath, trail, omitted),
            improvePreview: packet => OfflineOraclePacket.ImprovePreviewFallback(packagePath, packet),
            records: records,
            oracleGraph: (query, evidence) => OracleGraphProjection.FromPackage(packagePath, query, evidence,
                records?.OpenedRecords().Select(r => new OracleGraphProjection.OpenRecord(
                    r.Descriptor.Id, r.Descriptor.Name, r.Descriptor.Type, r.Descriptor.Sender)).ToArray() ?? []),
            provisionalDisplay: provisionalDisplay, handoffUpdate: handoffUpdate, editorialTurn: editorialTurn);
    }

    // Keep the SQLite relationship graph when the search source is decorated.
    private sealed class SqliteEdgeWalkGraph(SqliteKnowledgeSearch search) : IEdgeWalkGraph
    {
        public bool HasCompleteEdges => true;
        public CompositionEvidence GetApocryphaArticle(string path) => search.GetApocryphaArticle(path);
        public void Validate() => _ = search.GetEdges("");
        public CompositionEvidence GetArticle(string path) => search.GetArticle(path);
        public IReadOnlyList<EdgeWalkLink> GetEdges(string path) => search.GetEdges(path);
        public IReadOnlyList<EdgeWalkLink> GetAllEdges(string path) => search.GetAllEdges(path);
        public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
            => search.RelatedPaths(anchors, candidates);
        public string? GetArticleId(string path) => search.GetArticleId(path);
        public string[] GetAliases(string path) => search.GetAliases(path);
    }
}
