using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using Scryer;

using var rsa = RSA.Create(2048);
var attempt = new ChatGptAuthorizationAttempt(new Uri("https://example.test"), "http://127.0.0.1:1234/auth/callback", "state", "nonce", "verifier");
var callback = new ChatGptRegistrationCallback("code", "client");
var jwt = new JwtSecurityTokenHandler();
var descriptor = new SecurityTokenDescriptor
{
    Issuer = "https://auth.openai.com", Audience = "client",
    Expires = DateTime.UtcNow.AddMinutes(5), NotBefore = DateTime.UtcNow.AddMinutes(-1),
    Subject = new ClaimsIdentity([new Claim("sub", "subject"), new Claim("nonce", "nonce")]),
    SigningCredentials = new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = "key" }, SecurityAlgorithms.RsaSha256)
};
var idToken = jwt.WriteToken(jwt.CreateToken(descriptor));
var key = rsa.ExportParameters(false);
var jwks = JsonSerializer.Serialize(new { keys = new[] { new {
    kty = "RSA", kid = "key", use = "sig", alg = "RS256",
    n = Base64UrlEncoder.Encode(key.Modulus), e = Base64UrlEncoder.Encode(key.Exponent)
} } });
var tokenResponse = JsonSerializer.Serialize(new {
    access_token = "secret-access", id_token = idToken, refresh_token = "secret-refresh",
    token_type = "Bearer", expires_in = 3600, scope = "openid chatgpt.tokens.use.direct"
});
using var tokenClient = new HttpClient(new Handler(() => tokenResponse));
using var keyClient = new HttpClient(new Handler(() => jwks));
var staged = await ChatGptLoginFlow.StageAsync(attempt, callback, tokenClient, keyClient, CancellationToken.None);
Check(staged.ClientId == "client" && staged.Subject == "subject", "verified result");
var serialized = JsonSerializer.Serialize(staged);
Check(!serialized.Contains("secret") && !serialized.Contains(idToken), "tokens not public serialization properties");
using var badKeys = new HttpClient(new Handler(() => "{\"keys\":[]}"));
await Throws<InvalidOperationException>(() => ChatGptLoginFlow.StageAsync(attempt, callback, tokenClient, badKeys, CancellationToken.None));
using var canceled = new CancellationTokenSource();
canceled.Cancel();
await Throws<OperationCanceledException>(() => ChatGptLoginFlow.StageAsync(attempt, callback, tokenClient, keyClient, canceled.Token));
using var duringKeys = new CancellationTokenSource();
using var cancelingKeys = new HttpClient(new Handler(() => { duringKeys.Cancel(); return jwks; }));
await Throws<OperationCanceledException>(() => ChatGptLoginFlow.StageAsync(attempt, callback, tokenClient, cancelingKeys, duringKeys.Token));
Console.WriteLine("ChatGPT staging checks passed.");

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception("Failed: " + name);
}

static async Task Throws<T>(Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}

sealed class Handler(Func<string> response) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) {
            RequestMessage = request, Content = new StringContent(response())
        });
}
