using System.Text.RegularExpressions;

namespace Scryer;

// Section indexes are zero-based in the compilation and become SQLite section IDs.
public sealed record ResolvedLink(int SourceSectionIndex, string AuthoredLink,
    string TargetPath, int? TargetSectionIndex);

public static class LinkResolver
{
    public static IReadOnlyList<ResolvedLink> Resolve(IReadOnlyList<VaultDocument> documents,
        IReadOnlyList<KnowledgeSection> sections, List<string> warnings, IReadOnlyList<VaultRecord>? records = null)
    {
        var paths = documents.Select(d => d.Path).ToArray();
        var result = new List<ResolvedLink>();
        for (var index = 0; index < sections.Count; index++)
        {
            var section = sections[index];
            foreach (Match match in Regex.Matches(section.Text, @"\[\[([^\]|]+)(?:\|([^\]]+))?\]\]"))
            {
                var authored = match.Value;
                var target = match.Groups[1].Value.Trim().Replace('\\', '/');
                var split = target.Split('#', 2);
                var name = split[0].Trim();
                var heading = split.Length == 2 ? split[1].Trim() : null;
                // Do not fall back to a knowledge alias when the authored target
                // could name a record, even if a knowledge name also matches.
                var recordTarget = name.Length > 0 && (records ?? []).Any(r =>
                    name.Contains('/')
                        ? SamePath(r.Path, Normalize(name)) ||
                          SamePath(r.Path, Normalize((Path.GetDirectoryName(section.Path)?.Replace('\\', '/') ?? "") + "/" + name))
                        : (!r.ProvisionalId && string.Equals(r.RecordId, name, StringComparison.OrdinalIgnoreCase)) ||
                          string.Equals(Path.GetFileNameWithoutExtension(r.Path), StripExtension(name), StringComparison.OrdinalIgnoreCase) ||
                          (r.Aliases ?? []).Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase)));
                if (recordTarget)
                {
                    warnings.Add($"{section.Path}: unresolved link {authored}");
                    continue;
                }
                string[] candidates;
                if (name.Length == 0) candidates = [section.Path];
                else if (name.Contains('/'))
                {
                    var absolute = Normalize(name);
                    var relative = Normalize((Path.GetDirectoryName(section.Path)?.Replace('\\', '/') ?? "") + "/" + name);
                    candidates = paths.Where(p => SamePath(p, absolute)).ToArray();
                    if (candidates.Length == 0)
                        candidates = paths.Where(p => SamePath(p, relative)).ToArray();
                }
                else
                {
                    var basename = StripExtension(name);
                    candidates = paths.Where(p => string.Equals(Path.GetFileNameWithoutExtension(p), basename, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (candidates.Length == 0)
                        candidates = sections.Where(s => s.Aliases.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase)))
                            .Select(s => s.Path).Distinct(StringComparer.Ordinal).ToArray();
                }
                if (candidates.Length != 1)
                {
                    warnings.Add($"{section.Path}: {(candidates.Length == 0 ? "unresolved" : "ambiguous")} link {authored}");
                    continue;
                }
                int? targetSection = null;
                if (heading is not null)
                {
                    var matches = Enumerable.Range(0, sections.Count).Where(i =>
                        sections[i].Path == candidates[0] && string.Equals(sections[i].Heading, heading, StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (matches.Length != 1)
                    {
                        warnings.Add($"{section.Path}: {(matches.Length == 0 ? "unresolved" : "ambiguous")} link heading {authored}");
                        continue;
                    }
                    targetSection = matches[0];
                }
                result.Add(new(index, authored, candidates[0], targetSection));
            }
        }
        return result;
    }

    private static string StripExtension(string path) =>
        path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? path[..^3] : path;

    private static bool SamePath(string left, string right) =>
        string.Equals(StripExtension(left), StripExtension(right), StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string path)
    {
        var parts = new List<string>();
        foreach (var part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part == "..") { if (parts.Count == 0) return "\0"; parts.RemoveAt(parts.Count - 1); }
            else parts.Add(part);
        }
        return string.Join("/", parts);
    }
}
