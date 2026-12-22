using Scryer;

var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Temp", "opencode", "durable-provider-" + Guid.NewGuid().ToString("N"));
var path = Path.Combine(dir, ProviderConfigurationStore.FileName);
try
{
    var store = new ProviderConfigurationStore(dir);
    Check(store.Load() == DurableProviderConfiguration.Offline, "missing must be offline");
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
