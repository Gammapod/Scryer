using System.Text.Json;

namespace Scryer;

// A low request is an override, not evidence of a model's capabilities.
public sealed class ProviderReasoningSettings
{
    private sealed record Data(int Version, string[] LowModels);
    private HashSet<string> lowModels = new(StringComparer.Ordinal);
    private string? directory;
    private bool persistent;
    public bool Available { get; private set; } = true;

    // The parameterless form is deliberately in-memory for isolated callers.
    public static ProviderReasoningSettings Load(string? directory)
    {
        var settings = new ProviderReasoningSettings { directory = directory, persistent = true };
        if (string.IsNullOrWhiteSpace(directory)) { settings.Available = false; return settings; }
        try
        {
            string json;
            try
            {
                using var file = new FileStream(Path.Combine(directory, "openrouter-model-settings.json"), FileMode.Open, FileAccess.Read, FileShare.Read);
                if (file.Length > 131072) throw new JsonException();
                using var reader = new StreamReader(file);
                json = reader.ReadToEnd();
            }
            catch (FileNotFoundException) { return settings; }
            catch (DirectoryNotFoundException)
            {
                if (File.Exists(directory)) throw new IOException("The OpenRouter settings directory is not a directory.");
                return settings;
            }
            var data = JsonSerializer.Deserialize<Data>(json) ?? throw new JsonException();
            if (data.Version != 1 || data.LowModels is null || data.LowModels.Length > 128 ||
                data.LowModels.Any(m => !ValidModel(m)) ||
                data.LowModels.Distinct(StringComparer.Ordinal).Count() != data.LowModels.Length)
                throw new JsonException();
            settings.lowModels = new(data.LowModels, StringComparer.Ordinal);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        { settings.Available = false; }
        return settings;
    }

    public bool IsLow(string model) => Available
        ? lowModels.Contains(model)
        : throw new ScryException("OpenRouter model settings are unavailable. Repair the settings file before making requests.");
    public void SetLow(string model, bool low)
    {
        if (!Available || !ValidModel(model)) throw new InvalidOperationException("OpenRouter model settings are unavailable or invalid.");
        var next = new HashSet<string>(lowModels, StringComparer.Ordinal);
        if (low) next.Add(model); else next.Remove(model);
        if (next.Count > 128) throw new InvalidOperationException("Too many OpenRouter model settings.");
        if (persistent)
        {
            Directory.CreateDirectory(directory!);
            var temporary = Path.Combine(directory!, $"openrouter-settings-{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(new Data(1, next.Order(StringComparer.Ordinal).ToArray())));
                File.Move(temporary, Path.Combine(directory!, "openrouter-model-settings.json"), true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        lowModels = next;
    }
    private static bool ValidModel(string? model) =>
        !string.IsNullOrWhiteSpace(model) && model.Length <= 256 && !model.Any(char.IsWhiteSpace) && !model.Any(char.IsControl);
}
