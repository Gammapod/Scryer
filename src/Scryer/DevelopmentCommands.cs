namespace Scryer;

// Offline compiler and inspection entry points, separate from interactive startup.
public static class DevelopmentCommands
{
    public static bool TryRun(string[] args, TextWriter output, TextWriter error, out int exitCode)
    {
        exitCode = 0;
        if (args.Length == 0) return false;
        switch (args[0])
        {
            case "--compile-vault":
                if (args.Length != 3)
                {
                    error.WriteLine("Usage: --compile-vault <vault-directory> <new-package-path>");
                    exitCode = 1;
                    return true;
                }
                try
                {
                    var vault = VaultCompiler.Compile(args[1]);
                    SqliteKnowledgePackage.Create(args[2], vault);
                    foreach (var warning in vault.Warnings) error.WriteLine($"WARNING: {warning}");
                    output.WriteLine($"Created development package: {vault.Documents.Count} Markdown files, {vault.Sections.Count} sections, {vault.Warnings.Count} warnings.");
                    foreach (var document in vault.Documents) output.WriteLine($"INCLUDED: {document.Path}");
                    output.WriteLine($"Package: {args[2]}");
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
                {
                    error.WriteLine($"Could not compile vault: {e.Message}");
                    exitCode = 1;
                }
                return true;

            case "--inspect-sqlite":
                if (args.Length < 3) { error.WriteLine("Usage: --inspect-sqlite <package-path> <query>"); return true; }
                try
                {
                    var hits = SqliteKnowledgePackage.Search(args[1], string.Join(" ", args[2..]));
                    output.WriteLine("DEVELOPMENT SQLITE SEARCH: section metadata only; no generated answer.");
                    if (hits.Count == 0) output.WriteLine("No matching sections in this package.");
                    foreach (var hit in hits)
                        output.WriteLine($"{hit.RecordId} | {hit.Heading} | {hit.Path} | rank: {hit.Rank:G4}");
                }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
                return true;

            default:
                return false;
        }
    }

}
