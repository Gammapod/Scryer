using System.Text.Json;

namespace Scryer.Editorial;

internal sealed record EditorialProviderDiagnostic(string Code, string? Reference);

// A provider's non-success response may be inspected only within a small byte
// bound. This helper returns allowlisted identifiers, never messages or bodies.
internal static class EditorialProviderDiagnostics
{
    private const int MaxErrorBytes = 16_384;
    private static readonly string[] SchemaKeywords =
        ["maxItems", "minItems", "uniqueItems", "minLength", "maxLength"];

    internal static async Task<EditorialProviderDiagnostic> HttpFailureAsync(HttpResponseMessage response, string provider,
        CancellationToken token)
    {
        var baseCode = $"{provider}_http_{(int)response.StatusCode}";
        var reference = RequestReference(response, provider);
        try
        {
            if (response.Content.Headers.ContentLength > MaxErrorBytes)
                return new(baseCode + "_error_body_too_large", reference);
            using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            var bytes = new byte[MaxErrorBytes + 1];
            var used = 0;
            while (used < bytes.Length)
            {
                var read = await stream.ReadAsync(bytes.AsMemory(used), token).ConfigureAwait(false);
                if (read == 0) break;
                used += read;
            }
            if (used > MaxErrorBytes) return new(baseCode + "_error_body_too_large", reference);
            if (used == 0) return new(baseCode + "_error_body_empty", reference);
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(bytes.AsMemory(0, used), new JsonDocumentOptions { MaxDepth = 8 });
            }
            catch (JsonException)
            {
                return new(baseCode + "_error_non_json", reference);
            }
            using (document)
            {
                var root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    return new(baseCode + "_error_root_not_object", reference);
                if (!UniqueObject(root))
                    return new(baseCode + "_error_duplicate_fields", reference);
                if (!root.TryGetProperty("error", out var error))
                    return new(baseCode + "_error_missing_field", reference);
                if (error.ValueKind != JsonValueKind.Object)
                    return new(baseCode + "_error_field_not_object", reference);
                if (!UniqueObject(error))
                    return new(baseCode + "_error_duplicate_fields", reference);
                var suffix = "";
                if (error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String)
                    suffix = code.GetString() switch
                    {
                        "invalid_json_schema" => "_invalid_json_schema",
                        "invalid_request_error" => "_invalid_request",
                        "unsupported_parameter" => "_unsupported_parameter",
                        "model_not_found" => "_model_unavailable",
                        "invalid_api_key" => "_authentication",
                        "insufficient_quota" => "_quota",
                        "rate_limit_exceeded" => "_rate_limited",
                        "permission_denied" => "_permission",
                        "server_error" => "_server_error",
                        _ => ""
                    };
                if (suffix.Length == 0 && error.TryGetProperty("type", out var type) &&
                    type.ValueKind == JsonValueKind.String)
                    suffix = type.GetString() switch
                    {
                        "invalid_request_error" => "_invalid_request",
                        "authentication_error" => "_authentication",
                        "permission_error" => "_permission",
                        "rate_limit_error" => "_rate_limited",
                        "server_error" => "_server_error",
                        _ => ""
                    };
                if (suffix == "_invalid_request" && error.TryGetProperty("param", out var parameter) &&
                    parameter.ValueKind == JsonValueKind.String &&
                    parameter.GetString()!.Contains("schema", StringComparison.OrdinalIgnoreCase))
                    return new(baseCode + "_schema_parameter", reference);
                if (suffix == "_invalid_json_schema" &&
                    error.TryGetProperty("message", out var message) &&
                    message.ValueKind == JsonValueKind.String)
                {
                    foreach (var keyword in SchemaKeywords)
                    {
                        var quoted = $"'{keyword}'";
                        var position = message.GetString()!.IndexOf(quoted, StringComparison.OrdinalIgnoreCase);
                        if (position < 0) continue;
                        var tail = message.GetString()![(position + quoted.Length)..];
                        if (tail.Contains("not permitted", StringComparison.OrdinalIgnoreCase) ||
                            tail.Contains("not supported", StringComparison.OrdinalIgnoreCase))
                            return new(baseCode + "_schema_" + keyword.ToLowerInvariant(), reference);
                    }
                }
                if (suffix.Length == 0) suffix = "_unrecognized_api_error";
                return new(baseCode + suffix, reference);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return new(baseCode + "_error_diagnostic_unavailable", reference);
        }
    }

    internal static string? RequestReference(HttpResponseMessage response, string provider)
    {
        var header = provider == "chatgpt" ? "openai-request-id" : "x-request-id";
        var value = response.Headers.TryGetValues(header, out var values) ? values.FirstOrDefault() : null;
        return value is { Length: >= 5 and <= 128 } && value.StartsWith("req_", StringComparison.Ordinal) &&
            value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ? value : null;
    }

    private static bool UniqueObject(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object) return false;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
            if (!names.Add(property.Name)) return false;
        return true;
    }
}
