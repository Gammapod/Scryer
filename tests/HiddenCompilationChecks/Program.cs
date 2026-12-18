using Scryer;

var root = Path.Combine(Path.GetTempPath(), "scryer-hidden-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    void Write(string name, string text) => File.WriteAllText(Path.Combine(root, name), text);
    void Check(bool value, string name) { if (!value) throw new Exception(name); Console.WriteLine("PASS " + name); }
    Write("visible.md", "---\nid: V\nhidden: false\n---\n# Visible\n[[hidden]] [[secretalias]]\nvisibletoken\n");
    Write("other.md", "---\nid: O\naliases: [secretalias]\n---\n# Other\n");
    Write("hidden.md", "---\nid: H\nhidden: true\naliases: [secretalias]\n---\n# Hidden\nhiddentoken\n");
    Write("record.md", "---\nid: R\nhidden: TRUE\nscryer_kind: record\n---\nrecordtoken\n");
    Write("plain.md", "# Plain\nplain token\n");
    foreach (var (name, value) in new[] { ("quoted", "'true'"), ("null", "null"), ("list", "[true]"), ("number", "1"), ("tag", "!!str true") })
        Write(name + ".md", $"---\nid: {name}\nhidden: {value}\n---\nbadtoken\n");
    Write("edges.relationships.yaml", """
        version: 1
        relationships:
          - {subject: V, predicate: relates_to, object: H, sources: []}
          - {subject: R, predicate: relates_to, object: V, sources: []}
          - {subject: V, predicate: relates_to, object: O, sources: [{article: H}]}
          - {subject: V, predicate: relates_to, object: O, sources: []}
        """);
    var corpus = VaultCompiler.Compile(root);
    Check(corpus.Documents.Select(d => d.Path).Order().SequenceEqual(new[] { "other.md", "plain.md", "visible.md" }) &&
        corpus.Records!.Count == 0 && corpus.Sections.All(s => !s.Text.Contains("hiddentoken")),
        "HIDDEN classification and malformed values");
    Check(new[] { "quoted", "null", "list", "number", "tag" }.All(n =>
        corpus.Warnings.Any(w => w.StartsWith(n + ".md:") && w.Contains("document skipped"))),
        "HIDDEN invalid markers warn");
    Check(corpus.Links!.Count == 0 && corpus.Relationships!.Count == 1 &&
        corpus.UnifiedGraph!.Nodes.Count == 2 && corpus.UnifiedGraph.Edges.Count == 1 &&
        corpus.Warnings.Any(w => w.Contains("relationship 1")) &&
        corpus.Warnings.Any(w => w.Contains("relationship 2")) &&
        corpus.Warnings.Any(w => w.Contains("relationship 3")),
        "HIDDEN references and graph exclusion");
    var package = Path.Combine(root, "package.sqlite");
    SqliteKnowledgePackage.Create(package, corpus);
    Check(SqliteKnowledgePackage.Search(package, "hiddentoken").Count == 0 &&
        SqliteKnowledgePackage.Search(package, "visibletoken").Count > 0 &&
        UnifiedGraphPackage.Load(package)!.Nodes.All(n => n.Id is not ("H" or "R")),
        "HIDDEN package search and graph roundtrip");
    Write("collision.md", "---\nid: O\nhidden: true\n---\nignored\n");
    Write("boolean.md", "---\nid: B\nhidden: !!bool false\n---\nIncluded\n");
    var collision = VaultCompiler.Compile(root);
    Check(collision.Documents.Any(d => d.Path == "boolean.md") &&
        collision.Relationships!.Count == 0 && collision.UnifiedGraph!.Edges.Count == 0,
        "HIDDEN colliding identity blocks sidecars and explicit boolean false remains visible");
}
finally { Directory.Delete(root, true); }
