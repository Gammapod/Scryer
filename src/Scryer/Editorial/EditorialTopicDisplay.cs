using System.Collections.Immutable;

namespace Scryer.Editorial;

// Labels are presentation only: neither a display title nor a citation handle
// is a stable source identity or evidence that a claim is supported.
internal static class EditorialTopicDisplay
{
    internal const string Unavailable = "Source unavailable";

    internal static string Label(SourceGraph graph, SourceKey key)
    {
        var nodes = graph.Nodes.Where(node => node.Key == key).Take(2).ToArray();
        if (nodes.Length != 1 || !EditorialText.Safe(nodes[0].Title, 256) ||
            (nodes[0].Heading.Length > 0 && !EditorialText.Safe(nodes[0].Heading, 256)))
            return Unavailable;
        var title = SingleLine(nodes[0].Title);
        var heading = SingleLine(nodes[0].Heading);
        return heading.Length == 0 ? title : $"{title} — {heading}";
    }

    internal static ImmutableArray<string> Suggestions(SourceGraph graph, EditorialPacket packet) =>
        packet.Suggestions.Select(suggestion => Label(graph, suggestion.Article)).ToImmutableArray();

    internal static ImmutableArray<string> Citations(SourceGraph graph, EditorialPacket packet, EditorialResponse response)
    {
        var projections = packet.Projections.Where(projection => projection.Stage == response.Mode).Take(2).ToArray();
        return response.Citations.Select(handle =>
        {
            if (projections.Length != 1) return Unavailable;
            var matches = projections[0].Sources.Where(source => source.Handle == handle).Take(2).ToArray();
            return matches.Length == 1 ? Label(graph, matches[0].Source) : Unavailable;
        }).ToImmutableArray();
    }

    private static string SingleLine(string text) =>
        text.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
}
