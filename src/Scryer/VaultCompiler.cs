using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Scryer;

public sealed record VaultDocument(string Path, string RecordId, string Markdown, string? Salience = null, bool InvalidSalience = false, bool ProvisionalId = false);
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
                        if (map.Children.TryGetValue(new YamlScalarNode("discoverability"), out var discoverabilityNode) &&
                            !ValidDiscoverability(discoverabilityNode, out _))
                            warnings.Add($"{relative}: discoverability must be an integer from 1 to 5; using 3");
                    }
                    else if (yaml.Documents.Count > 0)
                        warnings.Add($"{relative}: frontmatter is not a mapping");
                }
                catch (YamlException e) { warnings.Add($"{relative}: invalid YAML ({e.Message}); raw metadata retained"); }
            }
            else if (Regex.IsMatch(markdown, @"\A\uFEFF?---[ \t]*\r?\n"))
                warnings.Add($"{relative}: unterminated frontmatter; indexed as Markdown");
            var provisional = string.IsNullOrWhiteSpace(id);
            if (provisional)
            {
                id = $"path:{relative}";
                warnings.Add($"{relative}: no usable id; using provisional path identity");
            }
            else if (!ids.TryAdd(id!, relative))
                warnings.Add($"{relative}: duplicate id '{id}' also used by {ids[id!]}; identities are ambiguous");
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
        var links = LinkResolver.Resolve(documents, sections, warnings);
        var authored = RelationshipCompiler.Compile(root, files, documents, sections, warnings);
        var relationships = RelationshipCompiler.IncludeWikiLinks(authored, links, documents, sections);
        return new(documents, sections, warnings, links, relationships);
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
