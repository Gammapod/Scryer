using Scryer.Editorial;

namespace Scryer;

// The coordinator serializes all calls; no other code may mutate the selected
// composer. Optional setup and removal delegates own credential operations.
internal interface IEditorialProviderSource
{
    IEditorialJsonProvider? CreateEditorialProvider();
    void EnsureEditorialHealthy();
}

public sealed class SavedProviderSettingsBackend : IProviderSettingsBackend, IProviderRemovalBackend, IProviderSetupBackend, IProviderModelChangeBackend, IProviderConnectionBackend, IProviderPostActionRecovery, IProviderDiscoveryBackend, IEditorialProviderSource
{
    private readonly ProviderConfigurationStore store;
    private readonly ProviderConfigurationStore.ProviderLease? sessionLease;
    private readonly SelectedComposer selected;
    private readonly Func<ProviderConfiguration, IEntryComposer> createComposer;
    private readonly object sync = new();
    private DurableProviderConfiguration saved;
    private ProviderConfiguration? active;
    private readonly WindowsProviderCredentialRemoval? removal;
    private readonly Func<ProviderConfiguration, CancellationToken, Task<IPendingProviderSetup>>? setup;
    private readonly Func<string, CancellationToken, Task<IPendingProviderConnection>>? connection;
    private readonly Func<string, bool>? hasCredential;
    private readonly Func<CancellationToken, Task<ModelDiscoveryResult>>? discoverRouter;
    private readonly Func<CancellationToken, Task<ModelDiscoveryResult>>? discoverChat;
    private readonly Func<ProviderConfiguration, IEditorialJsonProvider>? createEditorialProvider;
    private readonly Func<string, bool> supportsProvider;
    private readonly HashSet<string> connectionRecovery = new(StringComparer.Ordinal);
    private volatile bool recoveryRequired;
    public bool SupportsRemoval => removal is not null;
    public bool SupportsNewAccount => setup is not null && !recoveryRequired;
    public bool SupportsConnection => connection is not null && hasCredential is not null;

    // The legacy factory cannot safely own a provider-use lifetime.
    public static SavedProviderSettingsBackend CreateWindows(string directory, SelectedComposer selected, HttpClient client)
    {
        throw new NotSupportedException("An explicitly owned provider session lease is required.");
    }

    // The host owns the lease and redirect-disabled client until its settings
    // operations and inquiries have drained. The backend only borrows the lease.
    public static SavedProviderSettingsBackend CreateWindows(string directory, SelectedComposer selected, HttpClient client,
        ProviderConfigurationStore.ProviderLease sessionLease)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Saved credentials require Windows.");
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(sessionLease);
        var store = new ProviderConfigurationStore(directory);
        if (!store.OwnsLease(sessionLease)) throw new ArgumentException("A matching live provider lease is required.", nameof(sessionLease));
        var chat = new ChatGptWindowsCredentialStore(directory);
        var router = new OpenRouterWindowsKeyStore(directory);
        var chatSettings = ChatGptModelSettings.Load(directory);
        var routerSettings = ProviderReasoningSettings.Load(directory);
        var setup = new WindowsProviderAccountSetup(directory, client);
        return new SavedProviderSettingsBackend(store, selected, configuration => configuration.Provider switch
        {
            "chatgpt" when chat.HasCredentials => new ChatGptSavedComposer(chat, client, configuration.Model,
                requestLowReasoning: () => chatSettings.Get(configuration.Model).LowReasoning,
                configurationStore: store, lease: sessionLease),
            "openrouter" when router.HasKey => new OpenRouterComposer(router.Load(), client, model: configuration.Model,
                requestLowReasoning: () => routerSettings.IsLow(configuration.Model)),
            _ => throw new InvalidOperationException("Saved provider credentials are unavailable.")
        }, WindowsProviderCredentialRemoval.CreateWindows(directory, client),
            async (configuration, token) => await setup.PrepareAsync(configuration, token).ConfigureAwait(false),
            async (provider, token) => await setup.PrepareConnectionAsync(provider, token).ConfigureAwait(false),
            provider => provider == "chatgpt" ? chat.HasCredentials : provider == "openrouter" && router.HasKey,
            sessionLease, token => OpenRouterModelDiscovery.ListAsync(client, router, token),
            async token =>
            {
                if (!chat.HasCredentials) return new(ProviderOperationStatus.Unsupported, []);
                token.ThrowIfCancellationRequested();
                var credentials = await ChatGptTokenRefresh.EnsureFreshAsync(chat, store, sessionLease, client,
                    DateTimeOffset.UtcNow, token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                return await ChatGptDiscoveryCatalog.ListAsync(client, credentials.AccessToken, token).ConfigureAwait(false);
            },
            configuration => configuration.Provider switch
            {
                "chatgpt" when chat.HasCredentials =>
                    new CliChatGptEditorialProvider(chat, store, sessionLease, client, configuration.Model),
                "openrouter" when router.HasKey =>
                    new OpenRouterEditorialProvider(client, router.Load(), configuration.Model),
                _ => throw new InvalidOperationException("Saved provider credentials are unavailable.")
            });
    }

    public static SavedProviderSettingsBackend CreateMacOpenRouter(string directory, SelectedComposer selected, HttpClient client,
        ProviderConfigurationStore.ProviderLease sessionLease)
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException();
        return CreateOpenRouterOnlyCore(directory, selected, client, sessionLease, new OpenRouterMacKeyStore(),
            token => new OpenRouterOAuthStaging(client).StageAsync(token));
    }

    // The injectable implementation exercises the same backend without real
    // credentials, Keychain, browser or network.
    internal static SavedProviderSettingsBackend CreateOpenRouterOnlyCore(string directory, SelectedComposer selected,
        HttpClient client, ProviderConfigurationStore.ProviderLease sessionLease, IOpenRouterKeyStore router,
        Func<CancellationToken, Task<OpenRouterStagedKey>> stage)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(router);
        ArgumentNullException.ThrowIfNull(stage);
        var store = new ProviderConfigurationStore(directory);
        if (!store.OwnsLease(sessionLease)) throw new ArgumentException("A matching live provider lease is required.", nameof(sessionLease));
        var settings = ProviderReasoningSettings.Load(directory);
        async Task<StagedCredentialCommit> Stage(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (router.HasKey) throw new ProviderExistingCredentialException();
            var key = await stage(token).ConfigureAwait(false);
            try
            {
                token.ThrowIfCancellationRequested();
                return StagedCredentialCommit.ForOpenRouter(key, router, TimeSpan.FromMinutes(10));
            }
            catch { key.Dispose(); throw; }
        }
        async Task<IPendingProviderConnection> Connect(string provider, CancellationToken token)
        {
            if (provider != "openrouter") throw new NotSupportedException();
            return new PendingProviderConnection(provider, await Stage(token).ConfigureAwait(false));
        }
        async Task<IPendingProviderSetup> Setup(ProviderConfiguration configuration, CancellationToken token)
        {
            if (configuration.Provider != "openrouter") throw new NotSupportedException();
            ProviderConfigurationStore.ValidateModel(configuration.Model);
            if (store.Load().OpenRouterModel is not null) throw new InvalidOperationException("Provider already configured.");
            return new PendingWindowsProviderSetup(configuration, store, await Stage(token).ConfigureAwait(false));
        }
        return new SavedProviderSettingsBackend(store, selected, configuration =>
        {
            if (configuration.Provider != "openrouter" || !router.HasKey) throw new InvalidOperationException("Saved provider credentials are unavailable.");
            return new OpenRouterComposer(router.Load(), client, model: configuration.Model,
                requestLowReasoning: () => settings.IsLow(configuration.Model));
        }, new WindowsProviderCredentialRemoval(_ => throw new NotSupportedException(), router.Delete),
            Setup, Connect, provider => provider == "openrouter" && router.HasKey, sessionLease,
            token => OpenRouterModelDiscovery.ListAsync(client, router, token), null,
            configuration => configuration.Provider == "openrouter" && router.HasKey
                ? new OpenRouterEditorialProvider(client, router.Load(), configuration.Model)
                : throw new InvalidOperationException("Saved provider credentials are unavailable."),
            provider => provider == "openrouter");
    }

    public SavedProviderSettingsBackend(ProviderConfigurationStore store, SelectedComposer selected,
        Func<ProviderConfiguration, IEntryComposer> createComposer, WindowsProviderCredentialRemoval? removal = null,
        Func<ProviderConfiguration, CancellationToken, Task<IPendingProviderSetup>>? setup = null,
        Func<string, CancellationToken, Task<IPendingProviderConnection>>? connection = null,
        Func<string, bool>? hasCredential = null,
        ProviderConfigurationStore.ProviderLease? sessionLease = null,
        Func<CancellationToken, Task<ModelDiscoveryResult>>? discoverRouter = null,
        Func<CancellationToken, Task<ModelDiscoveryResult>>? discoverChat = null,
        Func<ProviderConfiguration, IEditorialJsonProvider>? createEditorialProvider = null,
        Func<string, bool>? supportsProvider = null)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        if (sessionLease is not null && !store.OwnsLease(sessionLease))
            throw new ArgumentException("A live lease for this settings directory is required.", nameof(sessionLease));
        this.sessionLease = sessionLease;
        this.selected = selected ?? throw new ArgumentNullException(nameof(selected));
        this.createComposer = createComposer ?? throw new ArgumentNullException(nameof(createComposer));
        this.removal = removal;
        this.setup = setup;
        this.connection = connection;
        this.hasCredential = hasCredential;
        this.discoverRouter = discoverRouter;
        this.discoverChat = discoverChat;
        this.createEditorialProvider = createEditorialProvider;
        this.supportsProvider = supportsProvider ?? (provider => provider is "chatgpt" or "openrouter");
        if (selected.Current is not null) throw new ArgumentException("Backend must start offline.", nameof(selected));
        using var lease = sessionLease?.Borrow() ?? store.AcquireLease();
        recoveryRequired = store.RecoveryRequired;
        saved = recoveryRequired ? DurableProviderConfiguration.Offline : store.Load();
    }

    IEditorialJsonProvider? IEditorialProviderSource.CreateEditorialProvider()
    {
        lock (sync)
        {
            EnsureEditorialHealthy();
            return active is not null && createEditorialProvider is not null
                ? createEditorialProvider(active) : null;
        }
    }

    void IEditorialProviderSource.EnsureEditorialHealthy() => EnsureEditorialHealthy();

    private void EnsureEditorialHealthy()
    {
        if (recoveryRequired || store.RecoveryRequired)
            throw new ProviderSetupRecoveryException();
    }

    public bool SupportsDiscovery(string provider) => sessionLease is not null &&
        (provider == "openrouter" && discoverRouter is not null || provider == "chatgpt" && discoverChat is not null);

    // Startup consent is obtained by the host, not by this method. Restore does
    // not rewrite configuration: the saved choice is re-read under the host's
    // lease and must still exactly match the separately approved selection.
    internal void RestoreApprovedSelection(ProviderConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        using var lease = AcquireCurrent(requireSame: true);
        lock (sync)
        {
            if (recoveryRequired || store.RecoveryRequired) throw new ProviderSetupRecoveryException();
            var current = store.Load();
            var model = configuration.Provider switch
            {
                "chatgpt" => current.ChatGptModel,
                "openrouter" => current.OpenRouterModel,
                _ => null
            };
            if (current != saved || current.SelectedProvider != configuration.Provider ||
                model is null || !string.Equals(model, configuration.Model, StringComparison.Ordinal))
                throw new InvalidOperationException("Saved selection changed; no fallback.");
            var composer = createComposer(configuration);
            if (store.RecoveryRequired) throw new ProviderSetupRecoveryException();
            selected.Current = composer;
            active = configuration;
        }
    }

    public async Task<ModelDiscoveryResult> DiscoverAsync(string provider, CancellationToken cancellationToken)
    {
        if (!SupportsDiscovery(provider)) return new(ProviderOperationStatus.Unsupported, []);
        try
        {
            using var lease = AcquireCurrent();
            lock (sync)
                if (connectionRecovery.Contains(provider)) return new(ProviderOperationStatus.RecoveryRequired, []);
            cancellationToken.ThrowIfCancellationRequested();
            var discover = provider == "chatgpt" ? discoverChat! : discoverRouter!;
            var result = await discover(cancellationToken).ConfigureAwait(false);
            if (((IProviderPostActionRecovery)this).ReconcileAfterAction())
                return new(ProviderOperationStatus.RecoveryRequired, []);
            return result;
        }
        catch (ProviderSetupRecoveryException) { return new(ProviderOperationStatus.RecoveryRequired, []); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return ((IProviderPostActionRecovery)this).ReconcileAfterAction()
                ? new(ProviderOperationStatus.RecoveryRequired, []) : new(ProviderOperationStatus.Canceled, []);
        }
        catch (IOException)
        {
            return ((IProviderPostActionRecovery)this).ReconcileAfterAction()
                ? new(ProviderOperationStatus.RecoveryRequired, []) : new(ProviderOperationStatus.LocalStorageFailure, []);
        }
        catch
        {
            if (((IProviderPostActionRecovery)this).ReconcileAfterAction())
                return new(ProviderOperationStatus.RecoveryRequired, []);
            return new(ProviderOperationStatus.Failed, []);
        }
    }

    // All cooperating backends check the marker and reload under the same lease.
    // A proposal based on an older snapshot must not overwrite another process.
    private ProviderConfigurationStore.ProviderLease AcquireCurrent(bool requireSame = false)
    {
        if (sessionLease is not null && !store.OwnsLease(sessionLease))
            throw new InvalidOperationException("The provider session lease is no longer held.");
        var lease = sessionLease?.Borrow() ?? store.AcquireLease();
        try
        {
            lock (sync)
            {
                bool markerPresent;
                try { markerPresent = store.RecoveryRequired; }
                catch
                {
                    selected.Current = null;
                    active = null;
                    recoveryRequired = true;
                    throw new ProviderSetupRecoveryException();
                }
                if (recoveryRequired || markerPresent)
                {
                    selected.Current = null;
                    active = null;
                    recoveryRequired = true;
                    throw new ProviderSetupRecoveryException();
                }
                var current = store.Load();
                if (current != saved)
                {
                    selected.Current = null;
                    active = null;
                    saved = current;
                    if (requireSame) throw new InvalidOperationException("Saved configuration changed.");
                }
            }
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }

    public ProviderSettingsSnapshot Snapshot()
    {
        lock (sync)
        {
            if (recoveryRequired) return new(null, []) { RecoveryRequired = true };
            var list = new List<ProviderConfiguration>();
            if (saved.ChatGptModel is not null) list.Add(new("chatgpt", saved.ChatGptModel));
            if (saved.OpenRouterModel is not null) list.Add(new("openrouter", saved.OpenRouterModel));
            return new(active, list.AsReadOnly())
            {
                ConnectedProviders = hasCredential is null ? [] :
                    new[] { "chatgpt", "openrouter" }.Where(hasCredential).ToArray(),
                ConnectionRecoveryProviders = connectionRecovery.ToArray()
            };
        }
    }

    bool IProviderPostActionRecovery.ReconcileAfterAction()
    {
        // Without a session owner another process may be performing a legitimate
        // protected write. Only the session-owned path can interpret a marker
        // after its action has completely finished.
        if (sessionLease is null) return false;
        lock (sync)
        {
            bool unresolved;
            try { unresolved = !store.OwnsLease(sessionLease) || store.RecoveryRequired; }
            catch { unresolved = true; }
            if (unresolved || recoveryRequired)
            {
                selected.Current = null;
                active = null;
                recoveryRequired = true;
            }
            return recoveryRequired;
        }
    }

    public async Task<ActivationResult> ConnectAsync(string provider, IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (!SupportsConnection || !supportsProvider(provider))
            return new(ProviderOperationStatus.Unsupported, PriorConfigurationState.Unchanged);
        ProviderConfigurationStore.ProviderLease lease;
        try { lease = AcquireCurrent(); }
        catch (ProviderSetupRecoveryException) { return new(ProviderOperationStatus.RecoveryRequired, PriorConfigurationState.Offline); }
        catch (IOException) { return new(ProviderOperationStatus.Busy, PriorConfigurationState.Unchanged); }
        using var heldLease = lease;
        lock (sync)
        {
            if (recoveryRequired || connectionRecovery.Contains(provider))
                return new(ProviderOperationStatus.RecoveryRequired, PriorConfigurationState.Unchanged);
            if (active?.Provider == provider || hasCredential!(provider))
                return new(ProviderOperationStatus.ExistingAccount, PriorConfigurationState.Unchanged);
        }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new(ProviderOperationPhase.WaitingForUser, true));
            using var pending = await connection!(provider, cancellationToken).ConfigureAwait(false);
            if (pending.Provider != provider) return new(ProviderOperationStatus.Failed, PriorConfigurationState.Unchanged);
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new(ProviderOperationPhase.Committing, false));
            CredentialCommitOutcome outcome;
            try
            {
                var marker = store.BeginProtectedWrite(lease);
                outcome = pending.Commit(cancellationToken);
                if (outcome is CredentialCommitOutcome.Committed or CredentialCommitOutcome.Cancelled or CredentialCommitOutcome.Expired)
                    marker.Complete();
            }
            catch
            {
                lock (sync) { selected.Current = null; active = null; recoveryRequired = true; }
                return new(ProviderOperationStatus.RecoveryRequired, PriorConfigurationState.Offline);
            }
            if (outcome == CredentialCommitOutcome.Committed)
                return new(ProviderOperationStatus.Succeeded, PriorConfigurationState.Unchanged);
            if (outcome is CredentialCommitOutcome.Cancelled or CredentialCommitOutcome.Expired)
                return new(ProviderOperationStatus.Canceled, PriorConfigurationState.Unchanged);
            lock (sync) { selected.Current = null; active = null; recoveryRequired = true; }
            return new(ProviderOperationStatus.RecoveryRequired, PriorConfigurationState.Offline);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            { return new(ProviderOperationStatus.Canceled, PriorConfigurationState.Unchanged); }
        catch (ProviderExistingCredentialException)
            { return new(ProviderOperationStatus.ExistingAccount, PriorConfigurationState.Unchanged); }
        catch { return new(ProviderOperationStatus.Failed, PriorConfigurationState.Unchanged); }
    }

    public Task<IPreparedProvider?> PrepareAsync(ProviderConfiguration configuration, CancellationToken cancellationToken)
    {
        using var lease = AcquireCurrent();
        cancellationToken.ThrowIfCancellationRequested();
        lock (sync)
        {
            if (recoveryRequired) throw new InvalidOperationException("Settings require recovery.");
            if (connectionRecovery.Contains(configuration.Provider)) throw new ProviderSetupRecoveryException();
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
        if (!supportsProvider(configuration.Provider)) throw new NotSupportedException();
        using var lease = AcquireCurrent();
        if (setup is null) throw new NotSupportedException();
        lock (sync)
        {
            if (recoveryRequired) throw new ProviderSetupRecoveryException();
            if (connectionRecovery.Contains(configuration.Provider)) throw new ProviderSetupRecoveryException();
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

    public Task<IPreparedProvider?> PrepareModelChangeAsync(ProviderConfiguration configuration, CancellationToken cancellationToken)
    {
        if (!supportsProvider(configuration.Provider)) throw new NotSupportedException();
        using var lease = AcquireCurrent();
        cancellationToken.ThrowIfCancellationRequested();
        if (configuration.Provider is not ("chatgpt" or "openrouter")) throw new ArgumentException("Unsupported provider.");
        if (configuration.Model is null) throw new ArgumentException("Model required.");
        ProviderConfigurationStore.ValidateModel(configuration.Model);
        lock (sync)
        {
            if (recoveryRequired) throw new ProviderSetupRecoveryException();
            var oldModel = configuration.Provider switch
            {
                "chatgpt" => saved.ChatGptModel,
                "openrouter" => saved.OpenRouterModel,
                _ => null
            };
            if (connectionRecovery.Contains(configuration.Provider)) throw new ProviderSetupRecoveryException();
            if (oldModel is null && (hasCredential is null || !hasCredential(configuration.Provider)))
                throw new InvalidOperationException("No saved account.");
            var composer = createComposer(configuration);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<IPreparedProvider?>(new ModelPrepared(configuration, oldModel, composer));
        }
    }

    public Task ActivateAsync(IPreparedProvider prepared)
    {
        using var lease = AcquireCurrent(requireSame: true);
        if (prepared is NewPrepared newCandidate) return ActivateNewAsync(newCandidate, lease);
        if (prepared is ModelPrepared modelCandidate) return ActivateModelAsync(modelCandidate, lease);
        if (prepared is not Prepared candidate) throw new InvalidOperationException("Unsupported proposal.");
        lock (sync)
        {
            if (recoveryRequired) throw new ProviderSetupRecoveryException();
            var expected = candidate.Configuration.Provider == "chatgpt" ? saved.ChatGptModel : saved.OpenRouterModel;
            if (candidate.Configuration.Model != expected) throw new InvalidOperationException("Saved configuration changed.");
            try
            {
                var next = saved with { SelectedProvider = candidate.Configuration.Provider };
                var marker = store.BeginProtectedWrite(lease);
                store.Save(next);
                marker.Complete();
                saved = next;
                selected.Current = candidate.Composer;
                active = candidate.Configuration;
            }
            catch
            {
                // On an ambiguous disk error never keep an active composer.
                selected.Current = null;
                active = null;
                recoveryRequired = true;
                throw new ProviderSetupRecoveryException();
            }
        }
        return Task.CompletedTask;
    }

    private Task ActivateModelAsync(ModelPrepared candidate, ProviderConfigurationStore.ProviderLease lease)
    {
        lock (sync)
        {
            if (recoveryRequired) throw new ProviderSetupRecoveryException();
            var config = candidate.Configuration;
            var oldModel = config.Provider == "chatgpt" ? saved.ChatGptModel : saved.OpenRouterModel;
            if (oldModel != candidate.OldModel) throw new InvalidOperationException("Saved configuration changed.");
            var next = config.Provider == "chatgpt"
                ? saved with { SelectedProvider = config.Provider, ChatGptModel = config.Model }
                : saved with { SelectedProvider = config.Provider, OpenRouterModel = config.Model };
            try
            {
                var marker = store.BeginProtectedWrite(lease);
                store.Save(next);
                marker.Complete();
                saved = next;
                selected.Current = candidate.Composer;
                active = config;
            }
            catch
            {
                selected.Current = null;
                active = null;
                recoveryRequired = true;
                throw new ProviderSetupRecoveryException();
            }
        }
        return Task.CompletedTask;
    }

    private Task ActivateNewAsync(NewPrepared candidate, ProviderConfigurationStore.ProviderLease lease)
    {
        try
        {
            var marker = store.BeginProtectedWrite(lease);
            var outcome = candidate.Pending.Commit();
            if (outcome != SetupConfigurationOutcome.Committed) throw new ProviderSetupRecoveryException();
            var next = store.Load();
            var config = candidate.Configuration;
            if (next.SelectedProvider != config.Provider ||
                (config.Provider == "chatgpt" ? next.ChatGptModel : next.OpenRouterModel) != config.Model)
                throw new ProviderSetupRecoveryException();
            var composer = createComposer(config);
            marker.Complete();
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
                recoveryRequired = true;
            }
            throw new ProviderSetupRecoveryException();
        }
    }

    public Task SetOfflineAsync()
    {
        lock (sync) { selected.Current = null; active = null; }
        using var lease = AcquireCurrent(requireSame: true);
        lock (sync)
        {
            // Disconnect even when persistence fails: never claim a safe active selection.
            selected.Current = null;
            active = null;
            if (recoveryRequired) throw new ProviderSetupRecoveryException();
            var next = saved with { SelectedProvider = "offline" };
            try
            {
                var marker = store.BeginProtectedWrite(lease);
                store.Save(next);
                marker.Complete();
                saved = next;
            }
            catch { recoveryRequired = true; throw new ProviderSetupRecoveryException(); }
        }
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string provider) =>
        throw new NotSupportedException("Credential removal is not implemented by this backend.");

    public async Task<RemovalResult> RemoveConfirmedAsync(string provider, CancellationToken cancellationToken)
    {
        if (removal is null || !supportsProvider(provider))
            return new(ProviderOperationStatus.Unsupported, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Unchanged);
        ProviderConfigurationStore.ProviderLease lease;
        try { lease = AcquireCurrent(requireSame: true); }
        catch (ProviderSetupRecoveryException) { return new(ProviderOperationStatus.RecoveryRequired, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Offline); }
        catch (IOException) { return new(ProviderOperationStatus.Busy, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Unchanged); }
        catch (InvalidOperationException) { return new(ProviderOperationStatus.Stale, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Offline); }
        using var heldLease = lease;
        if (recoveryRequired)
            return new(ProviderOperationStatus.RecoveryRequired, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Offline);
        var before = Snapshot().Active;
        ProviderCredentialRemovalResult result;
        ProviderConfigurationStore.ProtectedWrite marker;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            marker = store.BeginProtectedWrite(lease);
            result = await removal.RemoveAsync(provider, before?.Provider, () =>
            {
                lock (sync)
                {
                    selected.Current = null;
                    active = null;
                    var offline = saved with { SelectedProvider = "offline" };
                    store.Save(offline);
                    saved = offline;
                }
                return Task.CompletedTask;
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            lock (sync) { selected.Current = null; active = null; recoveryRequired = true; }
            return new(ProviderOperationStatus.RecoveryRequired, LocalRemovalOutcome.Unknown, RemoteRevocationOutcome.Unknown, PriorConfigurationState.Offline);
        }
        catch
        {
            lock (sync) { selected.Current = null; active = null; recoveryRequired = true; }
            return new(ProviderOperationStatus.RecoveryRequired, LocalRemovalOutcome.Unknown, RemoteRevocationOutcome.Unknown, PriorConfigurationState.Offline);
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
        {
            lock (sync) { selected.Current = null; active = null; recoveryRequired = true; }
            return new(ProviderOperationStatus.RecoveryRequired, local, remote, PriorConfigurationState.Offline);
        }
        try
        {
            lock (sync)
            {
                var next = provider == "chatgpt" ? saved with { ChatGptModel = null } : saved with { OpenRouterModel = null };
                store.Save(next);
                marker.Complete();
                saved = next;
                connectionRecovery.Remove(provider);
            }
            return new(ProviderOperationStatus.Succeeded, local, remote, prior);
        }
        catch
        {
            lock (sync) { selected.Current = null; active = null; recoveryRequired = true; }
            return new(ProviderOperationStatus.RecoveryRequired, local, remote, PriorConfigurationState.Offline);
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

    private sealed class ModelPrepared(ProviderConfiguration configuration, string? oldModel, IEntryComposer composer) : IPreparedProvider
    {
        public ProviderConfiguration Configuration { get; } = configuration;
        public string? OldModel { get; } = oldModel;
        public IEntryComposer Composer { get; } = composer;
        public string Disclosure => "Activation uses the exact selected model and may make multiple paid provider calls.";
        public void Dispose() { }
    }
}
