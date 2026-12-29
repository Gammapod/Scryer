using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;

namespace Scryer;

public sealed record VaultDocument(string Path, string RecordId, string Markdown, string? Salience = null, bool InvalidSalience = false, bool ProvisionalId = false)
{
    // Derived from retained source, never an independently mutable permission.
    public ApocryphaPermission Apocrypha => VaultCompiler.ReadApocryphaPermission(Markdown);
}
public sealed record VaultRecord(string Path, string RecordId, string Body, string Frontmatter, bool ProvisionalId = false, IReadOnlyList<string>? Aliases = null);
public sealed record VaultCompilation(IReadOnlyList<VaultDocument> Documents,
    IReadOnlyList<KnowledgeSection> Sections, IReadOnlyList<string> Warnings,
    IReadOnlyList<ResolvedLink>? Links = null, IReadOnlyList<SemanticRelationship>? Relationships = null,
    IReadOnlyList<VaultRecord>? Records = null, UnifiedGraph? UnifiedGraph = null);

// Classification is fail-closed: malformed/ambiguous documents are quarantined.
// Records remain separate from knowledge documents, sections and graphs.
public static class VaultCompiler
{
    private const string FrontmatterPattern = @"\A\uFEFF?---[ \t]*\r?\n(?<yaml>[\s\S]*?)\r?\n(?:---|\.\.\.)[ \t]*(?:\r?\n|$)";

    public static string ArticleBody(string markdown)
    {
        var front = Regex.Match(markdown, FrontmatterPattern);
        if (front.Success) return markdown[front.Length..];
        if (Regex.IsMatch(markdown, @"\A\uFEFF?---[ \t]*\r?\n"))
            throw new ScryException("Cannot use an article with unterminated frontmatter as full evidence.");
        return markdown;
    }

    public static VaultCompilation Compile(string root)
    {
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException($"Vault directory not found: {root}");
        var documents = new List<VaultDocument>();
        var records = new List<VaultRecord>();
        var quarantined = new List<VaultRecord>();
        var sections = new List<KnowledgeSection>();
        var warnings = new List<string>();
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var files = Directory.EnumerateFiles(root, "*", options).OrderBy(path => path, StringComparer.Ordinal).ToArray();
        foreach (var path in files.Where(path => Path.GetExtension(path).Equals(".md", StringComparison.OrdinalIgnoreCase)))
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            var markdown = File.ReadAllText(path);
            var body = markdown;
            var frontmatter = "";
            string? id = null;
            string? salience = null;
            var invalidSalience = false;
            string[] aliases = [];
            var isRecord = false;
            var front = Regex.Match(markdown, FrontmatterPattern);
            if (front.Success)
            {
                frontmatter = front.Groups["yaml"].Value;
                body = markdown[front.Length..];
                try
                {
                    var map = ParseFrontmatter(frontmatter);
                    {
                        if (map.Children.TryGetValue(new YamlScalarNode("hidden"), out var hidden))
                        {
                            if (hidden is not YamlScalarNode marker ||
                                marker.Style != ScalarStyle.Plain ||
                                (!marker.Tag.IsEmpty && marker.Tag.Value != "tag:yaml.org,2002:bool") ||
                                marker.Value is not ("true" or "True" or "TRUE" or "false" or "False" or "FALSE"))
                                throw new ScryException("Invalid hidden marker");
                            if (marker.Value is "true" or "True" or "TRUE")
                            {
                                var hiddenId = map.Children.TryGetValue(new YamlScalarNode("id"), out var hiddenIdNode)
                                    ? (hiddenIdNode as YamlScalarNode)?.Value : null;
                                var hiddenAliases = map.Children.TryGetValue(new YamlScalarNode("aliases"), out var hiddenAliasNode)
                                    ? hiddenAliasNode switch
                                    {
                                        YamlScalarNode scalar when !string.IsNullOrWhiteSpace(scalar.Value) => new[] { scalar.Value },
                                        YamlSequenceNode sequence => sequence.Children.OfType<YamlScalarNode>()
                                            .Select(n => n.Value).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!).ToArray(),
                                        _ => []
                                    } : [];
                                quarantined.Add(new(relative, hiddenId ?? "", "", "", string.IsNullOrWhiteSpace(hiddenId), hiddenAliases));
                                continue;
                            }
                        }
                        if (map.Children.TryGetValue(new YamlScalarNode("scryer_kind"), out var kind))
                        {
                            if (kind is not YamlScalarNode kindScalar || kindScalar.Value is not ("record" or "knowledge") ||
                                (!kindScalar.Tag.IsEmpty && kindScalar.Tag.Value != "tag:yaml.org,2002:str"))
                                throw new ScryException("Invalid marker");
                            isRecord = kindScalar.Value == "record";
                        }
                        if (map.Children.TryGetValue(new YamlScalarNode("id"), out var idNode))
                        {
                            id = (idNode as YamlScalarNode)?.Value;
                            if (string.IsNullOrWhiteSpace(id)) warnings.Add($"{relative}: empty or non-scalar id");
                        }
                        if (map.Children.TryGetValue(new YamlScalarNode("aliases"), out var aliasNode))
                        {
                            if (aliasNode is YamlSequenceNode sequence && sequence.Children.All(n => n is YamlScalarNode))
                                aliases = sequence.Children.Cast<YamlScalarNode>().Select(n => n.Value ?? "").Where(s => s.Length > 0).ToArray();
                            else if (aliasNode is YamlScalarNode scalar && !string.IsNullOrWhiteSpace(scalar.Value))
                                aliases = [scalar.Value];
                            else warnings.Add($"{relative}: unsupported aliases; raw metadata retained");
                        }
                        if (map.Children.TryGetValue(new YamlScalarNode("salience"), out var salienceNode))
                        {
                            if (salienceNode is YamlScalarNode salienceScalar && !string.IsNullOrWhiteSpace(salienceScalar.Value))
                                salience = salienceScalar.Value.Trim();
                            else
                            {
                                invalidSalience = true;
                                warnings.Add($"{relative}: empty or non-scalar salience; raw metadata retained");
                            }
                        }
                        if (map.Children.TryGetValue(new YamlScalarNode("discoverability"), out var discoverabilityNode) &&
                            !ValidDiscoverability(discoverabilityNode, out _))
                            warnings.Add($"{relative}: discoverability must be an integer from 1 to 5; using 3");
                        if (ParseApocryphaPermission(map) == ApocryphaPermission.Invalid)
                            warnings.Add($"{relative}: apocrypha_allowed must be a boolean; apocrypha ineligible");
                    }
                }
                catch (Exception e) when (e is YamlException or ArgumentException or ScryException)
                {
                    warnings.Add($"{relative}: invalid or ambiguous frontmatter; document skipped");
                    quarantined.Add(new(relative, "", "", ""));
                    continue;
                }
            }
            else if (Regex.IsMatch(markdown, @"\A\uFEFF?---[ \t]*(?:\r?\n|\r?$)"))
            {
                warnings.Add($"{relative}: unterminated frontmatter; document skipped");
                quarantined.Add(new(relative, "", "", ""));
                continue;
            }
            var provisional = string.IsNullOrWhiteSpace(id);
            if (isRecord && provisional)
                throw new ScryException($"{relative}: record requires an authored id; compilation aborted.");
            if (provisional)
            {
                id = $"path:{relative}";
                warnings.Add($"{relative}: no usable id; using provisional path identity");
            }
            else if (!ids.TryAdd(id!, relative))
                warnings.Add($"{relative}: duplicate id also used by {ids[id!]}; identities are ambiguous");
            if (isRecord)
            {
                if (!VaultRecordCatalog.TryInput(new(relative, id!, body, frontmatter, provisional, aliases), out _))
                    warnings.Add($"{relative}: record metadata invalid or protection unsupported; record unavailable");
                records.Add(new(relative, id!, body, frontmatter, provisional, aliases));
                continue;
            }
            documents.Add(new(relative, id!, markdown, salience, invalidSalience, provisional));
            var title = Path.GetFileNameWithoutExtension(path);
            var headings = Markdown.Parse(body).OfType<HeadingBlock>().ToArray();
            var starts = headings.Select(h => h.Span.Start).ToArray();
            if (starts.Length == 0 || starts[0] > 0)
                AddSection(sections, id!, title, "(preamble)", body[..(starts.Length == 0 ? body.Length : starts[0])], relative, aliases, frontmatter);
            for (var i = 0; i < headings.Length; i++)
            {
                var end = i + 1 < starts.Length ? starts[i + 1] : body.Length;
                var heading = body[headings[i].Span.Start..(headings[i].Span.End + 1)].Trim();
                heading = Regex.Replace(heading, @"^#{1,6}\s*|\s*#+$", "").Trim();
                AddSection(sections, id!, title, heading, body[starts[i]..end], relative, aliases, frontmatter);
            }
        }
        var recordIds = records.Select(r => r.RecordId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (recordIds.Count != records.Count || documents.Any(d => recordIds.Contains(d.RecordId)))
            throw new ScryException("A record identity is duplicated; compilation aborted.");
        var links = LinkResolver.Resolve(documents, sections, warnings, records.Concat(quarantined).ToArray());
        var blockedIds = quarantined.Where(r => !r.ProvisionalId && !string.IsNullOrWhiteSpace(r.RecordId))
            .Select(r => r.RecordId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var knowledgeWarnings = new List<string>();
        var authored = RelationshipCompiler.Compile(root, files, documents, sections, knowledgeWarnings, blockedIds);
        var relationships = RelationshipCompiler.IncludeWikiLinks(authored, links, documents, sections);
        var mixedWarnings = new List<string>();
        var unified = UnifiedGraphCompiler.Compile(root, files, documents, sections, records, relationships, mixedWarnings, blockedIds);
        // A sidecar can be valid in the mixed catalog but deliberately absent
        // from the knowledge-only graph. Suppress only the two entry-level
        // resolution diagnostics for entries actually compiled in that catalog.
        var resolvedWarnings = new HashSet<string>(StringComparer.Ordinal);
        foreach (var edge in unified.Edges.Where(e => e.Sidecar is not null && e.Entry is not null))
        {
            resolvedWarnings.Add(RelationshipCompiler.InvalidEntryWarning(edge.Sidecar!, edge.Entry!.Value));
            resolvedWarnings.Add(RelationshipCompiler.InvalidSourceWarning(edge.Sidecar!, edge.Entry!.Value));
        }
        warnings.AddRange(knowledgeWarnings.Where(w => !resolvedWarnings.Contains(w)));
        warnings.AddRange(mixedWarnings);
        return new(documents, sections, warnings, links, relationships, records, unified);
    }

    private static YamlMappingNode ParseFrontmatter(string frontmatter)
    {
        // Shared by compilation and package metadata interpretation: scalar aliases
        // only, no merge keys or recursive/collection expansion.
        var scalarAnchors = new HashSet<AnchorName>();
        var parser = new Parser(new StringReader(frontmatter));
        var aliasCount = 0;
        while (parser.MoveNext())
        {
            if (parser.Current is NodeEvent node && !node.Anchor.IsEmpty)
            {
                scalarAnchors.Remove(node.Anchor);
                if (node is Scalar) scalarAnchors.Add(node.Anchor);
            }
            if (parser.Current is AnchorAlias alias &&
                (++aliasCount > 128 || !scalarAnchors.Contains(alias.Value)))
                throw new ScryException("Unsupported YAML alias");
        }
        var yaml = new YamlStream();
        yaml.Load(new StringReader(frontmatter));
        if (yaml.Documents.Count != 1 || yaml.Documents[0].RootNode is not YamlMappingNode map)
            throw new ScryException("Frontmatter must be a single mapping");
        if (map.Children.Keys.Any(k => k is not YamlScalarNode key || key.Value == "<<"))
            throw new ScryException("Unsupported frontmatter key");
        return map;
    }

    private static ApocryphaPermission ParseApocryphaPermission(YamlMappingNode map)
    {
        if (!map.Children.TryGetValue(new YamlScalarNode("apocrypha_allowed"), out var node))
            return ApocryphaPermission.Missing;
        if (node is not YamlScalarNode scalar || scalar.Style != ScalarStyle.Plain ||
            (!scalar.Tag.IsEmpty && scalar.Tag.Value != "tag:yaml.org,2002:bool"))
            return ApocryphaPermission.Invalid;
        return scalar.Value switch
        {
            "true" or "True" or "TRUE" => ApocryphaPermission.Allowed,
            "false" or "False" or "FALSE" => ApocryphaPermission.Denied,
            _ => ApocryphaPermission.Invalid
        };
    }

    // Article frontmatter only: body/heading text cannot grant permission.
    // Existing v5 packages retain Markdown, requiring no migration or new column.
    public static ApocryphaPermission ReadApocryphaPermission(string markdown)
    {
        var front = Regex.Match(markdown, FrontmatterPattern);
        if (!front.Success)
            return Regex.IsMatch(markdown, @"\A\uFEFF?---[ \t]*(?:\r?\n|\r?$)")
                ? ApocryphaPermission.Invalid : ApocryphaPermission.Missing;
        try { return ParseApocryphaPermission(ParseFrontmatter(front.Groups["yaml"].Value)); }
        catch (Exception e) when (e is YamlException or ArgumentException or ScryException)
        {
            return ApocryphaPermission.Invalid;
        }
    }

    // Only an explicit plain YAML boolean in article frontmatter opts in.
    public static bool ReadStartingResearch(string markdown)
    {
        var front = Regex.Match(markdown, FrontmatterPattern);
        if (!front.Success) return false;
        try
        {
            var map = ParseFrontmatter(front.Groups["yaml"].Value);
            return map.Children.TryGetValue(new YamlScalarNode("starting_research"), out var node) &&
                node is YamlScalarNode scalar && scalar.Style == ScalarStyle.Plain &&
                (scalar.Tag.IsEmpty || scalar.Tag.Value == "tag:yaml.org,2002:bool") &&
                scalar.Value is "true" or "True" or "TRUE";
        }
        catch (Exception e) when (e is YamlException or ArgumentException or ScryException) { return false; }
    }

    private static bool ValidDiscoverability(YamlNode node, out int value)
    {
        value = 3;
        return node is YamlScalarNode scalar && scalar.Value is "1" or "2" or "3" or "4" or "5" &&
            int.TryParse(scalar.Value, out value);
    }

    // Existing packages retain original Markdown, so the experiment can also
    // interpret their metadata without changing the package schema.
    public static int Discoverability(string markdown)
    {
        var front = Regex.Match(markdown, FrontmatterPattern);
        if (!front.Success) return 3;
        try
        {
            var yaml = new YamlStream();
            yaml.Load(new StringReader(front.Groups["yaml"].Value));
            if (yaml.Documents.Count > 0 && yaml.Documents[0].RootNode is YamlMappingNode map &&
                map.Children.TryGetValue(new YamlScalarNode("discoverability"), out var node) &&
                ValidDiscoverability(node, out var value))
                return value;
        }
        catch (YamlException) { }
        return 3;
    }

    private static void AddSection(List<KnowledgeSection> sections, string id, string title, string heading,
        string text, string path, string[] aliases, string frontmatter)
    {
        var links = Regex.Matches(text, @"\[\[([^\]|]+)(?:\|([^\]]+))?\]\]")
            .Select(m => m.Groups[1].Value.Trim()).ToArray();
        sections.Add(new(id, title, heading, text, path, aliases, links, frontmatter));
    }
}
