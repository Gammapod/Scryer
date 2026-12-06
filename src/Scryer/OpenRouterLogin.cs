using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Scryer;

public sealed class OpenRouterLoginAttempt
{
    public string State { get; } = RandomValue();
    public string Verifier { get; } = RandomValue();
    public string Callback { get; }
    public Uri AuthorizationUri { get; }

    public OpenRouterLoginAttempt(int port)
    {
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        Callback = $"http://127.0.0.1:{port}/callback";
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier)));
        AuthorizationUri = new Uri("https://openrouter.ai/auth?callback_url=" + Uri.EscapeDataString(Callback) +
            "&code_challenge=" + Uri.EscapeDataString(challenge) + "&code_challenge_method=S256&state=" +
            Uri.EscapeDataString(State) + "&key_label=Scryer");
    }

    public string ValidateCallback(string query)
    {
        var values = System.Web.HttpUtility.ParseQueryString(query);
        var states = values.GetValues("state");
        var codes = values.GetValues("code");
        if (states is not { Length: 1 } || codes is not { Length: 1 } ||
            string.IsNullOrWhiteSpace(codes[0]) || values.GetValues("error") is not null ||
            !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(states[0] ?? ""), Encoding.UTF8.GetBytes(State)))
            throw new InvalidOperationException("OpenRouter authorization was not accepted.");
        return codes[0]!;
    }

    private static string RandomValue() => Base64Url(RandomNumberGenerator.GetBytes(32));
    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public interface IOpenRouterKeyStore
{
    bool HasKey { get; }
    void SaveNew(string key);
    string Load();
    bool Delete();
}

public sealed class OpenRouterWindowsKeyStore(string directory) : IOpenRouterKeyStore
{
    private string KeyPath => Path.Combine(directory, "openrouter-key.bin");
    public bool HasKey => File.Exists(KeyPath);

    public bool Delete()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        if (!File.Exists(KeyPath)) return false;
        File.Delete(KeyPath);
        return true;
    }

    public void SaveNew(string key)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        var plaintext = Encoding.UTF8.GetBytes(key);
        try
        {
            var encrypted = ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(directory);
            var temporary = Path.Combine(directory, $"openrouter-{Guid.NewGuid():N}.tmp");
            try
            {
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(encrypted);
                    file.Flush(true);
                }
                File.Move(temporary, KeyPath, overwrite: false);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }

    public string Load()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var encrypted = File.ReadAllBytes(KeyPath);
        if (encrypted.Length > 65536) throw new InvalidOperationException("Saved OpenRouter key is too large.");
        var plaintext = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
        try { return Encoding.UTF8.GetString(plaintext); }
        finally { CryptographicOperations.ZeroMemory(plaintext); }
    }
}

public static class OpenRouterLogin
{
    public static async Task<string> ExchangeAsync(HttpClient client, OpenRouterLoginAttempt attempt, string code, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "https://openrouter.ai/api/v1/auth/keys");
        request.Content = new StringContent(JsonSerializer.Serialize(new {
            code, code_verifier = attempt.Verifier, code_challenge_method = "S256"
        }), Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("OpenRouter did not accept the authorization.");
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[4096];
        int count;
        while ((count = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + count > 65536) throw new InvalidOperationException("OpenRouter response was too large.");
            buffer.Write(chunk, 0, count);
        }
        using var json = JsonDocument.Parse(buffer.ToArray());
        if (!json.RootElement.TryGetProperty("key", out var value) || value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidOperationException("OpenRouter response did not contain a key.");
        return value.GetString()!;
    }

    public static async Task<bool> ConnectAsync(IOpenRouterKeyStore store, TextWriter output, TextWriter error)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
        {
            error.WriteLine("Guided OpenRouter sign-in currently supports Windows and macOS only.");
            return false;
        }
        try
        {
            if (store.HasKey)
            {
                error.WriteLine("An OpenRouter key is already saved; it was not replaced.");
                return false;
            }
            for (var port = 1475; port <= 1494; port++)
            {
                var attempt = new OpenRouterLoginAttempt(port);
                using var listener = new HttpListener();
                listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                try { listener.Start(); }
                catch (HttpListenerException) { continue; }
                output.WriteLine("Opening OpenRouter. Sign in and authorize Scryer; review any credit limit before continuing.");
                Process.Start(new ProcessStartInfo(attempt.AuthorizationUri.AbsoluteUri) { UseShellExecute = true });
                using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(10));
                var context = await listener.GetContextAsync().WaitAsync(deadline.Token);
                string? code = null;
                try
                {
                    var url = context.Request.Url;
                    if (context.Request.HttpMethod != "GET" || url is null || url.OriginalString.Length > 16384 ||
                        url.GetLeftPart(UriPartial.Path) != attempt.Callback || url.UserInfo.Length != 0 || url.Fragment.Length != 0)
                        throw new InvalidOperationException("Invalid callback.");
                    code = attempt.ValidateCallback(url.Query);
                    context.Response.StatusCode = 200;
                }
                catch (InvalidOperationException) { context.Response.StatusCode = 400; }
                var bytes = Encoding.UTF8.GetBytes(code is null ? "Sign-in was not accepted. You may close this window." :
                    "Authorization received. Return to Scryer to finish connecting.");
                context.Response.ContentType = "text/plain; charset=utf-8";
                context.Response.Headers["Cache-Control"] = "no-store";
                context.Response.ContentLength64 = bytes.Length;
                try { await context.Response.OutputStream.WriteAsync(bytes, deadline.Token); }
                finally { context.Response.Close(); }
                if (code is null) throw new InvalidOperationException("Authorization was not accepted.");
                using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
                var key = await ExchangeAsync(client, attempt, code, deadline.Token);
                store.SaveNew(key);
                output.WriteLine("OpenRouter connected for this user.");
                return true;
            }
            throw new InvalidOperationException("No local sign-in port was available.");
        }
        catch (Exception e) when (e is InvalidOperationException or IOException or UnauthorizedAccessException or
            HttpListenerException or System.ComponentModel.Win32Exception or CryptographicException or
            HttpRequestException or OperationCanceledException or JsonException)
        {
            error.WriteLine("OpenRouter connection could not be completed. Check browser consent and network access, then try again.");
            return false;
        }
    }
}
