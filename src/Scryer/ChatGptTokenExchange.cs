using System.Text.Json;

namespace Scryer;

// This object must not be used for inference or persisted until the ID token's
// signature and claims have been validated against the authorization attempt.
public sealed class UnvalidatedChatGptTokens(
    string accessToken, string idToken, string refreshToken, int expiresIn, string[] grantedScopes, DateTimeOffset? earliestRefreshAt = null)
{
    public string AccessToken { get; } = accessToken;
    public string IdToken { get; } = idToken;
    public string RefreshToken { get; } = refreshToken;
    public int ExpiresIn { get; } = expiresIn;
    public IReadOnlyList<string> GrantedScopes { get; } = Array.AsReadOnly(grantedScopes);
    public DateTimeOffset? EarliestRefreshAt { get; } = earliestRefreshAt;
}

// Exchange returns unvalidated tokens; the login flow verifies identity before saving.
public sealed class ChatGptTokenExchange(HttpClient client)
{
    public async Task<UnvalidatedChatGptTokens> ExchangeAsync(
        ChatGptAuthorizationAttempt attempt, ChatGptRegistrationCallback callback, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(callback.ClientId) || callback.ClientId == "dynamic_agent_client" ||
            string.IsNullOrWhiteSpace(callback.Code))
            throw new InvalidOperationException("ChatGPT registration is incomplete.");
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://auth.openai.com/api/accounts/oauth/token");
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = callback.ClientId,
            ["code"] = callback.Code,
            ["code_verifier"] = attempt.Verifier,
            ["redirect_uri"] = attempt.RedirectUri,
            ["resource"] = "https://api.openai.com/v1"
        });
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
                throw new ChatGptAuthorizationException(await ChatGptProviderErrors.DescribeHttpAsync(response, cancellationToken));
            await response.Content.LoadIntoBufferAsync(65536, cancellationToken);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = json.RootElement;
            static string Required(JsonElement root, string name)
            {
                var text = root.GetProperty(name).GetString();
                return string.IsNullOrWhiteSpace(text) ? throw new JsonException() : text;
            }
            var access = Required(root, "access_token");
            var id = Required(root, "id_token");
            var refresh = Required(root, "refresh_token");
            var tokenType = Required(root, "token_type");
            var expires = root.GetProperty("expires_in").GetInt32();
            var scopes = Required(root, "scope").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (!tokenType.Equals("Bearer", StringComparison.OrdinalIgnoreCase) || expires <= 0 ||
                !scopes.Contains("chatgpt.tokens.use.direct", StringComparer.Ordinal))
                throw new InvalidOperationException("ChatGPT plan permission was not granted or the token response was invalid.");
            return new(access, id, refresh, expires, scopes, ChatGptTokenRefresh.ReadEarliest(root));
        }
        catch (InvalidOperationException) { throw; }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or IOException or
            FormatException or OverflowException)
        {
            throw new InvalidOperationException("ChatGPT authorization code exchange returned an invalid response.");
        }
    }
}

// Only sanitized provider diagnostics may pass through the login command.
public sealed class ChatGptAuthorizationException(string message) : InvalidOperationException(message);
