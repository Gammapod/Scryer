using System.Text.Json;

namespace Scryer;

/// <summary>A complete, immutable provider configuration. Null model means not configured.</summary>
public sealed record DurableProviderConfiguration(string SelectedProvider, string? ChatGptModel, string? OpenRouterModel)
{
    public static DurableProviderConfiguration Offline { get; } = new("offline", null, null);
}

/// <summary>
/// Persists provider/model identifiers only. The optional legacy import reads only selection
/// metadata, never credentials. Callers must serialize access across store instances
/// and processes; each instance serializes its own operations.
/// </summary>
public sealed class ProviderConfigurationStore
{
    public const string FileName = "provider-configuration.json";
    private readonly string path;
    internal string DirectoryPath => Path.GetDirectoryName(Path.GetFullPath(path))!;
    private readonly object gate = new();
    private string RecoveryPath => path + ".recovery";
    // Synthetic fault injection at the protected write boundary; never set by production.
    internal Action? BeforeImportWriteForTesting { get; set; }

    // A marker is created and flushed before any potentially indeterminate write.
    // Its contents deliberately contain no credentials or model identifiers.
    public bool RecoveryRequired
    {
        get
        {
            try
            {
                using var file = new FileStream(RecoveryPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                return true;
            }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException)
            {
                if (File.Exists(Path.GetDirectoryName(Path.GetFullPath(path))!)) throw;
                return false;
            }
        }
    }

    /// <summary>
    /// Acquires the cooperative, exclusive settings-directory lease. The lock file
    /// is persistent: deleting it would allow a second inode to be locked.
    /// </summary>
    public ProviderLease AcquireLease()
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var lockPath = Path.Combine(directory, ".provider-settings.lock");
        return new ProviderLease(lockPath, new FileStream(lockPath,
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
    }

    public sealed class ProviderLease : IDisposable
    {
        private readonly string path;
        private FileStream? stream;
        private readonly ProviderLease? owner;
        private int disposed;
        internal ProviderLease(string path, FileStream stream) { this.path = path; this.stream = stream; }
        private ProviderLease(ProviderLease owner) { path = owner.path; this.owner = owner; }
        internal ProviderLease Borrow() => new(this);
        internal bool Owns(string expected) => Volatile.Read(ref disposed) == 0 &&
            (owner is null ? stream is not null : owner.Owns(expected)) &&
            string.Equals(path, expected, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        public void Dispose()
        {
            Interlocked.Exchange(ref disposed, 1);
            Interlocked.Exchange(ref stream, null)?.Dispose();
        }
    }

    internal bool OwnsLease(ProviderLease lease) => lease.Owns(
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, ".provider-settings.lock"));

    internal ProtectedWrite BeginProtectedWrite(ProviderLease lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        var lockPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, ".provider-settings.lock");
        if (!lease.Owns(lockPath)) throw new InvalidOperationException("A live settings-directory lease is required.");
        lock (gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            using var file = new FileStream(RecoveryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            var owner = Guid.NewGuid().ToByteArray();
            file.Write(owner);
            file.Flush(flushToDisk: true);
            return new ProtectedWrite(RecoveryPath, owner, lease, lockPath);
        }
    }

    internal sealed class ProtectedWrite(string path, byte[] owner, ProviderLease lease, string lockPath)
    {
        private bool completed;
        // The caller must retain the directory lease through this check and delete.
        public void Complete()
        {
            if (completed) throw new InvalidOperationException("Marker already completed.");
            if (!lease.Owns(lockPath)) throw new InvalidOperationException("The settings-directory lease is no longer held.");
            if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(owner))
                throw new InvalidDataException("Recovery marker ownership changed.");
            File.Delete(path);
            completed = true;
        }
    }

    public ProviderConfigurationStore(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        path = Path.Combine(directory, FileName);
    }

    /// <summary>Missing configuration is explicitly offline. Invalid or inaccessible files throw.</summary>
    public DurableProviderConfiguration Load()
    {
        lock (gate) return LoadCore() ?? DurableProviderConfiguration.Offline;
    }

    /// <summary>Returns null only when no durable configuration exists; explicit offline is retained.</summary>
    public DurableProviderConfiguration? LoadIfPresent()
    {
        lock (gate) return LoadCore();
    }

    /// <summary>
    /// Import only the explicitly approved legacy ChatGPT model, if no durable configuration exists.
    /// The caller must hold the settings-directory lease throughout. A failed protected
    /// write leaves its recovery marker in place. No credential is inspected or changed.
    /// Returns the imported configuration, or null if the legacy selection changed.
    /// An existing durable configuration is a conflict, even if its values match.
    /// </summary>
    public DurableProviderConfiguration? ImportLegacyChatGpt(ProviderLease lease, string approvedModel)
    {
        ArgumentNullException.ThrowIfNull(lease);
        ArgumentNullException.ThrowIfNull(approvedModel);
        ValidateModel(approvedModel);
        if (!OwnsLease(lease)) throw new InvalidOperationException("A live settings-directory lease is required.");
        lock (gate)
        {
            if (RecoveryRequired) throw new IOException("Provider settings require recovery.");
            var existing = LoadCore();
            if (existing is not null) throw new InvalidOperationException("Provider configuration already exists.");

            if (ReadLegacyChatGptModel() != approvedModel) return null;

            // Recheck under the same lease immediately before creating the marker.
            if (!OwnsLease(lease)) throw new InvalidOperationException("The settings-directory lease is no longer held.");
            existing = LoadCore();
            if (existing is not null) throw new InvalidOperationException("Provider configuration already exists.");
            if (ReadLegacyChatGptModel() != approvedModel) return null;
            var marker = BeginProtectedWrite(lease);
            var imported = new DurableProviderConfiguration("chatgpt", approvedModel, null);
            BeforeImportWriteForTesting?.Invoke();
            SaveCore(imported, overwrite: false);
            marker.Complete();
            return imported;
        }
    }

    /// <summary>Record a declined legacy import as offline without overwriting an existing choice.</summary>
    public bool DeclineLegacyChatGptImport(ProviderLease lease, string offeredModel)
    {
        ArgumentNullException.ThrowIfNull(lease);
        ArgumentNullException.ThrowIfNull(offeredModel);
        ValidateModel(offeredModel);
        if (!OwnsLease(lease)) throw new InvalidOperationException("A live settings-directory lease is required.");
        lock (gate)
        {
            if (RecoveryRequired) throw new ProviderRecoveryRequiredException();
            if (LoadCore() is not null || ReadLegacyChatGptModel() != offeredModel) return false;
            var marker = BeginProtectedWrite(lease);
            BeforeImportWriteForTesting?.Invoke();
            SaveCore(DurableProviderConfiguration.Offline, overwrite: false);
            marker.Complete();
            return true;
        }
    }

    /// <summary>Read a possible import candidate without changing either store.</summary>
    public string? ReadLegacyChatGptModel()
    {
        if (RecoveryRequired) throw new ProviderRecoveryRequiredException();
        byte[] bytes;
        try
        {
            using var file = new FileStream(Path.Combine(DirectoryPath, "provider-selection.json"),
                FileMode.Open, FileAccess.Read, FileShare.Read);
            if (file.Length > 65536) throw new InvalidDataException("Legacy provider selection is too large.");
            bytes = new byte[(int)file.Length];
            file.ReadExactly(bytes);
            if (file.ReadByte() != -1) throw new InvalidDataException("Legacy provider selection changed while reading.");
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException)
        {
            if (File.Exists(DirectoryPath)) throw;
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Invalid legacy provider selection.");
            var properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
                if (!properties.TryAdd(property.Name, property.Value))
                    throw new InvalidDataException("Duplicate legacy provider selection property.");
            // ProviderSelectionStore.Save uses default System.Text.Json PascalCase names.
            if (properties.Count != 2 || !properties.TryGetValue("Provider", out var provider) ||
                !properties.TryGetValue("ChatGptModel", out var model) ||
                provider.ValueKind is not (JsonValueKind.String or JsonValueKind.Null) ||
                model.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                throw new InvalidDataException("Invalid legacy provider selection.");
            var providerName = provider.GetString();
            var modelName = model.GetString();
            if (providerName is not (null or "openrouter" or "chatgpt"))
                throw new InvalidDataException("Invalid legacy provider selection.");
            if (providerName != "chatgpt") return null;
            if (modelName is null) throw new InvalidDataException("Invalid legacy ChatGPT model.");
            try { ValidateModel(modelName); }
            catch (ArgumentException ex) { throw new InvalidDataException("Invalid legacy ChatGPT model.", ex); }
            return modelName;
        }
        catch (JsonException ex) { throw new InvalidDataException("Invalid legacy provider selection.", ex); }
    }

    /// <summary>Validate and atomically replace the entire configuration, retaining the old file on failure.</summary>
    public void Save(DurableProviderConfiguration configuration)
        => SaveCore(configuration, overwrite: true);

    private void SaveCore(DurableProviderConfiguration configuration, bool overwrite)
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
                File.Move(temporary, path, overwrite);
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private DurableProviderConfiguration? LoadCore()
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
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException)
        {
            // A file in place of the directory is not a missing configuration.
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            if (File.Exists(directory)) throw;
            return null;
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

    internal static void ValidateModel(string? model)
    {
        if (model is null) return;
        if (model.Length is 0 or > 256 || model.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new ArgumentException("Invalid model identifier.", nameof(model));
    }
}
