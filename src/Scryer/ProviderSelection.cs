using System.Text.Json;

namespace Scryer;

public sealed record ProviderSelection(string? Provider, string? ChatGptModel);

public sealed class ProviderRecoveryRequiredException(Exception? inner = null)
    : IOException("Provider settings require recovery or cannot be checked; provider selection is unavailable.", inner);

// A missing file means the legacy OpenRouter default. A persisted null provider
// explicitly means disconnected, and must not fall back on restart.
public sealed class ProviderSelectionStore(string directory)
{
    private string PathName => Path.Combine(directory, "provider-selection.json");
    internal string DirectoryPath => Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));

    public ProviderSelection Load()
    {
        ThrowIfRecoveryRequired();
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
        ThrowIfRecoveryRequired();
        SaveCore(selection);
    }

    // The CLI write boundary has already created its own marker under the lease.
    // Only call inside CliProtectedWrites.Run; the public path must reject markers.
    internal void SaveUnderProtectedWrite(ProviderSelection selection) => SaveCore(selection);

    private void SaveCore(ProviderSelection selection)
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

    // This check blocks a pre-existing marker, but is not a cross-process lease:
    // a protected write can still begin after the check.
    private void ThrowIfRecoveryRequired()
    {
        bool required;
        try { required = new ProviderConfigurationStore(directory).RecoveryRequired; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ProviderRecoveryRequiredException(e);
        }
        if (required)
            throw new ProviderRecoveryRequiredException();
    }
}

public sealed class SelectedComposer : IEntryComposer, ISpeculationComposer, IApocryphaComposer, IOracleComposer, IEdgeWalkComposer, IStartSelector, ISingleScryComposer, ITwoCallSelector
{
    private readonly Action? ensureProviderHealthy;
    public SelectedComposer() { }
    public SelectedComposer(Action ensureProviderHealthy) =>
        this.ensureProviderHealthy = ensureProviderHealthy ?? throw new ArgumentNullException(nameof(ensureProviderHealthy));
    private T Invoke<T>(Func<T> action)
    {
        ensureProviderHealthy?.Invoke();
        try { return action(); }
        finally { ensureProviderHealthy?.Invoke(); }
    }
    public IEntryComposer? Current { get; set; }
    public string Oracle(OfflineOraclePacket.Packet packet) =>
        Invoke(() => (Current as IOracleComposer ?? throw new ScryException("Oracle is unavailable for the selected provider."))
        .Oracle(packet));
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history) =>
        Invoke(() => (Current as IOracleComposer ?? throw new ScryException("Oracle is unavailable for the selected provider."))
        .Oracle(packet, history));
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) =>
        Invoke(() => (Current as ITwoCallSelector ?? throw new ScryException("Two-call selection is unavailable for the selected provider."))
        .SelectTwoCall(request));
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) =>
        Invoke(() => (Current as ISingleScryComposer ?? throw new ScryException("One-call scry is unavailable for the selected provider."))
        .ComposeScry(inquiry, evidence));
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange> history) =>
        Invoke(() => (Current as ISingleScryComposer ?? throw new ScryException("One-call scry is unavailable for the selected provider."))
        .ComposeScry(inquiry, evidence, history));

    public IReadOnlyList<string> Select(StartSelectionRequest request) =>
        Invoke(() => (Current as IStartSelector ?? throw new ScryException("Start selection is unavailable for the selected provider."))
        .Select(request));

    public EdgeWalkResponse Decide(EdgeWalkRequest request) =>
        Invoke(() => (Current as IEdgeWalkComposer ?? throw new ScryException("Edge walk is unavailable for the selected provider."))
        .Decide(request));

    public string Speculate(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null) =>
        Invoke(() => (Current as ISpeculationComposer ?? throw new ScryException("No provider connected. Use connect."))
        .Speculate(query, history, evidence, startLabel));

    public string Apocrypha(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null) =>
        Invoke(() => (Current as IApocryphaComposer ?? throw new ScryException("Apocrypha is unavailable for the selected provider."))
        .Apocrypha(query, history, evidence, startLabel));
}
