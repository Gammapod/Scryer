using System.Net;
using System.Text;

namespace Scryer;

// Unwired, single-use listener. It must be started before opening the browser.
public sealed class ChatGptCallbackListener : IDisposable
{
    private readonly HttpListener listener;
    private readonly string? existingClientId;
    private int used;
    public ChatGptAuthorizationAttempt Attempt { get; }

    private ChatGptCallbackListener(HttpListener listener, ChatGptAuthorizationAttempt attempt, string? existingClientId)
    {
        this.listener = listener;
        Attempt = attempt;
        this.existingClientId = existingClientId;
    }

    public static ChatGptCallbackListener Start(string hostId, int port, string? clientId = null, string? idTokenHint = null)
    {
        var attempt = clientId is null ? ChatGptAuthorization.Start(hostId, port) :
            ChatGptAuthorization.StartReturning(hostId, port, clientId, idTokenHint);
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        try
        {
            listener.Start();
            return new(listener, attempt, clientId);
        }
        catch
        {
            listener.Close();
            throw;
        }
    }

    public async Task<ChatGptRegistrationCallback> WaitAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref used, 1) != 0)
            throw new InvalidOperationException("The ChatGPT sign-in attempt has already been used.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        try
        {
            var context = await listener.GetContextAsync().WaitAsync(deadline.Token);
            ChatGptRegistrationCallback? result = null;
            try
            {
                var url = context.Request.Url;
                if (context.Request.HttpMethod != "GET" || url is null ||
                    url.OriginalString.Length > 16384 ||
                    url.GetLeftPart(UriPartial.Path) != Attempt.RedirectUri ||
                    url.UserInfo.Length != 0 || url.Fragment.Length != 0)
                    throw new InvalidOperationException("ChatGPT authorization callback is invalid.");
                result = ChatGptAuthorization.ValidateCallback(Attempt.State, url.Query, existingClientId);
                context.Response.StatusCode = 200;
            }
            catch (InvalidOperationException)
            {
                context.Response.StatusCode = 400;
            }
            var message = result is null ? "Sign-in could not be completed. You may close this window." :
                "Sign-in callback received. You may close this window.";
            var bytes = Encoding.UTF8.GetBytes(message);
            context.Response.ContentType = "text/plain; charset=utf-8";
            context.Response.Headers["Cache-Control"] = "no-store";
            context.Response.ContentLength64 = bytes.Length;
            try { await context.Response.OutputStream.WriteAsync(bytes, deadline.Token); }
            finally { context.Response.Close(); }
            return result ?? throw new InvalidOperationException("ChatGPT authorization callback was rejected.");
        }
        finally { listener.Stop(); }
    }

    public void Dispose() => listener.Close();
}
