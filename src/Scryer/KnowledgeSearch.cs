namespace Scryer;

// The inquiry workflow depends on ranked candidates, not a storage technology.
public interface IKnowledgeSearch
{
    void Validate() { }
    IReadOnlyList<SearchHit> Search(string inquiry);
    CompositionEvidence GetArticle(string path) =>
        throw new ScryException("Full article retrieval is unavailable for this knowledge source.");
    CompositionEvidence? GetArticleContext(SearchHit hit) => null;
    IReadOnlyList<SearchHit> GetLinkedCandidates(IReadOnlyList<string> seedPaths) => [];
    IReadOnlyList<CandidateLink> GetCandidateLinks(IReadOnlyList<SearchHit> candidates) => [];
}

public sealed class SqliteKnowledgeSearch(string packagePath) : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => SqliteKnowledgePackage.SearchEvidence(packagePath, inquiry);
    public CompositionEvidence GetArticle(string path) => SqliteKnowledgePackage.ReadArticleBody(packagePath, path);
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path) => EdgeWalk.ReadEdges(packagePath, path);
    public IReadOnlyList<EdgeWalkLink> GetAllEdges(string path) => EdgeWalk.ReadEdges(packagePath, path, all: true);
    public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
        => EdgeWalk.ReadRelatedPaths(packagePath, anchors, candidates);
    public string? GetArticleId(string path) => EdgeWalk.ReadArticleId(packagePath, path);
    public string[] GetAliases(string path) => SqliteKnowledgePackage.ReadAliases(packagePath, path);
    public CompositionEvidence? GetArticleContext(SearchHit hit) => SqliteKnowledgePackage.ReadArticleContext(packagePath, hit.Section);
    public IReadOnlyList<SearchHit> GetLinkedCandidates(IReadOnlyList<string> seedPaths) =>
        SqliteKnowledgePackage.ReadLinkedCandidates(packagePath, seedPaths);
    public IReadOnlyList<CandidateLink> GetCandidateLinks(IReadOnlyList<SearchHit> candidates) =>
        SqliteKnowledgePackage.ReadCandidateLinks(packagePath, candidates);
}
