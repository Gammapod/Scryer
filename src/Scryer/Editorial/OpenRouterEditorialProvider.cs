using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Scryer.Editorial;

// Transport only. The future host must authorize this exact model/key, wrap this
// instance in EditorialGuardedGeneration, and own a no-redirect/no-retry client.
// Construction does not load credentials, choose defaults or make a request.
public sealed class OpenRouterEditorialProvider : IIncrementalEditorialJsonProvider, IEditorialSelectionIdentity
{
    public const int MaxResponseBytes = 524_288;
    public const int MaxRequestBytes = 1_048_576;
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);
    private const string Endpoint = "https://openrouter.ai/api/v1/chat/completions";
    private readonly HttpClient client;
    private readonly string apiKey;
    private readonly string model;
    public string SelectionIdentity => $"openrouter:{model}";

    public OpenRouterEditorialProvider(HttpClient client, string apiKey, string model)
    {
        this.client = client ?? throw new ArgumentNullException(nameof(client));
        if (!Token(apiKey, 4096)) throw new ArgumentException("Invalid OpenRouter key.", nameof(apiKey));
        if (!Token(model, 256)) throw new ArgumentException("Invalid explicit model.", nameof(model));
        this.apiKey = apiKey;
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
        EditorialUsage.Selected("openrouter", model);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var body = Serialize(request);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(Deadline);
            var token = deadline.Token;
            using var message = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            message.Content = new ByteArrayContent(body);
            message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!response.IsSuccessStatusCode)
            {
                var diagnostic = await EditorialProviderDiagnostics.HttpFailureAsync(response, "openrouter", token).ConfigureAwait(false);
                throw new EditorialException(EditorialFailure.Provider, diagnostic.Code, diagnostic.Reference);
            }
            if (response.Content.Headers.ContentLength > MaxResponseBytes) throw Invalid();
            using var rawStream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var stream = new EditorialBoundedResponseStream(rawStream, MaxResponseBytes);
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true), false);
            var content = await ReadStreamAsync(reader, onText, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return content;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw new EditorialException(EditorialFailure.Provider, "openrouter_timeout");
        }
        catch (HttpRequestException)
        {
            throw new EditorialException(EditorialFailure.Provider, "openrouter_transport");
        }
        catch (EditorialException) { throw; }
        catch (JsonException) { throw Invalid(); }
        catch (EditorialResponseLimitException) { throw Invalid(); }
        catch (Exception)
        {
            // No raw details,
            // key, response body or nested exception enter the observable outcome.
            throw new EditorialException(EditorialFailure.Provider, "openrouter_transport");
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
            provider = new { require_parameters = true, allow_fallbacks = false },
            messages = new[]
            {
                new { role = "system", content = request.Instructions },
                new { role = "user", content = request.InputJson }
            },
            response_format = new
            {
                type = "json_schema",
                json_schema = new { name = "editorial_turn_response", strict = true, schema = schema.RootElement }
            },
            stream = true, n = 1, max_tokens = 3072
        });
        if (body.Length > MaxRequestBytes) throw new EditorialException(EditorialFailure.ContextBudget);
        return body;
    }

    private static async Task<string> ReadStreamAsync(TextReader reader, Action<string>? onText, CancellationToken token)
    {
        var output = new StringBuilder();
        var total = 0;
        var finished = false;
        while (true)
        {
            var line = await reader.ReadLineAsync(token).ConfigureAwait(false);
            if (line is null) break;
            total += line.Length + 1;
            if (total > MaxResponseBytes) throw Invalid();
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
            var data = line[5..].TrimStart();
            if (data == "[DONE]") { finished = true; break; }
            using var doc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 16 });
            var root = doc.RootElement;
            Object(root);
            if (Present(root, "error")) throw new EditorialException(EditorialFailure.Provider, "openrouter_api_error");
            if (root.TryGetProperty("usage", out var usage)) EditorialUsage.Capture(usage, true);
            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array ||
                choices.GetArrayLength() > 1) throw Invalid();
            if (choices.GetArrayLength() == 0)
            {
                if (!root.TryGetProperty("usage", out _)) throw Invalid();
                continue;
            }
            var choice = choices[0];
            Object(choice);
            if (Present(choice, "finish_reason"))
            {
                var finish = String(choice, "finish_reason");
                if (finish == "content_filter") throw new EditorialException(EditorialFailure.Safety);
                if (finish != "stop") throw Invalid();
                finished = true;
            }
            if (!choice.TryGetProperty("delta", out var delta)) continue;
            Object(delta);
            if (Present(delta, "refusal")) throw new EditorialException(EditorialFailure.Safety);
            if (!delta.TryGetProperty("content", out var part)) continue;
            if (part.ValueKind != JsonValueKind.String) throw Invalid();
            var text = part.GetString()!;
            if (output.Length + text.Length > EditorialJsonProtocol.MaxResponseJsonCharacters) throw Invalid();
            output.Append(text);
            onText?.Invoke(output.ToString());
        }
        token.ThrowIfCancellationRequested();
        if (!finished || string.IsNullOrWhiteSpace(output.ToString())) throw Invalid();
        return output.ToString();
    }

    private static string ParseEnvelope(ReadOnlyMemory<byte> bytes)
    {
        using var doc = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16 });
        var root = doc.RootElement;
        Object(root);
        if (Present(root, "error")) throw new EditorialException(EditorialFailure.Provider, "openrouter_api_error");
        if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array ||
            choices.GetArrayLength() != 1) throw Invalid();
        var choice = choices[0];
        Object(choice);
        if (Present(choice, "error")) throw new EditorialException(EditorialFailure.Provider, "openrouter_api_error");
        if (choice.TryGetProperty("index", out var index) &&
            (index.ValueKind != JsonValueKind.Number || !index.TryGetInt32(out var value) || value != 0)) throw Invalid();
        var finish = String(choice, "finish_reason");
        if (finish == "content_filter") throw new EditorialException(EditorialFailure.Safety);
        if (finish != "stop") throw Invalid();
        if (!choice.TryGetProperty("message", out var message)) throw Invalid();
        Object(message);
        if (Present(message, "refusal")) throw new EditorialException(EditorialFailure.Safety);
        if (Present(message, "tool_calls") || Present(message, "function_call") || String(message, "role") != "assistant")
            throw Invalid();
        var content = String(message, "content");
        if (string.IsNullOrWhiteSpace(content) || content.Length > EditorialJsonProtocol.MaxResponseJsonCharacters) throw Invalid();
        // Deliberately ignore reasoning/usage/other envelope metadata. Structured
        // content is validated against offered handles by the guarded protocol layer.
        return content;
    }

    private static void Object(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) throw Invalid();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in value.EnumerateObject())
            if (!names.Add(p.Name)) throw Invalid();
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
