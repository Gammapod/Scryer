using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Scryer.Editorial;

// Responses API transport using an already-refreshed access token and exact model.
// The host must refresh/validate under its existing provider lease and keep these
// credentials/model immutable for the binding lifetime. No refresh or login here.
public sealed class ChatGptEditorialProvider : IIncrementalEditorialJsonProvider, IEditorialSelectionIdentity
{
    public const int MaxResponseBytes = 524_288;
    public const int MaxRequestBytes = 1_048_576;
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);
    private const string Endpoint = "https://api.openai.com/v1/responses";
    private readonly HttpClient client;
    private readonly string accessToken;
    private readonly string model;
    public string SelectionIdentity => $"chatgpt:{model}";

    public ChatGptEditorialProvider(HttpClient client, string accessToken, string model)
    {
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        if (!Token(accessToken, 16_384)) throw new ArgumentException("Invalid ChatGPT access token.", nameof(accessToken));
        if (!Token(model, 256)) throw new ArgumentException("Invalid explicit model.", nameof(model));
        this.accessToken = accessToken;
        this.model = model;
    }

    public Task<string> GenerateAsync(EditorialWireRequest request, CancellationToken cancellationToken) =>
        GenerateCoreAsync(request, null, cancellationToken);

    public Task<string> GenerateIncrementallyAsync(EditorialWireRequest request, Action<string> onText,
        CancellationToken cancellationToken) =>
        GenerateCoreAsync(request, onText ?? throw new ArgumentNullException(nameof(onText)), cancellationToken);

    private async Task<string> GenerateCoreAsync(EditorialWireRequest request, Action<string>? onText,
        CancellationToken cancellationToken)
    {
        EditorialUsage.Selected("chatgpt", model);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = Serialize(request);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(Deadline);
            var token = deadline.Token;
            using var message = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            message.Content = new ByteArrayContent(body);
            message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!response.IsSuccessStatusCode)
            {
                var diagnostic = await EditorialProviderDiagnostics.HttpFailureAsync(response, "chatgpt", token).ConfigureAwait(false);
                throw new EditorialException(EditorialFailure.Provider, diagnostic.Code, diagnostic.Reference);
            }
            if (response.Content.Headers.ContentLength > MaxResponseBytes) throw Invalid();
            using var rawStream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var stream = new EditorialBoundedResponseStream(rawStream, MaxResponseBytes);
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
            var requestId = EditorialProviderDiagnostics.RequestReference(response, "chatgpt");
            var refused = false;
            string content;
            try
            {
                var provisional = new StringBuilder();
                content = await ChatGptResponseStream.ReadAsync(reader, token, requestId, delta =>
                {
                    if (provisional.Length + delta.Length > EditorialJsonProtocol.MaxResponseJsonCharacters)
                        throw new ChatGptStreamLimitException("Editorial response exceeded its limit.");
                    provisional.Append(delta);
                    onText?.Invoke(provisional.ToString());
                }, onRefusal: () => refused = true, onCompleted: root =>
                {
                    if (root.TryGetProperty("response", out var envelope) && envelope.ValueKind == JsonValueKind.Object &&
                        envelope.TryGetProperty("usage", out var usage))
                        EditorialUsage.Capture(usage, false);
                }).ConfigureAwait(false);
            }
            catch (ChatGptStreamLimitException)
            {
                throw Invalid();
            }
            catch (ScryException)
            {
                throw new EditorialException(EditorialFailure.Provider, "chatgpt_stream_failure", requestId);
            }
            if (refused) throw new EditorialException(EditorialFailure.Safety);
            if (string.IsNullOrWhiteSpace(content) || content.Length > EditorialJsonProtocol.MaxResponseJsonCharacters)
                throw Invalid();
            token.ThrowIfCancellationRequested();
            return content;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw new EditorialException(EditorialFailure.Provider, "chatgpt_timeout");
        }
        catch (HttpRequestException)
        {
            throw new EditorialException(EditorialFailure.Provider, "chatgpt_transport");
        }
        catch (EditorialException) { throw; }
        catch (JsonException) { throw Invalid(); }
        catch (EditorialResponseLimitException) { throw Invalid(); }
        catch (Exception)
        {
            throw new EditorialException(EditorialFailure.Provider, "chatgpt_transport");
        }
    }

    private byte[] Serialize(EditorialWireRequest request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Instructions) ||
            request.InputJson is null || request.ResponseSchemaJson is null) throw Invalid();
        if (request.Instructions.Length > 16_384 || request.InputJson.Length > EditorialJsonProtocol.MaxRequestJsonCharacters ||
            request.ResponseSchemaJson.Length > 32_768) throw new EditorialException(EditorialFailure.ContextBudget);
        using var input = JsonDocument.Parse(request.InputJson, new JsonDocumentOptions { MaxDepth = 16 });
        using var schema = JsonDocument.Parse(request.ResponseSchemaJson, new JsonDocumentOptions { MaxDepth = 16 });
        Object(input.RootElement);
        Object(schema.RootElement);
        if (String(input.RootElement, "protocol") != EditorialJsonProtocol.Version ||
            String(input.RootElement, "task") is not ("augury" or "scry" or "apocrypha" or "speculate" or "null_reading")) throw Invalid();
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            model,
            instructions = request.Instructions,
            input = new[] { new { role = "user", content = request.InputJson } },
            store = false,
            stream = true,
            text = new
            {
                format = new { type = "json_schema", name = "editorial_turn_response", strict = true, schema = schema.RootElement }
            }
        });
        if (body.Length > MaxRequestBytes) throw new EditorialException(EditorialFailure.ContextBudget);
        return body;
    }

    private static void Object(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) throw Invalid();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
            if (!names.Add(property.Name)) throw Invalid();
    }
    private static string String(JsonElement value, string name)
    {
        if (!value.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String) throw Invalid();
        return property.GetString()!;
    }
    private static bool Token(string? text, int limit) =>
        !string.IsNullOrEmpty(text) && text.Length <= limit && text.All(c => c is >= '!' and <= '~');
    private static EditorialException Invalid() => new(EditorialFailure.InvalidProposal);
}
