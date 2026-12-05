namespace Scryer;

// An owned temporary package is removed on disposal; an existing package is never owned.
public sealed class KnowledgePackageLease : IDisposable
{
    private readonly bool owned;
    public string Path { get; }
    public int? DocumentCount { get; }
    public int? SectionCount { get; }
    public int? WarningCount { get; }

    private KnowledgePackageLease(string path, bool owned, VaultCompilation? compilation = null)
    {
        Path = path;
        this.owned = owned;
        DocumentCount = compilation?.Documents.Count;
        SectionCount = compilation?.Sections.Count;
        WarningCount = compilation?.Warnings.Count;
    }

    public static KnowledgePackageLease UseExisting(string path) => new(path, false);

    public static KnowledgePackageLease Compile(string vaultPath, string? temporaryDirectory = null)
    {
        var compilation = VaultCompiler.Compile(vaultPath);
        var path = System.IO.Path.Combine(temporaryDirectory ?? System.IO.Path.GetTempPath(),
            $"scryer-session-{Guid.NewGuid():N}.sqlite");
        SqliteKnowledgePackage.Create(path, compilation);
        return new(path, true, compilation);
    }

    public void Dispose()
    {
        if (owned) File.Delete(Path);
    }
}
