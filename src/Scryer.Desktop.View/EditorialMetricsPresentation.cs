using System.Globalization;
using Scryer;

namespace Scryer.Desktop.View;

// Presentation only: baseline statistics are supplied by the host.
public sealed record MetricsRow(string Stage, string Status, string StageTime, string CallTime,
    string FirstFragment, string Tokens);
public sealed record MetricsTurnPoint(int Turn, double DurationMilliseconds, double RelativeHeight,
    string DurationLabel, string Outcome, bool IsComplete);
public sealed record MetricsReport(IReadOnlyList<string> Introduction,
    IReadOnlyList<MetricsRow> Rows, IReadOnlyList<string> Details)
{
    public IReadOnlyList<MetricsTurnPoint> TurnHistory { get; init; } = [];
}

public static class EditorialMetricsPresentation
{
    private static string Ms(double? value) => value is null ? "Unavailable" :
        value.Value < 1000 ? value.Value.ToString("0.##", CultureInfo.InvariantCulture) + " ms" :
        (value.Value / 1000).ToString("0.00", CultureInfo.InvariantCulture) + " s";
    private static string Number(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "Unavailable";
    private static string Median(EditorialMetricRange? value) => value is null ? "Unavailable" :
        $"{Ms(value.MedianMilliseconds)} (n={value.Samples})";
    private static string Median(EditorialMetricDecimalMedian? value) => value is null ? "Unavailable" :
        $"{value.Median.ToString("0.##", CultureInfo.InvariantCulture)} (n={value.Samples})";
    private static string Pair(string latest, string previous) => $"{latest}\nprior: {previous}";

    public static MetricsReport Build(EditorialMetricsSnapshot? snapshot, bool supported, bool inProgress)
    {
        var intro = new List<string>();
        var rows = new List<MetricsRow>();
        var details = new List<string>();
        if (!supported) { intro.Add("Metrics are unsupported by this session."); return new(intro, rows, details); }
        if (snapshot is null) { intro.Add("Metrics snapshot unavailable."); return new(intro, rows, details); }
        if (!snapshot.Enabled)
        {
            intro.Add("Metrics are disabled or unavailable. Set SCRYER_EDITORIAL_METRICS=1 before starting; snapshot failure also reports disabled.");
            return new(intro, rows, details);
        }
        if (inProgress) intro.Add("A turn is in progress; the report updates after it ends.");
        var comparison = snapshot.Comparison;
        if (comparison is null) { intro.Add("Comparison unavailable for this session."); return new(intro, rows, details); }
        var latest = comparison.Latest;
        if (latest is null) { intro.Add("No ended editorial turns in this session."); return new(intro, rows, details); }
        intro.Add($"Latest: turn {latest.Turn} · {latest.Completion} · {latest.Outcome?.ToString() ?? "outcome unavailable"} · {Ms(latest.DurationMilliseconds)}");
        if (!latest.Calls.IsEmpty)
            intro.Add("Selected provider / model: " + string.Join(", ", latest.Calls
                .Select(c => $"{c.Provider ?? "unavailable"} / {c.Model ?? "unavailable"}").Distinct()));
        intro.Add($"Prior baseline: {comparison.BaselineTurnCount} ended turns, excluding latest (up to {snapshot.Capacity - 1}); medians include observed failed and interrupted turns. n = available samples.");
        intro.Add("Each cell shows latest above prior median. Fragment time is from call start to first safe provisional text, not screen rendering or provider TTFT.");
        foreach (var stage in Enum.GetValues<EditorialTurnStage>())
        {
            var observation = latest.Stages.FirstOrDefault(s => s.Stage == stage);
            var calls = latest.Calls.Where(c => c.Stage == stage).ToArray();
            var baseline = comparison.BaselineStages.FirstOrDefault(s => s.Stage == stage);
            var status = observation?.Status.ToString() ?? "Not observed";
            var stageDuration = observation?.StartMilliseconds is double start && observation.EndMilliseconds is double end
                ? Ms(end - start) : observation?.Status == EditorialTurnStageStatus.Skipped ? "Skipped" : "Unavailable";
            var call = calls.Length == 1 ? calls[0] : null;
            var callMissing = calls.Length > 1 ? "Multiple calls; see details" : observation?.Status == EditorialTurnStageStatus.Skipped ? "Skipped" : "Unavailable";
            rows.Add(new(stage.ToString(), status, Pair(stageDuration, Median(baseline?.Duration)),
                Pair(call is null ? callMissing : Ms(call.DurationMilliseconds), Median(baseline?.Calls.Duration)),
                Pair(call is null ? callMissing : Ms(call.FirstSafeProvisionalFromCallStartMilliseconds), Median(baseline?.Calls.FirstSafeProvisionalFromCallStart)),
                Pair(call is null ? callMissing : $"{Number(call.InputTokens)} / {Number(call.OutputTokens)}",
                    $"{Median(baseline?.Calls.InputTokens)} / {Median(baseline?.Calls.OutputTokens)}")));
        }
        details.Add("Call success is not stage validation. Missing samples are not zero; unavailable first fragments include buffered or unsupported streaming. Reasoning may be part of output.");
        details.Add("Report is local and contains no transcript or source text. Timing, usage and model identity reveal activity and configuration.");
        foreach (var turn in snapshot.RecentTurns.Reverse())
        {
            details.Add($"Turn {turn.Turn} · {turn.Completion} · {turn.Outcome?.ToString() ?? "outcome unavailable"} · {Ms(turn.DurationMilliseconds)}");
            foreach (var s in turn.Stages) details.Add($"  {s.Stage}: {s.Status}" +
                (turn.Completion == EditorialMetricTurnCompletion.Interrupted && s.Status == EditorialTurnStageStatus.Running ? " (last observed; not still running)" : ""));
            foreach (var c in turn.Calls)
                details.Add($"  {c.Stage} call {c.Number}: {c.Outcome}, {Ms(c.DurationMilliseconds)}, {c.Provider ?? "provider unavailable"} / {c.Model ?? "model unavailable"}, input {Number(c.InputTokens)}, output {Number(c.OutputTokens)}");
        }
        return new(intro, rows, details) { TurnHistory = TurnHistory(snapshot.RecentTurns) };
    }

    // Ended turns are already ordered and bounded by the host. Preserve each
    // entry and mark interrupted/failed outcomes independently of color.
    public static IReadOnlyList<MetricsTurnPoint> TurnHistory(IEnumerable<EditorialMetricTurn> turns)
    {
        var valid = turns.Where(t => double.IsFinite(t.DurationMilliseconds) && t.DurationMilliseconds >= 0).ToArray();
        var maximum = valid.Select(t => t.DurationMilliseconds).DefaultIfEmpty(0).Max();
        return valid.Select(t => new MetricsTurnPoint(t.Turn, t.DurationMilliseconds,
            maximum > 0 ? t.DurationMilliseconds / maximum : 0, Ms(t.DurationMilliseconds),
            t.Completion == EditorialMetricTurnCompletion.Interrupted ? "Interrupted" :
                t.Outcome?.ToString() ?? "Unavailable",
            t.Completion == EditorialMetricTurnCompletion.Finalized && t.Outcome == EditorialTurnStatus.Completed)).ToArray();
    }
}
