using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;

namespace Scryer;

public sealed record RelationshipSource(string ArticleId, string ArticlePath, string? Heading);
public sealed record SemanticRelationship(string SubjectId, string SubjectPath, string Predicate,
    string ObjectId, string ObjectPath, string? Time, string? File, int? Index, IReadOnlyList<RelationshipSource> Sources);

// Experimental sidecars are data only: no tags are instantiated and invalid entries never become edges.
public static class RelationshipCompiler
{
    internal static string InvalidEntryWarning(string file, int index) =>
        $"{file}: relationship {index} is invalid or has an unresolved/ambiguous ID";
    internal static string InvalidSourceWarning(string file, int index) =>
        $"{file}: relationship {index} has an invalid, unresolved or ambiguous source";

    public static IReadOnlyList<SemanticRelationship> IncludeWikiLinks(
        IReadOnlyList<SemanticRelationship> authored, IReadOnlyList<ResolvedLink> links,
        IReadOnlyList<VaultDocument> documents, IReadOnlyList<KnowledgeSection> sections)
    {
        var result = authored.ToList();
        var byPath = documents.ToDictionary(d => d.Path, StringComparer.Ordinal);
        var uniqueIds = documents.GroupBy(d => d.RecordId, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() == 1 && !g.First().ProvisionalId)
            .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        static (string, string) Pair(string a, string b) =>
            StringComparer.Ordinal.Compare(a, b) < 0 ? (a, b) : (b, a);
        var pairs = authored.Select(e => Pair(e.SubjectPath, e.ObjectPath)).ToHashSet();
        foreach (var link in links)
        {
            var source = byPath[sections[link.SourceSectionIndex].Path];
            var target = byPath[link.TargetPath];
            if (source.Path == target.Path || !uniqueIds.Contains(source.RecordId) ||
                !uniqueIds.Contains(target.RecordId) || !pairs.Add(Pair(source.Path, target.Path))) continue;
            result.Add(new(source.RecordId, source.Path, "linked_to", target.RecordId, target.Path,
                null, null, null, []));
        }
        return result;
    }

    public static IReadOnlyList<SemanticRelationship> Compile(string root, IEnumerable<string> files,
        IReadOnlyList<VaultDocument> documents, IReadOnlyList<KnowledgeSection> sections, List<string> warnings,
        IReadOnlySet<string>? blockedIds = null)
    {
        var result = new List<SemanticRelationship>();
        var byId = documents.Where(d => !d.ProvisionalId).GroupBy(d => d.RecordId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.OrdinalIgnoreCase);
        VaultDocument? Resolve(string id) => blockedIds?.Contains(id) != true && byId.TryGetValue(id, out var matches) && matches.Length == 1 ? matches[0] : null;
        foreach (var path in files.Where(f => f.EndsWith(".relationships.yaml", StringComparison.OrdinalIgnoreCase)))
        {
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length > 1024 * 1024) { warnings.Add($"{relative}: relationship file exceeds 1 MiB"); continue; }
                using var reader = new StreamReader(stream);
                var buffer = new char[1024 * 1024 + 1];
                var length = reader.ReadBlock(buffer, 0, buffer.Length);
                if (length == buffer.Length) { warnings.Add($"{relative}: relationship file exceeds 1 MiB"); continue; }
                var text = new string(buffer, 0, length);
                var parser = new Parser(new StringReader(text));
                var depth = 0;
                var safe = true;
                while (parser.MoveNext())
                {
                    if (parser.Current is AnchorAlias) { safe = false; break; }
                    if (parser.Current is MappingStart or SequenceStart && ++depth > 32) { safe = false; break; }
                    if (parser.Current is MappingEnd or SequenceEnd) depth--;
                }
                if (!safe) { warnings.Add($"{relative}: aliases or excessive nesting are not supported"); continue; }
                var yaml = new YamlStream();
                yaml.Load(new StringReader(text));
                if (yaml.Documents.Count != 1 || yaml.Documents[0].RootNode is not YamlMappingNode map ||
                    !Keys(map, "version", "relationships") || !map.Children.TryGetValue(new YamlScalarNode("version"), out var version) ||
                    version is not YamlScalarNode v || v.Value != "1" ||
                    !map.Children.TryGetValue(new YamlScalarNode("relationships"), out var entries) || entries is not YamlSequenceNode sequence)
                { warnings.Add($"{relative}: invalid relationship document or unsupported version"); continue; }
                var index = 0;
                foreach (var node in sequence.Children)
                {
                    index++;
                    if (node is not YamlMappingNode edge || !Keys(edge, "subject", "predicate", "object", "time", "sources") ||
                        !String(edge, "subject", out var subject) || !String(edge, "predicate", out var predicate) ||
                        !System.Text.RegularExpressions.Regex.IsMatch(predicate!, @"\A[a-z]+(?:_[a-z]+)*\z") ||
                        !String(edge, "object", out var obj) || !OptionalString(edge, "time", out var time) ||
                        !edge.Children.TryGetValue(new YamlScalarNode("sources"), out var sourceNode) || sourceNode is not YamlSequenceNode sourceList ||
                        Resolve(subject!) is not { } s || Resolve(obj!) is not { } o)
                    { warnings.Add(InvalidEntryWarning(relative, index)); continue; }
                    var sources = new List<RelationshipSource>();
                    var valid = true;
                    foreach (var sourceNodeItem in sourceList.Children)
                    {
                        if (sourceNodeItem is not YamlMappingNode source || !Keys(source, "article", "heading") ||
                            !String(source, "article", out var article) || !OptionalString(source, "heading", out var heading) ||
                            Resolve(article!) is not { } doc ||
                            (heading is not null && sections.Count(x => x.Path == doc.Path && x.Heading == heading && x.Heading != "(preamble)") != 1))
                        { valid = false; break; }
                        sources.Add(new(article!, doc.Path, heading));
                    }
                    if (!valid) { warnings.Add(InvalidSourceWarning(relative, index)); continue; }
                    result.Add(new(subject!, s.Path, predicate!, obj!, o.Path, time, relative, index, sources));
                }
            }
            catch (Exception e) when (e is YamlException or IOException or UnauthorizedAccessException or ArgumentException)
            { warnings.Add($"{relative}: unreadable or invalid relationship YAML"); }
        }
        return result;
    }

    private static bool Keys(YamlMappingNode map, params string[] allowed) =>
        map.Children.Keys.All(k => k is YamlScalarNode key && allowed.Contains(key.Value, StringComparer.Ordinal));

    private static bool String(YamlMappingNode map, string key, out string? value)
    {
        value = null;
        if (!map.Children.TryGetValue(new YamlScalarNode(key), out var node) || node is not YamlScalarNode scalar ||
            string.IsNullOrWhiteSpace(scalar.Value)) return false;
        // Plain YAML null, boolean and numeric scalars are not strings.
        if (scalar.Style == ScalarStyle.Plain &&
            (scalar.Value is "~" or "null" or "Null" or "NULL" or "true" or "false" or "True" or "False" ||
             double.TryParse(scalar.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _))) return false;
        value = scalar.Value;
        return true;
    }

    private static bool OptionalString(YamlMappingNode map, string key, out string? value)
    {
        value = null;
        return !map.Children.ContainsKey(new YamlScalarNode(key)) || String(map, key, out value);
    }
}
