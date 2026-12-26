using Scryer;

var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Temp", "opencode", "durable-provider-" + Guid.NewGuid().ToString("N"));
var path = Path.Combine(dir, ProviderConfigurationStore.FileName);
try
{
    var store = new ProviderConfigurationStore(dir);
    Check(store.Load() == DurableProviderConfiguration.Offline, "missing must be offline");
    Check(store.LoadIfPresent() is null, "missing must be distinguishable");
    var importDir = Path.Combine(dir, "import");
    Directory.CreateDirectory(importDir);
    var legacyPath = Path.Combine(importDir, "provider-selection.json");
    const string legacy = "{\"Provider\":\"chatgpt\",\"ChatGptModel\":\"synthetic-chat\"}";
    File.WriteAllText(legacyPath, legacy);
    var importStore = new ProviderConfigurationStore(importDir);
    Check(importStore.ReadLegacyChatGptModel() == "synthetic-chat" && importStore.LoadIfPresent() is null,
        "legacy candidate read must not write");
    using (var otherLease = store.AcquireLease())
        Throws<InvalidOperationException>(() => importStore.ImportLegacyChatGpt(otherLease, "synthetic-chat"));
    using (var lease = importStore.AcquireLease())
    {
        Check(importStore.ImportLegacyChatGpt(lease, "different-model") is null, "unapproved model must not import");
        Check(importStore.LoadIfPresent() is null && !importStore.RecoveryRequired, "mismatch must not write");
        foreach (var invalidLegacy in new[] {
            "{", "{}", "{\"provider\":\"chatgpt\",\"chatGptModel\":\"synthetic-chat\"}",
            "{\"Provider\":\"chatgpt\",\"Provider\":\"chatgpt\",\"ChatGptModel\":\"synthetic-chat\"}",
            "{\"Provider\":\"chatgpt\",\"ChatGptModel\":\"synthetic-chat\",\"extra\":true}",
            "{\"Provider\":\"chatgpt\",\"ChatGptModel\":null}",
            "{\"Provider\":\"chatgpt\",\"ChatGptModel\":\"bad model\"}"
        })
        {
            File.WriteAllText(legacyPath, invalidLegacy);
            Throws<InvalidDataException>(() => importStore.ImportLegacyChatGpt(lease, "synthetic-chat"));
            Check(importStore.LoadIfPresent() is null && !importStore.RecoveryRequired, "invalid legacy must not write");
        }
        File.WriteAllText(legacyPath, legacy);
        var imported = importStore.ImportLegacyChatGpt(lease, "synthetic-chat");
        Check(imported == new DurableProviderConfiguration("chatgpt", "synthetic-chat", null), "legacy import");
        Check(!importStore.RecoveryRequired && File.ReadAllText(legacyPath) == legacy, "import must preserve legacy and clear marker");
        importStore.Save(DurableProviderConfiguration.Offline);
        Check(importStore.LoadIfPresent() == DurableProviderConfiguration.Offline, "explicit offline presence");
        Throws<InvalidOperationException>(() => importStore.ImportLegacyChatGpt(lease, "synthetic-chat"));
        Check(!importStore.DeclineLegacyChatGptImport(lease, "synthetic-chat"), "offline must prevent decline overwrite");
    }
    var raceDir = Path.Combine(dir, "race");
    Directory.CreateDirectory(raceDir);
    var raceLegacy = Path.Combine(raceDir, "provider-selection.json");
    File.WriteAllText(raceLegacy, legacy);
    var raceStore = new ProviderConfigurationStore(raceDir);
    Check(raceStore.LoadIfPresent() is null && raceStore.ReadLegacyChatGptModel() == "synthetic-chat", "offer preconditions");
    var matching = new DurableProviderConfiguration("chatgpt", "synthetic-chat", null);
    raceStore.Save(matching); // Another writer appears while approval is pending.
    var racePath = Path.Combine(raceDir, ProviderConfigurationStore.FileName);
    var raceBytes = File.ReadAllBytes(racePath);
    using (var lease = raceStore.AcquireLease())
    {
        Throws<InvalidOperationException>(() => raceStore.ImportLegacyChatGpt(lease, "synthetic-chat"));
        Check(!raceStore.DeclineLegacyChatGptImport(lease, "synthetic-chat"), "existing choice must block decline");
    }
    Check(raceBytes.SequenceEqual(File.ReadAllBytes(racePath)) && !raceStore.RecoveryRequired,
        "matching concurrent choice must remain untouched");
    var changedDir = Path.Combine(dir, "changed");
    Directory.CreateDirectory(changedDir);
    var changedPath = Path.Combine(changedDir, "provider-selection.json");
    File.WriteAllText(changedPath, legacy);
    var changedStore = new ProviderConfigurationStore(changedDir);
    Check(changedStore.ReadLegacyChatGptModel() == "synthetic-chat", "changed offer");
    File.WriteAllText(changedPath, "{\"Provider\":\"chatgpt\",\"ChatGptModel\":\"other-model\"}");
    using (var lease = changedStore.AcquireLease())
    {
        Check(changedStore.ImportLegacyChatGpt(lease, "synthetic-chat") is null, "changed legacy blocks approval");
        Check(!changedStore.DeclineLegacyChatGptImport(lease, "synthetic-chat"), "changed legacy blocks decline");
    }
    Check(changedStore.LoadIfPresent() is null && !changedStore.RecoveryRequired, "changed legacy must not write");
    File.WriteAllText(Path.Combine(changedDir, ProviderConfigurationStore.FileName), "{");
    using (var lease = changedStore.AcquireLease())
    {
        Throws<InvalidDataException>(() => changedStore.ImportLegacyChatGpt(lease, "synthetic-chat"));
        Throws<InvalidDataException>(() => changedStore.DeclineLegacyChatGptImport(lease, "synthetic-chat"));
    }
    Check(File.ReadAllText(Path.Combine(changedDir, ProviderConfigurationStore.FileName)) == "{" &&
        !changedStore.RecoveryRequired, "corrupt desktop store must not be overwritten");
    var declineDir = Path.Combine(dir, "decline");
    Directory.CreateDirectory(declineDir);
    File.WriteAllText(Path.Combine(declineDir, "provider-selection.json"), legacy);
    var declineStore = new ProviderConfigurationStore(declineDir);
    using (var lease = declineStore.AcquireLease())
        Check(declineStore.DeclineLegacyChatGptImport(lease, "synthetic-chat"), "decline writes offline");
    Check(declineStore.LoadIfPresent() == DurableProviderConfiguration.Offline && !declineStore.RecoveryRequired,
        "decline persists explicit offline and clears marker");
    var markerDir = Path.Combine(dir, "marker");
    Directory.CreateDirectory(markerDir);
    File.WriteAllText(Path.Combine(markerDir, "provider-selection.json"), legacy);
    File.WriteAllText(Path.Combine(markerDir, ProviderConfigurationStore.FileName + ".recovery"), "synthetic");
    var markerStore = new ProviderConfigurationStore(markerDir);
    Throws<ProviderRecoveryRequiredException>(() => markerStore.ReadLegacyChatGptModel());
    using (var lease = markerStore.AcquireLease())
    {
        Throws<IOException>(() => markerStore.ImportLegacyChatGpt(lease, "synthetic-chat"));
        Throws<ProviderRecoveryRequiredException>(() => markerStore.DeclineLegacyChatGptImport(lease, "synthetic-chat"));
    }
    Check(markerStore.LoadIfPresent() is null && markerStore.RecoveryRequired, "existing marker must block import");
    using (var lease = declineStore.AcquireLease())
    {
        Throws<IOException>(() => declineStore.AcquireLease());
    }
    var expiredLease = declineStore.AcquireLease();
    expiredLease.Dispose();
    Throws<InvalidOperationException>(() => declineStore.ImportLegacyChatGpt(expiredLease, "synthetic-chat"));
    Throws<InvalidOperationException>(() => declineStore.DeclineLegacyChatGptImport(expiredLease, "synthetic-chat"));
    foreach (var approve in new[] { true, false })
    {
        var failureDir = Path.Combine(dir, "protected-failure-" + approve);
        Directory.CreateDirectory(failureDir);
        File.WriteAllText(Path.Combine(failureDir, "provider-selection.json"), legacy);
        var failureStore = new ProviderConfigurationStore(failureDir)
        {
            BeforeImportWriteForTesting = () => throw new IOException("Synthetic protected write failure")
        };
        using (var lease = failureStore.AcquireLease())
        {
            if (approve) Throws<IOException>(() => failureStore.ImportLegacyChatGpt(lease, "synthetic-chat"));
            else Throws<IOException>(() => failureStore.DeclineLegacyChatGptImport(lease, "synthetic-chat"));
        }
        var restarted = new ProviderConfigurationStore(failureDir);
        Check(restarted.LoadIfPresent() is null && restarted.RecoveryRequired,
            "protected import or decline failure must retain recovery marker across restart");
        using var retryLease = restarted.AcquireLease();
        Throws<IOException>(() => restarted.ImportLegacyChatGpt(retryLease, "synthetic-chat"));
        Throws<ProviderRecoveryRequiredException>(() => restarted.DeclineLegacyChatGptImport(retryLease, "synthetic-chat"));
    }
    var first = new DurableProviderConfiguration("chatgpt", "synthetic-chat", "vendor/synthetic:free");
    store.Save(first);
    var snapshot = store.Load();
    var offline = first with { SelectedProvider = "offline" };
    store.Save(offline);
    Check(snapshot == first && new ProviderConfigurationStore(dir).Load() == offline, "offline and snapshot");
    var router = offline with { SelectedProvider = "openrouter" };
    store.Save(router);
    Check(store.Load() == router, "exact models survive restart and selection");
    var old = File.ReadAllBytes(path);
    foreach (var invalid in new[] {
        router with { SelectedProvider = "OpenRouter" }, router with { OpenRouterModel = null },
        router with { ChatGptModel = "" }, router with { ChatGptModel = "bad model" },
        router with { ChatGptModel = "bad\nmodel" }, router with { ChatGptModel = new string('x', 257) }
    })
    {
        Throws<ArgumentException>(() => store.Save(invalid));
        Check(old.SequenceEqual(File.ReadAllBytes(path)), "invalid save changed file");
    }
    foreach (var invalid in new[] {
        "{", "{}", "{\"version\":1,\"selectedProvider\":\"offline\",\"chatGptModel\":null,\"openRouterModel\":null,\"credential\":\"x\"}",
        "{\"version\":1,\"version\":1,\"selectedProvider\":\"offline\",\"chatGptModel\":null,\"openRouterModel\":null}",
        "{\"version\":2,\"selectedProvider\":\"offline\",\"chatGptModel\":null,\"openRouterModel\":null}",
        "{\"version\":1,\"selectedProvider\":\"chatgpt\",\"chatGptModel\":null,\"openRouterModel\":null}",
        "{\"version\":1,\"selectedProvider\":\"offline\",\"chatGptModel\":true,\"openRouterModel\":null}"
    })
    {
        File.WriteAllText(path, invalid);
        Throws<InvalidDataException>(() => store.Load());
        Throws<InvalidDataException>(() => store.Save(router));
        Check(File.ReadAllText(path) == invalid, "corrupt file overwritten");
    }
    File.WriteAllText(path, new string('x', 65537));
    Throws<InvalidDataException>(() => store.Load());
    Throws<InvalidDataException>(() => store.Save(router));
    Check(new FileInfo(path).Length == 65537, "oversized file overwritten");
    File.WriteAllBytes(path, old);
    // A locked destination simulates a failure at replacement after the temp file was written.
    using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        if (OperatingSystem.IsWindows())
        {
            try { store.Save(first); throw new Exception("Expected replacement failure"); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
    Check(old.SequenceEqual(File.ReadAllBytes(path)), "failed replacement changed file");
    Check(!Directory.EnumerateFiles(dir, "*.tmp").Any(), "temporary file leaked");
    Check(!File.Exists(Path.Combine(dir, "provider-selection.json")), "legacy file touched");
    Console.WriteLine("PASS: durable provider configuration");
}
finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
static void Throws<T>(Action action) where T : Exception
{
    try { action(); }
    catch (T) { return; }
    throw new Exception("Expected " + typeof(T).Name);
}
