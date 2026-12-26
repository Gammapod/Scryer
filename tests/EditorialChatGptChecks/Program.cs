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
string Envelope(string text, string status = "completed") => JsonSerializer.Serialize(new
{
    id = "resp_fixture", status, output = new[] { new
    {
        type = "message", role = "assistant", content = new[] { new { type = "output_text", text } }
    } }
});
HttpResponseMessage Response(string json, HttpStatusCode status = HttpStatusCode.OK) =>
    new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

await Test("CHATGPT exact Responses API model and nonstored nonstreaming request", async () =>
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
            root.GetProperty("stream").ValueKind == JsonValueKind.False);
        Assert(root.GetProperty("instructions").GetString() == wire.Instructions);
        Assert(root.GetProperty("input")[0].GetProperty("content").GetString() == wire.InputJson);
        var format = root.GetProperty("text").GetProperty("format");
        Assert(format.GetProperty("type").GetString() == "json_schema" &&
            format.GetProperty("strict").GetBoolean() && format.GetProperty("schema").GetProperty("required").GetArrayLength() == 3);
        Assert(!root.TryGetProperty("tools", out _) && !root.TryGetProperty("previous_response_id", out _));
        return Response(Envelope(Selection));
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
        using var handler = new Handler((_, _) => Task.FromResult(Response(Envelope(text))));
        using var client = new HttpClient(handler);
        var provider = new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model");
        var response = await new EditorialGuardedGeneration(() => provider, () => { }).ComposeAsync(stage, request, default);
        Assert(response.Citations.SequenceEqual(["e1"]) && handler.Calls == 1);
    }
});
await Test("CHATGPT rejects malformed duplicate refusal tool and incomplete envelopes", async () =>
{
    var cases = new (string Json, EditorialFailure Failure)[]
    {
        ("{", EditorialFailure.InvalidProposal),
        ("""{"output":[]}""", EditorialFailure.InvalidProposal),
        ("""{"status":"failed","output":[]}""", EditorialFailure.InvalidProposal),
        ("""{"status":"completed","output":[{"type":"function_call","role":"assistant"}]}""", EditorialFailure.InvalidProposal),
        ("""{"status":"completed","output":[{"type":"message","role":"assistant","content":[{"type":"refusal","refusal":"SECRET refusal"}]}]}""", EditorialFailure.Safety),
        ("""{"status":"completed","output":[{"type":"message","role":"assistant","content":[{"type":"tool_call","name":"x"}]}]}""", EditorialFailure.InvalidProposal),
        ("""{"status":"completed","output":[{"type":"message","role":"user","content":[{"type":"output_text","text":"x"}]}]}""", EditorialFailure.InvalidProposal),
        ("""{"status":"completed","status":"completed","output":[]}""", EditorialFailure.InvalidProposal),
        ("""{"status":"completed","output":[{"type":"message","role":"assistant","content":[{"type":"output_text","text":"a","text":"b"}]}]}""", EditorialFailure.InvalidProposal),
        ("""{"error":{"message":"SECRET provider error"}}""", EditorialFailure.Provider),
        (Envelope(Selection, "incomplete"), EditorialFailure.InvalidProposal)
    };
    foreach (var (json, failure) in cases)
    {
        using var handler = new Handler((_, _) => Task.FromResult(Response(json)));
        using var client = new HttpClient(handler);
        await Reject(() => new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model").GenerateAsync(wire, default), failure);
        Assert(handler.Calls == 1);
    }
});
await Test("CHATGPT HTTP errors do not read bodies or retry", async () =>
{
    foreach (var code in new[] { HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests, HttpStatusCode.ServiceUnavailable })
    {
        var stream = new ObservedStream(Encoding.UTF8.GetBytes("SECRET provider error"));
        using var handler = new Handler((_, _) => Task.FromResult(new HttpResponseMessage(code) { Content = new StreamContent(stream) }));
        using var client = new HttpClient(handler);
        await Reject(() => new ChatGptEditorialProvider(client, "synthetic-access-token", "fixture/model").GenerateAsync(wire, default),
            EditorialFailure.Provider);
        Assert(handler.Calls == 1 && stream.ReadBytes == 0 && stream.Disposed);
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
    using var oversized = new Handler((_, _) => Task.FromResult(Response(Envelope(new string('x', EditorialJsonProtocol.MaxResponseJsonCharacters + 1)))));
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
