namespace Scryer.Editorial;

/// <summary>
/// Uses the existing CLI credential lifecycle for each protocol call. The caller
/// holds the provider lease across the complete editorial command.
/// </summary>
public sealed class CliChatGptEditorialProvider(
    ChatGptWindowsCredentialStore credentials,
    ProviderConfigurationStore configuration,
    ProviderConfigurationStore.ProviderLease lease,
    HttpClient client,
    string model) : IIncrementalEditorialJsonProvider, IEditorialSelectionIdentity
{
    public string SelectionIdentity => $"chatgpt:{model}";

    public Task<string> GenerateAsync(EditorialWireRequest request, CancellationToken cancellationToken) =>
        GenerateCoreAsync(request, null, cancellationToken);

    public Task<string> GenerateIncrementallyAsync(EditorialWireRequest request, Action<string> onText,
        CancellationToken cancellationToken) =>
        GenerateCoreAsync(request, onText ?? throw new ArgumentNullException(nameof(onText)), cancellationToken);

    private async Task<string> GenerateCoreAsync(EditorialWireRequest request, Action<string>? onText,
        CancellationToken cancellationToken)
    {
        EditorialUsage.Selected("chatgpt", model);
        try
        {
            var current = await ChatGptTokenRefresh.EnsureFreshAsync(credentials, configuration,
                lease, client, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
            var visible = await new ChatGptModelCatalog(client)
                .ListAsync(current.AccessToken, cancellationToken).ConfigureAwait(false);
            if (!visible.Any(item => string.Equals(item.Slug, model, StringComparison.Ordinal)))
                throw new EditorialException(EditorialFailure.Provider);
            var provider = new ChatGptEditorialProvider(client, current.AccessToken, model);
            return onText is null
                ? await provider.GenerateAsync(request, cancellationToken).ConfigureAwait(false)
                : await provider.GenerateIncrementallyAsync(request, onText, cancellationToken).ConfigureAwait(false);
        }
        catch (EditorialException) { throw; }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // Existing auth/catalog exceptions may contain unsafe provider data.
            throw new EditorialException(EditorialFailure.Provider, "chatgpt_auth_or_catalog");
        }
    }
}
