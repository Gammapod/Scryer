using System.Security.Cryptography;
using System.Text;

namespace Scryer;

public sealed class ChatGptAuthorizationAttempt(Uri authorizationUri, string redirectUri,
    string state, string nonce, string verifier)
{
    public Uri AuthorizationUri { get; } = authorizationUri;
    public string RedirectUri { get; } = redirectUri;
    public string State { get; } = state;
    public string Nonce { get; } = nonce;
    public string Verifier { get; } = verifier;
}

public sealed class ChatGptRegistrationCallback(string code, string clientId)
{
    public string Code { get; } = code;
    public string ClientId { get; } = clientId;
}

// Prepares first registration and validates callback parameters only. It does
// not open a browser, consume attempts, exchange codes, or store credentials.
public static class ChatGptAuthorization
{
    public static ChatGptRegistrationCallback ValidateCallback(string expectedState, string query, string? existingClientId = null)
    {
        var values = System.Web.HttpUtility.ParseQueryString(query);
        static string Single(System.Collections.Specialized.NameValueCollection values, string key)
        {
            var items = values.GetValues(key);
            if (items is null || items.Length != 1 || string.IsNullOrWhiteSpace(items[0]))
                throw new InvalidOperationException("ChatGPT authorization callback is incomplete.");
            return items[0]!;
        }
        var state = Single(values, "state");
        if (string.IsNullOrEmpty(expectedState) ||
            !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(expectedState)))
            throw new InvalidOperationException("ChatGPT authorization state did not match.");
        if (values.GetValues("error") is not null)
            throw new InvalidOperationException("ChatGPT authorization was not granted.");
        var returnedClient = values.GetValues("client_id");
        string clientId;
        if (existingClientId is null) clientId = Single(values, "client_id");
        else
        {
            if (returnedClient is not null &&
                (returnedClient.Length != 1 || returnedClient[0] != existingClientId))
                throw new InvalidOperationException("ChatGPT authorization client did not match.");
            clientId = existingClientId;
        }
        return new(Single(values, "code"), clientId);
    }

    public static ChatGptAuthorizationAttempt Start(string hostId, int port) => Build(hostId, port, null, null);

    public static ChatGptAuthorizationAttempt StartReturning(string hostId, int port, string clientId, string? idTokenHint)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        if (clientId == "dynamic_agent_client") throw new ArgumentException("An issued client ID is required.", nameof(clientId));
        return Build(hostId, port, clientId, idTokenHint);
    }

    private static ChatGptAuthorizationAttempt Build(string hostId, int port, string? clientId, string? idTokenHint)
    {
        if (!hostId.StartsWith("urn:uuid:", StringComparison.Ordinal) ||
            !Guid.TryParseExact(hostId["urn:uuid:".Length..], "D", out var id) ||
            id.ToString("D")[14] != '4')
            throw new ArgumentException("A UUIDv4 host identity is required.", nameof(hostId));
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        var state = RandomValue();
        var nonce = RandomValue();
        var verifier = RandomValue();
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var redirect = $"http://127.0.0.1:{port}/auth/callback";
        var parameters = new Dictionary<string, string>
        {
            ["client_id"] = clientId ?? "dynamic_agent_client",
            ["ext_agent_host_id"] = hostId,
            ["response_type"] = "code",
            ["redirect_uri"] = redirect,
            ["scope"] = "openid profile email offline_access resource.invoke chatgpt.tokens.use.direct",
            ["resource"] = "https://api.openai.com/v1",
            ["state"] = state,
            ["nonce"] = nonce,
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = challenge
        };
        if (clientId is null) parameters["agent_name_hint"] = "Scryer";
        else if (!string.IsNullOrWhiteSpace(idTokenHint)) parameters["id_token_hint"] = idTokenHint;
        var query = string.Join("&", parameters.Select(p =>
            $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));
        return new(new Uri("https://auth.openai.com/api/accounts/authorize?" + query), redirect, state, nonce, verifier);
    }

    private static string RandomValue() => Base64Url(RandomNumberGenerator.GetBytes(32));
    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
