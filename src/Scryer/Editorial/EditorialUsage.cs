using System.Diagnostics;
using System.Text.Json;

namespace Scryer.Editorial;

// An ambient scope associates transport metadata and the selected adapter's
// configured identity with the runner call, without passing packet content.
internal static class EditorialUsage
{
    private static readonly AsyncLocal<Scope?> Current = new();

    internal sealed class Scope(int turn, int call, EditorialStage stage, long turnStart, bool log)
    {
        internal readonly int Turn = turn;
        internal readonly int Call = call;
        internal readonly EditorialStage Stage = stage;
        internal readonly long TurnStart = turnStart;
        internal readonly long Start = Stopwatch.GetTimestamp();
        internal readonly bool Log = log;
        internal long? Input, Output, Cached, Reasoning;
        internal decimal? Cost;
        internal string? Provider, Model;
    }

    // Called only by application-owned adapters, never with response metadata.
    // Restrict identifiers independently of the more permissive selection rules.
    internal static void Selected(string provider, string model)
    {
        var scope = Current.Value;
        if (scope is null) return;
        try
        {
            scope.Provider = provider is "chatgpt" or "openrouter" ? provider : null;
            scope.Model = scope.Provider is not null && model.Length is > 0 and <= 256 &&
                model.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9'
                    or '-' or '_' or '.' or '/' or ':') ? model : null;
        }
        catch { /* Diagnostics must not affect the call. */ }
    }

    internal static Scope? Begin(int turn, int call, EditorialStage stage, long turnStart, bool collect = false)
    {
        var log = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_USAGE") == "1";
        if (!collect && !log) return null;
        var scope = new Scope(turn, call, stage, turnStart, log);
        Current.Value = scope;
        return scope;
    }

    internal static void Capture(JsonElement usage, bool openRouter)
    {
        try { CaptureCore(usage, openRouter); }
        catch { /* Optional metadata must never change provider behavior. */ }
    }

    private static void CaptureCore(JsonElement usage, bool openRouter)
    {
        var scope = Current.Value;
        if (scope is null || usage.ValueKind != JsonValueKind.Object) return;
        // Each field is independently optional; invalid values remain unknown.
        scope.Input = Number(usage, openRouter ? "prompt_tokens" : "input_tokens") ?? scope.Input;
        scope.Output = Number(usage, openRouter ? "completion_tokens" : "output_tokens") ?? scope.Output;
        var inputDetails = Object(usage, openRouter ? "prompt_tokens_details" : "input_tokens_details");
        var outputDetails = Object(usage, openRouter ? "completion_tokens_details" : "output_tokens_details");
        scope.Cached = Number(inputDetails, "cached_tokens") ?? scope.Cached;
        scope.Reasoning = Number(outputDetails, "reasoning_tokens") ?? scope.Reasoning;
        if (openRouter && usage.TryGetProperty("cost", out var cost) &&
            cost.ValueKind == JsonValueKind.Number && cost.TryGetDecimal(out var amount) && amount >= 0)
            scope.Cost = amount;
    }

    private static JsonElement Object(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Object ? value : default;

    private static long? Number(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) && number >= 0 ? number : null;

    internal static void End(Scope? scope, StageStatus outcome, Action<Scope, StageStatus>? collect = null)
    {
        if (scope is null) return;
        Current.Value = null;
        try { collect?.Invoke(scope, outcome); } catch { }
        if (!scope.Log) return;
        try
        {
            Console.Error.WriteLine("[editorial-usage] " + JsonSerializer.Serialize(new
            {
                scope.Turn, scope.Call, scope.Stage, Outcome = outcome, scope.Provider, scope.Model,
                StartMilliseconds = Stopwatch.GetElapsedTime(scope.TurnStart, scope.Start).TotalMilliseconds,
                DurationMilliseconds = Stopwatch.GetElapsedTime(scope.Start).TotalMilliseconds,
                InputTokens = scope.Input, OutputTokens = scope.Output, CachedTokens = scope.Cached,
                ReasoningTokens = scope.Reasoning, ReportedCost = scope.Cost
            }));
        }
        catch { /* Diagnostics must not affect the turn. */ }
    }
}
