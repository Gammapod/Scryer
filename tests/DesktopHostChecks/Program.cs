using Scryer;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine($"PASS DESKTOP {name}");
}

static void Reject<T>(Action action, string name) where T : Exception
{
    try { action(); }
    catch (T) { Check(true, name); return; }
    throw new Exception(name);
}

var preferred = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "opencode");
var root = Path.Combine(Directory.Exists(preferred) ? preferred : Path.GetTempPath(), "desktop-host-check-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var fixtureDir = Path.Combine(root, "fixture");
    Directory.CreateDirectory(fixtureDir);
    File.WriteAllText(Path.Combine(fixtureDir, "Lantern.md"),
        "---\nid: lantern\n---\n# Lantern\nThe amber lantern illuminates the harbor.\n");
    using var package = KnowledgePackageLease.Compile(fixtureDir, root);
    Reject<InvalidOperationException>(() => DesktopInquiryHost.StartOffline(package.Path, false),
        "offline startup requires package approval");
    await using (var offline = DesktopInquiryHost.StartOffline(package.Path, true))
    {
        using var offlineView = offline.Session.Attach();
        Check(await offline.Session.SubmitActionAsync(new(InquiryActionKind.Scour, "lantern")),
            "offline host accepts local record search without provider configuration");
    }
    var settingsStore = new ProviderConfigurationStore(Path.Combine(root, "coordinated"));
    settingsStore.Save(new("offline", "synthetic-model", null));
    var coordinatedHandler = new NoNetworkHandler();
    await using (var coordinated = DesktopInquiryHost.StartCoordinatedCore(package.Path,
        (selected, _) => new SavedProviderSettingsBackend(settingsStore, selected, _ => new SelectedComposer()),
        () => new HttpClient(coordinatedHandler)))
    {
        var settings = coordinated.Settings ?? throw new Exception("Missing settings");
        Check(coordinated.Session is IProviderSettingsSession settingsSession &&
            ReferenceEquals(settingsSession.ProviderSettings, coordinated.Capabilities),
            "coordinated session exposes same typed settings service");
        var proposal = await settings.PrepareAsync(new("chatgpt", "synthetic-model"), CancellationToken.None);
        Check(proposal is not null && settings.Snapshot().Active is null,
            "coordinated host stages saved selection offline");
        Check(await settings.ApproveAsync(proposal!.Id, true) == ProviderSettingsResult.Applied &&
            settings.Snapshot().Active?.Provider == "chatgpt", "coordinated host activates only on approval");
        Check(await settings.SetOfflineAsync() == ProviderSettingsResult.Applied &&
            settings.Snapshot().Active is null, "coordinated host returns offline");
    }
    Check(coordinatedHandler.SendCount == 0 && coordinatedHandler.DisposeCount == 1,
        "coordinated host disposes client without network");
    if (OperatingSystem.IsWindows())
    {
        await using var realSettingsHost = DesktopInquiryHost.StartOfflineWithSavedSettings(package.Path, true,
            Path.Combine(root, "empty-windows-settings"));
        Check(realSettingsHost.Session is IProviderSettingsSession service &&
            service.ProviderSettings.Snapshot().Active is null &&
            service.ProviderSettings.Snapshot().Providers.All(p => !p.HasSavedConfiguration),
            "Windows settings host starts offline with isolated empty settings");
    }
    const string model = "synthetic-model-exact";
    var request = new DesktopInquiryStartRequest(package.Path, model);

    Check(request.PackagePath == Path.GetFullPath(package.Path) && request.ChatGptModel == model,
        "request preserves the chosen package and exact model");
    Check(request.Disclosure.Contains(request.PackagePath, StringComparison.Ordinal) &&
        request.Disclosure.Contains(model, StringComparison.Ordinal) &&
        request.Disclosure.Contains("OpenAI", StringComparison.Ordinal) &&
        request.Disclosure.Contains("multiple", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("paid", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("inquiries", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("graph information", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("conversation history", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("article bodies", StringComparison.OrdinalIgnoreCase),
        "disclosure identifies selection, recipient, shared data, multiple calls and cost");

    Reject<InvalidOperationException>(() => DesktopInquiryHost.Start(request, false),
        "startup requires explicit approval");
    Check(File.Exists(package.Path), "declined startup leaves caller-owned package intact");
    Reject<ArgumentNullException>(() => DesktopInquiryHost.Start(null!, false),
        "null startup request rejected");
    foreach (var invalid in new[] { "", " ", "model with space", "model\nother", new string('x', 257) })
        Reject<ArgumentException>(() => new DesktopInquiryStartRequest(package.Path, invalid),
            "invalid model rejected");
    Reject<ArgumentException>(() => new DesktopInquiryStartRequest("", model),
        "empty package path rejected");

    DesktopInquiryHost.ValidateSavedSelection(request, new("chatgpt", model));
    Check(true, "saved selection accepts exact approved provider and model");
    foreach (var selection in new ProviderSelection[]
    {
        new(null, model), new("openrouter", model), new("ChatGPT", model),
        new("chatgpt", null), new("chatgpt", model.ToUpperInvariant()),
        new("chatgpt", model + "-other")
    })
        Reject<InvalidOperationException>(() => DesktopInquiryHost.ValidateSavedSelection(request, selection),
            "saved selection rejects provider or exact model mismatch");

    var failureHandler = new NoNetworkHandler();
    var failureClient = new HttpClient(failureHandler);
    Reject<InvalidOperationException>(() => DesktopInquiryHost.StartCore(package.Path,
        _ => throw new InvalidOperationException("synthetic factory failure"), () => failureClient),
        "composer factory failure rejects startup");
    Check(failureHandler.DisposeCount == 1 && failureHandler.SendCount == 0 && File.Exists(package.Path),
        "failed startup disposes injected client without network or package deletion");

    var badPath = Path.Combine(root, "invalid.sqlite");
    File.WriteAllText(badPath, "not a SQLite package");
    var badHandler = new NoNetworkHandler();
    var badClient = new HttpClient(badHandler);
    var badFailed = false;
    try { _ = DesktopInquiryHost.StartCore(badPath, _ => new GatedComposer(), () => badClient); }
    catch (Exception e) when (e is ScryException or Microsoft.Data.Sqlite.SqliteException) { badFailed = true; }
    Check(badFailed && badHandler.DisposeCount == 1 && badHandler.SendCount == 0 && File.Exists(badPath),
        "package startup failure disposes client and retains caller-owned package");

    var handler = new NoNetworkHandler();
    var client = new HttpClient(handler);
    var fixture = new GatedComposer();
    var factoryCalls = 0;
    var host = DesktopInquiryHost.StartCore(package.Path, received =>
    {
        Check(ReferenceEquals(received, client), "composer factory receives injected client");
        factoryCalls++;
        return fixture;
    }, () => client);
    using var view = host.Session.Attach();
    var command = host.Session.SubmitInquiryAsync("lantern");
    try
    {
        Check(fixture.Entered.Wait(TimeSpan.FromSeconds(10)), "inquiry reaches synthetic gated composer");
        var first = host.DisposeAsync().AsTask();
        var second = host.DisposeAsync().AsTask();
        Check(!first.IsCompleted && !second.IsCompleted && handler.DisposeCount == 0,
            "concurrent disposal waits for accepted inquiry");
        Check(!await host.Session.SubmitInquiryAsync("another"), "shutdown rejects new inquiries");
        fixture.Release.Set();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));
        Check(await command.WaitAsync(TimeSpan.FromSeconds(10)), "accepted inquiry completes during drain");
        await host.DisposeAsync();
        Check(handler.DisposeCount == 1 && handler.SendCount == 0 && factoryCalls == 1,
            "concurrent and repeated disposal releases client exactly once without network");
        Check(File.Exists(package.Path), "host disposal retains caller-owned package");
        var latest = view.Initial;
        while (view.Updates.TryRead(out var update)) latest = update;
        Check(latest.Conversation.Any(line => line.Text.Contains("A synthetic answer.")),
            "synthetic answer projected after drain");
    }
    finally { fixture.Release.Set(); await host.DisposeAsync(); }
}
finally { Directory.Delete(root, true); }

sealed class NoNetworkHandler : HttpMessageHandler
{
    public int DisposeCount;
    public int SendCount;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref SendCount);
        throw new InvalidOperationException("Network access is forbidden in desktop host checks.");
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) Interlocked.Increment(ref DisposeCount);
        base.Dispose(disposing);
    }
}

sealed class GatedComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public readonly ManualResetEventSlim Entered = new();
    public readonly ManualResetEventSlim Release = new();
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        Entered.Set();
        if (!Release.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException();
        return [request.Candidates[0].Handle];
    }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) =>
        new("A synthetic answer.", [1], true);
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [];
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new NotSupportedException();
}
