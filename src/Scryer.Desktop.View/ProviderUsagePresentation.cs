using Scryer;

namespace Scryer.Desktop.View;

public sealed record ProviderUsageSummary(int EndedTurns, int InputTurns, decimal? AverageInput,
    int OutputTurns, decimal? AverageOutput);

public static class ProviderUsagePresentation
{
    // Only complete, nonempty call sets can represent a whole turn. Input and
    // output coverage are independent; a missing count is never treated as zero.
    public static ProviderUsageSummary Summarize(EditorialMetricsSnapshot? metrics)
    {
        if (metrics is null || !metrics.Enabled) return new(0, 0, null, 0, null);
        var turns = metrics.RecentTurns;
        static (int Count, decimal? Average) Average(IEnumerable<EditorialMetricTurn> turns,
            Func<EditorialMetricCall, long?> selector)
        {
            var totals = new List<decimal>();
            foreach (var turn in turns)
            {
                if (turn.Calls.IsDefaultOrEmpty) continue;
                var values = turn.Calls.Select(selector).ToArray();
                if (values.Any(v => v is null or < 0)) continue;
                totals.Add(values.Sum(v => (decimal)v!.Value));
            }
            return totals.Count == 0 ? (0, null) : (totals.Count, totals.Average());
        }
        var input = Average(turns, c => c.InputTokens);
        var output = Average(turns, c => c.OutputTokens);
        return new(turns.Length, input.Count, input.Average, output.Count, output.Average);
    }
}
