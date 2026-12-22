using Scryer;

var root = Path.Combine(Path.GetTempPath(), $"scryer-cleanup-check-{Guid.NewGuid():N}");
Directory.CreateDirectory(root);
try
{
    var vault = Path.Combine(root, "vault");
    Directory.CreateDirectory(vault);
    File.WriteAllText(Path.Combine(vault, "synthetic.md"), "# Synthetic\nA fixture.");
    var target = Path.Combine(root, "package.sqlite");
    var unrelated = Path.Combine(root, "unrelated.sqlite");
    File.WriteAllText(unrelated, "keep");
    var injected = new InvalidOperationException("synthetic failure");
    var sawPartial = false;
    try
    {
        using var unexpected = KnowledgePackageLease.Compile(vault, root, "package.sqlite", () =>
        {
            sawPartial = File.Exists(target);
            throw injected;
        });
        throw new Exception("Expected injected failure.");
    }
    catch (InvalidOperationException e) when (ReferenceEquals(e, injected)) { }
    Check(sawPartial && !File.Exists(target) && File.ReadAllText(unrelated) == "keep",
        "CLEANUP failed compilation removes reserved partial package only");

    File.WriteAllText(target, "caller owned");
    var called = false;
    try
    {
        using var unexpected = KnowledgePackageLease.Compile(vault, root, "package.sqlite", () => called = true);
        throw new Exception("Expected reservation failure.");
    }
    catch (IOException) { }
    Check(!called && File.ReadAllText(target) == "caller owned" && File.ReadAllText(unrelated) == "keep",
        "CLEANUP collision preserves caller files");
    using (KnowledgePackageLease.UseExisting(target)) { }
    Check(File.ReadAllText(target) == "caller owned", "CLEANUP existing lease retains caller ownership");

    File.Delete(target);
    using (var lease = KnowledgePackageLease.Compile(vault, root, "package.sqlite", null))
        Check(File.Exists(lease.Path), "CLEANUP successful compilation transfers ownership");
    Check(!File.Exists(target), "CLEANUP disposed owned package removed");
}
finally { Directory.Delete(root, true); }

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception($"FAIL {name}");
    Console.WriteLine($"PASS {name}");
}
