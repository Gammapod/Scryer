using Microsoft.Data.Sqlite;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Scryer;

// Paths remain application-only; the model receives only the projected offers.
public sealed record EdgeWalkLink(string SubjectPath, string ObjectPath, string SubjectTitle, string Predicate, string ObjectTitle, string? Time = null);
public sealed record EdgeWalkOffer(string Handle, string Subject, string Predicate, string Object, string? Time = null);
public sealed record EdgeWalkRequest(string Inquiry, IReadOnlyList<CompositionEvidence> Evidence, IReadOnlyList<EdgeWalkOffer> Offers);
public sealed record EdgeWalkResponse(string? Handle, string? Entry, IReadOnlyList<int> EvidenceIds, bool? SufficientEvidence);
public sealed record EdgeWalkResult(string Entry, IReadOnlyList<CompositionEvidence> Evidence, bool SufficientEvidence);
public interface IEdgeWalkComposer { EdgeWalkResponse Decide(EdgeWalkRequest request); }

public static class EdgeWalk
{
    public const int MaxHops = 2, MaxCalls = 3, MaxOffers = 16, MaxField = 256, MaxInquiry = 2000, MaxContext = 80000;

    public static EdgeWalkResult Run(string inquiry, IReadOnlyList<CompositionEvidence> initial,
        IReadOnlyList<string> selectedPaths, Func<string, CompositionEvidence> read,
        Func<string, IReadOnlyList<EdgeWalkLink>> edges, Func<EdgeWalkRequest, EdgeWalkResponse> decide, Action<string>? trace = null,
        Func<string, string?>? articleId = null, Action<string>? researchTrace = null, Action<CompositionEvidence, string>? captureRead = null)
    {
        try { return RunCore(inquiry, initial, selectedPaths, read, edges, decide, trace, articleId, researchTrace, captureRead); }
        catch
        {
            researchTrace?.Invoke("research stop=failure");
            throw;
        }
    }

    private static EdgeWalkResult RunCore(string inquiry, IReadOnlyList<CompositionEvidence> initial,
        IReadOnlyList<string> selectedPaths, Func<string, CompositionEvidence> read,
        Func<string, IReadOnlyList<EdgeWalkLink>> edges, Func<EdgeWalkRequest, EdgeWalkResponse> decide, Action<string>? trace,
        Func<string, string?>? articleId, Action<string>? researchTrace, Action<CompositionEvidence, string>? captureRead)
    {
        if (inquiry.Length > MaxInquiry) throw new ScryException("Edge walk inquiry exceeds the 2,000 character limit.");
        var evidence = initial.ToList();
        var visited = new HashSet<string>(selectedPaths, StringComparer.Ordinal);
        var paths = selectedPaths.Distinct(StringComparer.Ordinal).ToList();
        for (var call = 1; call <= MaxCalls; call++)
        {
            var choices = new List<(EdgeWalkOffer Offer, string Target)>();
            var seen = new HashSet<EdgeWalkLink>();
            if (call <= MaxHops)
                foreach (var path in paths)
                    foreach (var link in edges(path))
                    {
                        if (!seen.Add(link)) continue;
                        var target = link.SubjectPath == path ? link.ObjectPath : link.SubjectPath;
                        if (visited.Contains(target)) continue;
                        if (link.SubjectTitle.Length > MaxField || link.Predicate.Length > MaxField || link.ObjectTitle.Length > MaxField || link.Time?.Length > MaxField)
                            throw new ScryException("Edge walk relationship field exceeds the limit.");
                        if (choices.Count == MaxOffers) continue;
                        choices.Add((new($"w{call}-{choices.Count + 1}", link.SubjectTitle, link.Predicate, link.ObjectTitle, link.Time), target));
                    }
            if (evidence.Any(e => e.Text.Length > ScryWorkflow.ArticleCharacterLimit) ||
                inquiry.Length + evidence.Sum(e => (long)e.Title.Length + e.Heading.Length + e.Text.Length + (e.Aliases?.Sum(a => (long)a.Length) ?? 0)) +
                choices.Sum(c => (long)c.Offer.Handle.Length + c.Offer.Subject.Length + c.Offer.Predicate.Length + c.Offer.Object.Length + (c.Offer.Time?.Length ?? 0)) > MaxContext)
                throw new ScryException("Edge walk evidence or context exceeds the limit.");
            researchTrace?.Invoke($"research decision={call}/{MaxCalls} hops={call - 1}/{MaxHops} evidence={evidence.Count} offers={choices.Count}");
            if (researchTrace is not null)
                foreach (var (offer, _) in choices)
                    researchTrace($"research offer={offer.Handle} subject={System.Text.Json.JsonSerializer.Serialize(offer.Subject)} predicate={System.Text.Json.JsonSerializer.Serialize(offer.Predicate)} object={System.Text.Json.JsonSerializer.Serialize(offer.Object)} time={System.Text.Json.JsonSerializer.Serialize(offer.Time)}");
            var response = decide(new(inquiry, evidence.ToArray(), choices.Select(c => c.Offer).ToArray()));
            if (response.EvidenceIds is null || response.EvidenceIds.Any(id => id < 1 || id > evidence.Count))
                throw new ScryException("Edge walk provider returned invalid evidence IDs.");
            if (response.Handle is null)
            {
                if (response.Entry is null || response.SufficientEvidence is null)
                    throw new ScryException("Edge walk provider returned an invalid answer.");
                researchTrace?.Invoke($"research stop=finished hops={call - 1}/{MaxHops} decisions={call}/{MaxCalls} hop-budget-exhausted={(call > MaxHops ? "yes" : "no")} sufficient-evidence={response.SufficientEvidence.Value.ToString().ToLowerInvariant()}");
                return new(response.Entry, evidence.ToArray(), response.SufficientEvidence.Value);
            }
            if (response.Entry is not null || response.EvidenceIds.Count != 0 || response.SufficientEvidence is not null)
                throw new ScryException("Edge walk provider returned an invalid request.");
            var choice = choices.FirstOrDefault(c => c.Offer.Handle == response.Handle);
            if (choice.Offer is null || !visited.Add(choice.Target))
                throw new ScryException("Edge walk provider requested an unavailable or stale handle.");
            researchTrace?.Invoke($"research request={choice.Offer.Handle}");
            var article = read(choice.Target);
            if (article.Text.Length > ScryWorkflow.ArticleCharacterLimit)
                throw new ScryException("Edge walk article exceeds the 24,000 character limit.");
            evidence.Add(article);
            captureRead?.Invoke(article, choice.Target);
            paths.Add(choice.Target);
            if (researchTrace is not null)
                researchTrace($"research read article-id={SafeId(articleId?.Invoke(choice.Target)) ?? "unavailable"} hops={call}/{MaxHops}");
            if (trace is not null)
                trace($"edge-walk followed article-id={SafeId(articleId?.Invoke(choice.Target)) ?? "unavailable"}");
        }
        throw new ScryException("Edge walk provider exceeded the call limit.");
    }

    private static string? SafeId(string? id) =>
        id is not null && id.Length <= 256 &&
        Regex.IsMatch(id, @"\A[\p{L}\p{N}_-]+(?:\.[\p{L}\p{N}_-]+)*\z") ? id : null;

    public static IReadOnlySet<string> ReadRelatedPaths(string package, IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = package, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT DISTINCT r.object_path FROM semantic_relationships r
            WHERE r.subject_path IN (SELECT value FROM json_each($anchors))
              AND r.object_path IN (SELECT value FROM json_each($candidates))
            UNION
            SELECT DISTINCT r.subject_path FROM semantic_relationships r
            WHERE r.object_path IN (SELECT value FROM json_each($anchors))
              AND r.subject_path IN (SELECT value FROM json_each($candidates))
            """;
        cmd.Parameters.AddWithValue("$anchors", System.Text.Json.JsonSerializer.Serialize(anchors.Distinct(StringComparer.Ordinal)));
        cmd.Parameters.AddWithValue("$candidates", System.Text.Json.JsonSerializer.Serialize(candidates.Distinct(StringComparer.Ordinal)));
        using var reader = cmd.ExecuteReader();
        var paths = new HashSet<string>(StringComparer.Ordinal);
        while (reader.Read()) paths.Add(reader.GetString(0));
        return paths;
    }

    // The stored record ID can be a provisional path identity. Verify the actual
    // frontmatter and uniqueness before emitting anything to the trace.
    public static string? ReadArticleId(string package, string path)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = package, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "SELECT record_id, markdown FROM documents WHERE source_path=$path";
            cmd.Parameters.AddWithValue("$path", path);
            using var reader = cmd.ExecuteReader();
            if (!reader.Read()) return null;
            var id = reader.GetString(0);
            var front = Regex.Match(reader.GetString(1), @"\A\uFEFF?---[ \t]*\r?\n(?<yaml>[\s\S]*?)\r?\n(?:---|\.\.\.)[ \t]*(?:\r?\n|$)");
            if (!front.Success || SafeId(id) is null) return null;
            var yaml = new YamlStream();
            yaml.Load(new StringReader(front.Groups["yaml"].Value));
            if (yaml.Documents.Count == 0 || yaml.Documents[0].RootNode is not YamlMappingNode map ||
                !map.Children.TryGetValue(new YamlScalarNode("id"), out var node) ||
                node is not YamlScalarNode scalar || scalar.Value != id) return null;
            reader.Close();
            cmd.CommandText = "SELECT record_id FROM documents";
            using var ids = cmd.ExecuteReader();
            var matches = 0;
            while (ids.Read())
                if (string.Equals(ids.GetString(0), id, StringComparison.OrdinalIgnoreCase)) matches++;
            return matches == 1 ? id : null;
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException or InvalidCastException or YamlException)
        {
            return null;
        }
    }

    public static IReadOnlyList<EdgeWalkLink> ReadEdges(string package, string path, bool all = false)
    {
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = package, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = "PRAGMA user_version";
            if (Convert.ToInt32(cmd.ExecuteScalar()) != 5) throw new ScryException("Edge walk requires a v5 knowledge package. Rebuild the package.");
            cmd.CommandText = """
                SELECT r.subject_path, r.object_path,
                  (SELECT title FROM sections WHERE source_path=r.subject_path ORDER BY id LIMIT 1),
                  r.predicate,
                  (SELECT title FROM sections WHERE source_path=r.object_path ORDER BY id LIMIT 1), r.time
                FROM semantic_relationships r
                WHERE r.subject_path=$path OR r.object_path=$path ORDER BY r.id
                """;
            if (!all) cmd.CommandText += " LIMIT 17";
            cmd.Parameters.AddWithValue("$path", path);
            using var reader = cmd.ExecuteReader();
            var result = new List<EdgeWalkLink>();
            while (reader.Read())
                result.Add(new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.IsDBNull(5) ? null : reader.GetString(5)));
            return result;
        }
        catch (Exception e) when (e is SqliteException or IOException or InvalidOperationException or InvalidCastException)
        {
            throw new ScryException("Edge walk cannot read relationships. Rebuild or check the v5 knowledge package.");
        }
    }
}
