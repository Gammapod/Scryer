using System.Collections.Immutable;
using System.Diagnostics;

namespace Scryer.Editorial;

// Only fixed-schema values enter this bounded collector; it never receives packets.
internal sealed class EditorialMetricsCollector
{
    internal const int Capacity = 10;
    private readonly object gate = new();
    private readonly Queue<EditorialMetricTurn> turns = new();
    private readonly Dictionary<EditorialStage, EditorialMetricStage> stages = new();
    private readonly List<EditorialMetricCall> calls = [];
    private int turn;
    private long started;
    private bool active;

    internal void Begin(int number, long start)
    {
        lock (gate)
        {
            turn = number;
            started = start;
            stages.Clear();
            calls.Clear();
            active = true;
        }
    }

    internal void Event(EditorialTimingEvent value)
    {
        lock (gate)
        {
            if (!active) return;
            var stage = (EditorialTurnStage)value.Stage;
            var current = stages.GetValueOrDefault(value.Stage) ??
                new EditorialMetricStage(stage, EditorialTurnStageStatus.Pending, null, null, null);
            current = value.Event switch
            {
                "stage_start" => current with { Status = EditorialTurnStageStatus.Running, StartMilliseconds = value.ElapsedMilliseconds },
                "stage_end" => current with { Status = (EditorialTurnStageStatus)value.Outcome!.Value, EndMilliseconds = value.ElapsedMilliseconds },
                "first_displayable_fragment" => current with { FirstProvisionalMilliseconds = value.ElapsedMilliseconds },
                _ => current
            };
            stages[value.Stage] = current;
        }
    }

    internal void Call(EditorialUsage.Scope scope, StageStatus outcome)
    {
        lock (gate)
        {
            if (!active) return;
            calls.Add(new(scope.Call, (EditorialTurnStage)scope.Stage, (EditorialTurnStageStatus)outcome,
                Stopwatch.GetElapsedTime(scope.TurnStart, scope.Start).TotalMilliseconds,
                Stopwatch.GetElapsedTime(scope.Start).TotalMilliseconds, scope.Provider, scope.Model,
                scope.Input, scope.Output, scope.Cached, scope.Reasoning, scope.Cost));
        }
    }

    internal void End(EditorialTurnStatus? outcome)
    {
        lock (gate)
        {
            if (!active) return;
            turns.Enqueue(new EditorialMetricTurn(turn, Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                stages.OrderBy(x => x.Key).Select(x => x.Value).ToImmutableArray(), calls.ToImmutableArray())
            {
                Completion = outcome.HasValue ? EditorialMetricTurnCompletion.Finalized : EditorialMetricTurnCompletion.Interrupted,
                Outcome = outcome
            });
            while (turns.Count > Capacity) turns.Dequeue();
            active = false;
        }
    }

    internal EditorialMetricsSnapshot Snapshot()
    {
        lock (gate)
        {
            var recent = turns.Select(AssociateFragments).ToImmutableArray();
            var completed = recent.Where(t => t.Completion == EditorialMetricTurnCompletion.Finalized).ToImmutableArray();
            var baseline = recent.SkipLast(1).ToImmutableArray();
            var stageSummaries = recent.SelectMany(t => t.Stages).GroupBy(s => s.Stage)
                .OrderBy(g => g.Key).Select(group =>
                {
                    var observations = group.ToArray();
                    return new EditorialMetricStageSummary(group.Key, observations.Length,
                        Outcomes(observations.Select(s => s.Status)),
                        Range(observations.Where(s => s.StartMilliseconds.HasValue && s.EndMilliseconds.HasValue)
                            .Select(s => s.EndMilliseconds!.Value - s.StartMilliseconds!.Value)),
                        Range(observations.Where(s => s.FirstProvisionalMilliseconds.HasValue)
                            .Select(s => s.FirstProvisionalMilliseconds!.Value)),
                        SummarizeCalls(recent.SelectMany(t => t.Calls).Where(c => c.Stage == group.Key)));
                }).ToImmutableArray();
            return new(true, Capacity, completed, Range(completed.Select(t => t.DurationMilliseconds)),
                Range(completed.Select(t => t.Stages.Where(s => s.FirstProvisionalMilliseconds.HasValue)
                    .Select(s => s.FirstProvisionalMilliseconds!.Value).DefaultIfEmpty(double.NaN).Min())
                    .Where(double.IsFinite)))
            {
                RecentTurns = recent,
                StageSummaries = stageSummaries,
                CallSummary = SummarizeCalls(recent.SelectMany(t => t.Calls)),
                Comparison = new(recent.LastOrDefault(), baseline.Length,
                    baseline.SelectMany(t => t.Stages).GroupBy(s => s.Stage).OrderBy(g => g.Key)
                        .Select(g => new EditorialMetricComparisonStage(g.Key, g.Count(),
                            Outcomes(g.Select(s => s.Status)),
                            Range(g.Where(s => s.StartMilliseconds.HasValue && s.EndMilliseconds.HasValue)
                                .Select(s => s.EndMilliseconds!.Value - s.StartMilliseconds!.Value)),
                            ComparisonCalls(baseline.SelectMany(t => t.Calls).Where(c => c.Stage == g.Key))))
                        .ToImmutableArray(),
                    ComparisonCalls(baseline.SelectMany(t => t.Calls)))
            };
        }
    }

    private static EditorialMetricTurn AssociateFragments(EditorialMetricTurn turn) => turn with
    {
        Calls = turn.Calls.Select(call =>
        {
            var stage = turn.Stages.FirstOrDefault(s => s.Stage == call.Stage);
            var fragment = stage?.FirstProvisionalMilliseconds;
            return call with
            {
                FirstSafeProvisionalFromCallStartMilliseconds =
                    turn.Calls.Count(c => c.Stage == call.Stage) == 1 && fragment.HasValue &&
                    fragment.Value >= call.StartMilliseconds &&
                    fragment.Value <= call.StartMilliseconds + call.DurationMilliseconds
                        ? fragment.Value - call.StartMilliseconds : null
            };
        }).ToImmutableArray()
    };

    private static EditorialMetricComparisonCalls ComparisonCalls(IEnumerable<EditorialMetricCall> values)
    {
        var calls = values.ToArray();
        return new(calls.Length, Outcomes(calls.Select(c => c.Outcome)),
            Range(calls.Select(c => c.DurationMilliseconds)),
            DecimalMedian(calls.Where(c => c.InputTokens.HasValue).Select(c => (decimal)c.InputTokens!.Value)),
            DecimalMedian(calls.Where(c => c.OutputTokens.HasValue).Select(c => (decimal)c.OutputTokens!.Value)),
            Range(calls.Where(c => c.FirstSafeProvisionalFromCallStartMilliseconds.HasValue)
                .Select(c => c.FirstSafeProvisionalFromCallStartMilliseconds!.Value)));
    }

    private static EditorialMetricDecimalMedian? DecimalMedian(IEnumerable<decimal> values)
    {
        var sorted = values.Order().ToArray();
        if (sorted.Length == 0) return null;
        var middle = sorted.Length / 2;
        return new(sorted.Length, sorted.Length % 2 == 0
            ? sorted[middle - 1] / 2 + sorted[middle] / 2 : sorted[middle]);
    }

    private static ImmutableArray<EditorialMetricOutcomeCount> Outcomes(IEnumerable<EditorialTurnStageStatus> values) =>
        values.GroupBy(v => v).OrderBy(g => g.Key)
            .Select(g => new EditorialMetricOutcomeCount(g.Key, g.Count())).ToImmutableArray();

    private static EditorialMetricCallSummary SummarizeCalls(IEnumerable<EditorialMetricCall> values)
    {
        var calls = values.ToArray();
        return new(calls.Length, Outcomes(calls.Select(c => c.Outcome)),
            Range(calls.Select(c => c.DurationMilliseconds)),
            Total(calls.Select(c => (decimal?)c.InputTokens)),
            Total(calls.Select(c => (decimal?)c.OutputTokens)),
            Total(calls.Select(c => (decimal?)c.CachedTokens)),
            Total(calls.Select(c => (decimal?)c.ReasoningTokens)),
            Total(calls.Select(c => c.ReportedCost)));
    }

    private static EditorialMetricTotal Total(IEnumerable<decimal?> values)
    {
        var samples = 0;
        decimal total = 0;
        var overflow = false;
        foreach (var value in values)
        {
            if (!value.HasValue) continue;
            samples++;
            if (overflow) continue;
            try { total = checked(total + value.Value); }
            catch (OverflowException) { overflow = true; }
        }
        return new(samples, samples == 0 || overflow ? null : total);
    }

    private static EditorialMetricRange? Range(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        if (sorted.Length == 0) return null;
        var middle = sorted.Length / 2;
        var median = sorted.Length % 2 == 0 ? (sorted[middle - 1] + sorted[middle]) / 2 : sorted[middle];
        return new(sorted.Length, median, sorted[0], sorted[^1]);
    }

    internal static EditorialMetricsSnapshot Disabled => new(false, Capacity, [], null, null);
}
