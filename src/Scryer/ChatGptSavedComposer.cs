namespace Scryer;

// Selected explicitly by the application; it never falls back to OpenRouter.
public sealed class ChatGptSavedComposer(ChatGptWindowsCredentialStore store, HttpClient client, string model) : IEntryComposer
{
    public string Compose(string inquiry, bool deep, IReadOnlyList<CompositionEvidence> evidence)
    {
        try
        {
            var credentials = ChatGptTokenRefresh.EnsureFreshAsync(store, client, DateTimeOffset.UtcNow, CancellationToken.None)
                .GetAwaiter().GetResult();
            var models = new ChatGptModelCatalog(client).ListAsync(credentials.AccessToken, CancellationToken.None)
                .GetAwaiter().GetResult();
            if (!models.Any(item => item.Slug == model))
                throw new ScryException("The selected model is not available to this ChatGPT account.");
            return new ChatGptComposer(credentials.AccessToken, model, client).Compose(inquiry, deep, evidence);
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or
            System.Security.Cryptography.CryptographicException or PlatformNotSupportedException or System.Text.Json.JsonException)
        {
            throw new ScryException("ChatGPT credentials are unavailable. Check the saved login.");
        }
    }
}
