namespace Scryer;

// The caller supplies only the callback accepted by the active listener.
public static partial class ChatGptLoginFlow
{
    public static async Task CompleteAsync(ChatGptAuthorizationAttempt attempt, ChatGptRegistrationCallback callback,
        HttpClient tokenClient, HttpClient keyClient, ChatGptWindowsCredentialStore store, CancellationToken cancellationToken,
        ChatGptSavedCredentials? previous = null)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var tokens = await new ChatGptTokenExchange(tokenClient).ExchangeAsync(attempt, callback, deadline.Token);
        var subject = await ChatGptIdentityKeys.VerifyAsync(keyClient, tokens, callback, attempt, deadline.Token);
        if (previous is null) store.SaveNew(callback.ClientId, subject, tokens);
        else
        {
            if (previous.ClientId != callback.ClientId || previous.Subject != subject)
                throw new InvalidOperationException("The ChatGPT account does not match the saved registration.");
            store.ReplaceAfterRefresh(new ChatGptSavedCredentials
            {
                ClientId = previous.ClientId, Subject = subject, AccessToken = tokens.AccessToken,
                IdToken = tokens.IdToken, RefreshToken = tokens.RefreshToken, ExpiresIn = tokens.ExpiresIn,
                SavedAt = DateTimeOffset.UtcNow, Scopes = tokens.GrantedScopes.ToArray(),
                EarliestRefreshAt = tokens.EarliestRefreshAt
            });
        }
    }
}
