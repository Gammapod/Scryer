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
            case "--export-mermaid":
                if (!(args.Length == 2 && args[1] != "--vault" && !string.IsNullOrWhiteSpace(args[1])) &&
                    !(args.Length == 3 && args[1] == "--vault" && !string.IsNullOrWhiteSpace(args[2])))
                {
                    error.WriteLine("Usage: --export-mermaid <package-path> | --export-mermaid --vault <vault-directory>");
                    exitCode = 1;
                    return true;
                }
                try
                {
                    UnifiedGraph graph;
                    if (args.Length == 3)
                    {
                        var compilation = VaultCompiler.Compile(args[2]);
                        graph = compilation.UnifiedGraph
                            ?? throw new ScryException("Compilation did not produce a unified graph.");
                        foreach (var warning in compilation.Warnings) error.WriteLine($"WARNING: {warning}");
                    }
                    else
                        graph = UnifiedGraphPackage.Load(args[1])
                            ?? throw new ScryException("Unified graph is absent; rebuild the package before exporting.");
                    var mermaid = MermaidGraphExport.Render(graph);
                    output.Write(mermaid);
                }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                { error.WriteLine($"Could not export Mermaid graph: {e.Message}"); exitCode = 1; }
                return true;

            case "--experiment-oracle-packet":
                if (args.Length > 2 || (args.Length == 2 &&
                    args[1] is not ("session" or "fallback" or "empty" or "missing" or "ambiguous")))
                {
                    error.WriteLine("Usage: --experiment-oracle-packet [session|fallback|empty|missing|ambiguous]");
                    exitCode = 1;
                    return true;
                }
                output.WriteLine("OFFLINE SYNTHETIC ORACLE PACKET: illustrative labels only; no vault, provider or narrative facts.");
                output.WriteLine("LIMITS: 3 anchors in session order; 4 distinct direct relationships sorted ordinally by subject, predicate, object.");
                output.WriteLine(System.Text.Json.JsonSerializer.Serialize(OfflineOraclePacket.Scenario(args.Length == 1 ? "session" : args[1])));
                return true;

            case "--preview-snippets":
                if (args.Length < 3 || string.IsNullOrWhiteSpace(string.Join(" ", args[2..])))
                {
                    error.WriteLine("Usage: --preview-snippets <package-path> <inquiry>");
                    exitCode = 1;
                    return true;
                }
                try
                {
                    var inquiry = string.Join(" ", args[2..]);
                    if (inquiry.Length > EdgeWalk.MaxInquiry) throw new ScryException("Inquiry exceeds the 2,000 character limit.");
                    var search = new SqliteKnowledgeSearch(args[1]);
                    ((IKnowledgeSearch)search).Validate();
                    var hits = TwoCall.Candidates(inquiry, search.Search(inquiry));
                    error.WriteLine("WARNING: preview output contains sensitive source text and inquiry data; review before sharing. No provider is called.");
                    if (hits.Count == 0)
                        output.WriteLine("{\"status\":\"no_match\"}");
                    else
                    {
                        var (request, snippets) = SnippetPreview.Prepare(inquiry, hits);
                        using var input = System.Text.Json.JsonDocument.Parse(TwoCall.Input(request));
                        output.WriteLine(System.Text.Json.JsonSerializer.Serialize(new {
                            status = "preview", input = input.RootElement,
                            diagnostics = snippets.Select((s, i) => new {
                                handle = $"c{i + 1}", fallback = s.Fallback,
                                spans = s.Spans.Select(span => new { start = span.Start, end = span.End }),
                                terms = s.Terms
                            })
                        }));
                    }
                }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
                return true;

            case "--experiment-chatgpt-decision":
                if (args.Length < 3 || string.IsNullOrWhiteSpace(string.Join(" ", args[2..])))
                {
                    error.WriteLine("Usage: --experiment-chatgpt-decision <package-path> <query>");
                    exitCode = 1;
                    return true;
                }
                try
                {
                    var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(root))
                        throw new ScryException("ChatGPT saved login is unavailable on this platform.");
                    using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
                    var store = new ChatGptWindowsCredentialStore(Path.Combine(root, "Scryer"));
                    if (!store.HasCredentials) throw new ScryException("No saved ChatGPT login found.");
                    var credentials = ChatGptTokenRefresh.EnsureFreshAsync(store, client, DateTimeOffset.UtcNow, CancellationToken.None).GetAwaiter().GetResult();
                    var models = new ChatGptModelCatalog(client).ListAsync(credentials.AccessToken, CancellationToken.None).GetAwaiter().GetResult();
                    if (!models.Any(m => m.Slug == LiveDecision.Model))
                        throw new ScryException("The selected model is not available to this ChatGPT account.");
                    output.WriteLine($"LIVE EXPERIMENT: {LiveDecision.Model}; package content is sent to ChatGPT; no fallback or generated answer.");
                    var live = OfflineDecision.RunPackage(args[1], string.Join(" ", args[2..]), request =>
                        LiveDecision.DecideAsync(client, credentials.AccessToken, request).GetAwaiter().GetResult(),
                        p => p.Replace('\\', '/').Contains("/Vega/", StringComparison.OrdinalIgnoreCase) ||
                            p.Replace('\\', '/').EndsWith("/Vega.md", StringComparison.OrdinalIgnoreCase));
                    foreach (var line in live.Trace) output.WriteLine(line);
                }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or
                    System.Security.Cryptography.CryptographicException or PlatformNotSupportedException or System.Text.Json.JsonException)
                { error.WriteLine("ChatGPT credentials are unavailable. Check the saved login."); exitCode = 1; }
                return true;

            case "--experiment-decision":
                if (args.Length < 3 || string.IsNullOrWhiteSpace(string.Join(" ", args[2..])))
                {
                    error.WriteLine("Usage: --experiment-decision <package-path> <query>");
                    exitCode = 1;
                    return true;
                }
                try
                {
                    output.WriteLine("OFFLINE DECISION EXPERIMENT: scripted first unvisited offer; no provider or answer.");
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    var decision = OfflineDecision.RunPackage(args[1], string.Join(" ", args[2..]), request =>
                    {
                        var offer = request.Offers.FirstOrDefault(o => !seen.Contains(o.Path));
                        if (offer is not null) seen.Add(offer.Path);
                        return offer?.Handle;
                    });
                    foreach (var line in decision.Trace) output.WriteLine(line);
                }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
                return true;

            case "--experiment-package-navigation":
                if (args.Length < 3 || string.IsNullOrWhiteSpace(string.Join(" ", args[2..])))
                {
                    error.WriteLine("Usage: --experiment-package-navigation <package-path> <query>");
                    exitCode = 1;
                    return true;
                }
                try
                {
                    var (hits, navigation) = SqliteKnowledgePackage.NavigateScripted(args[1], string.Join(" ", args[2..]));
                    output.WriteLine("OFFLINE PACKAGE NAVIGATION: no provider, no answer; not intelligent selection.");
                    output.WriteLine("POLICY: start at first ranked section's article; choose first offered edge in compiled relationship ID order; finish if none. Cycles stop.");
                    output.WriteLine($"BUDGETS: {OfflineNavigation.MaxHops} hops; {OfflineNavigation.MaxEvidence} bodies; {OfflineNavigation.MaxArticleCharacters} characters/body; {OfflineNavigation.MaxOffers} offers; {OfflineNavigation.MaxFieldCharacters} characters/field; {OfflineNavigation.MaxContextCharacters} context characters (UTF-16).");
                    if (navigation is null) output.WriteLine("No matching sections in this package.");
                    else
                    {
                        var hit = hits[0];
                        output.WriteLine($"START: {hit.RecordId} | {hit.Heading} | {hit.Path} | rank: {hit.Rank.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)} (not a probability)");
                        foreach (var line in navigation.Trace) output.WriteLine(line);
                    }
                }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
                return true;

            case "--experiment-navigation":
                if (args.Length != 1)
                {
                    error.WriteLine("Usage: --experiment-navigation");
                    exitCode = 1;
                    return true;
                }
                output.WriteLine("OFFLINE SYNTHETIC NAVIGATION: scripted model; no provider or vault access.");
                var result = OfflineNavigation.Run(OfflineNavigation.SyntheticVault(), "Beacon.md",
                    request => request.Offers.FirstOrDefault(offer => offer.OtherId ==
                        (request.Evidence.Count == 1 ? "harbor" : "island"))?.Handle);
                foreach (var line in result.Trace) output.WriteLine(line);
                return true;

            case "--inspect-relationships":
                if (args.Length < 3 || string.IsNullOrWhiteSpace(string.Join(" ", args[2..])))
                {
                    error.WriteLine("Usage: --inspect-relationships <package-path> <query>");
                    exitCode = 1;
                    return true;
                }
                try
                {
                    var hits = SqliteKnowledgePackage.InspectRelationships(args[1], string.Join(" ", args[2..]));
                    output.WriteLine("DEVELOPMENT RELATIONSHIP SEARCH: section metadata and compiled relationships only; no generated answer.");
                    if (hits.Count == 0) output.WriteLine("No matching sections in this package.");
                    foreach (var hit in hits)
                    {
                        output.WriteLine($"{hit.RecordId} | {hit.Heading} | {hit.Path} | rank: {hit.Rank.ToString("G4", System.Globalization.CultureInfo.InvariantCulture)}");
                        if (hit.Relationships.Count == 0) output.WriteLine("  No compiled relationships.");
                        foreach (var edge in hit.Relationships)
                        {
                            var direction = edge.SubjectPath == hit.Path && edge.ObjectPath == hit.Path ? "OUTGOING + INCOMING (self)" :
                                edge.SubjectPath == hit.Path ? "OUTGOING" : "INCOMING";
                            output.WriteLine($"  {direction}: {edge.SubjectId} ({edge.SubjectPath}) --{edge.Predicate}--> {edge.ObjectId} ({edge.ObjectPath})");
                            if (edge.Time is not null) output.WriteLine($"    time: {System.Text.Json.JsonSerializer.Serialize(edge.Time)}");
                            output.WriteLine(edge.Sidecar is null
                                ? "    provenance: compiled wiki link"
                                : $"    sidecar: {edge.Sidecar} | entry: {edge.Entry}");
                            if (edge.Sources.Count == 0) output.WriteLine("    sources: (none)");
                            foreach (var source in edge.Sources)
                                output.WriteLine($"    source: {source.Id} ({source.Path})" + (source.Heading is null ? "" : $" | heading: {source.Heading}"));
                        }
                    }
                }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
                return true;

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

            case "--trace-research":
                if (args.Length < 3 || string.IsNullOrWhiteSpace(string.Join(" ", args[2..])))
                {
                    error.WriteLine("Usage: --trace-research <package-path> <query>");
                    exitCode = 1;
                    return true;
                }
                try { ResearchTrace.Run(args[1], string.Join(" ", args[2..]), output); }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
                return true;

            case "--compare-discoverability":
                if (args.Length != 4 || string.IsNullOrWhiteSpace(args[2]) || string.IsNullOrWhiteSpace(args[3]))
                {
                    error.WriteLine("Usage: --compare-discoverability <package-path> <article-path> <quoted-query>");
                    exitCode = 1;
                    return true;
                }
                try
                {
                    output.WriteLine("OFFLINE DISCOVERABILITY COMPARISON: paths, headings and query may disclose vault content; no provider or answer.");
                    output.WriteLine("Full matching section ranks before the 50-hit cutoff; candidate promotion and provider selection are not simulated.");
                    output.WriteLine($"QUERY {System.Text.Json.JsonSerializer.Serialize(args[3])} TARGET {System.Text.Json.JsonSerializer.Serialize(args[2])}");
                    var profiles = new (string Name, double[] Weights)[]
                    {
                        ("neutral", [1, 1, 1, 1, 1]),
                        ("current", Enumerable.Range(1, 5).Select(level => 0.5 + level / 6.0).ToArray()),
                        ("strong", [0.2, 0.5, 1, 1.25, 1.5]),
                        ("very-strong", [0.05, 0.25, 1, 1.25, 1.5])
                    };
                    foreach (var (name, weights) in profiles)
                    {
                        var hits = SqliteKnowledgePackage.CompareDiscoverability(args[1], args[3], weights);
                        output.WriteLine($"PROFILE {name} weights={string.Join(",", weights.Select(w => w.ToString("G4", System.Globalization.CultureInfo.InvariantCulture)))} matches={hits.Count}");
                        var target = hits.Select((hit, index) => (hit, index)).FirstOrDefault(x => x.hit.Section.Path == args[2]);
                        output.WriteLine(target.hit is null ? "  target: no matching section" :
                            $"  target: section-rank={target.index + 1} within-top-50={target.index < 50} heading={System.Text.Json.JsonSerializer.Serialize(target.hit.Section.Heading)} score={target.hit.Score.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)}");
                        foreach (var (hit, index) in hits.Take(10).Select((hit, index) => (hit, index)))
                            output.WriteLine($"  {index + 1}. {System.Text.Json.JsonSerializer.Serialize(hit.Section.Path)} | {System.Text.Json.JsonSerializer.Serialize(hit.Section.Heading)} | score={hit.Score.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)}");
                    }
                }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
                return true;

            case "--compare-search":
                if (args.Length < 4 || args.Length > 10 || args[2..].Any(string.IsNullOrWhiteSpace))
                {
                    error.WriteLine("Usage: --compare-search <package-path> <quoted-query> <quoted-query> [more-quoted-queries]");
                    exitCode = 1;
                    return true;
                }
                try
                {
                    output.WriteLine("OFFLINE SEARCH COMPARISON: independent searches; top three sections per query; no provider or answer.");
                    output.WriteLine("Scores are ranking signals, not probabilities; comparisons do not establish relevance. No research is performed.");
                    for (var queryIndex = 2; queryIndex < args.Length; queryIndex++)
                    {
                        var hits = SqliteKnowledgePackage.SearchEvidence(args[1], args[queryIndex]);
                        output.WriteLine($"SEARCH {queryIndex - 1}: {System.Text.Json.JsonSerializer.Serialize(args[queryIndex])}");
                        if (hits.Count == 0) output.WriteLine("  No matching sections.");
                        for (var i = 0; i < Math.Min(hits.Count, ScryWorkflow.EvidenceLimit); i++)
                        {
                            var hit = hits[i];
                            output.WriteLine($"  {i + 1}. {hit.Section.Path} | section: {hit.Section.Heading} | score: {hit.Score.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)}");
                        }
                    }
                }
                catch (ScryException e) { error.WriteLine(e.Message); exitCode = 1; }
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
                    output.WriteLine("TOP THREE SECTIONS: ranked search only; selection and research may choose other results.");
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
