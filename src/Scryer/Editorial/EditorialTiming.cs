using System.Text.Json;

namespace Scryer.Editorial;

// Fixed-schema local diagnostics; never pass user or provider data here.
public sealed record EditorialTimingEvent(string Event, EditorialStage Stage, StageStatus? Outcome, double ElapsedMilliseconds);

internal static class EditorialTiming
{
    internal static Action<EditorialTimingEvent>? FromEnvironment() =>
        Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_TIMING") == "1" ? Write : null;

    private static void Write(EditorialTimingEvent value) =>
        Console.Error.WriteLine("[editorial-timing] " + JsonSerializer.Serialize(value));
}
