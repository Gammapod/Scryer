namespace Scryer;

// Selected explicitly by the application; it never falls back to OpenRouter.
public sealed class ChatGptSavedComposer(ChatGptWindowsCredentialStore store, HttpClient client, string model,
    Action<string>? provisional = null, Func<bool>? provisionalEnabled = null, Func<bool>? requestLowReasoning = null,
    ProviderConfigurationStore? configurationStore = null, ProviderConfigurationStore.ProviderLease? lease = null) : IEntryComposer, ISpeculationComposer, IApocryphaComposer, IOracleComposer, IEdgeWalkComposer, IStartSelector, ISingleScryComposer, ITwoCallSelector
{
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        IReadOnlyList<string>? result = null;
        Run(composer => { result = composer.SelectTwoCall(request); return ""; });
        return result!;
    }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    {
        SingleScryResponse? result = null;
        Run(composer => { result = composer.ComposeScry(inquiry, evidence); return ""; });
        return result!;
    }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange> history)
    {
        SingleScryResponse? result = null;
        Run(composer => { result = composer.ComposeScry(inquiry, evidence, history); return ""; });
        return result!;
    }
    public IReadOnlyList<string> Select(StartSelectionRequest request)
    {
        IReadOnlyList<string>? result = null;
        Run(composer => { result = composer.Select(request); return ""; });
        return result!;
    }
    public EdgeWalkResponse Decide(EdgeWalkRequest request)
    {
        EdgeWalkResponse? result = null;
        Run(composer => { result = composer.Decide(request); return ""; });
        return result!;
    }
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null)
        => Run(composer => composer.Speculate(query, history, evidence, startLabel));

    public string Apocrypha(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null)
        => Run(composer => composer.Apocrypha(query, history, evidence, startLabel));

    public string Oracle(OfflineOraclePacket.Packet packet) => Run(composer => composer.Oracle(packet));
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history)
    {
        OracleInput.ValidateHistory(history);
        return Run(composer => composer.Oracle(packet, history));
    }

    private string Run(Func<ChatGptComposer, string> compose)
    {
        try
        {
            if (configurationStore is null || lease is null)
                throw new ScryException("ChatGPT requires an explicitly held provider lease.");
            var credentials = ChatGptTokenRefresh.EnsureFreshAsync(store, configurationStore, lease, client, DateTimeOffset.UtcNow, CancellationToken.None)
                .GetAwaiter().GetResult();
            var models = new ChatGptModelCatalog(client).ListAsync(credentials.AccessToken, CancellationToken.None)
                .GetAwaiter().GetResult();
            if (!models.Any(item => item.Slug == model))
                throw new ScryException("The selected model is not available to this ChatGPT account.");
            return compose(new ChatGptComposer(credentials.AccessToken, model, client,
                provisionalEnabled?.Invoke() == true ? provisional : null, requestLowReasoning));
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or
            System.Security.Cryptography.CryptographicException or PlatformNotSupportedException or System.Text.Json.JsonException)
        {
            throw new ScryException("ChatGPT credentials are unavailable. Check the saved login.");
        }
    }
}
