using System.Text.Json;

namespace Scryer;

public sealed record ProviderSelection(string? Provider, string? ChatGptModel);

// A missing file means the legacy OpenRouter default. A persisted null provider
// explicitly means disconnected, and must not fall back on restart.
public sealed class ProviderSelectionStore(string directory)
{
    private string PathName => Path.Combine(directory, "provider-selection.json");

    public ProviderSelection Load()
    {
        if (!File.Exists(PathName)) return new("openrouter", null);
        var selection = JsonSerializer.Deserialize<ProviderSelection>(File.ReadAllText(PathName))
            ?? throw new InvalidOperationException("Provider selection is invalid.");
        if (selection.Provider is not (null or "openrouter" or "chatgpt") ||
            (selection.Provider == "chatgpt" && string.IsNullOrWhiteSpace(selection.ChatGptModel)))
            throw new InvalidOperationException("Provider selection is invalid.");
        return selection;
    }

    public void Save(ProviderSelection selection)
    {
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $"provider-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(selection));
            File.Move(temporary, PathName, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

public sealed class SelectedComposer : IEntryComposer, ISpeculationComposer, IApocryphaComposer, IOracleComposer, IEdgeWalkComposer, IStartSelector, ISingleScryComposer, ITwoCallSelector
{
    public IEntryComposer? Current { get; set; }
    public string Oracle(OfflineOraclePacket.Packet packet) =>
        (Current as IOracleComposer ?? throw new ScryException("Oracle is unavailable for the selected provider."))
        .Oracle(packet);
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history) =>
        (Current as IOracleComposer ?? throw new ScryException("Oracle is unavailable for the selected provider."))
        .Oracle(packet, history);
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) =>
        (Current as ITwoCallSelector ?? throw new ScryException("Two-call selection is unavailable for the selected provider."))
        .SelectTwoCall(request);
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) =>
        (Current as ISingleScryComposer ?? throw new ScryException("One-call scry is unavailable for the selected provider."))
        .ComposeScry(inquiry, evidence);
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange> history) =>
        (Current as ISingleScryComposer ?? throw new ScryException("One-call scry is unavailable for the selected provider."))
        .ComposeScry(inquiry, evidence, history);

    public IReadOnlyList<string> Select(StartSelectionRequest request) =>
        (Current as IStartSelector ?? throw new ScryException("Start selection is unavailable for the selected provider."))
        .Select(request);

    public EdgeWalkResponse Decide(EdgeWalkRequest request) =>
        (Current as IEdgeWalkComposer ?? throw new ScryException("Edge walk is unavailable for the selected provider."))
        .Decide(request);

    public string Speculate(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null) =>
        (Current as ISpeculationComposer ?? throw new ScryException("No provider connected. Use connect."))
        .Speculate(query, history, evidence, startLabel);

    public string Apocrypha(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null) =>
        (Current as IApocryphaComposer ?? throw new ScryException("Apocrypha is unavailable for the selected provider."))
        .Apocrypha(query, history, evidence, startLabel);
}
