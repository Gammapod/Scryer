using System.Text.RegularExpressions;
using Markdig;
using Markdig.Syntax;

namespace Scryer;

public enum UnifiedNodeKind { Knowledge, Record }
public sealed record UnifiedNode(string Id, string Path, UnifiedNodeKind Kind, string? RecordType = null);
public sealed record UnifiedSource(UnifiedNode Node, string? Heading);
public sealed record UnifiedEdge(UnifiedNode Subject, string Predicate, UnifiedNode Object,
    string? Time, string? Sidecar, int? Entry, IReadOnlyList<UnifiedSource> Sources);
public sealed record UnifiedGraph(IReadOnlyList<UnifiedNode> Nodes, IReadOnlyList<UnifiedEdge> Edges);

// Mixed sidecars plus retained knowledge wiki associations. Existing knowledge
// graph consumers do not read this graph.
public static class UnifiedGraphCompiler
{
    public static UnifiedGraph Compile(string root, IEnumerable<string> files,
        IReadOnlyList<VaultDocument> documents, IReadOnlyList<KnowledgeSection> sections,
        IReadOnlyList<VaultRecord> records, IReadOnlyList<SemanticRelationship> knowledgeGraph, List<string> warnings,
        IReadOnlySet<string>? blockedIds = null)
    {
        var candidates = documents.Where(d => !d.ProvisionalId)
            .Select(d => new UnifiedNode(d.RecordId, d.Path, UnifiedNodeKind.Knowledge))
            .Concat(records.Where(r => !r.ProvisionalId && VaultRecordCatalog.TryInput(r, out _))
                .Select(r => { VaultRecordCatalog.TryInput(r, out var input);
                    return new UnifiedNode(r.RecordId, r.Path, UnifiedNodeKind.Record, input!.Type); })).ToArray();
        var nodes = candidates.GroupBy(n => n.Id, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() == 1).Select(g => g.Single()).ToArray();
        var byPath = nodes.ToDictionary(n => n.Path, StringComparer.Ordinal);
        var docs = nodes.Select(n => new VaultDocument(n.Path, n.Id, "")).ToArray();
        var headings = sections.Where(s => byPath.ContainsKey(s.Path)).ToList();
        foreach (var record in records.Where(r => byPath.ContainsKey(r.Path)))
        {
            foreach (var heading in Markdown.Parse(record.Body).OfType<HeadingBlock>())
            {
                var text = record.Body[heading.Span.Start..(heading.Span.End + 1)].Trim();
                text = Regex.Replace(text, @"^#{1,6}\s*|\s*#+$", "").Trim();
                headings.Add(new(record.RecordId, "", text, "", record.Path, [], []));
            }
        }
        var mixedWarnings = new List<string>();
        var edges = RelationshipCompiler.Compile(root, files, docs, headings, mixedWarnings, blockedIds)
            .Select(e => new UnifiedEdge(byPath[e.SubjectPath], e.Predicate, byPath[e.ObjectPath],
                e.Time, e.File, e.Index,
                e.Sources.Select(s => new UnifiedSource(byPath[s.ArticlePath], s.Heading)).ToArray())).ToList();
        static (string, string) Pair(string a, string b) =>
            StringComparer.Ordinal.Compare(a, b) < 0 ? (a, b) : (b, a);
        var authoredPairs = edges.Select(e => Pair(e.Subject.Path, e.Object.Path)).ToHashSet();
        foreach (var edge in knowledgeGraph.Where(e => e.File is null &&
                     byPath.ContainsKey(e.SubjectPath) && byPath.ContainsKey(e.ObjectPath)))
            if (authoredPairs.Add(Pair(edge.SubjectPath, edge.ObjectPath)))
                edges.Add(new(byPath[edge.SubjectPath], edge.Predicate, byPath[edge.ObjectPath],
                    edge.Time, null, null, []));
        // Keep mixed diagnostics distinct from knowledge-only diagnostics.
        warnings.AddRange(mixedWarnings.Select(w => "mixed graph: " + w));
        return new(nodes, edges);
    }
}
