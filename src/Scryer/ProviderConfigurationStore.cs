using System.Text.Json;

namespace Scryer;

/// <summary>A complete, immutable provider configuration. Null model means not configured.</summary>
public sealed record DurableProviderConfiguration(string SelectedProvider, string? ChatGptModel, string? OpenRouterModel)
{
    public static DurableProviderConfiguration Offline { get; } = new("offline", null, null);
}

/// <summary>
/// Persists provider/model identifiers only. This store never reads or writes credentials or
/// the legacy provider-selection.json. Callers must serialize access across store instances
/// and processes; each instance serializes its own operations.
/// </summary>
public sealed class ProviderConfigurationStore
{
    public const string FileName = "provider-configuration.json";
    private readonly string path;
    private readonly object gate = new();

    public ProviderConfigurationStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        path = Path.Combine(directory, FileName);
    }

    /// <summary>Missing configuration is explicitly offline. Invalid or inaccessible files throw.</summary>
    public DurableProviderConfiguration Load()
    {
        lock (gate) return LoadCore();
    }

    /// <summary>Validate and atomically replace the entire configuration, retaining the old file on failure.</summary>
    public void Save(DurableProviderConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        Validate(configuration);
        lock (gate)
        {
            // Do not overwrite a file that this version cannot safely interpret.
            _ = LoadCore();
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            Directory.CreateDirectory(directory);
            var temporary = Path.Combine(directory, "." + FileName + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (var writer = new Utf8JsonWriter(stream))
                    {
                        writer.WriteStartObject();
                        writer.WriteNumber("version", 1);
                        writer.WriteString("selectedProvider", configuration.SelectedProvider);
                        if (configuration.ChatGptModel is null) writer.WriteNull("chatGptModel");
                        else writer.WriteString("chatGptModel", configuration.ChatGptModel);
                        if (configuration.OpenRouterModel is null) writer.WriteNull("openRouterModel");
                        else writer.WriteString("openRouterModel", configuration.OpenRouterModel);
                        writer.WriteEndObject();
                    }
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private DurableProviderConfiguration LoadCore()
    {
        byte[] bytes;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length > 65536) throw new InvalidDataException("Provider configuration is too large.");
            bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
            if (file.ReadByte() != -1) throw new InvalidDataException("Provider configuration changed while reading.");
        }
        catch (FileNotFoundException) { return DurableProviderConfiguration.Offline; }
        catch (DirectoryNotFoundException)
        {
            // A file in place of the directory is not a missing configuration.
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            if (File.Exists(directory)) throw;
            return DurableProviderConfiguration.Offline;
        }

        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Invalid provider configuration.");
            var properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in root.EnumerateObject())
                if (!properties.TryAdd(property.Name, property.Value))
                    throw new InvalidDataException("Duplicate provider configuration property.");
            if (properties.Count != 4 || !properties.TryGetValue("version", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != 1 ||
                !properties.TryGetValue("selectedProvider", out var selected) || selected.ValueKind != JsonValueKind.String ||
                !properties.TryGetValue("chatGptModel", out var chat) ||
                !properties.TryGetValue("openRouterModel", out var router))
                throw new InvalidDataException("Invalid provider configuration.");
            var configuration = new DurableProviderConfiguration(selected.GetString()!, ReadModel(chat), ReadModel(router));
            Validate(configuration);
            return configuration;
        }
        catch (JsonException ex) { throw new InvalidDataException("Invalid provider configuration.", ex); }
        catch (ArgumentException ex) { throw new InvalidDataException("Invalid provider configuration.", ex); }
    }

    private static string? ReadModel(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Null => null,
        JsonValueKind.String => element.GetString(),
        _ => throw new InvalidDataException("Invalid model identifier.")
    };

    private static void Validate(DurableProviderConfiguration configuration)
    {
        if (configuration.SelectedProvider is not ("offline" or "chatgpt" or "openrouter"))
            throw new ArgumentException("Unknown selected provider.", nameof(configuration));
        ValidateModel(configuration.ChatGptModel);
        ValidateModel(configuration.OpenRouterModel);
        if ((configuration.SelectedProvider == "chatgpt" && configuration.ChatGptModel is null) ||
            (configuration.SelectedProvider == "openrouter" && configuration.OpenRouterModel is null))
            throw new ArgumentException("Selected provider requires a saved model.", nameof(configuration));
    }

    private static void ValidateModel(string? model)
    {
        if (model is null) return;
        if (model.Length is 0 or > 256 || model.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new ArgumentException("Invalid model identifier.", nameof(model));
    }
}
