using System.Text;
using System.Text.Json;

namespace Scryer;

public static class OpenRouterResponseStream
{
    public static async Task<string> ReadAsync(TextReader reader)
    {
        var output = new StringBuilder();
        var data = new StringBuilder();
        var extractor = new StreamingEntry();
        var total = 0;
        var finished = false;
        var lineBuffer = new StringBuilder();
        var character = new char[1];
        while (true)
        {
            var read = await reader.ReadAsync(character.AsMemory());
            if (read == 0) throw new ScryException("OpenRouter response ended before completion.");
            if (++total > 1048576) throw new ScryException("OpenRouter response exceeded the stream limit.");
            if (character[0] != '\n')
            {
                if (lineBuffer.Length >= 65536) throw new ScryException("OpenRouter response event exceeded the limit.");
                lineBuffer.Append(character[0]);
                continue;
            }
            var line = lineBuffer.ToString().TrimEnd('\r');
            lineBuffer.Clear();
            if (line.Length != 0)
            {
                if (line.StartsWith("data:", StringComparison.Ordinal))
                {
                    if (data.Length > 0) data.Append('\n');
                    data.Append(line[5..].TrimStart(' '));
                    if (data.Length > 65536) throw new ScryException("OpenRouter response event exceeded the limit.");
                }
                continue;
            }
            if (data.Length == 0) continue;
            var payload = data.ToString();
            data.Clear();
            if (payload == "[DONE]")
            {
                if (!finished) throw new ScryException("OpenRouter response ended before completion.");
                return output.ToString();
            }
            using var json = JsonDocument.Parse(payload);
            var root = json.RootElement;
            if (root.TryGetProperty("error", out _)) throw new ScryException("OpenRouter response did not complete successfully.");
            var choices = root.GetProperty("choices");
            if (choices.GetArrayLength() == 0) continue;
            var choice = choices[0];
            if (choice.TryGetProperty("finish_reason", out var reason) && reason.ValueKind == JsonValueKind.String)
            {
                if (reason.GetString() != "stop") throw new ScryException("OpenRouter response did not complete successfully.");
                finished = true;
            }
            if (!choice.TryGetProperty("delta", out var delta) || !delta.TryGetProperty("content", out var content) ||
                content.ValueKind == JsonValueKind.Null) continue;
            var text = content.GetString() ?? throw new JsonException();
            if (output.Length + text.Length > 65536) throw new ScryException("OpenRouter response exceeded the output limit.");
            output.Append(text);
            extractor.Append(text);
        }
    }
}
