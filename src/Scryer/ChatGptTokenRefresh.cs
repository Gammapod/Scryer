using System.Text.Json;

namespace Scryer;

// Use a redirect-disabled HTTP client; refresh tokens must never be
// forwarded to a redirect target. Do not retry a successful rotating exchange.
public static class ChatGptTokenRefresh
{
    public static Task<ChatGptSavedCredentials> EnsureFreshAsync(ChatGptWindowsCredentialStore store,
        HttpClient client, DateTimeOffset now, CancellationToken cancellationToken)
        => throw new ScryException("ChatGPT refresh requires an explicitly held provider lease.");

    public static async Task<ChatGptSavedCredentials> EnsureFreshAsync(ChatGptWindowsCredentialStore store,
        ProviderConfigurationStore configurationStore, ProviderConfigurationStore.ProviderLease lease,
        HttpClient client, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(configurationStore);
        ArgumentNullException.ThrowIfNull(lease);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var directory = Path.TrimEndingDirectorySeparator(configurationStore.DirectoryPath);
        if (!string.Equals(directory, Path.TrimEndingDirectorySeparator(store.DirectoryPath), comparison) ||
            !lease.Owns(Path.Combine(configurationStore.DirectoryPath, ".provider-settings.lock")))
            throw new ScryException("A matching live provider lease is required.");
        if (configurationStore.RecoveryRequired)
            throw new ScryException("Provider recovery is required before ChatGPT credentials can be used.");
        FileStream heldLock;
        try { heldLock = store.AcquireRefreshLock(); }
        catch (IOException) { throw new ScryException("ChatGPT credentials are in use by another Scryer process."); }
        using (heldLock)
        {
            var previous = store.Load();
            if (string.IsNullOrWhiteSpace(previous.RefreshToken) || string.IsNullOrWhiteSpace(previous.AccessToken))
                throw new ScryException("ChatGPT is signed out. Run --chatgpt-login to reconnect.");
            var expiresAt = previous.SavedAt.AddSeconds(previous.ExpiresIn);
            var refreshAt = previous.EarliestRefreshAt is { } earliest
                ? new[] { expiresAt.Subtract(TimeSpan.FromMinutes(5)), earliest }.Max()
                : expiresAt;
            if (refreshAt > now && expiresAt > now)
                return previous;
            if (refreshAt > now)
                throw new ScryException("ChatGPT credentials cannot be refreshed yet; try again later.");
            cancellationToken.ThrowIfCancellationRequested();
            var marker = configurationStore.BeginProtectedWrite(lease);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://auth.openai.com/api/accounts/oauth/token");
            request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = previous.ClientId,
                ["refresh_token"] = previous.RefreshToken,
                ["resource"] = "https://api.openai.com/v1"
            });
            try
            {
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                if (!response.IsSuccessStatusCode)
                    throw new ScryException(await ChatGptProviderErrors.DescribeHttpAsync(response, deadline.Token) + " Credentials were retained.");
                await response.Content.LoadIntoBufferAsync(65536, deadline.Token);
                using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(deadline.Token));
                var root = json.RootElement;
                static string Required(JsonElement root, string key)
                {
                    var value = root.GetProperty(key).GetString();
                    return string.IsNullOrWhiteSpace(value) ? throw new JsonException() : value;
                }
                var scope = root.TryGetProperty("scope", out var scopeValue)
                    ? (scopeValue.GetString() ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    : previous.Scopes;
                var expires = root.GetProperty("expires_in").GetInt32();
                if (!Required(root, "token_type").Equals("Bearer", StringComparison.OrdinalIgnoreCase) ||
                    expires <= 0 || !scope.Contains("chatgpt.tokens.use.direct", StringComparer.Ordinal))
                    throw new JsonException();
                var replacement = new ChatGptSavedCredentials
                {
                    ClientId = previous.ClientId, Subject = previous.Subject, IdToken = previous.IdToken,
                    AccessToken = Required(root, "access_token"), RefreshToken = Required(root, "refresh_token"),
                    ExpiresIn = expires, SavedAt = DateTimeOffset.UtcNow, Scopes = scope,
                    EarliestRefreshAt = ReadEarliest(root)
                };
                if (!lease.Owns(Path.Combine(configurationStore.DirectoryPath, ".provider-settings.lock")))
                    throw new ScryException("The provider lease was released during ChatGPT refresh; recovery is required.");
                try { store.ReplaceAfterRefresh(replacement); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException)
                {
                    throw new ScryException("ChatGPT refreshed credentials could not be saved; reauthorization may be required.");
                }
                marker.Complete();
                return replacement;
            }
            catch (ScryException) { throw; }
            catch (Exception e) when (e is HttpRequestException or IOException or JsonException or
                InvalidOperationException or KeyNotFoundException or FormatException or OverflowException or OperationCanceledException)
            {
                throw new ScryException("ChatGPT token refresh failed or returned an invalid response; reauthorization may be required.");
            }
        }
    }

    // The preview documentation does not specify the field format. Accept
    // unambiguous Unix seconds or ISO timestamps; otherwise defer to expiry.
    public static DateTimeOffset? ReadEarliest(JsonElement root)
    {
        if (!root.TryGetProperty("earliest_refresh_at", out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var seconds))
        {
            try { return DateTimeOffset.FromUnixTimeSeconds(seconds); }
            catch (ArgumentOutOfRangeException) { return null; }
        }
        if (value.ValueKind == JsonValueKind.String &&
            DateTimeOffset.TryParse(value.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal, out var parsed))
            return parsed.ToUniversalTime();
        return null;
    }
}
