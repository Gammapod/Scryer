using Scryer;

internal static class MacOpenRouterBackendChecks
{
    public static async Task RunAsync(string dir)
    {
        var store = new ProviderConfigurationStore(dir);
        using var lease = store.AcquireLease();
        using var client = new HttpClient(new RejectHttp());
        var key = new FixtureKeyStore();
        var selected = new SelectedComposer();
        var stages = 0;
        var backend = SavedProviderSettingsBackend.CreateOpenRouterOnlyCore(dir, selected, client, lease, key,
            _ => { stages++; return Task.FromResult(new OpenRouterStagedKey("synthetic")); });

        Check((await backend.ConnectAsync("chatgpt", null, default)).Status == ProviderOperationStatus.Unsupported &&
            stages == 0, "MAC-ROUTER unsupported ChatGPT cannot stage");
        Check((await backend.ConnectAsync("openrouter", null, default)).Status == ProviderOperationStatus.Succeeded &&
            stages == 1 && key.HasKey && store.Load().SelectedProvider == "offline",
            "MAC-ROUTER connection stores key without activating");
        using (var proposal = await backend.PrepareModelChangeAsync(new("openrouter", "synthetic/model"), default))
        {
            Check(proposal is not null && selected.Current is null && store.Load().SelectedProvider == "offline",
                "MAC-ROUTER model proposal does not activate");
            await backend.ActivateAsync(proposal!);
        }
        Check(backend.Snapshot().Active == new ProviderConfiguration("openrouter", "synthetic/model"),
            "MAC-ROUTER activation selects exact model");
        var restoredSelected = new SelectedComposer();
        var restored = SavedProviderSettingsBackend.CreateOpenRouterOnlyCore(dir, restoredSelected, client, lease, key,
            _ => throw new Exception("Unexpected staging"));
        var mismatch = false;
        try { restored.RestoreApprovedSelection(new("openrouter", "synthetic/other")); }
        catch (InvalidOperationException) { mismatch = true; }
        Check(mismatch && restoredSelected.Current is null, "MAC-ROUTER restore rejects changed model");
        restored.RestoreApprovedSelection(new("openrouter", "synthetic/model"));
        Check(restored.Snapshot().Active == new ProviderConfiguration("openrouter", "synthetic/model"),
            "MAC-ROUTER restore accepts exact approved selection");
        var removed = await backend.RemoveConfirmedAsync("openrouter", default);
        Check(removed.Status == ProviderOperationStatus.Succeeded && removed.Local == LocalRemovalOutcome.Deleted &&
            removed.Remote == RemoteRevocationOutcome.UserActionRequired && !key.HasKey &&
            selected.Current is null && store.Load().SelectedProvider == "offline",
            "MAC-ROUTER removal disconnects and requires remote action");
        var unsupported = await backend.RemoveConfirmedAsync("chatgpt", default);
        Check(unsupported.Status == ProviderOperationStatus.Unsupported && !store.RecoveryRequired,
            "MAC-ROUTER unsupported removal makes no protected write");

        var failingDir = Path.Combine(dir, "ambiguous");
        var failingStore = new ProviderConfigurationStore(failingDir);
        using var failingLease = failingStore.AcquireLease();
        var failingKey = new FixtureKeyStore { FailWrite = true };
        var failing = SavedProviderSettingsBackend.CreateOpenRouterOnlyCore(failingDir, new SelectedComposer(),
            client, failingLease, failingKey, _ => Task.FromResult(new OpenRouterStagedKey("synthetic")));
        var result = await failing.ConnectAsync("openrouter", null, default);
        Check(result.Status == ProviderOperationStatus.RecoveryRequired && failingStore.RecoveryRequired &&
            (await failing.ConnectAsync("openrouter", null, default)).Status == ProviderOperationStatus.RecoveryRequired,
            "MAC-ROUTER ambiguous credential write blocks retry");

        var chatDir = Path.Combine(dir, "chat-selection");
        var chatStore = new ProviderConfigurationStore(chatDir);
        chatStore.Save(new("chatgpt", "synthetic/chat", "synthetic/model"));
        using var chatLease = chatStore.AcquireLease();
        var chatSelected = new SelectedComposer();
        var chatBackend = SavedProviderSettingsBackend.CreateOpenRouterOnlyCore(chatDir, chatSelected, client,
            chatLease, new FixtureKeyStore(), _ => throw new Exception("Unexpected staging"));
        var rejected = false;
        try { chatBackend.RestoreApprovedSelection(new("chatgpt", "synthetic/chat")); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected && chatSelected.Current is null && chatStore.Load().SelectedProvider == "chatgpt",
            "MAC-ROUTER saved ChatGPT fails without fallback");

        var setupDir = Path.Combine(dir, "new-account");
        var setupStore = new ProviderConfigurationStore(setupDir);
        using var setupLease = setupStore.AcquireLease();
        var setupKey = new FixtureKeyStore();
        var setupSelection = new SelectedComposer();
        var setupBackend = SavedProviderSettingsBackend.CreateOpenRouterOnlyCore(setupDir, setupSelection, client,
            setupLease, setupKey, _ => Task.FromResult(new OpenRouterStagedKey("synthetic")));
        using var setup = await setupBackend.PrepareNewAsync(new("openrouter", "synthetic/model"), default);
        Check(!setupKey.HasKey && setupSelection.Current is null, "MAC-ROUTER new account stays staged");
        await setupBackend.ActivateAsync(setup!);
        Check(setupKey.HasKey && setupBackend.Snapshot().Active == new ProviderConfiguration("openrouter", "synthetic/model"),
            "MAC-ROUTER new account activation commits exact model");
    }

    private static void Check(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        Console.WriteLine(name);
    }

    private sealed class RejectHttp : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            throw new Exception("Unexpected HTTP");
    }

    private sealed class FixtureKeyStore : IOpenRouterKeyStore
    {
        private string? key;
        public bool FailWrite { get; init; }
        public bool HasKey => key is not null;
        public void SaveNew(string value)
        {
            if (key is not null) throw new InvalidOperationException();
            key = value;
            if (FailWrite) throw new IOException();
        }
        public string Load() => key ?? throw new InvalidOperationException();
        public bool Delete() { var found = key is not null; key = null; return found; }
    }
}
