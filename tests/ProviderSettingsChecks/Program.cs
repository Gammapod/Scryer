using Scryer;

var calls = new List<string>();
string Manage(string action, string provider, bool forget)
{
    calls.Add($"{action}:{provider}:{forget}");
    return "result";
}
var output = new StringWriter();
foreach (var choice in new[] { "1", "2", "3", "4", "5\nn", "5\ny", "6\ny", "", "invalid" })
    ProviderMenu.Run(new StringReader(choice + "\n"), output, "chatgpt", "model", "openrouter/free", Manage);
if (!calls.SequenceEqual(new[] { "offline::False", "connect:openrouter:False", "connect:chatgpt:False",
    "model:chatgpt:False", "disconnect:openrouter:True", "disconnect:chatgpt:True" }))
    throw new Exception("Menu dispatch or confirmation failed.");
if (!output.ToString().Contains("network revocation") || !output.ToString().Contains("Live response streaming: not implemented"))
    throw new Exception("Menu status or consent warning missing.");
Console.WriteLine("PASS: SETTINGS menu choices confirmation and cancellation");
calls.Clear();
foreach (var choice in new[] { "7\nvendor/model:free", "7\nvendor/paid\nn", "7\nvendor/paid\n", "7\nvendor/paid\ny", "7\n" })
    ProviderMenu.Run(new StringReader(choice + "\n"), output, null, null, "openrouter/free", Manage);
if (!calls.SequenceEqual(new[] { "router-model:vendor/model:free:False", "router-model:vendor/paid:True" }) ||
    !output.ToString().Contains("may incur charges"))
    throw new Exception("Model menu consent or cancellation failed.");
Console.WriteLine("PASS: SETTINGS model menu consent and cancellation");

var dir = Path.Combine(Path.GetTempPath(), "scryer-settings-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new ProviderSelectionStore(dir);
    var selected = new SelectedComposer();
    var router = new OpenRouterComposer(null, new HttpClient());
    var chat = new OpenRouterComposer(null, new HttpClient());
    var failPrepare = false;
    var failSave = false;
    var removed = false;
    var failRemove = false;
    var createdModel = "";
    var preparedModel = "";
    var manager = new ProviderManager(new("openrouter", null), selected, "openrouter/free",
        selection => { if (failSave) throw new IOException(); store.Save(selection); },
        (provider, model, force) => { preparedModel = model; return failPrepare ? null :
            new ProviderPrepared(provider == "openrouter" ? router : chat,
                provider == "chatgpt" ? "model-a" : null); },
        provider => { removed = true; if (failRemove) throw new IOException(); return "removed"; },
        model => { createdModel = model; return router; });
    selected.Current = router;
    manager.Manage("connect", "chatgpt", false);
    if (store.Load() != new ProviderSelection("chatgpt", "model-a") || selected.Current != chat)
        throw new Exception("Switch was not committed.");
    failPrepare = true;
    manager.Manage("connect", "openrouter", false);
    if (store.Load().Provider != "chatgpt" || selected.Current != chat)
        throw new Exception("Failed setup changed selection.");
    failPrepare = false;
    failSave = true;
    manager.Manage("offline", "", false);
    if (store.Load().Provider != "chatgpt" || selected.Current != chat)
        throw new Exception("Failed persistence changed active selection.");
    failSave = false;
    manager.Manage("offline", "", false);
    if (store.Load().Provider != null || selected.Current != null || removed)
        throw new Exception("Offline did not retain credentials.");
    manager.Manage("connect", "openrouter", false);
    manager.Manage("router-model", "vendor/paid", false);
    if (manager.RouterModel != "openrouter/free" || selected.Current != router)
        throw new Exception("Unconsented paid model was accepted.");
    manager.Manage("router-model", "vendor/paid", true);
    if (manager.RouterModel != "vendor/paid" || createdModel != "vendor/paid" || store.Load().Provider != "openrouter" ||
        File.ReadAllText(Path.Combine(dir, "provider-selection.json")).Contains("vendor/paid"))
        throw new Exception("Consented model selection failed.");
    manager.Manage("router-model", "bad model", true);
    if (manager.RouterModel != "vendor/paid") throw new Exception("Invalid model accepted.");
    manager.Manage("connect", "chatgpt", false);
    manager.Manage("connect", "openrouter", false);
    if (preparedModel != "vendor/paid") throw new Exception("Session model was lost when switching providers.");
    var restarted = new ProviderManager(store.Load(), new SelectedComposer(), "openrouter/free",
        store.Save, (p, m, f) => null, p => "removed", m => router);
    if (restarted.RouterModel != "openrouter/free") throw new Exception("Paid model persisted across restart.");
    failSave = true;
    manager.Manage("disconnect", "openrouter", true);
    if (removed || store.Load().Provider != "openrouter" || selected.Current != router)
        throw new Exception("Failed offline persistence removed credentials.");
    failSave = false;
    failRemove = true;
    manager.Manage("disconnect", "openrouter", true);
    if (store.Load().Provider != null || selected.Current != null || !removed)
        throw new Exception("Failed credential removal did not remain offline.");
    removed = false;
    failRemove = false;
    manager.Manage("connect", "openrouter", false);
    manager.Manage("disconnect", "openrouter", true);
    if (!removed || selected.Current is not null) throw new Exception("Credential removal retry failed.");
    Console.WriteLine("PASS: SETTINGS persistence switching recovery and paid consent");
}
finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

