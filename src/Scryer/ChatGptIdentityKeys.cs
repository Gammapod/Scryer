namespace Scryer;

// Unwired. Production callers must use CreateClient to disable HTTP redirects.
public static class ChatGptIdentityKeys
{
    private const string JwksUrl = "https://auth.openai.com/.well-known/jwks.json";

    public static HttpClient CreateClient() => new(new HttpClientHandler { AllowAutoRedirect = false });

    public static async Task<string> VerifyAsync(HttpClient client, UnvalidatedChatGptTokens tokens,
        ChatGptRegistrationCallback callback, ChatGptAuthorizationAttempt attempt, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, JwksUrl);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (!response.IsSuccessStatusCode || response.RequestMessage?.RequestUri?.AbsoluteUri != JwksUrl)
                throw new InvalidOperationException();
            await response.Content.LoadIntoBufferAsync(262144, deadline.Token);
            var keys = await response.Content.ReadAsStringAsync(deadline.Token);
            return ChatGptIdentityValidator.Validate(tokens.IdToken, keys, callback.ClientId, attempt.Nonce);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException or OperationCanceledException)
        {
            throw new InvalidOperationException("ChatGPT identity signing keys could not be verified.");
        }
    }
}
