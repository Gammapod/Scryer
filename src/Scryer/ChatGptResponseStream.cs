using System.Text;
using System.Text.Json;

namespace Scryer;

internal sealed class ChatGptStreamLimitException(string message) : ScryException(message);

// Reads the opt-in composer's bounded streaming responses.
public static class ChatGptResponseStream
{
    private const int MaxLine = 65536;
    private const int MaxEvent = 65536;
    private const int MaxOutput = 65536;
    private const int MaxStream = 1048576;

    public static string Read(TextReader reader) => ReadAsync(reader, CancellationToken.None).GetAwaiter().GetResult();

    public static async Task<string> ReadAsync(TextReader reader, CancellationToken cancellationToken, string? requestId = null,
        Action<string>? onDelta = null, Action? onRefusal = null, Action<JsonElement>? onCompleted = null)
    {
        var line = new StringBuilder();
        var data = new StringBuilder();
        var output = new StringBuilder();
        var total = 0;
        var character = new char[1];
        try
        {
            while (true)
            {
                var count = await reader.ReadAsync(character.AsMemory(), cancellationToken);
                if (count == 0) throw new ScryException("ChatGPT response ended before completion.");
                var next = character[0];
                if (++total > MaxStream) throw new ChatGptStreamLimitException("ChatGPT response exceeded the stream limit.");
                if (next != '\n')
                {
                    if (line.Length >= MaxLine) throw new ChatGptStreamLimitException("ChatGPT response event exceeded the limit.");
                    line.Append((char)next);
                    continue;
                }
                var text = line.ToString().TrimEnd('\r');
                line.Clear();
                if (text.Length == 0)
                {
                    if (data.Length == 0) continue;
                    using var json = JsonDocument.Parse(data.ToString());
                    data.Clear();
                    var root = json.RootElement;
                    var type = root.GetProperty("type").GetString();
                    if (type == "response.completed")
                    {
                        if (ContainsRefusal(root)) onRefusal?.Invoke();
                        onCompleted?.Invoke(root);
                        return output.ToString();
                    }
                    if (type == "response.failed" &&
                        root.TryGetProperty("response", out var response) && response.ValueKind == JsonValueKind.Object &&
                        response.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object &&
                        error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String)
                    {
                        throw new ScryException(ChatGptProviderErrors.Describe(code.GetString(), 0, requestId,
                            ChatGptProviderErrors.Parameter(error)));
                    }
                    if (type is "response.failed" or "response.incomplete" or "error")
                        throw new ScryException("ChatGPT response did not complete successfully.");
                    if (type == "response.refusal.delta")
                    {
                        onRefusal?.Invoke();
                        continue;
                    }
                    if (type == "response.output_text.delta")
                    {
                        var delta = root.GetProperty("delta").GetString() ?? throw new JsonException();
                        if (output.Length + delta.Length > MaxOutput)
                            throw new ChatGptStreamLimitException("ChatGPT response exceeded the output limit.");
                        output.Append(delta);
                        onDelta?.Invoke(delta);
                    }
                }
                else if (text.StartsWith("data:", StringComparison.Ordinal))
                {
                    var value = text[5..];
                    if (value.StartsWith(' ')) value = value[1..];
                    if (data.Length + value.Length + 1 > MaxEvent)
                        throw new ChatGptStreamLimitException("ChatGPT response event exceeded the limit.");
                    if (data.Length > 0) data.Append('\n');
                    data.Append(value);
                }
            }
        }
        catch (ScryException) { throw; }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or IOException)
        {
            throw new ScryException("ChatGPT response was invalid or interrupted.");
        }
    }

    private static bool ContainsRefusal(JsonElement root)
    {
        if (!root.TryGetProperty("response", out var response) || response.ValueKind != JsonValueKind.Object ||
            !response.TryGetProperty("output", out var output) || output.ValueKind != JsonValueKind.Array)
            return false;
        foreach (var item in output.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !item.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
                continue;
            if (content.EnumerateArray().Any(part =>
                part.ValueKind == JsonValueKind.Object &&
                part.TryGetProperty("type", out var type) &&
                type.ValueKind == JsonValueKind.String && type.GetString() == "refusal"))
                return true;
        }
        return false;
    }
}
