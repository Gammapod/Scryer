using System.Text.RegularExpressions;
using Scryer;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

// Synthetic-only offline check, not a runtime package or access-control boundary.
// Schema: frontmatter is a YAML mapping with a nonempty scalar id; optional
// scryer_kind is exactly "knowledge" or "record", defaulting to knowledge.
// Other metadata is preserved by VaultCompiler. IDs share its case-insensitive
// namespace. Sidecars use the existing version-1 relationship compiler schema.
// The production compiler separates records; the mixed graph below is constructed
// independently for this experiment and is not the production graph.
internal static class Program
{
    private sealed record Catalog(IReadOnlyList<VaultDocument> Documents,
        IReadOnlyList<KnowledgeSection> KnowledgeSections,
        IReadOnlyDictionary<string, string> RecordBodies,
        IReadOnlyList<SemanticRelationship> Relationships,
        IReadOnlyList<SemanticRelationship> MixedExperiment);

    private static Catalog CompileSynthetic(string root)
    {
        var kinds = new Dictionary<string, string>(StringComparer.Ordinal);
        var bodies = new Dictionary<string, string>(StringComparer.Ordinal);
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var path in Directory.EnumerateFiles(root, "*", options)
            .Where(p => Path.GetExtension(p).Equals(".md", StringComparison.OrdinalIgnoreCase)))
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            var text = File.ReadAllText(path);
            // Match precisely the delimiter syntax used by VaultCompiler.
            var front = Regex.Match(text, @"\A\uFEFF?---[ \t]*\r?\n(?<yaml>[\s\S]*?)\r?\n(?:---|\.\.\.)[ \t]*(?:\r?\n|$)");
            if (!front.Success) throw new InvalidDataException("Missing or unterminated frontmatter");
            try
            {
                var yaml = new YamlStream();
                yaml.Load(new StringReader(front.Groups["yaml"].Value));
                if (yaml.Documents.Count != 1 || yaml.Documents[0].RootNode is not YamlMappingNode map ||
                    !map.Children.TryGetValue(new YamlScalarNode("id"), out var id) ||
                    id is not YamlScalarNode scalar || string.IsNullOrWhiteSpace(scalar.Value))
                    throw new InvalidDataException("Invalid frontmatter or ID");
                var kind = "knowledge";
                if (map.Children.TryGetValue(new YamlScalarNode("scryer_kind"), out var node))
                {
                    if (node is not YamlScalarNode marker || marker.Value is not ("knowledge" or "record"))
                        throw new InvalidDataException("Invalid source kind");
                    kind = marker.Value;
                }
                kinds.Add(relative, kind);
                if (kind == "record") bodies.Add(relative, VaultCompiler.ArticleBody(text));
            }
            catch (YamlException e) { throw new InvalidDataException("Invalid YAML", e); }
        }

        var compiled = VaultCompiler.Compile(root);
        // Existing compiler intentionally tolerates ambiguous IDs and bad sidecars;
        // this isolated catalog instead rejects the entire result on any warning.
        if (compiled.Documents.Any(d => !kinds.ContainsKey(d.Path)) ||
            compiled.Documents.GroupBy(d => d.RecordId, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() != 1))
            throw new InvalidDataException("Compiler rejected catalog");
        var mixedDocuments = compiled.Documents.Concat((compiled.Records ?? []).Select(r =>
            new VaultDocument(r.Path, r.RecordId, File.ReadAllText(Path.Combine(root, r.Path))))).ToArray();
        var mixedSections = compiled.Sections.Concat((compiled.Records ?? []).Select(r =>
            new KnowledgeSection(r.RecordId, Path.GetFileNameWithoutExtension(r.Path),
                Regex.Match(r.Body, @"(?m)^#\s+([^\r\n]+)").Groups[1].Value, r.Body, r.Path, [], []))).ToArray();
        var mixedWarnings = new List<string>();
        var mixed = RelationshipCompiler.Compile(root, Directory.EnumerateFiles(root), mixedDocuments, mixedSections, mixedWarnings);
        if (mixedWarnings.Count != 0) throw new InvalidDataException("Experimental mixed graph rejected sidecar");
        return new(compiled.Documents,
            compiled.Sections, bodies, compiled.Relationships ?? [], mixed);
    }

    private static void Main(string[] args)
    {
        if (args.Length != 0) throw new ArgumentException("Synthetic check accepts no arguments.");
        var temp = Environment.GetEnvironmentVariable("TEMP") ?? Path.GetTempPath();
        var root = Path.Combine(temp, "scryer-catalog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            void Write(string name, string content) => File.WriteAllText(Path.Combine(root, name), content);
            void Reject(string name, string content)
            {
                Write(name, content);
                try { CompileSynthetic(root); throw new Exception("Expected rejection: " + name); }
                catch (Exception e) when (e is InvalidDataException or ScryException) { }
                finally { File.Delete(Path.Combine(root, name)); }
            }

            Write("knowledge.md", "---\nid: \"K\"\naliases: [\"multi: word\", other]\n---\n# Knowledge\nPublic text.\n");
            Write("knowledge2.md", "---\nid: K2\n---\n# Knowledge two\nOther text.\n");
            const string body = "\r\n# Record\r\nSECRET\r\n---\r\nlast";
            Write("record.md", "---\r\nid: R\r\nscryer_kind: 'record'\r\nnotes: |\r\n  multiline: metadata\r\n---\r\n" + body);
            Write("record2.md", "---\nid: R2\nscryer_kind: record\n---\nSecond record.\n");
            Write("mixed.relationships.yaml", """
                version: 1
                relationships:
                  - subject: K
                    predicate: refers_to
                    object: R
                    sources: [{article: R, heading: Record}]
                  - subject: R
                    predicate: refers_to
                    object: K
                    sources: [{article: K, heading: Knowledge}]
                  - subject: R
                    predicate: refers_to
                    object: R2
                    sources: []
                  - subject: K
                    predicate: refers_to
                    object: K2
                    sources: []
                """);
            var result = CompileSynthetic(root);
            if (result.RecordBodies["record.md"] != body ||
                result.KnowledgeSections.Count == 0 ||
                result.KnowledgeSections.Any(s => s.Path is not ("knowledge.md" or "knowledge2.md") || s.Text.Contains("SECRET") || s.Frontmatter.Contains("multiline")) ||
                result.Relationships.Count != 1 ||
                result.MixedExperiment.Count != 4 ||
                !result.MixedExperiment.Any(e => e.SubjectId == "K" && e.ObjectId == "R" &&
                    e.Sources.Count == 1 && e.Sources[0].ArticlePath == "record.md" && e.Sources[0].Heading == "Record") ||
                !result.MixedExperiment.Any(e => e.SubjectId == "R" && e.ObjectId == "K") ||
                !result.MixedExperiment.Any(e => e.SubjectId == "R" && e.ObjectId == "R2") ||
                !result.Relationships.Any(e => e.SubjectId == "K" && e.ObjectId == "K2"))
                throw new Exception("Catalog boundary or mixed relationships failed");
            Console.WriteLine("PASS CATALOG production separation and independently constructed mixed experiment");
            Reject("unknown.md", "---\nid: X\nscryer_kind: other\n---\n");
            Reject("duplicate-kind.md", "---\nid: X\nscryer_kind: record\nscryer_kind: knowledge\n---\n");
            Reject("malformed.md", "---\nid: X\nscryer_kind: [record\n---\n");
            Reject("duplicate-id.md", "---\nid: r\n---\n");
            Reject("unterminated.md", "---\nid: X\n");
            Reject("nonscalar-kind.md", "---\nid: X\nscryer_kind: [record]\n---\n");
            Console.WriteLine("PASS CATALOG invalid kinds identities and frontmatter rejected");
            Write("bad-heading.relationships.yaml", "version: 1\nrelationships: [{subject: K, predicate: refers_to, object: R, sources: [{article: R, heading: Missing}]}]");
            try { CompileSynthetic(root); throw new Exception("Expected invalid record heading rejection"); }
            catch (InvalidDataException) { }
            File.Delete(Path.Combine(root, "bad-heading.relationships.yaml"));
            Console.WriteLine("PASS CATALOG record source heading validation");
            Write("bad.relationships.yaml", "version: 1\nrelationships: [{subject: K, predicate: refers_to, object: missing, sources: []}]");
            try { CompileSynthetic(root); throw new Exception("Expected invalid sidecar rejection"); }
            catch (InvalidDataException) { }
            Console.WriteLine("PASS CATALOG unresolved sidecar rejected");
            Console.WriteLine("Synthetic catalog checks passed.");
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
