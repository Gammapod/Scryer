using System.Reflection;
using Microsoft.Data.Sqlite;
using RealSessionHost;
using Scryer;

var root = Path.Combine(Path.GetTempPath(), $"scryer-bundled-checks-{Guid.NewGuid():N}");
Directory.CreateDirectory(root);
try
{
    var request = new LaunchRequest(new("chatgpt", "synthetic"), Path.Combine(root, "no-vault"))
        { Bundled = true, DevelopmentCompile = true };

    // An owned lease is normally created only by extraction. Construct the same
    // lease for synthetic files without embedding a test resource or compiling a vault.
    KnowledgePackageLease Owned(string path) =>
        (KnowledgePackageLease)Activator.CreateInstance(typeof(KnowledgePackageLease),
            BindingFlags.Instance | BindingFlags.NonPublic, null, [path, true, null], null)!;

    var missing = new DesktopStartupBackend(_ => null);
    try
    {
        using var unexpected = await missing.CompileAsync(request);
        throw new Exception("Missing package was accepted.");
    }
    catch (InvalidOperationException e) when (e.Message.Contains("Bundled knowledge package")) { }
    Console.WriteLine("PASS BundledMissingFailsClosed");

    var corruptPath = Path.Combine(root, "corrupt.sqlite");
    File.WriteAllText(corruptPath, "not a database");
    var corrupt = new DesktopStartupBackend(_ => Owned(corruptPath));
    var rejected = false;
    try { using var unexpected = await corrupt.CompileAsync(request); }
    catch (Exception) { rejected = true; }
    if (!rejected || File.Exists(corruptPath)) throw new Exception("Corrupt package was accepted or not cleaned up.");
    Console.WriteLine("PASS BundledCorruptFailsAndCleansUp");

    var incompletePath = Path.Combine(root, "incomplete-catalog.sqlite");
    SqliteKnowledgePackage.Create(incompletePath, new VaultCompilation([], [], []));
    using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = incompletePath, Pooling = false }.ToString()))
    {
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "DROP TABLE scryer_record_catalog";
        command.ExecuteNonQuery();
    }
    var incomplete = new DesktopStartupBackend(_ => Owned(incompletePath));
    var catalogRejected = false;
    try { using var unexpected = await incomplete.CompileAsync(request); }
    catch (ScryException) { catalogRejected = true; }
    if (!catalogRejected || File.Exists(incompletePath))
        throw new Exception("Incomplete catalog was accepted or not cleaned up.");
    Console.WriteLine("PASS BundledIncompleteCatalogFailsAndCleansUp");

    var validPath = Path.Combine(root, "valid.sqlite");
    SqliteKnowledgePackage.Create(validPath, new VaultCompilation([], [], []));
    var valid = new DesktopStartupBackend(_ => Owned(validPath));
    using (var package = await valid.CompileAsync(request))
    {
        if (package.Path != validPath || !File.Exists(validPath))
            throw new Exception("Valid package was not retained.");
    }
    if (File.Exists(validPath)) throw new Exception("Valid package was not cleaned up.");
    Console.WriteLine("PASS BundledValidLeaseTransfersAndCleansUp");
}
finally
{
    Directory.Delete(root, true);
}
