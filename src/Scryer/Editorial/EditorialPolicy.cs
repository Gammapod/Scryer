using System.Collections.Immutable;
using System.Numerics;

namespace Scryer.Editorial;

// Provisional deterministic comparison policy, not a claim of editorial quality.
// All rule choices and limits are captured in every packet; orchestration has no
// probability/color counters. Change decision/ranking rules here, not adapters.
public sealed record EditorialPolicy
{
    public string Version { get; init; } = "editorial-csharp-v1-provisional";
    public int RecentPackets { get; init; } = 10;
    public int MaxOffers { get; init; } = 20;
    public int MaxSelected { get; init; } = 3;
    public int MaxItems { get; init; } = 8;
    public int MaxBody { get; init; } = 1000;
    public int MaxContext { get; init; } = 8000;
    public int MaxResponse { get; init; } = 1000;
    public int MaxQuery { get; init; } = 500;
    public int MinAdjacentArticles { get; init; } = 1;
    public int OracleLimit { get; init; } = 5;
    public bool PreferFollowUp { get; init; } = true;
    public bool PreferHypothetical { get; init; } = true;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Version) || new[] { RecentPackets, MaxOffers, MaxSelected,
            MaxItems, MaxBody, MaxContext, MaxResponse, MaxQuery, MinAdjacentArticles, OracleLimit }.Any(n => n < 1)
            || OracleLimit > 5 || MaxSelected > MaxOffers)
            throw new ArgumentException("Invalid editorial policy.");
    }

    public (bool Run, string Reason) Speculation(EditorialPacket packet, bool hasDirectResearch)
    {
        if (!hasDirectResearch) return (false, "no_direct_research");
        if (packet.EffectiveSufficiency == Judgment.False && packet.Interpretation == Judgment.True)
            return (true, "insufficient_interpretable");
        if (packet.Hypothetical == Judgment.True && PreferHypothetical) return (true, "hypothetical_preference");
        if (packet.FollowUp == Judgment.True && PreferFollowUp) return (true, "follow_up_preference");
        return (false, "no_positive_speculation_signal");
    }

    public ImmutableArray<OracleSuggestion> RankOracle(SourceGraph packageGraph, EditorialResearch research)
    {
        var cores = research.DirectSections.Select(EditorialGraphs.Article).ToHashSet();
        var directSections = research.DirectSections.ToHashSet();
        var turns = research.Nodes.Where(n => directSections.Contains(n.Source))
            .SelectMany(n => n.Contributions.Where(c => c.Role == "direct")
                .Select(c => (c.Turn, Article: EditorialGraphs.Article(n.Source))))
            .GroupBy(x => x.Turn)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Article).ToHashSet());
        var neighbors = packageGraph.Nodes.Where(n => n.Key.Section is null)
            .ToDictionary(n => n.Key, _ => new HashSet<SourceKey>());
        foreach (var e in packageGraph.Edges.Where(e => !e.Membership && e.Subject != e.Object))
        {
            neighbors[e.Subject].Add(e.Object);
            neighbors[e.Object].Add(e.Subject);
        }
        var scored = research.Graph.Nodes.Where(n => n.Key.Section is null && !cores.Contains(n.Key))
            .Select(n =>
            {
                var matchingTurns = turns.Where(t => neighbors[n.Key].Overlaps(t.Value)).ToArray();
                if (matchingTurns.Length == 0)
                    return (n.Key, Turn: -1, Count: 0, Score: new Fraction(0, 1));
                var latest = matchingTurns.MaxBy(t => t.Key);
                var links = neighbors[n.Key].Intersect(latest.Value).ToArray();
                var sum = new Fraction(0, 1);
                foreach (var c in links) sum += new Fraction(1, Math.Max(1, neighbors[c].Count));
                return (n.Key, Turn: latest.Key, Count: links.Length, Score: sum);
            }).Where(s => s.Count > 0)
            .OrderByDescending(s => s.Turn).ThenByDescending(s => s.Count).ThenByDescending(s => s.Score)
            .ThenBy(s => s.Key.Article, StringComparer.Ordinal).Take(OracleLimit);
        return scored.Select(s => new OracleSuggestion(s.Key, s.Count, s.Score.ToString())).ToImmutableArray();
    }

    private readonly record struct Fraction(BigInteger Numerator, BigInteger Denominator) : IComparable<Fraction>
    {
        public static Fraction operator +(Fraction a, Fraction b)
        {
            var n = a.Numerator * b.Denominator + b.Numerator * a.Denominator;
            var d = a.Denominator * b.Denominator;
            var gcd = BigInteger.GreatestCommonDivisor(n, d);
            return new(n / gcd, d / gcd);
        }
        public int CompareTo(Fraction other) => (Numerator * other.Denominator).CompareTo(other.Numerator * Denominator);
        public override string ToString() => Denominator == 1 ? Numerator.ToString() : $"{Numerator}/{Denominator}";
    }
}
