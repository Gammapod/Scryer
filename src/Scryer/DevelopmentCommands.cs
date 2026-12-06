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

            case "--inspect-inquiry":
                if (args.Length < 3 || string.IsNullOrWhiteSpace(string.Join(" ", args[2..])))
                {
                    error.WriteLine("Usage: --inspect-inquiry <package-path> <query>");
                    exitCode = 1;
                    return true;
                }
                try
                {
                    var articles = SqliteKnowledgePackage.InspectInquiry(args[1], string.Join(" ", args[2..]), out var sections);
                    output.WriteLine("DEVELOPMENT INQUIRY REPORT: best matching section per article; up to 50 search hits; scores are not probabilities.");
                    var proposal = DepthExperiment.Evaluate(sections);
                    output.WriteLine($"EXPERIMENTAL DEPTH PROPOSAL: {proposal.Profile} — {proposal.Reason}. Explicit overrides and article-size failures are not included.");
                    foreach (var item in proposal.Evidence)
                        output.WriteLine(item.Heading is null
                            ? $"  WOULD SEND article body (without frontmatter): {item.Path}"
                            : $"  WOULD SEND section: {item.Path} | {item.Heading}");
                    for (var i = 0; i < sections.Count; i++)
                    {
                        var section = sections[i];
                        var salience = section.InvalidSalience ? "(invalid)" :
                            section.Salience is null ? "(missing)" : System.Text.Json.JsonSerializer.Serialize(section.Salience);
                        output.WriteLine($"  {i + 1}. {section.Path} | section: {section.Heading} | score: {section.Score.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)} | salience: {salience}");
                    }
                    if (articles.Count == 0) output.WriteLine("No matching articles in this package.");
                    foreach (var article in articles)
                    {
                        var salience = article.InvalidSalience ? "(invalid)" :
                            article.Salience is null ? "(missing)" : System.Text.Json.JsonSerializer.Serialize(article.Salience);
                        output.WriteLine($"{article.Path} | section: {article.Heading} | score: {article.Score.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)} | incoming topics: {article.Incoming} | outgoing topics: {article.Outgoing} | salience: {salience}");
                    }
                }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
                return true;

            case "--inspect-links":
                if (args.Length != 2)
                {
                    error.WriteLine("Usage: --inspect-links <package-path>");
                    exitCode = 1;
                    return true;
                }
                try
                {
                    var graph = SqliteKnowledgePackage.ReadGraph(args[1]);
                    var adjacency = graph.Topics.ToDictionary(p => p, _ => new HashSet<string>(), StringComparer.Ordinal);
                    foreach (var edge in graph.Edges)
                    {
                        adjacency[edge.SourcePath].Add(edge.TargetPath);
                        adjacency[edge.TargetPath].Add(edge.SourcePath);
                    }
                    var remaining = graph.Topics.ToHashSet(StringComparer.Ordinal);
                    var sizes = new List<int>();
                    while (remaining.Count > 0)
                    {
                        var stack = new Stack<string>();
                        var size = 0;
                        stack.Push(remaining.First());
                        while (stack.TryPop(out var topic))
                        {
                            if (!remaining.Remove(topic)) continue;
                            size++;
                            foreach (var neighbor in adjacency[topic]) stack.Push(neighbor);
                        }
                        sizes.Add(size);
                    }
                    output.WriteLine($"DEVELOPMENT TOPIC GRAPH: {graph.Topics.Count} topics, {graph.Edges.Count} directed links, {sizes.Count} weakly connected components, largest {sizes.DefaultIfEmpty(0).Max()} topics.");
                    foreach (var edge in graph.Edges)
                        output.WriteLine($"{edge.SourcePath} | {edge.SourceHeading} | {edge.AuthoredLink} -> {edge.TargetPath}" +
                            (edge.TargetHeading is null ? "" : $" #{edge.TargetHeading}"));
                }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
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
