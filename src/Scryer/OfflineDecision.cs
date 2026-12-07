using Microsoft.Data.Sqlite;

namespace Scryer;

public sealed record DecisionOffer(string Handle, string Kind, string Title, string Id, string Path,
    double? Rank, string? Predicate, string? Direction, string? FromId, string? Time);
public sealed record DecisionEvidence(string Id, string Path, string Body);
public sealed record DecisionRequest(string Inquiry, IReadOnlyList<DecisionEvidence> Evidence, IReadOnlyList<DecisionOffer> Offers);
public sealed record DecisionResult(string Stop, IReadOnlyList<string> Trace, IReadOnlyList<DecisionEvidence> Evidence);

// Offline mechanics only: offers are metadata, not evidence or an authorization boundary.
public static class OfflineDecision
{
    public const int MaxCandidates = 5, MaxCalls = 3, MaxOffers = 16, MaxField = 256;
    public const int MaxInquiry = 2000, MaxBody = 24000, MaxContext = 30000;

    public static DecisionResult Run(string inquiry, IReadOnlyList<DecisionOffer> candidates,
        Func<string, VaultDocument?> read, Func<string, IReadOnlyList<DecisionOffer>> relationships,
        Func<DecisionRequest, string?> decide)
    {
        var trace = new List<string>();
        var evidence = new List<DecisionEvidence>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        DecisionResult Stop(string reason) { trace.Add("STOP: " + reason); return new(reason, trace, evidence); }
        if (inquiry.Length > MaxInquiry) return Stop("inquiry limit");
        var options = candidates.Take(MaxCandidates).ToArray();
        for (var call = 1; call <= MaxCalls; call++)
        {
            if (options.Length > MaxOffers || options.Any(o => Fields(o).Any(f => f.Length > MaxField)))
                return Stop("offer limit");
            var offers = options.Select((o, i) => o with { Handle = $"d{call}-{i + 1}" }).ToArray();
            if (inquiry.Length + evidence.Sum(e => e.Id.Length + e.Path.Length + e.Body.Length) +
                offers.Sum(o => Fields(o).Sum(f => f.Length)) > MaxContext) return Stop("context limit");
            var request = new DecisionRequest(inquiry, evidence.ToArray(), offers);
            trace.Add("DECISION: " + System.Text.Json.JsonSerializer.Serialize(request));
            var choice = decide(request);
            if (choice is null) return Stop("script finished");
            trace.Add("REQUEST: " + choice);
            var selected = offers.FirstOrDefault(o => o.Handle == choice);
            if (selected is null) return Stop("unoffered handle");
            if (!visited.Add(selected.Path)) return Stop("cycle");
            var document = read(selected.Path);
            if (document is null) return Stop("missing article");
            string body;
            try { body = VaultCompiler.ArticleBody(document.Markdown); }
            catch (ScryException) { return Stop("invalid article"); }
            if (body.Length > MaxBody) return Stop("article limit");
            if (inquiry.Length + evidence.Sum(e => e.Id.Length + e.Path.Length + e.Body.Length) +
                document.RecordId.Length + document.Path.Length + body.Length > MaxContext) return Stop("context limit");
            evidence.Add(new(document.RecordId, document.Path, body));
            trace.Add($"READ: {document.Path} | characters: {body.Length}");
            if (call == MaxCalls) return Stop("call limit");
            // Retain search choices and add only the selected article's relationships.
            options = candidates.Take(MaxCandidates).Concat(relationships(selected.Path)).ToArray();
        }
        return Stop("call limit");
    }

    private static IEnumerable<string> Fields(DecisionOffer o) =>
        [o.Handle, o.Kind, o.Title, o.Id, o.Path, o.Predicate ?? "", o.Direction ?? "", o.FromId ?? "", o.Time ?? ""];

    public static DecisionResult RunPackage(string path, string inquiry, Func<DecisionRequest, string?> decide,
        Func<string, bool>? includePath = null)
    {
        if (inquiry.Length > MaxInquiry) return Run(inquiry, [], _ => null, _ => [], decide);
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
                { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            db.Open();
            using (var check = db.CreateCommand())
            {
                check.CommandText = "PRAGMA user_version";
                if (Convert.ToInt32(check.ExecuteScalar()) != 5) throw new ScryException("Decision experiment requires a v5 knowledge package.");
                check.CommandText = "SELECT subject_id, subject_path, predicate, object_id, object_path, time FROM semantic_relationships LIMIT 0";
                using var ignored = check.ExecuteReader();
            }
            var candidates = SqliteKnowledgePackage.Search(path, inquiry).Where(h => includePath?.Invoke(h.Path) ?? true).Take(MaxCandidates)
                .Select(h => new DecisionOffer("", "search", h.Heading, h.RecordId, h.Path, h.Rank, null, null, null, null)).ToArray();
            VaultDocument? Read(string p)
            {
                using var cmd = db.CreateCommand();
                cmd.CommandText = "SELECT record_id, markdown FROM documents WHERE source_path = $p";
                cmd.Parameters.AddWithValue("$p", p);
                using var r = cmd.ExecuteReader();
                return r.Read() ? new(p, r.GetString(0), r.GetString(1)) : null;
            }
            IReadOnlyList<DecisionOffer> Relationships(string p)
            {
                using var cmd = db.CreateCommand();
                cmd.CommandText = "SELECT subject_id, subject_path, predicate, object_id, object_path, time FROM semantic_relationships WHERE subject_path = $p OR object_path = $p ORDER BY id LIMIT 17";
                cmd.Parameters.AddWithValue("$p", p);
                using var r = cmd.ExecuteReader();
                var result = new List<DecisionOffer>();
                while (r.Read())
                {
                    var outgoing = r.GetString(1) == p;
                    var target = r.GetString(outgoing ? 4 : 1);
                    if (includePath is not null && !includePath(target)) continue;
                    result.Add(new("", "relationship", Path.GetFileNameWithoutExtension(target),
                        r.GetString(outgoing ? 3 : 0), target, null, r.GetString(2),
                        r.GetString(1) == r.GetString(4) ? "self" : outgoing ? "outgoing" : "incoming",
                        r.GetString(outgoing ? 0 : 3), r.IsDBNull(5) ? null : r.GetString(5)));
                }
                return result;
            }
            return Run(inquiry, candidates, Read, Relationships, decide);
        }
        catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
        {
            throw new ScryException("Decision experiment unavailable. Rebuild or check the v5 knowledge package.");
        }
    }
}
