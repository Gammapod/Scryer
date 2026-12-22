using System.Net;
using System.Text;
using Scryer;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

static async Task ThrowsAsync<T>(Func<Task> action) where T : Exception
{
    try { await action(); }
    catch (T) { return; }
    throw new Exception($"Expected {typeof(T).Name}.");
}

static Uri Callback(Uri authorization, bool valid = true)
{
    var query = System.Web.HttpUtility.ParseQueryString(authorization.Query);
    return new Uri(query["callback_url"] + "?state=" +
        Uri.EscapeDataString(valid ? query["state"]! : "wrong") + "&code=synthetic-code");
}

using var browser = new HttpClient(new HttpClientHandler { UseProxy = false });
var handler = new FakeHandler();
using var exchange = new HttpClient(handler);
Task<HttpResponseMessage>? callback = null;
var firstPort = 0;
var stage = new OpenRouterOAuthStaging(exchange, (uri, _) =>
{
    var target = Callback(uri);
    if (firstPort == 0) firstPort = target.Port;
    else Check(firstPort == target.Port, "The original listener port was not released.");
    callback = browser.GetAsync(target);
    return Task.CompletedTask;
}, TimeSpan.FromSeconds(5));
using (var result = await stage.StageAsync())
{
    Check(result.Key == "synthetic-key", "Unexpected staged key.");
    Check((await callback!).StatusCode == HttpStatusCode.OK, "Callback rejected.");
    Check(handler.Count == 1 && handler.Body!.Contains("synthetic-code") &&
        handler.Body.Contains("code_verifier"), "Exchange was not performed correctly.");
    result.Dispose();
    await ThrowsAsync<ObjectDisposedException>(() => Task.FromResult(result.Key));
}

handler.Count = 0;
var rejected = new OpenRouterOAuthStaging(exchange, (uri, _) =>
{
    callback = browser.GetAsync(Callback(uri, false));
    return Task.CompletedTask;
}, TimeSpan.FromSeconds(5));
await ThrowsAsync<InvalidOperationException>(() => rejected.StageAsync());
Check((await callback!).StatusCode == HttpStatusCode.BadRequest && handler.Count == 0,
    "Invalid state reached exchange.");

using (var cancellation = new CancellationTokenSource())
{
    var waiting = new OpenRouterOAuthStaging(exchange, (_, _) =>
    {
        cancellation.Cancel();
        return Task.CompletedTask;
    }, TimeSpan.FromSeconds(5));
    await ThrowsAsync<OperationCanceledException>(() => waiting.StageAsync(cancellation.Token));
}

using (var cancellation = new CancellationTokenSource())
{
    handler.OnSend = () => cancellation.Cancel();
    var racing = new OpenRouterOAuthStaging(exchange, (uri, _) =>
    {
        callback = browser.GetAsync(Callback(uri));
        return Task.CompletedTask;
    }, TimeSpan.FromSeconds(5));
    await ThrowsAsync<OperationCanceledException>(() => racing.StageAsync(cancellation.Token));
    await callback!;
}
handler.OnSend = null;

var timed = new OpenRouterOAuthStaging(exchange, (_, _) => Task.CompletedTask, TimeSpan.FromMilliseconds(100));
await ThrowsAsync<OperationCanceledException>(() => timed.StageAsync());
var stuckLauncher = new OpenRouterOAuthStaging(exchange, (_, _) =>
    new TaskCompletionSource().Task, TimeSpan.FromMilliseconds(100));
await ThrowsAsync<OperationCanceledException>(() => stuckLauncher.StageAsync());

// A subsequent attempt can bind after cancellation and timeout.
using (var result = await stage.StageAsync())
    Check(result.Key == "synthetic-key", "Listener was not released.");
await callback!;
Console.WriteLine("OpenRouter staging offline checks passed.");

sealed class FakeHandler : HttpMessageHandler
{
    public int Count;
    public string? Body;
    public Action? OnSend;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Count++;
        Body = await request.Content!.ReadAsStringAsync(cancellationToken);
        OnSend?.Invoke();
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"key\":\"synthetic-key\"}", Encoding.UTF8, "application/json")
        };
    }
}
