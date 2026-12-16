namespace Scryer;

public sealed record KnowledgeSection(string RecordId, string Title, string Heading, string Text, string Path, string[] Aliases, string[] Links, string Frontmatter = "")
{
    public bool IsPrimaryRecord { get; init; }
}
public sealed record SearchHit(KnowledgeSection Section, double Score, IReadOnlyList<string> Reasons,
    string? Salience = null, bool InvalidSalience = false);
