using Microsoft.Data.Sqlite;
using Scryer;

var root = Path.Combine(Path.GetTempPath(), "scryer-editorial-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    Run("META compiler package roundtrip and article scope", Roundtrip);
    Run("META strict booleans and invalid diagnostics", InvalidValues);
    Run("META malformed documents remain quarantined", Quarantine);
    Run("META compatible v5 retained markdown needs no migration", Compatibility);
    Run("META missing unsupported and broken packages fail closed", Unavailable);
    Console.WriteLine("5 editorial metadata checks passed.");
}
finally { Directory.Delete(root, true); }

void Run(string name, Action action) { action(); Console.WriteLine("PASS: " + name); }
void Assert(bool value) { if (!value) throw new Exception("Assertion failed."); }
string Dir() { var p = Path.Combine(root, Guid.NewGuid().ToString("N")); Directory.CreateDirectory(p); return p; }
string Markdown(string id, string marker) => $"---\nid: {id}\n{marker}---\n# First\nSynthetic beacon.\n## Second\nAnother synthetic beacon.\n";

void Roundtrip()
{
    var vault = Dir();
    File.WriteAllText(Path.Combine(vault, "allowed.md"), Markdown("shared", "apocrypha_allowed: true\n"));
    File.WriteAllText(Path.Combine(vault, "denied.md"), Markdown("shared", "apocrypha_allowed: false\n"));
    File.WriteAllText(Path.Combine(vault, "missing.md"), Markdown("missing", ""));
    File.WriteAllText(Path.Combine(vault, "body-only.md"), "# Body\napocrypha_allowed: true\nSynthetic beacon.");
    File.WriteAllText(Path.Combine(vault, "hidden.md"), Markdown("hidden", "hidden: true\napocrypha_allowed: true\n"));
    File.WriteAllText(Path.Combine(vault, "record.md"), Markdown("record", "scryer_kind: record\nname: Synthetic record\ntype: note\nsender: Fixture\napocrypha_allowed: true\n"));
    var compiled = VaultCompiler.Compile(vault);
    Assert(compiled.Documents.Count == 4);
    Assert(compiled.Documents.Single(d => d.Path == "allowed.md").Apocrypha == ApocryphaPermission.Allowed);
    Assert(compiled.Documents.Single(d => d.Path == "denied.md").Apocrypha == ApocryphaPermission.Denied);
    var package = Path.Combine(root, Guid.NewGuid() + ".db");
    SqliteKnowledgePackage.Create(package, compiled);
    var before = File.ReadAllBytes(package);
    var catalog = SqliteKnowledgePackage.ReadEditorialMetadata(package);
    Assert(catalog.Count == 4);
    foreach (var doc in compiled.Documents)
    {
        var entry = catalog.Single(e => e.Path == doc.Path);
        Assert(entry.RecordId == doc.RecordId && entry.Apocrypha == doc.Apocrypha);
        Assert(entry.ApocryphaAllowed == (doc.Path == "allowed.md"));
    }
    Assert(catalog.Where(e => e.RecordId == "shared").Count() == 2); // Never merge ambiguous authored IDs.
    Assert(compiled.Sections.Where(s => s.Path == "allowed.md").Count() == 2);
    Assert(SqliteKnowledgePackage.Search(package, "beacon").Any(h => h.Path == "denied.md"));
    Assert(SqliteKnowledgePackage.Search(package, "beacon").Any(h => h.Path == "missing.md"));
    Assert(before.SequenceEqual(File.ReadAllBytes(package)));
}

void InvalidValues()
{
    var vault = Dir();
    var values = new[] { "\"true\"", "'true'", "yes", "1", "null", "", "[true]", "{value: true}", "!!str true", "!!int 1" };
    for (var i = 0; i < values.Length; i++)
        File.WriteAllText(Path.Combine(vault, $"invalid{i}.md"), Markdown($"i{i}", $"apocrypha_allowed: {values[i]}\n"));
    foreach (var (name, value) in new[] { ("capital", "True"), ("tagged", "!!bool true"), ("upperFalse", "FALSE") })
        File.WriteAllText(Path.Combine(vault, name + ".md"), Markdown(name, $"apocrypha_allowed: {value}\n"));
    File.WriteAllText(Path.Combine(vault, "alias.md"), Markdown("alias", "flag: &permission true\napocrypha_allowed: *permission\n"));
    var compilation = VaultCompiler.Compile(vault);
    Assert(compilation.Documents.Count == values.Length + 4);
    Assert(compilation.Warnings.Count(w => w.Contains("apocrypha_allowed must be a boolean")) == values.Length);
    var package = Path.Combine(root, Guid.NewGuid() + ".db");
    SqliteKnowledgePackage.Create(package, compilation);
    var entries = SqliteKnowledgePackage.ReadEditorialMetadata(package);
    Assert(entries.Count(e => e.Apocrypha == ApocryphaPermission.Invalid) == values.Length);
    Assert(entries.Count(e => e.ApocryphaAllowed) == 3);
    Assert(entries.Single(e => e.Path == "upperFalse.md").Apocrypha == ApocryphaPermission.Denied);
}

void Quarantine()
{
    var vault = Dir();
    var malformed = new[] {
        "---\napocrypha_allowed: true\n", // Unterminated
        "---\napocrypha_allowed: [\n---\ntext",
        "---\napocrypha_allowed: true\napocrypha_allowed: false\n---\ntext",
        "---\n- apocrypha_allowed: true\n---\ntext",
        "---\nbase: &b {apocrypha_allowed: true}\n<<: *b\n---\ntext"
    };
    for (var i = 0; i < malformed.Length; i++)
    {
        File.WriteAllText(Path.Combine(vault, $"{i}.md"), malformed[i]);
        Assert(VaultCompiler.ReadApocryphaPermission(malformed[i]) == ApocryphaPermission.Invalid);
    }
    var c = VaultCompiler.Compile(vault);
    Assert(c.Documents.Count == 0 && c.Warnings.Count == malformed.Length);
    Assert(c.Warnings.All(w => w.Contains("document skipped")));
}

void Compatibility()
{
    var path = Path.Combine(root, "old-v5.db");
    using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
    {
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "PRAGMA user_version=5; CREATE TABLE documents(source_path TEXT PRIMARY KEY, record_id TEXT NOT NULL, markdown TEXT NOT NULL); INSERT INTO documents VALUES ('old.md', 'old', $markdown), ('missing.md', 'missing', '# Old article'), ('invalid.md', 'invalid', $invalid);";
        cmd.Parameters.AddWithValue("$markdown", Markdown("old", "apocrypha_allowed: true\n"));
        cmd.Parameters.AddWithValue("$invalid", "---\napocrypha_allowed: true\napocrypha_allowed: false\n---\nOld malformed source.");
        cmd.ExecuteNonQuery();
    }
    var bytes = File.ReadAllBytes(path);
    var catalog = SqliteKnowledgePackage.ReadEditorialMetadata(path);
    Assert(catalog.Single(e => e.Path == "old.md").ApocryphaAllowed);
    Assert(catalog.Single(e => e.Path == "missing.md").Apocrypha == ApocryphaPermission.Missing);
    Assert(catalog.Single(e => e.Path == "invalid.md").Apocrypha == ApocryphaPermission.Invalid);
    Assert(bytes.SequenceEqual(File.ReadAllBytes(path)));
}

void Unavailable()
{
    var missing = Path.Combine(root, "absent.db");
    Fails(missing);
    Assert(!File.Exists(missing));
    foreach (var version in new[] { 4, 6, 5 })
    {
        var path = Path.Combine(root, $"bad-{version}.db");
        using (var db = new SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = $"PRAGMA user_version={version};";
            cmd.ExecuteNonQuery();
        }
        Fails(path);
    }
    void Fails(string path)
    {
        try { SqliteKnowledgePackage.ReadEditorialMetadata(path); }
        catch (ScryException) { return; }
        throw new Exception("Expected unavailable metadata catalog.");
    }
}
