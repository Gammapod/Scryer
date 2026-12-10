using System.Text.Json;
using System.Text.RegularExpressions;
using Scryer;

if (args.Length == 1 && args[0] == "--self-test")
{
    ParentHeadingResolver.SelfTest();
    Console.WriteLine("Parent heading resolver self-test passed.");
    return 0;
}
if (args.Length is < 2 or > 4 || (args.Length == 4 && args[3] != "--resolve-headings"))
{
    Console.Error.WriteLine("Usage: GraphRetrievalExperiment <package.sqlite> <retrieval-evaluation.md> [holdout.json] [--resolve-headings]");
    return 1;
}
var doc = File.ReadAllText(args[1]);
var cases = Regex.Matches(doc, @"## (R\d+) — [^\r\n]+\r?\n[\s\S]*?\*\*Question:\*\* ([^\r\n]+)")
    .Select(m => (Id: m.Groups[1].Value, Query: m.Groups[2].Value)).ToList();
cases.Add(("V01", "will vlaakith go to heaven?"));
if (args.Length >= 3)
{
    using var holdout = JsonDocument.Parse(File.ReadAllText(args[2]));
    foreach (var item in holdout.RootElement.EnumerateArray())
        cases.Add((item.GetProperty("id").GetString()!, item.GetProperty("question").GetString()!));
}
var search = new SqliteKnowledgeSearch(args[0]);
var identities = new SectionIds(args[0]);
var resolver = args.Length == 4 ? ParentHeadingResolver.FromPackage(args[0]) : null;
foreach (var (id, query) in cases)
{
    static object[] Search(SqliteKnowledgeSearch search, string query, SectionIds identities, ParentHeadingResolver? resolver = null)
    {
        var unique = new HashSet<long>();
        var result = new List<object>();
        foreach (var hit in search.Search(query))
        {
            var replacement = resolver?.Resolve(hit.Section.Path, hit.Section.Heading);
            var heading = replacement?.Replacement ?? hit.Section.Heading;
            var sectionId = replacement is null
                ? identities.Exact(hit.Section.Path, hit.Section.Heading, hit.Section.Text)
                : identities.Label(hit.Section.Path, heading);
            if (resolver is null || unique.Add(sectionId))
                result.Add(new { rank = result.Count + 1, path = hit.Section.Path, heading,
                    section_id = sectionId, resolved_from = replacement?.Original });
        }
        return result.ToArray();
    }
    // An intentionally narrow control, not a proposed general stop-word list.
    var cleaned = Regex.Replace(query, @"\b(will|go|to)\b", " ", RegexOptions.IgnoreCase).Trim();
    if (string.IsNullOrWhiteSpace(cleaned)) cleaned = query;
    Console.WriteLine(JsonSerializer.Serialize(new {
        id, query, cleaned_query = cleaned, hits = Search(search, query, identities), cleaned_hits = Search(search, cleaned, identities),
        resolved_hits = resolver is null ? null : Search(search, query, identities, resolver),
        resolved_cleaned_hits = resolver is null ? null : Search(search, cleaned, identities, resolver)
    }));
}
return 0;
