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
    string model) : IEditorialJsonProvider, IEditorialSelectionIdentity
{
    public string SelectionIdentity => $"chatgpt:{model}";

    public async Task<string> GenerateAsync(EditorialWireRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var current = await ChatGptTokenRefresh.EnsureFreshAsync(credentials, configuration,
                lease, client, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
            var visible = await new ChatGptModelCatalog(client)
                .ListAsync(current.AccessToken, cancellationToken).ConfigureAwait(false);
            if (!visible.Any(item => string.Equals(item.Slug, model, StringComparison.Ordinal)))
                throw new EditorialException(EditorialFailure.Provider);
            return await new ChatGptEditorialProvider(client, current.AccessToken, model)
                .GenerateAsync(request, cancellationToken).ConfigureAwait(false);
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
