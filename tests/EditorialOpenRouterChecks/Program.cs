using System.Net;
using System.Text;
using System.Text.Json;
using Scryer.Editorial;

const string Selection = """{"handles":["e1"],"is_followup":false,"hypothetical":null}""";
const string Answer = """{"text":"Bounded factual answer.","citations":["e1"],"sufficient":true,"interpretation":false}""";
const string Creative = """{"text":"Labeled creative response.","citations":["e1"]}""";
var request = new EditorialRequest("fixture question", [], [], [new("e1", "Fixture", "", "A distinct source observation.")]);
var policy = new EditorialPolicy();
var wire = EditorialJsonProtocol.CreateRequest(EditorialStage.Augury, request, policy);
var count = 0;
void Assert(bool ok) { if (!ok) throw new Exception("Assertion failed."); }
async Task Reject(Func<Task> action, EditorialFailure failure)
{
    try { await action(); }
    catch (EditorialException e) when (e.Failure == failure)
    {
        Assert(e.InnerException is null && !e.ToString().Contains("SECRET") && !e.ToString().Contains("fixture-key"));
        return;
    }
    throw new Exception($"Expected {failure}.");
}
async Task Test(string name, Func<Task> check) { await check(); count++; Console.WriteLine($"PASS {name}"); }
string Envelope(string content)
{
    var split = content.Length / 2;
    var first = JsonSerializer.Serialize(new { choices = new[] { new { index = 0, finish_reason = (string?)null, delta = new { content = content[..split] } } } });
    var second = JsonSerializer.Serialize(new { choices = new[] { new { index = 0, finish_reason = (string?)null, delta = new { content = content[split..] } } } });
    var end = JsonSerializer.Serialize(new { choices = new[] { new { index = 0, finish_reason = "stop", delta = new { } } } });
    return $"data: {first}\n\ndata: {second}\n\ndata: {end}\n\ndata: [DONE]\n\n";
}
HttpResponseMessage Response(string json, HttpStatusCode code = HttpStatusCode.OK) =>
    new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

await Test("OPENROUTER optional streaming usage and empty choices", async () =>
{
    var previous = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_USAGE");
    Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", "1");
    try
    {
        foreach (var metadata in new[]
        {
            """{"prompt_tokens":12,"completion_tokens":3,"prompt_tokens_details":{"cached_tokens":4},"completion_tokens_details":{"reasoning_tokens":2},"cost":0.125}""",
            """{"prompt_tokens":-1,"completion_tokens":"SECRET","prompt_tokens_details":[],"completion_tokens_details":{"reasoning_tokens":1.5},"cost":-1}""",
            "null"
        })
        {
            var scope = EditorialUsage.Begin(1, 1, EditorialStage.Augury, System.Diagnostics.Stopwatch.GetTimestamp())!;
            var body = Envelope(Selection).Replace("data: [DONE]", "data: {\"choices\":[],\"usage\":" + metadata + "}\n\ndata: [DONE]");
            using var handler = new Handler((_, _) => Task.FromResult(Response(body)));
            using var client = new HttpClient(handler);
            var result = await new OpenRouterEditorialProvider(client, "fixture-key", "fixture/model").GenerateAsync(wire, default);
            Assert(result == Selection && handler.Calls == 1);
            if (metadata.StartsWith("{\"prompt_tokens\":12"))
                Assert(scope.Input == 12 && scope.Output == 3 && scope.Cached == 4 && scope.Reasoning == 2 && scope.Cost == 0.125m);
            else Assert(scope.Input is null && scope.Output is null && scope.Cached is null && scope.Reasoning is null && scope.Cost is null);
            EditorialUsage.End(scope, StageStatus.Succeeded);
        }
    }
    finally { Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", previous); }
});

await Test("OPENROUTER usage remains optional on failure and cancellation", async () =>
{
    var previous = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_USAGE");
    Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", "1");
    try
    {
        var scope = EditorialUsage.Begin(1, 1, EditorialStage.Augury, System.Diagnostics.Stopwatch.GetTimestamp())!;
        using var handler = new Handler((_, _) => Task.FromResult(Response(
            "data: {\"choices\":[],\"usage\":{\"prompt_tokens\":7}}\n\ndata: {\"error\":{}}\n\n")));
        using var client = new HttpClient(handler);
        await Reject(() => new OpenRouterEditorialProvider(client, "fixture-key", "fixture/model").GenerateAsync(wire, default), EditorialFailure.Provider);
        Assert(scope.Input == 7 && scope.Output is null && handler.Calls == 1);
        EditorialUsage.End(scope, StageStatus.Failed);
        scope = EditorialUsage.Begin(1, 2, EditorialStage.Augury, System.Diagnostics.Stopwatch.GetTimestamp())!;
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        try { await new OpenRouterEditorialProvider(client, "fixture-key", "fixture/model").GenerateAsync(wire, cts.Token); throw new Exception("Expected cancellation."); }
        catch (OperationCanceledException) { }
        Assert(scope.Input is null && handler.Calls == 1);
        EditorialUsage.End(scope, StageStatus.Cancelled);
    }
    finally { Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", previous); }
});

await Test("OPENROUTER exact model schema endpoint and no fallback", async () =>
{
    using var handler = new Handler(async (message, token) =>
    {
        Assert(message.Method == HttpMethod.Post && message.RequestUri!.AbsoluteUri == "https://openrouter.ai/api/v1/chat/completions");
        Assert(message.Headers.Authorization?.Scheme == "Bearer" && message.Headers.Authorization.Parameter == "fixture-key");
        using var doc = JsonDocument.Parse(await message.Content!.ReadAsStringAsync(token));
        var root = doc.RootElement;
        Assert(root.GetProperty("model").GetString() == "fixture/exact-model");
        Assert(!root.GetProperty("provider").GetProperty("allow_fallbacks").GetBoolean());
        Assert(root.GetProperty("provider").GetProperty("require_parameters").GetBoolean());
        Assert(root.GetProperty("stream").GetBoolean() && root.GetProperty("n").GetInt32() == 1);
        Assert(root.GetProperty("messages")[0].GetProperty("content").GetString() == wire.Instructions);
        Assert(root.GetProperty("messages")[1].GetProperty("content").GetString() == wire.InputJson);
        var schema = root.GetProperty("response_format").GetProperty("json_schema");
        Assert(schema.GetProperty("strict").GetBoolean() && schema.GetProperty("schema").GetProperty("required").GetArrayLength() == 3);
        Assert(!root.TryGetProperty("tools", out _) && !root.TryGetProperty("models", out _));
        return Response(Envelope(Selection));
    });
    using var client = new HttpClient(handler);
    var provider = new OpenRouterEditorialProvider(client, "fixture-key", "fixture/exact-model");
    var guard = new EditorialGuardedGeneration(() => provider, () => { });
    var result = await guard.SelectAsync(request, default);
    Assert(result.Handles.SequenceEqual(["e1"]) && result.Hypothetical == Judgment.Unknown && handler.Calls == 1);
});
await Test("OPENROUTER all generated stages use protocol validation", async () =>
{
    foreach (var stage in new[] { EditorialStage.Scry, EditorialStage.Apocrypha, EditorialStage.Speculate })
    {
        using var handler = new Handler((_, _) => Task.FromResult(Response(Envelope(stage == EditorialStage.Scry ? Answer : Creative))));
        using var client = new HttpClient(handler);
        var provider = new OpenRouterEditorialProvider(client, "fixture-key", "fixture/exact-model");
        var guard = new EditorialGuardedGeneration(() => provider, () => { });
        var result = await guard.ComposeAsync(stage, request, default);
        Assert(result.Citations.SequenceEqual(["e1"]) && handler.Calls == 1);
    }
    using var bad = new Handler((_, _) => Task.FromResult(Response(Envelope(Selection.Replace("e1", "invented")))));
    using var badClient = new HttpClient(bad);
    var badProvider = new OpenRouterEditorialProvider(badClient, "fixture-key", "fixture/exact-model");
    await Reject(() => new EditorialGuardedGeneration(() => badProvider, () => { }).SelectAsync(request, default),
        EditorialFailure.InvalidProposal);
});
await Test("OPENROUTER structured deltas project only answer fragments before validation", async () =>
{
    using var handler = new Handler((_, _) => Task.FromResult(Response(Envelope(Answer))));
    using var client = new HttpClient(handler);
    var provider = new OpenRouterEditorialProvider(client, "fixture-key", "fixture/exact-model");
    var updates = new List<string>();
    var result = await new EditorialGuardedGeneration(() => provider, () => { })
        .ComposeIncrementallyAsync(EditorialStage.Scry, request, updates.Add, default);
    Assert(string.Concat(updates) == "Bounded factual answer." && updates.Count > 0);
    Assert(result.Text == "Bounded factual answer." && result.Citations.SequenceEqual(["e1"]));
    using var invalid = new Handler((_, _) => Task.FromResult(Response(Envelope(Answer.Replace("\"e1\"", "\"invented\"")))));
    using var invalidClient = new HttpClient(invalid);
    var invalidProvider = new OpenRouterEditorialProvider(invalidClient, "fixture-key", "fixture/exact-model");
    await Reject(() => new EditorialGuardedGeneration(() => invalidProvider, () => { })
        .ComposeIncrementallyAsync(EditorialStage.Scry, request, _ => { }, default), EditorialFailure.InvalidProposal);
});
await Test("OPENROUTER bounded HTTP error diagnostics omit response text and never retry", async () =>
{
    foreach (var code in new[] { HttpStatusCode.BadRequest, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests, HttpStatusCode.ServiceUnavailable })
    {
        var errorJson = code == HttpStatusCode.BadRequest
            ? """{"error":{"message":"Invalid schema: 'uniqueItems' is not permitted.","type":"invalid_request_error","code":"invalid_json_schema"}}"""
            : """{"error":{"message":"SECRET provider error","type":"server_error","code":"server_error"}}""";
        using var handler = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(code)
            { Content = new StringContent(errorJson, Encoding.UTF8, "application/json") }));
        using var client = new HttpClient(handler);
        try
        {
            await new OpenRouterEditorialProvider(client, "fixture-key", "fixture/exact-model").GenerateAsync(wire, default);
            throw new Exception("Expected sanitized provider failure.");
        }
        catch (EditorialException e)
        {
            var expected = code == HttpStatusCode.BadRequest
                    ? "openrouter_http_400_schema_uniqueitems"
                    : $"openrouter_http_{(int)code}_server_error";
            if (e.Failure != EditorialFailure.Provider || e.DiagnosticCode != expected ||
                e.ToString().Contains("SECRET provider error"))
                throw new Exception($"Unexpected safe diagnostic {e.Failure}/{e.DiagnosticCode}; expected {expected}.");
        }
        Assert(handler.Calls == 1);
    }
});
await Test("OPENROUTER rejects incomplete ambiguous and unsafe envelopes", async () =>
{
    var cases = new (string Json, EditorialFailure Failure)[]
    {
        ("{", EditorialFailure.InvalidProposal),
        ("""{"choices":[]}""", EditorialFailure.InvalidProposal),
        ("""{"choices":[],"choices":[]}""", EditorialFailure.InvalidProposal),
        (Envelope(Selection).Replace("\"stop\"", "\"length\""), EditorialFailure.InvalidProposal),
        (Envelope(Selection).Replace("\"stop\"", "\"content_filter\""), EditorialFailure.Safety),
        ("""{"choices":[{"finish_reason":null,"delta":{"refusal":"SECRET refusal"}}]}""", EditorialFailure.Safety),
        ("""{"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"x","content":"y"}}]}""", EditorialFailure.InvalidProposal),
        ("""{"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"x","tool_calls":[{}]}}]}""", EditorialFailure.InvalidProposal),
        ("""{"choices":[{"finish_reason":"stop","message":{"role":"user","content":"x"}}]}""", EditorialFailure.InvalidProposal),
        ("""{"choices":[{"message":{"role":"assistant","content":"x"}}]}""", EditorialFailure.InvalidProposal),
        ("""{"choices":[{"finish_reason":"stop","message":{"role":"assistant","content":[]}}]}""", EditorialFailure.InvalidProposal),
        ("""{"error":{"message":"SECRET provider failure"}}""", EditorialFailure.Provider),
        ("""{"choices":[{},{}]}""", EditorialFailure.InvalidProposal)
    };
    foreach (var (json, failure) in cases)
    {
        var sse = json.StartsWith("data:", StringComparison.Ordinal) ? json : $"data: {json}\n\n";
        using var handler = new Handler((_, _) => Task.FromResult(Response(sse)));
        using var client = new HttpClient(handler);
        await Reject(() => new OpenRouterEditorialProvider(client, "fixture-key", "fixture/exact-model").GenerateAsync(wire, default), failure);
        Assert(handler.Calls == 1);
    }
});
await Test("OPENROUTER bounds declared and streamed response bodies", async () =>
{
    foreach (var declared in new[] { false, true })
    {
        var stream = new ObservedStream(new byte[OpenRouterEditorialProvider.MaxResponseBytes + 20]);
        var content = new StreamContent(stream);
        if (declared) content.Headers.ContentLength = OpenRouterEditorialProvider.MaxResponseBytes + 20;
        using var handler = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content }));
        using var client = new HttpClient(handler);
        await Reject(() => new OpenRouterEditorialProvider(client, "fixture-key", "fixture/exact-model").GenerateAsync(wire, default),
            EditorialFailure.InvalidProposal);
        Assert(stream.Disposed && stream.ReadBytes <= OpenRouterEditorialProvider.MaxResponseBytes + 1 &&
            (!declared || stream.ReadBytes == 0));
    }
    using var oversized = new Handler((_, _) => Task.FromResult(Response(Envelope(new string('x', EditorialJsonProtocol.MaxResponseJsonCharacters + 1)))));
    using var oversizedClient = new HttpClient(oversized);
    await Reject(() => new OpenRouterEditorialProvider(oversizedClient, "fixture-key", "fixture/exact-model").GenerateAsync(wire, default),
        EditorialFailure.InvalidProposal);
});
await Test("OPENROUTER cancellation and transport errors stay sanitized", async () =>
{
    using var cancel = new CancellationTokenSource();
    using var handler = new Handler((_, token) =>
    {
        cancel.Cancel();
        token.ThrowIfCancellationRequested();
        throw new Exception("Unexpected uncancelled transport.");
    });
    using var client = new HttpClient(handler);
    var provider = new OpenRouterEditorialProvider(client, "fixture-key", "fixture/exact-model");
    for (var i = 0; i < 2; i++)
    {
        try { await provider.GenerateAsync(wire, cancel.Token); throw new Exception("Expected cancellation."); }
        catch (OperationCanceledException e) { Assert(e.CancellationToken == cancel.Token && e.InnerException is null); }
    }
    Assert(handler.Calls == 1);
    foreach (var timeout in new[] { false, true })
    {
        using var faulty = new Handler((_, _) => Task.FromException<HttpResponseMessage>(timeout
            ? new TaskCanceledException("SECRET timeout") : new HttpRequestException("SECRET transport")));
        using var faultyClient = new HttpClient(faulty);
        await Reject(() => new OpenRouterEditorialProvider(faultyClient, "fixture-key", "fixture/exact-model").GenerateAsync(wire, default),
            EditorialFailure.Provider);
        Assert(faulty.Calls == 1);
    }
});
await Test("OPENROUTER invalid configuration and wire never send HTTP", async () =>
{
    using var handler = new Handler((_, _) => throw new Exception("Must not send."));
    using var client = new HttpClient(handler);
    foreach (var (key, model) in new[] { ("", "fixture/model"), ("fixture-key", ""), ("bad\nkey", "fixture/model") })
    {
        try { _ = new OpenRouterEditorialProvider(client, key, model); throw new Exception("Expected invalid configuration."); }
        catch (ArgumentException) { }
    }
    var provider = new OpenRouterEditorialProvider(client, "fixture-key", "fixture/model");
    await Reject(() => provider.GenerateAsync(wire with { InputJson = "{" }, default), EditorialFailure.InvalidProposal);
    await Reject(() => provider.GenerateAsync(wire with { ResponseSchemaJson = "[]" }, default), EditorialFailure.InvalidProposal);
    await Reject(() => provider.GenerateAsync(wire with { InputJson = new string('x', EditorialJsonProtocol.MaxRequestJsonCharacters + 1) }, default),
        EditorialFailure.ContextBudget);
    Assert(handler.Calls == 0);
});
Console.WriteLine($"{count} editorial OpenRouter checks passed.");

sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
{
    public int Calls;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        return send(request, cancellationToken);
    }
}
sealed class ObservedStream(byte[] bytes) : MemoryStream(bytes)
{
    public int ReadBytes;
    public bool Disposed;
    public override bool CanSeek => false;
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await base.ReadAsync(buffer, cancellationToken);
        ReadBytes += read;
        return read;
    }
    protected override void Dispose(bool disposing) { Disposed = true; base.Dispose(disposing); }
}
