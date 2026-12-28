using System.Net;
using System.Text;
using System.Text.Json;
using Scryer.Editorial;

const string Selection = """{"handles":["e1"],"is_followup":true,"hypothetical":null}""";
const string Answer = """{"text":"Bounded factual answer.","citations":["e1"],"sufficient":true,"interpretation":false}""";
var request = new EditorialRequest("fixture question", [], [], [new("e1", "Fixture", "", "Distinct synthetic observation.")]);
var wire = EditorialJsonProtocol.CreateRequest(EditorialStage.Augury, request, new EditorialPolicy());
var count = 0;
void Assert(bool condition) { if (!condition) throw new Exception("Assertion failed."); }
async Task Reject(Func<Task> action, EditorialFailure failure)
{
    try { await action(); }
    catch (EditorialException e) when (e.Failure == failure)
    {
        Assert(e.InnerException is null && !e.ToString().Contains("SECRET") && !e.ToString().Contains("synthetic-access-token"));
        return;
    }
    throw new Exception($"Expected {failure}.");
}
async Task Test(string name, Func<Task> check) { await check(); count++; Console.WriteLine($"PASS {name}"); }
string Event(object value) => $"data: {JsonSerializer.Serialize(value)}\n\n";
string EventJson(string json) => $"data: {json}\n\n";
string Stream(string content, string terminal = "response.completed") =>
    Event(new { type = "response.output_text.delta", delta = content }) + Event(new { type = terminal });
HttpResponseMessage StreamResponse(string content) =>
    new(HttpStatusCode.OK) { Content = new StringContent(content, Encoding.UTF8, "text/event-stream") };

await Test("CHATGPT optional streaming usage is bounded and nonintrusive", async () =>
{
    var previous = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_USAGE");
    Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", "1");
    try
    {
        foreach (var metadata in new[]
        {
            """{"input_tokens":12,"output_tokens":3,"input_tokens_details":{"cached_tokens":4},"output_tokens_details":{"reasoning_tokens":2}}""",
            """{"input_tokens":-1,"output_tokens":"SECRET","input_tokens_details":[],"output_tokens_details":{"reasoning_tokens":1.5}}""",
            "null"
        })
        {
            var scope = EditorialUsage.Begin(1, 1, EditorialStage.Augury, System.Diagnostics.Stopwatch.GetTimestamp())!;
            var body = Event(new { type = "response.output_text.delta", delta = Selection }) +
                EventJson("""{"type":"response.completed","response":{"usage":""" + metadata + "}}");
            using var handler = new Handler((_, _) => Task.FromResult(StreamResponse(body)));
            using var client = new HttpClient(handler);
            var result = await new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model").GenerateAsync(wire, default);
            Assert(result == Selection && handler.Calls == 1);
            if (metadata.StartsWith("{\"input_tokens\":12"))
                Assert(scope.Input == 12 && scope.Output == 3 && scope.Cached == 4 && scope.Reasoning == 2);
            else Assert(scope.Input is null && scope.Output is null && scope.Cached is null && scope.Reasoning is null);
            EditorialUsage.End(scope, StageStatus.Succeeded);
        }
    }
    finally { Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", previous); }
});

await Test("CHATGPT usage remains unknown on failure and cancellation", async () =>
{
    var previous = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_USAGE");
    Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", "1");
    try
    {
        var scope = EditorialUsage.Begin(1, 1, EditorialStage.Augury, System.Diagnostics.Stopwatch.GetTimestamp())!;
        using var handler = new Handler((_, _) => Task.FromResult(StreamResponse(Event(new { type = "response.failed" }))));
        using var client = new HttpClient(handler);
        await Reject(() => new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model").GenerateAsync(wire, default), EditorialFailure.Provider);
        Assert(scope.Input is null && scope.Output is null && handler.Calls == 1);
        EditorialUsage.End(scope, StageStatus.Failed);
        scope = EditorialUsage.Begin(1, 2, EditorialStage.Augury, System.Diagnostics.Stopwatch.GetTimestamp())!;
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        try { await new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model").GenerateAsync(wire, cts.Token); throw new Exception("Expected cancellation."); }
        catch (OperationCanceledException) { }
        Assert(scope.Input is null && handler.Calls == 1);
        EditorialUsage.End(scope, StageStatus.Cancelled);
    }
    finally { Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_USAGE", previous); }
});

await Test("CHATGPT exact Responses API model uses buffered streaming and no storage", async () =>
{
    using var handler = new Handler(async (message, token) =>
    {
        Assert(message.Method == HttpMethod.Post && message.RequestUri!.AbsoluteUri == "https://api.openai.com/v1/responses");
        Assert(message.Headers.Authorization?.Scheme == "Bearer" &&
            message.Headers.Authorization.Parameter == "synthetic-access-token");
        using var doc = JsonDocument.Parse(await message.Content!.ReadAsStringAsync(token));
        var root = doc.RootElement;
        Assert(root.GetProperty("model").GetString() == "fixture/exact-chatgpt-model");
        Assert(root.GetProperty("store").ValueKind == JsonValueKind.False &&
            root.GetProperty("stream").ValueKind == JsonValueKind.True);
        Assert(!root.TryGetProperty("max_output_tokens", out _));
        Assert(root.GetProperty("instructions").GetString() == wire.Instructions);
        Assert(root.GetProperty("input")[0].GetProperty("content").GetString() == wire.InputJson);
        var format = root.GetProperty("text").GetProperty("format");
        Assert(format.GetProperty("type").GetString() == "json_schema" &&
            format.GetProperty("strict").GetBoolean() && format.GetProperty("schema").GetProperty("required").GetArrayLength() == 3);
        Assert(!root.TryGetProperty("tools", out _) && !root.TryGetProperty("previous_response_id", out _));
        return StreamResponse(Stream(Selection));
    });
    using var client = new HttpClient(handler);
    var provider = new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/exact-chatgpt-model");
    var result = await new EditorialGuardedGeneration(() => provider, () => { }).SelectAsync(request, default);
    Assert(result.FollowUp == Judgment.True && result.Hypothetical == Judgment.Unknown && handler.Calls == 1);
});
await Test("CHATGPT stages parse through shared protocol", async () =>
{
    foreach (var stage in new[] { EditorialStage.Scry, EditorialStage.Apocrypha, EditorialStage.Speculate })
    {
        var text = stage == EditorialStage.Scry ? Answer :
            """{"text":"Labeled creative response.","citations":["e1"]}""";
        using var handler = new Handler((_, _) => Task.FromResult(StreamResponse(Stream(text))));
        using var client = new HttpClient(handler);
        var provider = new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model");
        var response = await new EditorialGuardedGeneration(() => provider, () => { }).ComposeAsync(stage, request, default);
        Assert(response.Citations.SequenceEqual(["e1"]) && handler.Calls == 1);
    }
});
await Test("CHATGPT structured deltas project only answer fragments before validation", async () =>
{
    var split = Answer.Length / 2;
    using var handler = new Handler((_, _) => Task.FromResult(StreamResponse(
        Event(new { type = "response.output_text.delta", delta = Answer[..split] })
        + Event(new { type = "response.output_text.delta", delta = Answer[split..] })
        + Event(new { type = "response.completed" }))));
    using var client = new HttpClient(handler);
    var provider = new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model");
    var updates = new List<string>();
    var result = await new EditorialGuardedGeneration(() => provider, () => { })
        .ComposeIncrementallyAsync(EditorialStage.Scry, request, updates.Add, default);
    Assert(string.Concat(updates) == "Bounded factual answer." && updates.Count > 0);
    Assert(result.Text == "Bounded factual answer." && result.Citations.SequenceEqual(["e1"]));
});
await Test("CHATGPT rejects malformed, refusal, tool and incomplete stream events", async () =>
{
    var cases = new (string Json, EditorialFailure Failure)[]
    {
        (Event(new { type = "response.output_text.delta", delta = "{" }) + Event(new { type = "response.completed" }), EditorialFailure.InvalidProposal),
        (Stream("""{"handles":["e1"],"handles":["e1"],"is_followup":true,"hypothetical":null}"""), EditorialFailure.InvalidProposal),
        (Event(new { type = "response.output_text.delta", delta = Selection }), EditorialFailure.Provider),
        (Event(new { type = "response.incomplete" }), EditorialFailure.Provider),
        (Event(new { type = "response.failed" }), EditorialFailure.Provider),
        (Event(new { type = "response.refusal.delta", delta = "SECRET refusal" }) + Event(new { type = "response.completed" }), EditorialFailure.Safety),
        (EventJson("""{"type":"response.completed","response":{"output":[{"content":[{"type":"refusal","refusal":"SECRET refusal"}]}]}}"""), EditorialFailure.Safety),
        (Event(new { type = "response.output_item.added", item = new { type = "function_call" } }) + Event(new { type = "response.completed" }), EditorialFailure.InvalidProposal)
    };
    var caseIndex = 0;
    foreach (var (json, failure) in cases)
    {
        caseIndex++;
        using var handler = new Handler((_, _) => Task.FromResult(StreamResponse(json)));
        using var client = new HttpClient(handler);
        var provider = new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model");
        try
        {
            await Reject(() => new EditorialGuardedGeneration(
                () => provider, () => { })
                .SelectAsync(request, default), failure);
        }
        catch (EditorialException error)
        {
            throw new Exception($"Stream case {caseIndex}: expected {failure}; got {error.Failure}/{error.DiagnosticCode}.");
        }
        Assert(handler.Calls == 1);
    }
});
await Test("CHATGPT bounded HTTP error diagnostics omit response text and never retry", async () =>
{
    foreach (var code in new[] { HttpStatusCode.BadRequest, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests, HttpStatusCode.ServiceUnavailable })
    {
        var errorJson = code == HttpStatusCode.BadRequest
            ? """{"error":{"message":"Invalid schema: 'uniqueItems' is not permitted.","type":"invalid_request_error","code":"invalid_json_schema"}}"""
            : """{"error":{"message":"SECRET provider error","type":"server_error","code":"server_error"}}""";
        var stream = new ObservedStream(Encoding.UTF8.GetBytes(errorJson));
        using var handler = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(code) { Content = new StreamContent(stream) }));
        using var client = new HttpClient(handler);
        try
        {
            await new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model").GenerateAsync(wire, default);
            throw new Exception("Expected sanitized provider failure.");
        }
        catch (EditorialException e)
        {
            var expected = code == HttpStatusCode.BadRequest
                ? "chatgpt_http_400_schema_uniqueitems"
                : $"chatgpt_http_{(int)code}_server_error";
            if (e.Failure != EditorialFailure.Provider || e.DiagnosticCode != expected ||
                e.ToString().Contains("SECRET provider error"))
                throw new Exception($"Unexpected safe diagnostic {e.Failure}/{e.DiagnosticCode}; expected {expected}.");
        }
        Assert(handler.Calls == 1 && stream.ReadBytes <= 16_385 && stream.Disposed);
    }
});
await Test("CHATGPT unknown HTTP error envelopes classify safely and preserve a validated request reference", async () =>
{
    const string responseText = """{"error":{"message":"SECRET rejected schema detail","type":"invalid_request_error","code":"unrecognized_provider_code","param":"text.format.schema"}}""";
    using var handler = new Handler((_, _) =>
    {
        var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
            { Content = new StringContent(responseText, Encoding.UTF8, "application/json") };
        response.Headers.TryAddWithoutValidation("openai-request-id", "req_fixture-123456");
        return Task.FromResult(response);
    });
    using var client = new HttpClient(handler);
    try
    {
        await new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model").GenerateAsync(wire, default);
        throw new Exception("Expected sanitized provider failure.");
    }
    catch (EditorialException e)
    {
        Assert(e.DiagnosticCode == "chatgpt_http_400_schema_parameter");
        Assert(e.DiagnosticReference == "req_fixture-123456");
        Assert(!e.ToString().Contains("SECRET") && !e.ToString().Contains("text.format.schema"));
    }
    Assert(handler.Calls == 1);
});
await Test("CHATGPT unrecognized and non-JSON errors are categorized without exposing arbitrary fields", async () =>
{
    foreach (var (body, expected) in new[]
    {
        ("""{"error":{"message":"SECRET account value","type":"other_error","code":"private_provider_code"}}""",
            "chatgpt_http_400_unrecognized_api_error"),
        ("upstream proxy diagnostic SECRET", "chatgpt_http_400_error_non_json")
    })
    {
        using var handler = new Handler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.BadRequest)
                { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            response.Headers.TryAddWithoutValidation("openai-request-id", "not-a-request-id SECRET");
            return Task.FromResult(response);
        });
        using var client = new HttpClient(handler);
        try
        {
            await new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model").GenerateAsync(wire, default);
            throw new Exception("Expected sanitized provider failure.");
        }
        catch (EditorialException e)
        {
            Assert(e.DiagnosticCode == expected && e.DiagnosticReference is null);
            Assert(!e.ToString().Contains("SECRET") && !e.ToString().Contains("private_provider_code"));
        }
    }
});
await Test("CHATGPT unexpected error-envelope shapes receive fixed structural categories", async () =>
{
    foreach (var (body, expected) in new[]
    {
        ("[]", "chatgpt_http_400_error_root_not_object"),
        ("""{"detail":"SECRET body"}""", "chatgpt_http_400_error_missing_field"),
        ("""{"error":"SECRET body"}""", "chatgpt_http_400_error_field_not_object"),
        ("""{"error":{"code":"one","code":"SECRET"}}""", "chatgpt_http_400_error_duplicate_fields")
    })
    {
        using var handler = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
            { Content = new StringContent(body, Encoding.UTF8, "application/json") }));
        using var client = new HttpClient(handler);
        try
        {
            await new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model").GenerateAsync(wire, default);
            throw new Exception("Expected sanitized provider failure.");
        }
        catch (EditorialException e)
        {
            Assert(e.DiagnosticCode == expected && e.DiagnosticReference is null);
            Assert(!e.ToString().Contains("SECRET"));
        }
    }
});
await Test("CHATGPT response bytes and structured content are bounded", async () =>
{
    var stream = new ObservedStream(new byte[ChatGptEditorialProvider.MaxResponseBytes + 10]);
    using var handler = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) }));
    using var client = new HttpClient(handler);
    await Reject(() => new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model").GenerateAsync(wire, default),
        EditorialFailure.InvalidProposal);
    Assert(stream.ReadBytes <= ChatGptEditorialProvider.MaxResponseBytes + 1 && stream.Disposed);
    using var oversized = new Handler((_, _) => Task.FromResult(StreamResponse(
        Stream(new string('x', EditorialJsonProtocol.MaxResponseJsonCharacters + 1)))));
    using var oversizedClient = new HttpClient(oversized);
    await Reject(() => new ChatGptEditorialProvider(oversizedClient, "synthetic-access-token", "fixture/model").GenerateAsync(wire, default),
        EditorialFailure.InvalidProposal);
});
await Test("CHATGPT cancellation timeout and transport failures are sanitized", async () =>
{
    using var cancel = new CancellationTokenSource();
    using var cancelling = new Handler((_, token) =>
    {
        cancel.Cancel();
        token.ThrowIfCancellationRequested();
        throw new Exception("unexpected");
    });
    using var cancellingClient = new HttpClient(cancelling);
    try
    {
        await new ChatGptEditorialProvider(cancellingClient, "synthetic-access-token", "fixture/model").GenerateAsync(wire, cancel.Token);
        throw new Exception("Expected cancellation.");
    }
    catch (OperationCanceledException e) { Assert(e.CancellationToken == cancel.Token && e.InnerException is null); }
    Assert(cancelling.Calls == 1);
    foreach (var error in new Exception[] { new HttpRequestException("SECRET transport"), new TaskCanceledException("SECRET timeout") })
    {
        using var handler = new Handler((_, _) => Task.FromException<HttpResponseMessage>(error));
        using var client = new HttpClient(handler);
        await Reject(() => new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model").GenerateAsync(wire, default),
            EditorialFailure.Provider);
        Assert(handler.Calls == 1);
    }
});
await Test("CHATGPT invalid config and invalid request never send", async () =>
{
    using var handler = new Handler((_, _) => throw new Exception("Must not send."));
    using var client = new HttpClient(handler);
    foreach (var (token, model) in new[] { ("", "fixture/model"), ("synthetic-access-token", ""), ("bad\ntoken", "fixture/model") })
    {
        try { _ = new ChatGptEditorialProvider(client, token, model); throw new Exception("Expected invalid config."); }
        catch (ArgumentException) { }
    }
    var provider = new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model");
    await Reject(() => provider.GenerateAsync(wire with { InputJson = "{" }, default), EditorialFailure.InvalidProposal);
    await Reject(() => provider.GenerateAsync(wire with { InputJson = new string('x', EditorialJsonProtocol.MaxRequestJsonCharacters + 1) }, default),
        EditorialFailure.ContextBudget);
    Assert(handler.Calls == 0);
});
Console.WriteLine($"{count} editorial ChatGPT checks passed.");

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
