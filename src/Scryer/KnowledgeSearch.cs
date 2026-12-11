namespace Scryer;

// The inquiry workflow depends on ranked candidates, not a storage technology.
public interface IKnowledgeSearch
{
    void Validate() { }
    IReadOnlyList<SearchHit> Search(string inquiry);
    CompositionEvidence? GetArticleContext(KnowledgeSection section) => null;
    IReadOnlyList<SnippetSpan> GetSnippetChunks(KnowledgeSection section) => SnippetPreview.Chunks(section.Text);
    CompositionEvidence GetArticle(string path) =>
        throw new ScryException("Full article retrieval is unavailable for this knowledge source.");
}

public sealed class SqliteKnowledgeSearch(string packagePath) : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => SqliteKnowledgePackage.SearchEvidence(packagePath, inquiry);
    public CompositionEvidence GetArticle(string path) => SqliteKnowledgePackage.ReadArticleBody(packagePath, path);
    public CompositionEvidence? GetArticleContext(KnowledgeSection section) => SqliteKnowledgePackage.ReadArticleContext(packagePath, section);
    public IReadOnlyList<SnippetSpan> GetSnippetChunks(KnowledgeSection section) => SqliteKnowledgePackage.PreviewChunks(packagePath, section);
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path) => EdgeWalk.ReadEdges(packagePath, path);
    public IReadOnlyList<EdgeWalkLink> GetAllEdges(string path) => EdgeWalk.ReadEdges(packagePath, path, all: true);
    public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
        => EdgeWalk.ReadRelatedPaths(packagePath, anchors, candidates);
    public string? GetArticleId(string path) => EdgeWalk.ReadArticleId(packagePath, path);
    public string[] GetAliases(string path) => SqliteKnowledgePackage.ReadAliases(packagePath, path);
}
