using System.Text.Json;

namespace Scryer;

public sealed record ChatGptModelOptions(bool Streaming, bool LowReasoning);

// Separate from provider choice and credentials. Commit disk before changing
// memory; a read failure disables streaming and prevents overwriting the file.
public sealed class ChatGptModelSettings
{
    private sealed record Data(int Version, Dictionary<string, ChatGptModelOptions> Models);
    private readonly string? directory;
    private readonly Dictionary<string, ChatGptModelOptions> models;
    private readonly bool available;
    private ChatGptModelSettings(string? directory, Dictionary<string, ChatGptModelOptions> models, bool available)
        => (this.directory, this.models, this.available) = (directory, models, available);

    public static ChatGptModelSettings Load(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory)) return new(null, new(StringComparer.Ordinal), false);
        try
        {
            var path = Path.Combine(directory, "chatgpt-model-settings.json");
            string json;
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (file.Length > 131072) throw new JsonException();
                using var reader = new StreamReader(file);
                json = reader.ReadToEnd();
            }
            catch (FileNotFoundException)
            {
                if (File.Exists(directory)) throw new IOException("The settings directory is a file.");
                return new(directory, new(StringComparer.Ordinal), true);
            }
            catch (DirectoryNotFoundException)
            {
                if (File.Exists(directory)) throw new IOException("The settings directory is a file.");
                return new(directory, new(StringComparer.Ordinal), true);
            }
            using var parsed = JsonDocument.Parse(json);
            var root = parsed.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                root.EnumerateObject().Count(p => p.NameEquals("Version")) != 1 ||
                root.EnumerateObject().Count(p => p.NameEquals("Models")) != 1 ||
                !root.TryGetProperty("Version", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != 1 ||
                !root.TryGetProperty("Models", out var entries) || entries.ValueKind != JsonValueKind.Object)
                throw new JsonException();
            var models = new Dictionary<string, ChatGptModelOptions>(StringComparer.Ordinal);
            foreach (var item in entries.EnumerateObject())
            {
                var options = item.Value;
                if (models.Count >= 128 || !ValidModel(item.Name) || options.ValueKind != JsonValueKind.Object ||
                    options.EnumerateObject().Count(p => p.NameEquals("Streaming")) != 1 ||
                    options.EnumerateObject().Count(p => p.NameEquals("LowReasoning")) != 1 ||
                    !options.TryGetProperty("Streaming", out var streaming) ||
                    streaming.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                    !options.TryGetProperty("LowReasoning", out var reasoning) ||
                    reasoning.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                    !models.TryAdd(item.Name, new(streaming.GetBoolean(), reasoning.GetBoolean())))
                    throw new JsonException();
            }
            return new(directory, models, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        { return new(directory, new(StringComparer.Ordinal), false); }
    }
    public bool Available => available;
    public ChatGptModelOptions Get(string model) => models.TryGetValue(model, out var value)
        ? value : new(available, false);

    public void Save(string model, ChatGptModelOptions value)
    {
        if (!available || directory is null) throw new InvalidOperationException("ChatGPT model settings are unavailable.");
        if (!ValidModel(model) || (!models.ContainsKey(model) && models.Count >= 128))
            throw new InvalidOperationException("Invalid model settings.");
        var next = new Dictionary<string, ChatGptModelOptions>(models, StringComparer.Ordinal) { [model] = value };
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, $"chatgpt-settings-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(new Data(1, next)));
            File.Move(temp, Path.Combine(directory, "chatgpt-model-settings.json"), true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        models[model] = value;
    }
    private static bool ValidModel(string model) =>
        !string.IsNullOrWhiteSpace(model) && model.Length <= 256 && !model.Any(char.IsControl);
}
