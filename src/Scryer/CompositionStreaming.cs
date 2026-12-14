using System.Text;
using System.Text.Json;

namespace Scryer;

// The sink is scoped to an interactive command. Provider decisions never use it.
public static class CompositionStreaming
{
    private static readonly AsyncLocal<Action<string>?> CurrentSink = new();
    public static Action<string>? Sink { get => CurrentSink.Value; set => CurrentSink.Value = value; }
}

// Extract only the top-level entry string, never the surrounding structured data.
public sealed class StreamingEntry
{
    private readonly StringBuilder buffer = new();
    private int emitted;
    private bool stopped;

    public void Append(string delta)
    {
        if (stopped || CompositionStreaming.Sink is null) return;
        buffer.Append(delta);
        try
        {
            var bytes = Encoding.UTF8.GetBytes(buffer.ToString());
            var reader = new Utf8JsonReader(bytes, false, default);
            while (reader.Read())
            {
                if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1 ||
                    !reader.ValueTextEquals("entry")) continue;
                var index = (int)reader.BytesConsumed;
                while (index < bytes.Length && char.IsWhiteSpace((char)bytes[index])) index++;
                if (index == bytes.Length || bytes[index] != '"') return;
                var start = ++index;
                var escaped = false;
                while (index < bytes.Length)
                {
                    var c = bytes[index];
                    if (!escaped && c == '"') break;
                    if (!escaped && c == '\\') escaped = true;
                    else escaped = false;
                    index++;
                }
                // An unfinished escape cannot yet be decoded.
                var end = index;
                if (index == bytes.Length)
                {
                    var slash = end - 1;
                    while (slash >= start && bytes[slash] != '\\') slash--;
                    if (slash >= start)
                    {
                        var count = 0;
                        for (var i = slash; i >= start && bytes[i] == '\\'; i--) count++;
                        if ((count & 1) != 0 && (slash + 1 == end ||
                            (bytes[slash + 1] == 'u' && end - slash < 6))) end = slash;
                    }
                }
                var literal = "\"" + Encoding.UTF8.GetString(bytes, start, end - start) + "\"";
                var decoded = JsonSerializer.Deserialize<string>(literal) ?? "";
                if (decoded.Length > 0 && char.IsHighSurrogate(decoded[^1])) decoded = decoded[..^1];
                if (decoded.Length > emitted)
                {
                    CompositionStreaming.Sink(decoded[emitted..]);
                    emitted = decoded.Length;
                }
                if (index < bytes.Length) stopped = true;
                return;
            }
        }
        catch (JsonException) { /* The full response is validated separately. */ }
    }
}
