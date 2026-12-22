using System.Diagnostics;
using System.Net;
using System.Text;

namespace Scryer;

/// <summary>A transient, unsaved credential. The owner must dispose it after use.</summary>
public sealed class OpenRouterStagedKey : IDisposable
{
    private string? key;

    internal OpenRouterStagedKey(string key) => this.key = key;

    public string Key => key ?? throw new ObjectDisposedException(nameof(OpenRouterStagedKey));

    // Strings cannot be zeroed; disposal releases this object's reference only.
    public void Dispose() => Interlocked.Exchange(ref key, null);
}

/// <summary>
/// Stages an OpenRouter key without persisting it or activating a provider.
/// The caller owns the HTTP client, result, and any subsequent consent or persistence.
/// Configure the client to disable automatic redirects to protect exchange credentials.
/// </summary>
public sealed class OpenRouterOAuthStaging
{
    private readonly HttpClient client;
    private readonly Func<Uri, CancellationToken, Task> launchBrowser;
    private readonly TimeSpan timeout;

    public OpenRouterOAuthStaging(HttpClient client, Func<Uri, CancellationToken, Task>? launchBrowser = null,
        TimeSpan? timeout = null)
    {
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        this.launchBrowser = launchBrowser ?? LaunchBrowserAsync;
        this.timeout = timeout ?? TimeSpan.FromMinutes(10);
        if (this.timeout <= TimeSpan.Zero || this.timeout > TimeSpan.FromMinutes(10))
            throw new ArgumentOutOfRangeException(nameof(timeout));
    }

    public async Task<OpenRouterStagedKey> StageAsync(CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        var token = deadline.Token;
        token.ThrowIfCancellationRequested();
        for (var port = 1475; port <= 1494; port++)
        {
            token.ThrowIfCancellationRequested();
            var attempt = new OpenRouterLoginAttempt(port);
            using var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            try { listener.Start(); }
            catch (HttpListenerException) { continue; }
            await launchBrowser(attempt.AuthorizationUri, token).WaitAsync(token);
            token.ThrowIfCancellationRequested();
            var context = await listener.GetContextAsync().WaitAsync(token);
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
            try
            {
                var bytes = Encoding.UTF8.GetBytes(code is null
                    ? "Sign-in was not accepted. You may close this window."
                    : "Authorization received. Return to Scryer to finish connecting.");
                context.Response.ContentType = "text/plain; charset=utf-8";
                context.Response.Headers["Cache-Control"] = "no-store";
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes, token);
            }
            finally { context.Response.Close(); }
            if (code is null) throw new InvalidOperationException("Authorization was not accepted.");
            token.ThrowIfCancellationRequested();
            var key = await OpenRouterLogin.ExchangeAsync(client, attempt, code, token).WaitAsync(token);
            token.ThrowIfCancellationRequested();
            return new OpenRouterStagedKey(key);
        }
        token.ThrowIfCancellationRequested();
        throw new InvalidOperationException("No local sign-in port was available.");
    }

    private static Task LaunchBrowserAsync(Uri uri, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        return Task.CompletedTask;
    }
}
