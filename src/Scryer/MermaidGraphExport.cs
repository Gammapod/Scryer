using System.Globalization;
using System.Text;

namespace Scryer;

// Export a compiled unified graph, not an oracle projection or the legacy graph.
public static class MermaidGraphExport
{
    public static string Render(UnifiedGraph graph)
    {
        var nodes = graph.Nodes.OrderBy(n => n.Path, StringComparer.Ordinal).ToArray();
        var ids = nodes.Select((node, index) => (node.Path, Id: "n" + index.ToString(CultureInfo.InvariantCulture)))
            .ToDictionary(pair => pair.Path, pair => pair.Id, StringComparer.Ordinal);
        var text = new StringBuilder("flowchart LR\n");
        foreach (var node in nodes)
            text.Append("    ").Append(ids[node.Path]).Append("[\"")
                .Append(node.Kind == UnifiedNodeKind.Record ? "record: " : "knowledge: ")
                .Append(Escape(node.Id)).Append("\"]\n");
        foreach (var edge in graph.Edges.OrderBy(e => e.Subject.Path, StringComparer.Ordinal)
                     .ThenBy(e => e.Predicate, StringComparer.Ordinal)
                     .ThenBy(e => e.Object.Path, StringComparer.Ordinal))
            text.Append("    ").Append(ids[edge.Subject.Path]).Append(" -->|\"")
                .Append(Escape(edge.Predicate)).Append("\"| ").Append(ids[edge.Object.Path]).Append('\n');
        return text.ToString();
    }

    private static string Escape(string value)
    {
        var result = new StringBuilder();
        foreach (var rune in value.EnumerateRunes())
        {
            var c = rune.Value;
            if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or ' ' or '_' or '-' or '.')
                result.Append((char)c);
            else if (Rune.IsControl(rune) || Rune.GetUnicodeCategory(rune) is
                     UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                result.Append("U+").Append(c.ToString("X4", CultureInfo.InvariantCulture));
            else
                result.Append('#').Append(c.ToString(CultureInfo.InvariantCulture)).Append(';');
        }
        return result.ToString();
    }
}
