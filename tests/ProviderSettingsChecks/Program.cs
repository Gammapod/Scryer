using Scryer;
using System.Net;
using System.Text.Json;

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
if (!output.ToString().Contains("network revocation") || !output.ToString().Contains("OpenRouter streaming is not implemented"))
    throw new Exception("Menu status or consent warning missing.");
Console.WriteLine("PASS: SETTINGS menu choices confirmation and cancellation");
calls.Clear();
foreach (var choice in new[] { "7\nvendor/model:free", "7\nvendor/paid\nn", "7\nvendor/paid\n", "7\nvendor/paid\ny", "7\n" })
    ProviderMenu.Run(new StringReader(choice + "\n"), output, null, null, "openrouter/free", Manage);
if (!calls.SequenceEqual(new[] { "router-model:vendor/model:free:False", "router-model:vendor/paid:True" }) ||
    !output.ToString().Contains("may incur charges"))
    throw new Exception("Model menu consent or cancellation failed.");
Console.WriteLine("PASS: SETTINGS model menu consent and cancellation");
calls.Clear();
ProviderMenu.Run(new StringReader("8\n2\n"), output, null, null, "openrouter/free", Manage);
ProviderMenu.Run(new StringReader("8\n1\n"), output, null, null, "openrouter/free", Manage);
ProviderMenu.Run(new StringReader("8\n0\n"), output, null, null, "openrouter/free", Manage);
if (!calls.SequenceEqual(new[] { "router-reasoning::True", "router-reasoning::False" }) ||
    !output.ToString().Contains("unsupported or ignored"))
    throw new Exception("Reasoning choices or warning missing.");
Console.WriteLine("PASS: SETTINGS reasoning menu warning and cancellation");
calls.Clear();
ProviderMenu.Run(new StringReader("9\n2\n"), output, "chatgpt", "model-a", "openrouter/free", Manage);
ProviderMenu.Run(new StringReader("9\n1\n"), output, "chatgpt", "model-a", "openrouter/free", Manage);
ProviderMenu.Run(new StringReader("9\n2\n"), output, null, null, "openrouter/free", Manage);
if (!calls.SequenceEqual(new[] { "chat-stream:model-a:True", "chat-stream:model-a:False" }) ||
    !output.ToString().Contains("recorded in session logs"))
    throw new Exception("Streaming menu choices or logging warning failed.");
Console.WriteLine("PASS: SETTINGS ChatGPT streaming menu and warning");
calls.Clear();
ProviderMenu.Run(new StringReader("10\n2\n"), output, "chatgpt", "model-a", "openrouter/free", Manage);
ProviderMenu.Run(new StringReader("10\n1\n"), output, "chatgpt", "model-a", "openrouter/free", Manage);
ProviderMenu.Run(new StringReader("10\n0\n"), output, "chatgpt", "model-a", "openrouter/free", Manage);
if (!calls.SequenceEqual(new[] { "chat-reasoning:model-a:True", "chat-reasoning:model-a:False" }))
    throw new Exception("ChatGPT reasoning menu dispatch failed.");
Console.WriteLine("PASS: SETTINGS ChatGPT reasoning choices");

var recoveryDir = Path.Combine(Path.GetTempPath(), "scryer-selection-recovery-" + Guid.NewGuid().ToString("N"));
try
{
    Directory.CreateDirectory(recoveryDir);
    var selectionStore = new ProviderSelectionStore(recoveryDir);
    selectionStore.Save(new("chatgpt", "model-a"));
    var marker = Path.Combine(recoveryDir, ProviderConfigurationStore.FileName + ".recovery");
    File.WriteAllText(marker, "synthetic");
    foreach (Action operation in new Action[] { () => selectionStore.Load(), () => selectionStore.Save(new(null, null)) })
    {
        var blocked = false;
        try { operation(); }
        catch (ProviderRecoveryRequiredException) { blocked = true; }
        if (!blocked) throw new Exception("Recovery marker did not block legacy selection.");
    }
    File.Delete(marker);
    if (selectionStore.Load() != new ProviderSelection("chatgpt", "model-a"))
        throw new Exception("Blocked selection write changed the saved selection.");
    Directory.CreateDirectory(marker);
    try
    {
        try { selectionStore.Load(); throw new Exception("Unreadable recovery marker was ignored."); }
        catch (ProviderRecoveryRequiredException) { }
    }
    finally { Directory.Delete(marker); }
    Console.WriteLine("PASS: SETTINGS recovery marker blocks legacy selection");
}
finally { Directory.Delete(recoveryDir, recursive: true); }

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
    manager.Manage("router-reasoning", "", true);
    if (!manager.Reasoning.IsLow("openrouter/free")) throw new Exception("Reasoning setting not stored.");
    manager.Manage("router-model", "vendor/model:free", false);
    if (manager.Reasoning.IsLow("vendor/model:free")) throw new Exception("Reasoning leaked between models.");
    manager.Manage("router-model", "openrouter/free", false);
    if (!manager.Reasoning.IsLow("openrouter/free")) throw new Exception("Per-model setting was lost.");
    manager.Manage("router-reasoning", "", false);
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

var chatDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Temp", "opencode", "scryer-provider-check-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new ProviderSelectionStore(chatDir);
    store.Save(new("chatgpt", "model-a"));
    var active = new OpenRouterComposer(null, new HttpClient());
    var replacement = new OpenRouterComposer(null, new HttpClient());
    var selected = new SelectedComposer { Current = active };
    var model = "model-b";
    var cancel = true;
    var saveFails = false;
    var forceSeen = false;
    var credentialsExist = true;
    var revokeSucceeds = false;
    var manager = new ProviderManager(store.Load(), selected, "openrouter/free",
        next => { if (saveFails) throw new IOException(); store.Save(next); },
        (provider, routerModel, force) =>
        {
            forceSeen = force;
            return cancel ? null : new ProviderPrepared(replacement, model);
        },
        provider =>
        {
            if (revokeSucceeds) { credentialsExist = false; return "revoked"; }
            return "ChatGPT revocation was not confirmed; credentials were retained for retry.";
        }, _ => active);
    manager.Manage("model", "chatgpt", false);
    if (!forceSeen || store.Load() != new ProviderSelection("chatgpt", "model-a") ||
        selected.Current != active || !credentialsExist)
        throw new Exception("Canceled model selection changed provider, model or credentials.");
    cancel = false;
    saveFails = true;
    manager.Manage("model", "chatgpt", false);
    if (store.Load().ChatGptModel != "model-a" || selected.Current != active || !credentialsExist)
        throw new Exception("Failed model persistence changed active model or credentials.");
    saveFails = false;
    manager.Manage("model", "chatgpt", false);
    if (store.Load() != new ProviderSelection("chatgpt", "model-b") || selected.Current != replacement)
        throw new Exception("Model retry did not commit.");
    manager.Manage("disconnect", "chatgpt", true);
    if (store.Load().Provider is not null || selected.Current is not null || !credentialsExist)
        throw new Exception("Unconfirmed revocation did not retain credentials while offline.");
    revokeSucceeds = true;
    manager.Manage("disconnect", "chatgpt", true);
    if (credentialsExist || store.Load().Provider is not null)
        throw new Exception("Revocation retry did not remove credentials while remaining offline.");
    Console.WriteLine("PASS: SETTINGS ChatGPT model and credential failure recovery");
}
finally { if (Directory.Exists(chatDir)) Directory.Delete(chatDir, true); }

var settingsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Temp", "opencode", "scryer-chat-options-" + Guid.NewGuid().ToString("N"));
try
{
    var persisted = ChatGptModelSettings.Load(settingsDir);
    if (!persisted.Available || persisted.Get("a") != new ChatGptModelOptions(true, false))
        throw new Exception("Incorrect ChatGPT defaults.");
    persisted.Save("a", new(false, true));
    var restarted = ChatGptModelSettings.Load(settingsDir);
    if (restarted.Get("a") != new ChatGptModelOptions(false, true) ||
        restarted.Get("b") != new ChatGptModelOptions(true, false))
        throw new Exception("Per-model settings did not persist or isolate.");
    var display = new ProvisionalDisplay(new StringWriter(), name => restarted.Get(name).Streaming);
    if (display.IsEnabled("a") || !display.IsEnabled("b"))
        throw new Exception("Restored streaming options were not applied to display.");
    try { restarted.Save("bad\nmodel", new(true, true)); throw new Exception("Invalid model accepted."); }
    catch (InvalidOperationException) { }
    if (restarted.Get("a") != new ChatGptModelOptions(false, true))
        throw new Exception("Invalid save changed settings.");
    var moved = settingsDir + "-moved";
    Directory.Move(settingsDir, moved);
    try
    {
        File.WriteAllText(settingsDir, "block directory");
        try { restarted.Save("a", new(true, false)); throw new Exception("Inaccessible settings saved."); }
        catch (IOException) { }
        if (restarted.Get("a") != new ChatGptModelOptions(false, true))
            throw new Exception("Failed disk save changed in-memory settings.");
    }
    finally
    {
        if (File.Exists(settingsDir)) File.Delete(settingsDir);
        Directory.Move(moved, settingsDir);
    }
    File.WriteAllText(Path.Combine(settingsDir, "chatgpt-model-settings.json"), "{bad");
    var broken = ChatGptModelSettings.Load(settingsDir);
    if (broken.Available || broken.Get("a") != new ChatGptModelOptions(false, false))
        throw new Exception("Corrupt settings did not fail safely.");
    try { broken.Save("a", new(true, true)); throw new Exception("Corrupt file overwritten."); }
    catch (InvalidOperationException) { }
    Console.WriteLine("PASS: SETTINGS ChatGPT defaults persistence isolation and corrupt recovery");
}
finally { if (Directory.Exists(settingsDir)) Directory.Delete(settingsDir, true); }

var validationDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Temp", "opencode", "scryer-chat-json-" + Guid.NewGuid().ToString("N"));
try
{
    Directory.CreateDirectory(validationDir);
    var path = Path.Combine(validationDir, "chatgpt-model-settings.json");
    foreach (var options in new[] {
        "{}", "{\"Streaming\":true}", "{\"LowReasoning\":false}",
        "{\"Streaming\":null,\"LowReasoning\":false}",
        "{\"Streaming\":\"true\",\"LowReasoning\":false}",
        "{\"Streaming\":true,\"LowReasoning\":1}",
        "{\"Streaming\":true,\"Streaming\":false,\"LowReasoning\":false}"
    })
    {
        File.WriteAllText(path, "{\"Version\":1,\"Models\":{\"a\":" + options + "}}");
        var invalid = ChatGptModelSettings.Load(validationDir);
        if (invalid.Available || invalid.Get("a") != new ChatGptModelOptions(false, false))
            throw new Exception("Invalid ChatGPT model options did not fail closed: " + options);
        try { invalid.Save("a", new(true, true)); throw new Exception("Invalid JSON was overwritten."); }
        catch (InvalidOperationException) { }
    }
    File.WriteAllText(path, "{\"Version\":1,\"Models\":{\"a\":{\"Streaming\":true,\"LowReasoning\":false}}}");
    var valid = ChatGptModelSettings.Load(validationDir);
    if (!valid.Available || valid.Get("a") != new ChatGptModelOptions(true, false))
        throw new Exception("Valid explicit options were rejected.");
    File.Delete(path);
    Directory.Delete(validationDir);
    File.WriteAllText(validationDir, "not a directory");
    var notDirectory = ChatGptModelSettings.Load(validationDir);
    if (notDirectory.Available || notDirectory.Get("a") != new ChatGptModelOptions(false, false))
        throw new Exception("File in place of directory did not fail closed.");
    Console.WriteLine("PASS: SETTINGS ChatGPT required booleans and directory failure");
}
finally
{
    if (File.Exists(validationDir)) File.Delete(validationDir);
    if (Directory.Exists(validationDir)) Directory.Delete(validationDir, true);
}

var routerSettingsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Temp", "opencode", "scryer-router-options-" + Guid.NewGuid().ToString("N"));
try
{
    var first = ProviderReasoningSettings.Load(routerSettingsDir);
    if (!first.Available || first.IsLow("a")) throw new Exception("Unverified model did not use provider default.");
    first.SetLow("a", true);
    var second = ProviderReasoningSettings.Load(routerSettingsDir);
    if (!second.IsLow("a") || second.IsLow("b")) throw new Exception("OpenRouter settings did not persist per model.");
    second.SetLow("b", true);
    second.SetLow("a", false);
    var third = ProviderReasoningSettings.Load(routerSettingsDir);
    if (third.IsLow("a") || !third.IsLow("b")) throw new Exception("OpenRouter settings did not retain independent changes.");
    var moved = routerSettingsDir + "-moved";
    Directory.Move(routerSettingsDir, moved);
    try
    {
        File.WriteAllText(routerSettingsDir, "block directory");
        try { third.SetLow("b", false); throw new Exception("Unavailable settings saved."); }
        catch (IOException) { }
        if (!third.IsLow("b")) throw new Exception("Failed save changed the active override.");
        var manager = new ProviderManager(new("openrouter", null), new SelectedComposer(), "b",
            _ => { }, (_, _, _) => null, _ => "", _ => new OpenRouterComposer(null, new HttpClient()), third);
        var message = manager.Manage("router-reasoning", "", false);
        if (!message.Contains("save", StringComparison.OrdinalIgnoreCase) || message.Contains("network", StringComparison.OrdinalIgnoreCase) ||
            !third.IsLow("b"))
            throw new Exception("OpenRouter setting failure was misleading or changed the override.");
    }
    finally
    {
        if (File.Exists(routerSettingsDir)) File.Delete(routerSettingsDir);
        Directory.Move(moved, routerSettingsDir);
    }
    File.WriteAllText(Path.Combine(routerSettingsDir, "openrouter-model-settings.json"), "{bad");
    var broken = ProviderReasoningSettings.Load(routerSettingsDir);
    if (broken.Available) throw new Exception("Invalid settings accepted.");
    try { broken.IsLow("a"); throw new Exception("Invalid settings silently ignored."); }
    catch (ScryException) { }
    try { broken.SetLow("a", true); throw new Exception("Invalid settings overwritten."); }
    catch (InvalidOperationException) { }
    var blockedHandler = new CaptureHandler();
    var blocked = new OpenRouterComposer("synthetic", new HttpClient(blockedHandler), model: "a",
        requestLowReasoning: () => broken.IsLow("a"));
    try { blocked.SelectTwoCall(new("test", [])); throw new Exception("Request ignored invalid settings."); }
    catch (ScryException) { }
    if (blockedHandler.Bodies.Count != 0) throw new Exception("Unavailable settings sent a request.");
    Console.WriteLine("PASS: SETTINGS OpenRouter reasoning persistence and fail-closed recovery");
}
finally { if (Directory.Exists(routerSettingsDir)) Directory.Delete(routerSettingsDir, true); }

var handler = new CaptureHandler();
var settings = new ProviderReasoningSettings();
var composer = new OpenRouterComposer("synthetic", new HttpClient(handler), model: "vendor/test:free",
    requestLowReasoning: () => settings.IsLow("vendor/test:free"));
void Attempt(Action action)
{
    try { action(); }
    catch (ScryException) { return; }
    throw new Exception("Provider failure was not propagated.");
}
Attempt(() => composer.SelectTwoCall(new("question", [])));
settings.SetLow("vendor/test:free", true);
Attempt(() => composer.SelectTwoCall(new("question", [])));
Attempt(() => composer.ComposeScry("question", []));
Attempt(() => composer.Select(new("question", [])));
Attempt(() => composer.Decide(new("question", [], [])));
Attempt(() => composer.Speculate("question", [], []));
Attempt(() => composer.Apocrypha("question", [], []));
settings.SetLow("vendor/test:free", false);
Attempt(() => composer.SelectTwoCall(new("question", [])));
if (handler.Bodies.Count != 8) throw new Exception("Unexpected request count.");
for (var i = 0; i < handler.Bodies.Count; i++)
{
    using var request = JsonDocument.Parse(handler.Bodies[i]);
    var root = request.RootElement;
    var hasReasoning = root.TryGetProperty("reasoning", out var reasoning);
    if (hasReasoning != (i is >= 1 and <= 6) ||
        (hasReasoning && reasoning.GetProperty("effort").GetString() != "low") ||
        !root.GetProperty("provider").GetProperty("require_parameters").GetBoolean() ||
        root.GetProperty("model").GetString() != "vendor/test:free")
        throw new Exception("Unexpected request reasoning, routing, or model.");
}
Console.WriteLine("PASS: SETTINGS OpenRouter low request and provider failure without fallback");

var chatHandler = new CaptureHandler();
var chatLow = false;
var chatComposer = new ChatGptComposer("synthetic", "model-a", new HttpClient(chatHandler),
    requestLowReasoning: () => chatLow);
Attempt(() => chatComposer.SelectTwoCall(new("question", [])));
chatLow = true;
Attempt(() => chatComposer.SelectTwoCall(new("question", [])));
Attempt(() => chatComposer.ComposeScry("question", []));
Attempt(() => chatComposer.Select(new("question", [])));
Attempt(() => chatComposer.Decide(new("question", [], [])));
Attempt(() => chatComposer.Speculate("question", [], []));
Attempt(() => chatComposer.Apocrypha("question", [], []));
chatLow = false;
Attempt(() => chatComposer.SelectTwoCall(new("question", [])));
if (chatHandler.Bodies.Count != 8) throw new Exception("Unexpected ChatGPT request count or retry.");
for (var i = 0; i < chatHandler.Bodies.Count; i++)
{
    using var request = JsonDocument.Parse(chatHandler.Bodies[i]);
    var root = request.RootElement;
    var hasReasoning = root.TryGetProperty("reasoning", out var reasoning);
    if (hasReasoning != (i is >= 1 and <= 6) ||
        (hasReasoning && reasoning.GetProperty("effort").GetString() != "low") ||
        !root.GetProperty("stream").GetBoolean() || root.GetProperty("model").GetString() != "model-a")
        throw new Exception("Unexpected ChatGPT request reasoning or streaming transport.");
}
Console.WriteLine("PASS: SETTINGS ChatGPT reasoning request paths and no retry");

sealed class CaptureHandler : HttpMessageHandler
{
    public List<string> Bodies { get; } = [];
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
        return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{}") };
    }
}
