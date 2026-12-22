namespace Scryer;

// Supports only switching previously saved configurations and offline. It does
// not authenticate, revoke or delete credentials. All calls must be serialized
// by the coordinator; no other code may mutate the selected composer.
public sealed class SavedProviderSettingsBackend : IProviderSettingsBackend, IProviderRemovalBackend, IProviderSetupBackend
{
    private readonly ProviderConfigurationStore store;
    private readonly SelectedComposer selected;
    private readonly Func<ProviderConfiguration, IEntryComposer> createComposer;
    private readonly object sync = new();
    private DurableProviderConfiguration saved;
    private ProviderConfiguration? active;
    private readonly WindowsProviderCredentialRemoval? removal;
    private readonly Func<ProviderConfiguration, CancellationToken, Task<IPendingProviderSetup>>? setup;
    private volatile bool recoveryRequired;
    public bool SupportsRemoval => removal is not null;
    public bool SupportsNewAccount => setup is not null && !recoveryRequired;

    // Uses saved Windows credentials only. This does not authorize inference or
    // discover models, and never falls back to an environment credential.
    public static SavedProviderSettingsBackend CreateWindows(string directory, SelectedComposer selected, HttpClient client)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Saved credentials require Windows.");
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(client);
        var chat = new ChatGptWindowsCredentialStore(directory);
        var router = new OpenRouterWindowsKeyStore(directory);
        var chatSettings = ChatGptModelSettings.Load(directory);
        var routerSettings = ProviderReasoningSettings.Load(directory);
        var newSetup = new WindowsProviderAccountSetup(directory, client);
        return new(new ProviderConfigurationStore(directory), selected, configuration => configuration.Provider switch
        {
            "chatgpt" when chat.HasCredentials => new ChatGptSavedComposer(chat, client, configuration.Model,
                requestLowReasoning: () => chatSettings.Get(configuration.Model).LowReasoning),
            "openrouter" when router.HasKey => new OpenRouterComposer(router.Load(), client, model: configuration.Model,
                requestLowReasoning: () => routerSettings.IsLow(configuration.Model)),
            _ => throw new InvalidOperationException("Saved provider credentials are unavailable.")
        }, WindowsProviderCredentialRemoval.CreateWindows(directory, client),
            async (configuration, token) => await newSetup.PrepareAsync(configuration, token).ConfigureAwait(false));
    }

    public SavedProviderSettingsBackend(ProviderConfigurationStore store, SelectedComposer selected,
        Func<ProviderConfiguration, IEntryComposer> createComposer, WindowsProviderCredentialRemoval? removal = null,
        Func<ProviderConfiguration, CancellationToken, Task<IPendingProviderSetup>>? setup = null)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.selected = selected ?? throw new ArgumentNullException(nameof(selected));
        this.createComposer = createComposer ?? throw new ArgumentNullException(nameof(createComposer));
        this.removal = removal;
        this.setup = setup;
        if (selected.Current is not null) throw new ArgumentException("Backend must start offline.", nameof(selected));
        saved = store.Load();
    }

    public ProviderSettingsSnapshot Snapshot()
    {
        lock (sync)
        {
            if (recoveryRequired) return new(null, []) { RecoveryRequired = true };
            var list = new List<ProviderConfiguration>();
            if (saved.ChatGptModel is not null) list.Add(new("chatgpt", saved.ChatGptModel));
            if (saved.OpenRouterModel is not null) list.Add(new("openrouter", saved.OpenRouterModel));
            return new(active, list.AsReadOnly());
        }
    }

    public Task<IPreparedProvider?> PrepareAsync(ProviderConfiguration configuration, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (sync)
        {
            if (recoveryRequired) throw new InvalidOperationException("Settings require recovery.");
            var model = configuration.Provider switch
            {
                "chatgpt" => saved.ChatGptModel,
                "openrouter" => saved.OpenRouterModel,
                _ => null
            };
            if (model is null || model != configuration.Model)
                throw new InvalidOperationException("No matching saved configuration.");
            var composer = createComposer(configuration);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<IPreparedProvider?>(new Prepared(configuration, composer));
        }
    }

    public async Task<IPreparedProvider?> PrepareNewAsync(ProviderConfiguration configuration, CancellationToken cancellationToken)
    {
        if (setup is null) throw new NotSupportedException();
        lock (sync)
        {
            if (recoveryRequired) throw new ProviderSetupRecoveryException();
            if (configuration.Provider is not ("chatgpt" or "openrouter") ||
                (configuration.Provider == "chatgpt" ? saved.ChatGptModel : saved.OpenRouterModel) is not null)
                throw new InvalidOperationException("Provider already configured or unsupported.");
        }
        var staged = await setup(configuration, cancellationToken).ConfigureAwait(false);
        if (staged.Configuration != configuration)
        {
            staged.Dispose();
            throw new InvalidOperationException("Mismatched staged configuration.");
        }
        return new NewPrepared(staged);
    }

    public Task ActivateAsync(IPreparedProvider prepared)
    {
        if (prepared is NewPrepared newCandidate) return ActivateNewAsync(newCandidate);
        if (prepared is not Prepared candidate) throw new InvalidOperationException("Unsupported proposal.");
        lock (sync)
        {
            var expected = candidate.Configuration.Provider == "chatgpt" ? saved.ChatGptModel : saved.OpenRouterModel;
            if (candidate.Configuration.Model != expected) throw new InvalidOperationException("Saved configuration changed.");
            try
            {
                var next = saved with { SelectedProvider = candidate.Configuration.Provider };
                store.Save(next);
                saved = next;
                selected.Current = candidate.Composer;
                active = candidate.Configuration;
            }
            catch
            {
                // On an ambiguous disk error never keep an active composer.
                selected.Current = null;
                active = null;
                throw;
            }
        }
        return Task.CompletedTask;
    }

    private Task ActivateNewAsync(NewPrepared candidate)
    {
        var recoveredOffline = false;
        try
        {
            var outcome = candidate.Pending.Commit();
            if (outcome == SetupConfigurationOutcome.ConfigurationIndeterminate)
            {
                // This outcome is returned only after the create-only credential
                // commit succeeded. Reconcile its model offline, never activate it.
                try
                {
                    var offline = store.Load() with { SelectedProvider = "offline" };
                    store.Save(offline);
                    recoveredOffline = SetupConfigurationCommit.RecoverConfiguration(store,
                        candidate.Configuration.Provider, candidate.Configuration.Model) == SetupConfigurationOutcome.RecoveredOffline;
                }
                catch { }
                throw new ProviderSetupRecoveryException();
            }
            if (outcome != SetupConfigurationOutcome.Committed) throw new ProviderSetupRecoveryException();
            var next = store.Load();
            var config = candidate.Configuration;
            if (next.SelectedProvider != config.Provider ||
                (config.Provider == "chatgpt" ? next.ChatGptModel : next.OpenRouterModel) != config.Model)
                throw new ProviderSetupRecoveryException();
            var composer = createComposer(config);
            lock (sync)
            {
                saved = next;
                selected.Current = composer;
                active = config;
            }
            return Task.CompletedTask;
        }
        catch
        {
            // A write can have succeeded despite an error. Do not use either
            // configuration until the caller reconciles it independently.
            lock (sync)
            {
                selected.Current = null;
                active = null;
                recoveryRequired = !recoveredOffline;
                try
                {
                    var current = store.Load();
                    if (!recoveredOffline)
                    {
                        current = current with { SelectedProvider = "offline" };
                        store.Save(current);
                    }
                    saved = current;
                }
                catch { recoveryRequired = true; }
            }
            throw new ProviderSetupRecoveryException();
        }
    }

    public Task SetOfflineAsync()
    {
        lock (sync)
        {
            // Disconnect even when persistence fails: never claim a safe active selection.
            selected.Current = null;
            active = null;
            if (recoveryRequired) throw new ProviderSetupRecoveryException();
            var next = saved with { SelectedProvider = "offline" };
            store.Save(next);
            saved = next;
        }
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string provider) =>
        throw new NotSupportedException("Credential removal is not implemented by this backend.");

    public async Task<RemovalResult> RemoveConfirmedAsync(string provider, CancellationToken cancellationToken)
    {
        if (removal is null || provider is not ("chatgpt" or "openrouter"))
            return new(ProviderOperationStatus.Unsupported, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Unchanged);
        var before = Snapshot().Active;
        ProviderCredentialRemovalResult result;
        try
        {
            result = await removal.RemoveAsync(provider, before?.Provider, SetOfflineAsync, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new(ProviderOperationStatus.Canceled, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted,
                before is not null && Snapshot().Active is null ? PriorConfigurationState.Offline : PriorConfigurationState.Unchanged);
        }
        var prior = before is not null && Snapshot().Active is null ? PriorConfigurationState.Offline : PriorConfigurationState.Unchanged;
        var local = result.Local switch
        {
            CredentialLocalRemoval.Removed => LocalRemovalOutcome.Deleted,
            CredentialLocalRemoval.Cleared => LocalRemovalOutcome.Cleared,
            CredentialLocalRemoval.AlreadyAbsent => LocalRemovalOutcome.NotFound,
            CredentialLocalRemoval.NotAttempted => LocalRemovalOutcome.Retained,
            _ => LocalRemovalOutcome.Unknown
        };
        var remote = result.Remote switch
        {
            CredentialRemoteRemoval.Revoked => RemoteRevocationOutcome.Revoked,
            CredentialRemoteRemoval.UserActionRequired => RemoteRevocationOutcome.UserActionRequired,
            CredentialRemoteRemoval.NotAttempted => RemoteRevocationOutcome.NotAttempted,
            _ => RemoteRevocationOutcome.Unknown
        };
        if (result.OfflineFailed || local is LocalRemovalOutcome.Unknown or LocalRemovalOutcome.Retained)
            return new(ProviderOperationStatus.Failed, local, remote, prior);
        try
        {
            lock (sync)
            {
                var next = provider == "chatgpt" ? saved with { ChatGptModel = null } : saved with { OpenRouterModel = null };
                store.Save(next);
                saved = next;
            }
            return new(ProviderOperationStatus.Succeeded, local, remote, prior);
        }
        catch
        {
            return new(ProviderOperationStatus.LocalStorageFailure, local, remote, prior);
        }
    }

    private sealed class Prepared(ProviderConfiguration configuration, IEntryComposer composer) : IPreparedProvider
    {
        public ProviderConfiguration Configuration { get; } = configuration;
        public IEntryComposer Composer { get; } = composer;
        public string Disclosure => Configuration.Provider == "chatgpt"
            ? DesktopInquiryHost.StartupDisclosure
            : "OpenRouter may receive inquiries, selected excerpts or full article bodies, graph information and conversation history. " +
              "An inquiry may make multiple automatic provider calls. Usage may be paid; prices and availability can change.";
        public void Dispose() { }
    }

    private sealed class NewPrepared(IPendingProviderSetup pending) : IPreparedProvider
    {
        public IPendingProviderSetup Pending { get; } = pending;
        public ProviderConfiguration Configuration => Pending.Configuration;
        public string Disclosure => Configuration.Provider == "chatgpt" ? DesktopInquiryHost.StartupDisclosure
            : "OpenRouter may receive inquiries, selected excerpts or full article bodies, graph information and conversation history. " +
              "An inquiry may make multiple automatic provider calls. Usage may be paid; prices and availability can change.";
        public void Dispose() => Pending.Dispose();
    }
}
