using System.Text.Json;

namespace Scryer;

public static class ChatGptProviderErrors
{
    public static string Describe(string? code, int status, string? requestId = null, string? parameter = null)
    {
        var message = code switch
        {
        "subscription_sharing_usage_limit_exceeded" => "ChatGPT plan usage limit reached. Review https://chatgpt.com/settings/usage before retrying.",
        "subscription_sharing_user_not_eligible" => "This account or workspace is not eligible for ChatGPT plan usage.",
        "subscription_sharing_usage_unavailable" or "subscription_sharing_user_unavailable" => "ChatGPT plan usage is temporarily unavailable; try again later.",
        "subscription_sharing_unsupported_capability" => "ChatGPT rejected an unsupported capability, model or request option.",
        "subscription_sharing_route_not_supported" => "ChatGPT plan usage does not support this request route.",
        "subscription_sharing_invalid_user" => "ChatGPT could not validate this account; check the login.",
        "chatpass_v2_scope_not_authorized" or "chatpass_v2_invalid_authorization_context" => "ChatGPT plan permission was not accepted; check the account authorization.",
        "invalid_grant" or "invalid_refresh_token" or "token_expired" or "refresh_token_expired" or
            "refresh_token_invalidated" or "refresh_token_reused" => "ChatGPT authorization expired, was revoked or could not be used. Run --chatgpt-login to reauthorize.",
        "invalid_client" => "ChatGPT rejected this client registration. Check the account configuration.",
        _ when status == 401 => "ChatGPT did not accept the account credentials or plan permission.",
        _ when status == 403 => "ChatGPT denied this request due to account, workspace or policy restrictions.",
        _ when status == 503 => "ChatGPT is temporarily unavailable; try again later.",
        _ when status > 0 => "ChatGPT request failed.",
        _ => "ChatGPT response did not complete successfully."
        };
        var known = code is "subscription_sharing_usage_limit_exceeded" or "subscription_sharing_user_not_eligible" or
            "subscription_sharing_usage_unavailable" or "subscription_sharing_user_unavailable" or
            "subscription_sharing_unsupported_capability" or "subscription_sharing_route_not_supported" or
            "subscription_sharing_invalid_user" or "chatpass_v2_scope_not_authorized" or "chatpass_v2_invalid_authorization_context" or
            "invalid_grant" or "invalid_refresh_token" or "token_expired" or "refresh_token_expired" or
            "refresh_token_invalidated" or "refresh_token_reused" or "invalid_client";
        var details = new List<string>();
        if (status > 0) details.Add($"HTTP {status}");
        if (known) details.Add($"code: {code}");
        if (parameter is "model" or "input" or "tools" or "service_tier" or "text") details.Add($"parameter: {parameter}");
        if (requestId is { Length: >= 5 and <= 128 } && requestId.StartsWith("req_", StringComparison.Ordinal) &&
            requestId.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            details.Add($"request ID: {requestId}");
        return details.Count == 0 ? message : $"{message} ({string.Join("; ", details)})";
    }

    public static string? Code(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (root.TryGetProperty("error", out var error))
        {
            if (error.ValueKind == JsonValueKind.String) return error.GetString();
            if (error.ValueKind == JsonValueKind.Object &&
                error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String)
                return code.GetString();
        }
        return null;
    }

    public static async Task<string> DescribeHttpAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        string? code = null;
        string? parameter = null;
        try
        {
            await response.Content.LoadIntoBufferAsync(65536, cancellationToken);
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            code = Code(json.RootElement);
            if (json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("error", out var detail))
                parameter = Parameter(detail);
        }
        catch (Exception e) when (e is JsonException or HttpRequestException or IOException or InvalidOperationException) { }
        var requestId = response.Headers.TryGetValues("openai-request-id", out var values) ? values.FirstOrDefault() :
            response.Headers.TryGetValues("x-request-id", out values) ? values.FirstOrDefault() : null;
        return Describe(code, (int)response.StatusCode, requestId, parameter);
    }

    public static string? Parameter(JsonElement error)
    {
        if (error.ValueKind == JsonValueKind.Object && error.TryGetProperty("param", out var value) &&
            value.ValueKind == JsonValueKind.String)
            return value.GetString();
        return null;
    }
}
