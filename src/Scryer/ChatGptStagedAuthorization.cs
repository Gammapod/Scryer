namespace Scryer;

// Host-owned only: never return this object through a frontend contract or log it.
// Tokens are intentionally not public properties and the result is not a record.
public sealed class ChatGptStagedAuthorization
{
    internal ChatGptStagedAuthorization(string clientId, string subject, UnvalidatedChatGptTokens tokens)
    {
        ClientId = clientId;
        Subject = subject;
        Tokens = tokens;
    }

    public string ClientId { get; }
    public string Subject { get; }
    internal UnvalidatedChatGptTokens Tokens { get; }
}

public static partial class ChatGptLoginFlow
{
    // The caller supplies only the callback accepted by the active listener.
    // Staging does not persist credentials or decide whether to replace an account.
    public static async Task<ChatGptStagedAuthorization> StageAsync(
        ChatGptAuthorizationAttempt attempt, ChatGptRegistrationCallback callback,
        HttpClient tokenClient, HttpClient keyClient, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        deadline.Token.ThrowIfCancellationRequested();
        var tokens = await new ChatGptTokenExchange(tokenClient).ExchangeAsync(attempt, callback, deadline.Token);
        deadline.Token.ThrowIfCancellationRequested();
        string subject;
        try
        {
            subject = await ChatGptIdentityKeys.VerifyAsync(keyClient, tokens, callback, attempt, deadline.Token);
        }
        catch (InvalidOperationException) when (deadline.IsCancellationRequested)
        {
            deadline.Token.ThrowIfCancellationRequested();
            throw;
        }
        deadline.Token.ThrowIfCancellationRequested();
        return new ChatGptStagedAuthorization(callback.ClientId, subject, tokens);
    }
}
