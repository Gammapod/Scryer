using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Scryer;

public sealed record VaultDocument(string Path, string RecordId, string Markdown, string? Salience = null, bool InvalidSalience = false, bool ProvisionalId = false, bool Unlisted = false, bool InvalidUnlisted = false, IReadOnlyList<string>? Requires = null, bool ValidRequires = false, IReadOnlyList<string>? PrerequisitePaths = null);
public sealed record VaultCompilation(IReadOnlyList<VaultDocument> Documents,
    IReadOnlyList<KnowledgeSection> Sections, IReadOnlyList<string> Warnings,
    IReadOnlyList<ResolvedLink>? Links = null, IReadOnlyList<SemanticRelationship>? Relationships = null);

// Full-vault development inventory. Raw files are retained even if metadata is invalid.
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
            var unlisted = false;
            var invalidUnlisted = false;
            string[]? requires = null;
            string[] aliases = [];
            var front = Regex.Match(markdown, FrontmatterPattern);
            if (front.Success)
            {
                frontmatter = front.Groups["yaml"].Value;
                body = markdown[front.Length..];
                try
                {
                    var yaml = new YamlStream();
                    yaml.Load(new StringReader(frontmatter));
                    if (yaml.Documents.Count > 0 && yaml.Documents[0].RootNode is YamlMappingNode map)
                    {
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
                        if (map.Children.TryGetValue(new YamlScalarNode("unlisted"), out var unlistedNode))
                        {
                            if (unlistedNode is YamlScalarNode flag && flag.Style == ScalarStyle.Plain &&
                                (flag.Value == "true" || flag.Value == "false"))
                                unlisted = flag.Value == "true";
                            else
                            {
                                unlisted = true;
                                invalidUnlisted = true;
                                warnings.Add($"{relative}: invalid unlisted boolean; treated as unlisted");
                            }
                        }
                        if (map.Children.TryGetValue(new YamlScalarNode("requires"), out var requiresNode) &&
                            requiresNode is YamlSequenceNode required && required.Children.Count > 0 &&
                            required.Children.All(n => n is YamlScalarNode s && !string.IsNullOrWhiteSpace(s.Value)))
                            requires = required.Children.Cast<YamlScalarNode>().Select(n => n.Value!.Trim()).ToArray();
                    }
                    else if (yaml.Documents.Count > 0)
                    {
                        unlisted = true;
                        invalidUnlisted = true;
                        warnings.Add($"{relative}: frontmatter is not a mapping");
                    }
                }
                catch (YamlException e) { unlisted = true; invalidUnlisted = true; warnings.Add($"{relative}: invalid YAML ({e.Message}); raw metadata retained; treated as unlisted"); }
            }
            else if (Regex.IsMatch(markdown, @"\A\uFEFF?---[ \t]*\r?\n"))
            {
                unlisted = true;
                invalidUnlisted = true;
                warnings.Add($"{relative}: unterminated frontmatter; indexed as Markdown");
            }
            var provisional = string.IsNullOrWhiteSpace(id);
            if (provisional)
            {
                id = $"path:{relative}";
                warnings.Add($"{relative}: no usable id; using provisional path identity");
            }
            else if (!ids.TryAdd(id!, relative))
                warnings.Add($"{relative}: duplicate id '{id}' also used by {ids[id!]}; identities are ambiguous");
            documents.Add(new(relative, id!, markdown, salience, invalidSalience, provisional, unlisted, invalidUnlisted, requires));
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
        ValidateRequirements(documents, warnings);
        var links = LinkResolver.Resolve(documents, sections, warnings);
        var authored = RelationshipCompiler.Compile(root, files, documents, sections, warnings);
        var relationships = RelationshipCompiler.IncludeWikiLinks(authored, links, documents, sections);
        return new(documents, sections, warnings, links, relationships);
    }

    private static void ValidateRequirements(List<VaultDocument> documents, List<string> warnings)
    {
        var ids = documents.GroupBy(d => d.RecordId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        var graph = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var document in documents.Where(d => d.Unlisted))
        {
            var paths = new HashSet<string>(StringComparer.Ordinal);
            var valid = !document.InvalidUnlisted && !document.ProvisionalId &&
                ids[document.RecordId].Length == 1 && document.Requires is { Count: > 0 };
            if (valid)
                foreach (var id in document.Requires!)
                {
                    if (!ids.TryGetValue(id, out var matches) || matches.Length != 1 ||
                        matches[0].ProvisionalId || matches[0].Path == document.Path)
                    {
                        valid = false;
                        break;
                    }
                    paths.Add(matches[0].Path);
                }
            if (valid) graph.Add(document.Path, paths.OrderBy(p => p, StringComparer.Ordinal).ToArray());
            else warnings.Add($"{document.Path}: invalid requires (missing, malformed, ambiguous, or self reference); cannot unlock");
        }
        // Only nodes actually participating in a cycle are invalidated; a dependency
        // on one cannot be encountered through discovery until it is itself usable.
        bool InCycle(string start)
        {
            var pending = new Stack<string>(graph[start]);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (pending.TryPop(out var current))
            {
                if (current == start) return true;
                if (visited.Add(current) && graph.TryGetValue(current, out var next))
                    foreach (var path in next) pending.Push(path);
            }
            return false;
        }
        var cyclic = graph.Keys.Where(InCycle).ToHashSet(StringComparer.Ordinal);
        for (var i = 0; i < documents.Count; i++)
        {
            var document = documents[i];
            if (!document.Unlisted || !graph.TryGetValue(document.Path, out var paths)) continue;
            if (cyclic.Contains(document.Path))
                warnings.Add($"{document.Path}: cyclic requires; cannot unlock");
            else
                documents[i] = document with { ValidRequires = true, PrerequisitePaths = paths };
        }
    }

    private static void AddSection(List<KnowledgeSection> sections, string id, string title, string heading,
        string text, string path, string[] aliases, string frontmatter)
    {
        var links = Regex.Matches(text, @"\[\[([^\]|]+)(?:\|([^\]]+))?\]\]")
            .Select(m => m.Groups[1].Value.Trim()).ToArray();
        sections.Add(new(id, title, heading, text, path, aliases, links, frontmatter));
    }
}
