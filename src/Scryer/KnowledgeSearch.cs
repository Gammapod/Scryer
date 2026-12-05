namespace Scryer;

// The inquiry workflow depends on ranked candidates, not a storage technology.
public interface IKnowledgeSearch
{
    void Validate() { }
    IReadOnlyList<SearchHit> Search(string inquiry);
}

public sealed class SqliteKnowledgeSearch(string packagePath) : IKnowledgeSearch
{
    public IReadOnlyList<SearchHit> Search(string inquiry) => SqliteKnowledgePackage.SearchEvidence(packagePath, inquiry);
}
