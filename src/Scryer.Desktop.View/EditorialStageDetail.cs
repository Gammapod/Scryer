using System.Globalization;
using Scryer;

namespace Scryer.Desktop.View;

public static class EditorialStageDetail
{
    private static string Time(double? value) => value is null ? "Unavailable" :
        value.Value < 1000 ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + " ms" :
        (value.Value / 1000).ToString("0.00", CultureInfo.InvariantCulture) + " s";
    private static string Count(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "Unavailable";
    private static string Median(EditorialMetricRange? range) => range is null ? "Unavailable" :
        $"{Time(range.MedianMilliseconds)} (n={range.Samples})";
    private static string Median(EditorialMetricDecimalMedian? median) => median is null ? "Unavailable" :
        $"{median.Median.ToString("0.##", CultureInfo.InvariantCulture)} (n={median.Samples})";

    public static IReadOnlyList<string> Lines(EditorialMetricsSnapshot snapshot, int turnNumber, EditorialTurnStage stage)
    {
        var turn = snapshot.RecentTurns.FirstOrDefault(t => t.Turn == turnNumber);
        if (turn is null) return ["Selected turn is no longer in the retained window."];
        var observation = turn.Stages.FirstOrDefault(s => s.Stage == stage);
        var duration = observation?.StartMilliseconds is double start && observation.EndMilliseconds is double end &&
            double.IsFinite(start) && double.IsFinite(end) && end >= start ? end - start : (double?)null;
        var baseline = snapshot.Comparison?.BaselineStages.FirstOrDefault(s => s.Stage == stage);
        var lines = new List<string>
        {
            $"SELECTED · Turn {turn.Turn} · {stage} · {observation?.Status.ToString() ?? "Not observed"}",
            $"Turn: {turn.Completion} · {turn.Outcome?.ToString() ?? "outcome unavailable"}; stage duration: {Time(duration)}",
            $"Recent baseline: preceding {snapshot.Comparison?.BaselineTurnCount ?? 0} ended turns, excluding the latest turn; " +
                "for an older selection this can include the selected turn. Observed skipped and failed stages may contribute.",
            $"Stage duration median: {Median(baseline?.Duration)}; call duration median: {Median(baseline?.Calls.Duration)}",
            $"Call input median: {Median(baseline?.Calls.InputTokens)}; output median: {Median(baseline?.Calls.OutputTokens)}",
            "Medians use available samples, not zero for missing data. Stage duration includes local work and does not isolate provider time."
        };
        var calls = turn.Calls.Where(c => c.Stage == stage).ToArray();
        if (calls.Length == 0) lines.Add("No generation call recorded for this stage.");
        foreach (var call in calls)
        {
            lines.Add($"Call {call.Number} · {call.Outcome} · {Time(call.DurationMilliseconds)} · {call.Provider ?? "provider unavailable"} / {call.Model ?? "model unavailable"}");
            lines.Add($"  Input: {Count(call.InputTokens)} · Output: {Count(call.OutputTokens)} · Reasoning: {Count(call.ReasoningTokens)} · Cached: {Count(call.CachedTokens)}");
            lines.Add($"  First safe provisional from call start: {Time(call.FirstSafeProvisionalFromCallStartMilliseconds)}");
        }
        lines.Add("Reasoning may be included in output. Call success does not establish stage validation; first provisional text is not screen rendering.");
        return lines;
    }
}
