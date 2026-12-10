using Markdig;
using Markdig.Syntax;
using Microsoft.Data.Sqlite;

// Offline search-result substitution prototype, not a package/compiler change.
// The source section remains in the package; the result records a substitution.
internal sealed class ParentHeadingResolver
{
    internal sealed record Section(string Path, string Heading, int? Level, bool HasBody);
    internal sealed record Mapping(string Path, string Original, string Replacement);
    private readonly Dictionary<(string Path, string Heading), Mapping> mappings;

    internal ParentHeadingResolver(IReadOnlyList<Section> sections)
    {
        mappings = [];
        var ambiguous = sections.GroupBy(s => (s.Path, s.Heading))
            .Where(group => group.Count() != 1).Select(group => group.Key).ToHashSet();
        foreach (var article in sections.GroupBy(s => s.Path))
        {
            var items = article.ToArray();
            for (var i = 0; i < items.Length; i++)
            {
                var parent = items[i];
                if (parent.Level is null || parent.HasBody || ambiguous.Contains((parent.Path, parent.Heading))) continue;
                for (var j = i + 1; j < items.Length; j++)
                {
                    var child = items[j];
                    if (child.Level is null || child.Level <= parent.Level) break;
                    if (!child.HasBody || ambiguous.Contains((child.Path, child.Heading))) continue;
                    mappings[(parent.Path, parent.Heading)] = new(parent.Path, parent.Heading, child.Heading);
                    break;
                }
            }
        }
    }

    internal Mapping? Resolve(string path, string heading) =>
        mappings.GetValueOrDefault((path, heading));

    internal static ParentHeadingResolver FromPackage(string package)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = package, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "SELECT source_path,heading,body FROM sections ORDER BY id";
        using var reader = command.ExecuteReader();
        var items = new List<Section>();
        while (reader.Read())
            items.Add(Describe(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        return new(items);
    }

    internal static Section Describe(string path, string name, string markdown)
    {
        var blocks = Markdown.Parse(markdown).ToArray();
        var heading = blocks.FirstOrDefault() as HeadingBlock;
        var hasBody = blocks.Skip(heading is null ? 0 : 1).Any(block => block is not ThematicBreakBlock);
        return new(path, name, heading?.Level, hasBody);
    }

    internal static void SelfTest()
    {
        var r = new ParentHeadingResolver([
            new("a", "root", 1, false), new("a", "empty child", 2, false),
            new("a", "grandchild", 3, true), new("a", "next sibling", 2, true),
            new("a", "empty leaf", 2, false), new("a", "separate", 1, true),
            new("b", "short useful", 1, true), new("b", "empty terminal", 2, false),
            new("c", "dup", 1, false), new("c", "dup", 2, true)
        ]);
        if (r.Resolve("a", "root")?.Replacement != "grandchild" ||
            r.Resolve("a", "empty child")?.Replacement != "grandchild" ||
            r.Resolve("a", "empty leaf") is not null || r.Resolve("b", "empty terminal") is not null ||
            r.Resolve("b", "short useful") is not null || r.Resolve("c", "dup") is not null ||
            Describe("d", "empty", "# empty\n\n---\n").HasBody ||
            !Describe("d", "short", "## short\nA.\n").HasBody ||
            Describe("d", "setext", "setext\n=======\n").Level != 1 ||
            !Describe("d", "code", "# code\n\n```\nhello\n```\n").HasBody)
            throw new InvalidOperationException("Parent heading resolution self-test failed.");
    }
}
