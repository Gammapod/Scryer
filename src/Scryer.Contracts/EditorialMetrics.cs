using System.Collections.Immutable;

namespace Scryer;

// Read-only, process-local diagnostics. Null values mean unavailable, not zero.
public interface IEditorialMetricsSession
{
    EditorialMetricsSnapshot EditorialMetrics { get; }
}

public sealed record EditorialMetricRange(int Samples, double MedianMilliseconds,
    double MinimumMilliseconds, double MaximumMilliseconds);
public sealed record EditorialMetricCall(int Number, EditorialTurnStage Stage,
    EditorialTurnStageStatus Outcome, double StartMilliseconds, double DurationMilliseconds,
    string? Provider, string? Model, long? InputTokens, long? OutputTokens,
    long? CachedTokens, long? ReasoningTokens, decimal? ReportedCost)
{
    // Only populated when the stage has exactly one call and its first fragment falls inside it.
    public double? FirstSafeProvisionalFromCallStartMilliseconds { get; init; }
}
public sealed record EditorialMetricStage(EditorialTurnStage Stage, EditorialTurnStageStatus Status,
    double? StartMilliseconds, double? EndMilliseconds, double? FirstProvisionalMilliseconds);
public enum EditorialMetricTurnCompletion { Finalized, Interrupted }
public sealed record EditorialMetricTurn(int Turn, double DurationMilliseconds,
    ImmutableArray<EditorialMetricStage> Stages, ImmutableArray<EditorialMetricCall> Calls)
{
    public EditorialMetricTurnCompletion Completion { get; init; } = EditorialMetricTurnCompletion.Finalized;
    public EditorialTurnStatus? Outcome { get; init; }
}

public sealed record EditorialMetricOutcomeCount(EditorialTurnStageStatus Status, int Count);
// Total is null for no known samples or decimal overflow; unknown values are not zero.
public sealed record EditorialMetricTotal(int Samples, decimal? Total);
public sealed record EditorialMetricCallSummary(int Count, ImmutableArray<EditorialMetricOutcomeCount> Outcomes,
    EditorialMetricRange? Duration, EditorialMetricTotal InputTokens, EditorialMetricTotal OutputTokens,
    EditorialMetricTotal CachedTokens, EditorialMetricTotal ReasoningTokens, EditorialMetricTotal ReportedCost)
{
    public static EditorialMetricCallSummary Empty { get; } = new(0, [], null,
        new(0, null), new(0, null), new(0, null), new(0, null), new(0, null));
}
public sealed record EditorialMetricStageSummary(EditorialTurnStage Stage, int Observations,
    ImmutableArray<EditorialMetricOutcomeCount> Outcomes, EditorialMetricRange? Duration,
    EditorialMetricRange? FirstProvisional, EditorialMetricCallSummary Calls);
public sealed record EditorialMetricDecimalMedian(int Samples, decimal Median);
public sealed record EditorialMetricComparisonCalls(int Count,
    ImmutableArray<EditorialMetricOutcomeCount> Outcomes, EditorialMetricRange? Duration,
    EditorialMetricDecimalMedian? InputTokens, EditorialMetricDecimalMedian? OutputTokens,
    EditorialMetricRange? FirstSafeProvisionalFromCallStart);
public sealed record EditorialMetricComparisonStage(EditorialTurnStage Stage, int Observations,
    ImmutableArray<EditorialMetricOutcomeCount> Outcomes, EditorialMetricRange? Duration,
    EditorialMetricComparisonCalls Calls);
// Baseline is strictly the preceding ended turns, never the latest turn.
public sealed record EditorialMetricComparison(EditorialMetricTurn? Latest, int BaselineTurnCount,
    ImmutableArray<EditorialMetricComparisonStage> BaselineStages, EditorialMetricComparisonCalls BaselineCalls);
public sealed record EditorialMetricsSnapshot(bool Enabled, int Capacity,
    ImmutableArray<EditorialMetricTurn> RecentCompletedTurns,
    EditorialMetricRange? TurnDuration, EditorialMetricRange? FirstProvisional)
{
    // Includes finalized and interrupted turns, in the same bounded window.
    public ImmutableArray<EditorialMetricTurn> RecentTurns { get; init; } = [];
    public ImmutableArray<EditorialMetricStageSummary> StageSummaries { get; init; } = [];
    public EditorialMetricCallSummary CallSummary { get; init; } = EditorialMetricCallSummary.Empty;
    public EditorialMetricComparison? Comparison { get; init; }
}
