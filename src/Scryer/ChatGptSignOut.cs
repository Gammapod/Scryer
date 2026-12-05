using System.Text.Json;

namespace Scryer;

// Caller supplies a redirect-disabled client. On remote failure we retain the
// refresh token so that revocation can be retried.
public static class ChatGptSignOut
{
    public static async Task RevokeAsync(ChatGptWindowsCredentialStore store, HttpClient client, CancellationToken cancellationToken)
    {
        FileStream heldLock;
        try { heldLock = store.AcquireRefreshLock(); }
        catch (IOException) { throw new ScryException("ChatGPT credentials are in use by another Scryer process."); }
        using (heldLock)
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        {
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            var previous = store.Load();
            if (string.IsNullOrWhiteSpace(previous.RefreshToken))
                throw new ScryException("This ChatGPT account is already signed out.");
            try
            {
                const string discoveryUrl = "https://auth.openai.com/.well-known/openid-configuration";
                using var discovery = await client.GetAsync(discoveryUrl, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                if (!discovery.IsSuccessStatusCode || discovery.RequestMessage?.RequestUri?.AbsoluteUri != discoveryUrl)
                    throw new ScryException("Could not verify the ChatGPT revocation endpoint; login was retained.");
                await discovery.Content.LoadIntoBufferAsync(65536, deadline.Token);
                using var json = JsonDocument.Parse(await discovery.Content.ReadAsStringAsync(deadline.Token));
                var root = json.RootElement;
                if (root.GetProperty("issuer").GetString() != "https://auth.openai.com" ||
                    !Uri.TryCreate(root.GetProperty("revocation_endpoint").GetString(), UriKind.Absolute, out var endpoint) ||
                    endpoint.Scheme != Uri.UriSchemeHttps || endpoint.Host != "auth.openai.com" ||
                    !endpoint.IsDefaultPort || endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0)
                    throw new ScryException("Could not verify the ChatGPT revocation endpoint; login was retained.");
                using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
                request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["token"] = previous.RefreshToken,
                    ["token_type_hint"] = "refresh_token",
                    ["client_id"] = previous.ClientId
                });
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
                if (response.StatusCode != System.Net.HttpStatusCode.OK)
                    throw new ScryException("ChatGPT revocation was not confirmed; login was retained for retry.");
                store.ReplaceAfterRefresh(new ChatGptSavedCredentials
                {
                    ClientId = previous.ClientId, Subject = previous.Subject,
                    AccessToken = "", IdToken = "", RefreshToken = "", ExpiresIn = 0,
                    SavedAt = DateTimeOffset.UtcNow, Scopes = []
                });
            }
            catch (ScryException) { throw; }
            catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or
                JsonException or InvalidOperationException or KeyNotFoundException or OperationCanceledException or
                System.Security.Cryptography.CryptographicException)
            {
                throw new ScryException("ChatGPT sign-out could not be completed; remote revocation or local cleanup may be unconfirmed.");
            }
        }
    }
}
