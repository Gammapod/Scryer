using System.Text.RegularExpressions;

namespace Scryer;

public sealed record PrimaryRecordSource(string Id, string Name, string Type, string Payload);

// The supplied view contains only records opened in this session.
public sealed class RecordKnowledgeSearch(IKnowledgeSearch inner, Func<IReadOnlyList<PrimaryRecordSource>> opened) : IKnowledgeSearch
{
    public static LocalEvidence Evidence(PrimaryRecordSource record) =>
        new(new($"Primary source: {record.Name}", $"Primary source (may be mistaken); type: {record.Type}",
            record.Payload, []) { IsPrimaryRecord = true }, "\0record:" + record.Id) { IsPrimaryRecord = true };

    public void Validate() => inner.Validate();

    public IReadOnlyList<SearchHit> Search(string inquiry)
    {
        var articles = inner.Search(inquiry);
        var terms = Regex.Matches(inquiry, @"[\p{L}\p{N}]+")
            .Select(m => m.Value).Where(s => s.Length > 1).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (terms.Length == 0) return articles;
        var records = opened().Select(r => (Record: r, Score: terms.Count(t =>
                r.Name.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                r.Type.Contains(t, StringComparison.OrdinalIgnoreCase) ||
                r.Payload.Contains(t, StringComparison.OrdinalIgnoreCase))))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score).ThenBy(x => x.Record.Id, StringComparer.Ordinal)
            .Select(x => new SearchHit(new KnowledgeSection(x.Record.Id, $"Primary source: {x.Record.Name}",
                $"Primary source (may be mistaken); type: {x.Record.Type}", x.Record.Payload,
                "\0record:" + x.Record.Id, [], []) { IsPrimaryRecord = true }, x.Score, ["opened primary source"]));
        return articles.Concat(records).Take(50).ToArray();
    }

    public CompositionEvidence? GetArticleContext(KnowledgeSection section) =>
        LocalSource.Kind(section) == LocalSourceKind.Record ? null : inner.GetArticleContext(section);

    public CompositionEvidence GetArticle(string path) => inner.GetArticle(path);
}
