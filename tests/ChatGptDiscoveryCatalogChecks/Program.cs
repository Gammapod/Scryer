using System.Net;
using System.Text;
using Scryer;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}

static HttpClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
    => new(new Handler(send));
static HttpResponseMessage Response(string body, HttpStatusCode status = HttpStatusCode.OK)
    => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
static async Task<ModelDiscoveryResult> Run(string body, HttpStatusCode status = HttpStatusCode.OK)
{
    using var client = Client((_, _) => Task.FromResult(Response(body, status)));
    return await ChatGptDiscoveryCatalog.ListAsync(client, "synthetic-token", default);
}

using (var client = Client((request, _) =>
{
    Check(request.Method == HttpMethod.Get && request.RequestUri!.ToString() == "https://api.openai.com/v1/models" &&
        request.Headers.Authorization?.ToString() == "Bearer synthetic-token", "request");
    return Task.FromResult(Response("""{"models":[{"visibility":"list","slug":"model-1","display_name":"Model One"},{"visibility":"hidden"},{"visibility":"list","slug":"model-2","display_name":"Model Two"}]}"""));
}))
{
    var result = await ChatGptDiscoveryCatalog.ListAsync(client, "synthetic-token", default);
    Check(result.Status == ProviderOperationStatus.Succeeded && result.ResultsMayBeIncomplete &&
        result.Models.Select(m => m.Id).SequenceEqual(["model-1", "model-2"]), "visible models and order");
}

foreach (var body in new[] {
    "{}", """{"models":[{}]}""", """{"models":[{"visibility":"list","slug":"bad id","display_name":"Name"}]}""",
    """{"models":[{"visibility":"list","slug":"ok","display_name":"bad\nname"}]}""",
    """{"models":[{"visibility":"list","slug":"ok","display_name":"A"},{"visibility":"list","slug":"ok","display_name":"B"}]}""",
    """{"models":[{"visibility":"list","slug":"ok\u200b","display_name":"A"}]}""",
    "{\"models\":[" + string.Join(",", Enumerable.Repeat("{\"visibility\":\"hidden\"}", 1001)) + "]}",
    new string('x', 1024 * 1024 + 1)
})
{
    var result = await Run(body);
    Check(result.Status == ProviderOperationStatus.InvalidResponse && result.Models.Count == 0, "invalid input rejected");
}
Check((await Run("secret", HttpStatusCode.Unauthorized)).Status == ProviderOperationStatus.ProviderRejected, "rejection sanitized");
Check((await Run("secret", HttpStatusCode.Redirect)).Status == ProviderOperationStatus.NetworkFailure, "redirect not followed by adapter");
Check((await Run("secret", HttpStatusCode.InternalServerError)).Status == ProviderOperationStatus.NetworkFailure, "failure sanitized");

using (var client = Client(async (_, token) =>
{
    await Task.Delay(Timeout.InfiniteTimeSpan, token);
    return Response("");
}))
{
    using var cancel = new CancellationTokenSource();
    cancel.CancelAfter(20);
    Check((await ChatGptDiscoveryCatalog.ListAsync(client, "token", cancel.Token)).Status == ProviderOperationStatus.Canceled, "in-flight cancellation");
}
using (var client = Client(async (_, token) =>
{
    await Task.Delay(Timeout.InfiniteTimeSpan, token);
    return Response("");
}))
{
    client.Timeout = TimeSpan.FromMilliseconds(20);
    Check((await ChatGptDiscoveryCatalog.ListAsync(client, "token", default)).Status == ProviderOperationStatus.NetworkFailure, "timeout is not cancellation");
}

sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => send(request, cancellationToken);
}
