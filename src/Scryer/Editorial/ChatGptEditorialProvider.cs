using System.Net.Http.Headers;
using System.Text.Json;

namespace Scryer.Editorial;

// Responses API transport using an already-refreshed access token and exact model.
// The host must refresh/validate under its existing provider lease and keep these
// credentials/model immutable for the binding lifetime. No refresh or login here.
public sealed class ChatGptEditorialProvider : IEditorialJsonProvider
{
    public const int MaxResponseBytes = 524_288;
    public const int MaxRequestBytes = 1_048_576;
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);
    private const string Endpoint = "https://api.openai.com/v1/responses";
    private readonly HttpClient client;
    private readonly string accessToken;
    private readonly string model;

    public ChatGptEditorialProvider(HttpClient client, string accessToken, string model)
    {
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        if (!Token(accessToken, 16_384)) throw new ArgumentException("Invalid ChatGPT access token.", nameof(accessToken));
        if (!Token(model, 256)) throw new ArgumentException("Invalid explicit model.", nameof(model));
        this.accessToken = accessToken;
        this.model = model;
    }

    public async Task<string> GenerateAsync(EditorialWireRequest request, CancellationToken cancellationToken)
    {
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
            if (!response.IsSuccessStatusCode) throw new EditorialException(EditorialFailure.Provider);
            if (response.Content.Headers.ContentLength > MaxResponseBytes) throw Invalid();
            using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            var buffer = new byte[MaxResponseBytes + 1];
            var used = 0;
            while (used < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(used), token).ConfigureAwait(false);
                if (read == 0) break;
                used += read;
            }
            token.ThrowIfCancellationRequested();
            if (used > MaxResponseBytes) throw Invalid();
            var content = ParseEnvelope(buffer.AsMemory(0, used));
            token.ThrowIfCancellationRequested();
            return content;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (EditorialException) { throw; }
        catch (JsonException) { throw Invalid(); }
        catch (Exception)
        {
            throw new EditorialException(EditorialFailure.Provider);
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
            String(input.RootElement, "task") is not ("augury" or "scry" or "apocrypha" or "speculate")) throw Invalid();
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            model,
            instructions = request.Instructions,
            input = new[] { new { role = "user", content = request.InputJson } },
            store = false,
            stream = false,
            text = new
            {
                format = new { type = "json_schema", name = "editorial_turn_response", strict = true, schema = schema.RootElement }
            },
            max_output_tokens = 3072
        });
        if (body.Length > MaxRequestBytes) throw new EditorialException(EditorialFailure.ContextBudget);
        return body;
    }

    private static string ParseEnvelope(ReadOnlyMemory<byte> bytes)
    {
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        var root = doc.RootElement;
        Object(root);
        if (Present(root, "error")) throw new EditorialException(EditorialFailure.Provider);
        if (String(root, "status") != "completed") throw Invalid();
        if (!root.TryGetProperty("output", out var output) || output.ValueKind != JsonValueKind.Array ||
            output.GetArrayLength() != 1) throw Invalid();
        var item = output[0];
        Object(item);
        if (String(item, "type") != "message" || String(item, "role") != "assistant") throw Invalid();
        if (!item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array ||
            content.GetArrayLength() != 1) throw Invalid();
        var part = content[0];
        Object(part);
        var type = String(part, "type");
        if (type == "refusal") throw new EditorialException(EditorialFailure.Safety);
        if (type != "output_text") throw Invalid();
        var text = String(part, "text");
        if (string.IsNullOrWhiteSpace(text) || text.Length > EditorialJsonProtocol.MaxResponseJsonCharacters) throw Invalid();
        return text;
    }

    private static void Object(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) throw Invalid();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
            if (!names.Add(property.Name)) throw Invalid();
    }
    private static bool Present(JsonElement value, string name) =>
        value.TryGetProperty(name, out var property) && property.ValueKind != JsonValueKind.Null;
    private static string String(JsonElement value, string name)
    {
        if (!value.TryGetProperty(name, out var property) || property.ValueKind != JsonValueKind.String) throw Invalid();
        return property.GetString()!;
    }
    private static bool Token(string? text, int limit) =>
        !string.IsNullOrEmpty(text) && text.Length <= limit && text.All(c => c is >= '!' and <= '~');
    private static EditorialException Invalid() => new(EditorialFailure.InvalidProposal);
}
