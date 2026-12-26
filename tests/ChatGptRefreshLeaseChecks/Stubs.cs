namespace Scryer;

public sealed class ChatGptSavedCredentials
{
    public required string ClientId { get; init; }
    public required string Subject { get; init; }
    public required string AccessToken { get; init; }
    public required string IdToken { get; init; }
    public required string RefreshToken { get; init; }
    public required int ExpiresIn { get; init; }
    public required DateTimeOffset SavedAt { get; init; }
    public required string[] Scopes { get; init; }
    public DateTimeOffset? EarliestRefreshAt { get; init; }
}

public sealed class ChatGptWindowsCredentialStore(string directory)
{
    internal string DirectoryPath => directory;
    public ChatGptSavedCredentials Record = new() { ClientId = "client", Subject = "subject", AccessToken = "access", IdToken = "id", RefreshToken = "refresh", ExpiresIn = 1, SavedAt = DateTimeOffset.UnixEpoch, Scopes = ["chatgpt.tokens.use.direct"] };
    public bool FailSave;
    public FileStream AcquireRefreshLock() => new(Path.Combine(directory, "refresh.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    public ChatGptSavedCredentials Load() => Record;
    public void ReplaceAfterRefresh(ChatGptSavedCredentials record)
    {
        if (FailSave) throw new IOException("save failed");
        Record = record;
    }
}

public sealed class ScryException(string message) : Exception(message);
public static class ChatGptProviderErrors
{
    public static Task<string> DescribeHttpAsync(HttpResponseMessage response, CancellationToken token) => Task.FromResult("HTTP error");
}

public interface IEntryComposer;
public interface ISpeculationComposer;
public interface IApocryphaComposer;
public interface IOracleComposer;
public interface IEdgeWalkComposer;
public interface IStartSelector;
public interface ISingleScryComposer;
public interface ITwoCallSelector;
public sealed class TwoCallRequest;
public sealed class SingleScryResponse;
public sealed class CompositionEvidence;
public sealed class SessionExchange;
public sealed class StartSelectionRequest;
public sealed class EdgeWalkRequest;
public sealed class EdgeWalkResponse;
public static class OfflineOraclePacket { public sealed class Packet; }
public static class OracleInput { public static void ValidateHistory(IReadOnlyList<SessionExchange> history) { } }
public sealed record Model(string Slug);
public sealed class ChatGptModelCatalog(HttpClient client)
{
    public static int Calls;
    public Task<IReadOnlyList<Model>> ListAsync(string accessToken, CancellationToken token)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<Model>>([new("model")]);
    }
}
public sealed class ChatGptComposer(string token, string model, HttpClient client, Action<string>? provisional, Func<bool>? lowReasoning)
{
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => [];
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) => new();
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange> history) => new();
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [];
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => new();
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel) => token;
    public string Apocrypha(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel) => token;
    public string Oracle(OfflineOraclePacket.Packet packet) => token;
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history) => token;
}
