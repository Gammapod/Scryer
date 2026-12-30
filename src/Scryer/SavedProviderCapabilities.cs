namespace Scryer;

public enum SavedProviderPlatform { Unsupported, Windows, MacOS }

// Capabilities reflect the injected coordinator; unsupported operations are not simulated.
public sealed class SavedProviderCapabilities(IProviderSettings settings, SavedProviderPlatform platform)
    : IProviderSettingsCapabilities
{
    public SavedProviderCapabilities(IProviderSettings settings, bool windowsCredentialsAvailable)
        : this(settings, windowsCredentialsAvailable ? SavedProviderPlatform.Windows : SavedProviderPlatform.Unsupported) { }

    internal static bool SupportsProvider(SavedProviderPlatform platform, string provider) =>
        provider == "openrouter" && platform is SavedProviderPlatform.Windows or SavedProviderPlatform.MacOS ||
        provider == "chatgpt" && platform == SavedProviderPlatform.Windows;

    private bool SupportsProvider(string provider) => SupportsProvider(platform, provider);
    private readonly SemaphoreSlim operations = new(1, 1);
    private readonly object sync = new();
    private readonly Dictionary<Guid, ProviderConfiguration> proposals = [];
    private readonly Dictionary<Guid, (string Provider, ProviderConfiguration? Configuration)> removalProposals = [];
    private long removalStagedAt;
    private Timer? removalExpiry;
    private static readonly TimeSpan RemovalLifetime = TimeSpan.FromMinutes(5);

    public ProviderCapabilitiesSnapshot Snapshot()
    {
        var snapshot = settings.Snapshot();
        return new(new[] { Capability("chatgpt", snapshot), Capability("openrouter", snapshot) }, snapshot.Active)
            { RecoveryRequired = snapshot.RecoveryRequired };
    }

    private ProviderCapability Capability(string provider, ProviderSettingsSnapshot snapshot)
    {
        var config = snapshot.Saved.SingleOrDefault(x => x.Provider == provider);
        var supported = SupportsProvider(provider);
        return new(provider, supported ? ProviderPlatformSupport.Supported : ProviderPlatformSupport.Unsupported,
            config is not null, config, supported && !snapshot.RecoveryRequired && settings is IProviderDiscoveryCoordinator discovery && discovery.SupportsDiscovery(provider)
                ? ModelDiscoverySupport.Available : ModelDiscoverySupport.Unavailable,
            supported && !snapshot.RecoveryRequired && settings is IProviderSetupCoordinator { SupportsNewAccount: true },
            supported && !snapshot.RecoveryRequired,
            supported && !snapshot.RecoveryRequired && settings is IProviderSetupCoordinator { SupportsNewAccount: true },
            supported && !snapshot.RecoveryRequired && settings is IProviderRemovalCoordinator { SupportsRemoval: true })
        {
            SupportsSavedModelChange = (config is not null || snapshot.ConnectedProviders.Contains(provider)) &&
                !snapshot.ConnectionRecoveryProviders.Contains(provider) && supported && !snapshot.RecoveryRequired &&
                settings is IProviderModelChangeCoordinator { SupportsSavedModelChange: true },
            HasLocalCredential = snapshot.ConnectedProviders.Contains(provider),
            ConnectionRecoveryRequired = snapshot.ConnectionRecoveryProviders.Contains(provider),
            SupportsConnection = supported && !snapshot.RecoveryRequired &&
                settings is IProviderConnectionCoordinator { SupportsConnection: true }
        };
    }

    public async Task<ActivationResult> ConnectAccountAsync(string provider,
        IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (!operations.Wait(0)) return new(ProviderOperationStatus.Busy, PriorConfigurationState.Unchanged);
        try
        {
            if (cancellationToken.IsCancellationRequested) return new(ProviderOperationStatus.Canceled, PriorConfigurationState.Unchanged);
            if (!SupportsProvider(provider) || settings is not IProviderConnectionCoordinator { SupportsConnection: true } coordinator)
                return new(ProviderOperationStatus.Unsupported, PriorConfigurationState.Unchanged);
            var result = await coordinator.ConnectAsync(provider, progress, cancellationToken).ConfigureAwait(false);
            if (result.Status != ProviderOperationStatus.Busy)
                lock (sync) proposals.Clear();
            return result;
        }
        finally { operations.Release(); }
    }

    public ModelDiscoveryDisclosure GetModelDiscoveryDisclosure(string provider) =>
        new(provider, provider == "chatgpt" ? "OpenAI" : "OpenRouter",
            provider == "openrouter" ? ["OpenRouter account credential and network address"] :
            provider == "chatgpt" ? ["ChatGPT access credential; refresh credential if refresh is needed (cancellation or failure during refresh may require recovery); network address"] : [], provider == "chatgpt",
            provider is "chatgpt" or "openrouter", true, true) { ResultsMayBeIncomplete = true };

    public async Task<ModelDiscoveryResult> DiscoverModelsAsync(string provider, bool networkAuthorized, CancellationToken cancellationToken)
    {
        if (!networkAuthorized) return new(ProviderOperationStatus.Canceled, []);
        if (cancellationToken.IsCancellationRequested) return new(ProviderOperationStatus.Canceled, []);
        if (!operations.Wait(0)) return new(ProviderOperationStatus.Busy, []);
        try
        {
            if (!SupportsProvider(provider) || settings is not IProviderDiscoveryCoordinator discovery || !discovery.SupportsDiscovery(provider))
                return new(ProviderOperationStatus.Unsupported, []);
            return await discovery.DiscoverAsync(provider, networkAuthorized, cancellationToken).ConfigureAwait(false);
        }
        finally { operations.Release(); }
    }

    public async Task<PreparationResult> PrepareNewAccountAsync(ProviderConfiguration configuration,
        IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (!operations.Wait(0)) return new(ProviderOperationStatus.Busy, null, PriorConfigurationState.Unchanged);
        try
        {
            if (cancellationToken.IsCancellationRequested) return new(ProviderOperationStatus.Canceled, null, PriorConfigurationState.Unchanged);
            var snapshot = settings.Snapshot();
            if (snapshot.RecoveryRequired) return new(ProviderOperationStatus.RecoveryRequired, null, PriorConfigurationState.Offline);
            if (!SupportsProvider(configuration.Provider) || settings is not IProviderSetupCoordinator { SupportsNewAccount: true } setup)
                return new(ProviderOperationStatus.Unsupported, null, PriorConfigurationState.Unchanged);
            if (snapshot.Saved.Any(x => x.Provider == configuration.Provider))
                return new(ProviderOperationStatus.ExistingAccount, null, PriorConfigurationState.Unchanged);
            progress?.Report(new(ProviderOperationPhase.WaitingForUser, true));
            ProviderSetupProposal? proposal;
            try { proposal = await setup.PrepareNewAsync(configuration, cancellationToken).ConfigureAwait(false); }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                { return new(ProviderOperationStatus.Canceled, null, PriorConfigurationState.Unchanged); }
            catch (ProviderSetupRecoveryException)
                { return new(ProviderOperationStatus.RecoveryRequired, null, PriorConfigurationState.Offline); }
            catch (ProviderExistingCredentialException)
                { return new(ProviderOperationStatus.ExistingAccount, null, PriorConfigurationState.Unchanged); }
            catch { return new(ProviderOperationStatus.Failed, null, PriorConfigurationState.Unchanged); }
            if (proposal is null)
                return new(cancellationToken.IsCancellationRequested ? ProviderOperationStatus.Canceled : ProviderOperationStatus.Busy,
                    null, PriorConfigurationState.Unchanged);
            lock (sync) { proposals.Clear(); proposals[proposal.Id] = configuration; }
            return new(ProviderOperationStatus.Succeeded,
                new ActivationProposal(proposal.Id, Disclosure(configuration)) { ExpiresAt = proposal.ExpiresAt },
                PriorConfigurationState.Unchanged);
        }
        finally { operations.Release(); }
    }

    public async Task<PreparationResult> PrepareSavedSwitchAsync(string provider,
        IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (!operations.Wait(0)) return new(ProviderOperationStatus.Busy, null, PriorConfigurationState.Unchanged);
        try
        {
            if (cancellationToken.IsCancellationRequested) return new(ProviderOperationStatus.Canceled, null, PriorConfigurationState.Unchanged);
            if (!SupportsProvider(provider))
                return new(ProviderOperationStatus.Unsupported, null, PriorConfigurationState.Unchanged);
            var snapshot = settings.Snapshot();
            if (snapshot.RecoveryRequired) return new(ProviderOperationStatus.RecoveryRequired, null, PriorConfigurationState.Offline);
            var configuration = snapshot.Saved.SingleOrDefault(x => x.Provider == provider);
            if (configuration is null) return new(ProviderOperationStatus.Unsupported, null, PriorConfigurationState.Unchanged);
            progress?.Report(new(ProviderOperationPhase.Preparing, true));
            ProviderSetupProposal? proposal;
            try { proposal = await settings.PrepareAsync(configuration, cancellationToken).ConfigureAwait(false); }
            catch (ProviderSetupRecoveryException) { return new(ProviderOperationStatus.RecoveryRequired, null, PriorConfigurationState.Unchanged); }
            catch { return new(ProviderOperationStatus.Failed, null, PriorConfigurationState.Unchanged); }
            if (proposal is null)
                return new(cancellationToken.IsCancellationRequested ? ProviderOperationStatus.Canceled : ProviderOperationStatus.Busy,
                    null, PriorConfigurationState.Unchanged);
            lock (sync) { proposals.Clear(); proposals[proposal.Id] = configuration; }
            return new(ProviderOperationStatus.Succeeded,
                new ActivationProposal(proposal.Id, Disclosure(configuration)) { ExpiresAt = proposal.ExpiresAt },
                PriorConfigurationState.Unchanged);
        }
        finally { operations.Release(); }
    }

    public async Task<PreparationResult> PrepareSavedModelChangeAsync(ProviderConfiguration configuration,
        IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (!operations.Wait(0)) return new(ProviderOperationStatus.Busy, null, PriorConfigurationState.Unchanged);
        try
        {
            if (cancellationToken.IsCancellationRequested) return new(ProviderOperationStatus.Canceled, null, PriorConfigurationState.Unchanged);
            var snapshot = settings.Snapshot();
            if (snapshot.RecoveryRequired) return new(ProviderOperationStatus.RecoveryRequired, null, PriorConfigurationState.Offline);
            if (configuration is null || !SupportsProvider(configuration.Provider) ||
                settings is not IProviderModelChangeCoordinator { SupportsSavedModelChange: true } coordinator ||
                (!snapshot.Saved.Any(x => x.Provider == configuration.Provider) &&
                 !snapshot.ConnectedProviders.Contains(configuration.Provider)))
                return new(ProviderOperationStatus.Unsupported, null, PriorConfigurationState.Unchanged);
            progress?.Report(new(ProviderOperationPhase.Preparing, true));
            ProviderSetupProposal? proposal;
            try { proposal = await coordinator.PrepareModelChangeAsync(configuration, cancellationToken).ConfigureAwait(false); }
            catch (ProviderSetupRecoveryException) { return new(ProviderOperationStatus.RecoveryRequired, null, PriorConfigurationState.Offline); }
            catch { return new(ProviderOperationStatus.Failed, null, PriorConfigurationState.Unchanged); }
            if (proposal is null)
                return new(cancellationToken.IsCancellationRequested ? ProviderOperationStatus.Canceled : ProviderOperationStatus.Busy,
                    null, PriorConfigurationState.Unchanged);
            lock (sync) { proposals.Clear(); proposals[proposal.Id] = configuration; }
            return new(ProviderOperationStatus.Succeeded,
                new ActivationProposal(proposal.Id, Disclosure(configuration)) { ExpiresAt = proposal.ExpiresAt },
                PriorConfigurationState.Unchanged);
        }
        finally { operations.Release(); }
    }

    public async Task<ActivationResult> ApproveActivationAsync(Guid proposalId,
        IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (!operations.Wait(0)) return new(ProviderOperationStatus.Busy, PriorConfigurationState.Unchanged);
        try
        {
            lock (sync) if (!proposals.ContainsKey(proposalId)) return new(ProviderOperationStatus.Stale, PriorConfigurationState.Unchanged);
            if (cancellationToken.IsCancellationRequested)
            {
                var declined = await settings.ApproveAsync(proposalId, false).ConfigureAwait(false);
                if (declined == ProviderSettingsResult.Busy) return new(ProviderOperationStatus.Busy, PriorConfigurationState.Unchanged);
                lock (sync) proposals.Remove(proposalId);
                return new(ProviderOperationStatus.Canceled, PriorConfigurationState.Unchanged);
            }
            var before = settings.Snapshot().Active;
            progress?.Report(new(ProviderOperationPhase.Committing, false));
            if (cancellationToken.IsCancellationRequested)
            {
                var declined = await settings.ApproveAsync(proposalId, false).ConfigureAwait(false);
                if (declined == ProviderSettingsResult.Busy) return new(ProviderOperationStatus.Busy, PriorConfigurationState.Unchanged);
                lock (sync) proposals.Remove(proposalId);
                return new(ProviderOperationStatus.Canceled, PriorConfigurationState.Unchanged);
            }
            var result = await settings.ApproveAsync(proposalId, true).ConfigureAwait(false);
            if (result != ProviderSettingsResult.Busy) lock (sync) proposals.Remove(proposalId);
            return new(Map(result), Prior(before, settings.Snapshot().Active, result));
        }
        finally { operations.Release(); }
    }

    public async Task<ProviderOperationStatus> DeclineActivationAsync(Guid proposalId)
    {
        if (!operations.Wait(0)) return ProviderOperationStatus.Busy;
        try
        {
            var result = await settings.ApproveAsync(proposalId, false).ConfigureAwait(false);
            if (result != ProviderSettingsResult.Busy) lock (sync) proposals.Remove(proposalId);
            return Map(result);
        }
        finally { operations.Release(); }
    }

    public async Task<ActivationResult> SetOfflineAsync(CancellationToken cancellationToken)
    {
        if (!operations.Wait(0)) return new(ProviderOperationStatus.Busy, PriorConfigurationState.Unchanged);
        try
        {
            if (cancellationToken.IsCancellationRequested) return new(ProviderOperationStatus.Canceled, PriorConfigurationState.Unchanged);
            var before = settings.Snapshot().Active;
            var result = await settings.SetOfflineAsync().ConfigureAwait(false);
            if (result != ProviderSettingsResult.Busy) lock (sync) proposals.Clear();
            return new(Map(result), Prior(before, settings.Snapshot().Active, result));
        }
        finally { operations.Release(); }
    }

    public Task<RemovalPreparationResult> PrepareRemovalAsync(string provider, CancellationToken cancellationToken)
    {
        if (!operations.Wait(0)) return Task.FromResult(new RemovalPreparationResult(ProviderOperationStatus.Busy, null));
        try
        {
            if (cancellationToken.IsCancellationRequested) return Task.FromResult(new RemovalPreparationResult(ProviderOperationStatus.Canceled, null));
            if (!SupportsProvider(provider) || settings is not IProviderRemovalCoordinator { SupportsRemoval: true })
                return Task.FromResult(new RemovalPreparationResult(ProviderOperationStatus.Unsupported, null));
            var snapshot = settings.Snapshot();
            var configuration = snapshot.Saved.SingleOrDefault(x => x.Provider == provider);
            if (configuration is null && !snapshot.ConnectedProviders.Contains(provider))
                return Task.FromResult(new RemovalPreparationResult(ProviderOperationStatus.Unsupported, null));
            var id = Guid.NewGuid();
            lock (sync)
            {
                removalProposals.Clear();
                removalExpiry?.Dispose();
                removalProposals[id] = (provider, configuration);
                removalStagedAt = System.Diagnostics.Stopwatch.GetTimestamp();
                removalExpiry = new Timer(_ => ExpireRemoval(id), null, RemovalLifetime, Timeout.InfiniteTimeSpan);
            }
            var disclosure = new RemovalDisclosure(provider, "Remove the saved local credentials and model after confirmation.",
                provider == "chatgpt" ? "Attempt to revoke the ChatGPT credentials with OpenAI." : "Local deletion does not revoke the OpenRouter key.",
                true, provider == "openrouter" ? "Revoke the key in OpenRouter key management." : null);
            return Task.FromResult(new RemovalPreparationResult(ProviderOperationStatus.Succeeded,
                new RemovalProposal(id, disclosure) { ExpiresAt = DateTimeOffset.UtcNow + RemovalLifetime }));
        }
        finally { operations.Release(); }
    }

    public async Task<RemovalResult> ConfirmRemovalAsync(Guid proposalId, IProgress<ProviderOperationProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (!operations.Wait(0)) return new(ProviderOperationStatus.Busy, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Unchanged);
        try
        {
            (string Provider, ProviderConfiguration? Configuration) proposal;
            bool found;
            lock (sync)
            {
                if (System.Diagnostics.Stopwatch.GetElapsedTime(removalStagedAt) >= RemovalLifetime)
                    removalProposals.Clear();
                found = removalProposals.TryGetValue(proposalId, out proposal);
            }
            var snapshot = settings.Snapshot();
            if (!found || (proposal.Configuration is not null ? !snapshot.Saved.Contains(proposal.Configuration) :
                !snapshot.ConnectedProviders.Contains(proposal.Provider) || snapshot.Saved.Any(x => x.Provider == proposal.Provider)))
                return new(ProviderOperationStatus.Stale, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Unchanged);
            if (cancellationToken.IsCancellationRequested)
            {
                lock (sync) removalProposals.Remove(proposalId);
                return new(ProviderOperationStatus.Canceled, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Unchanged);
            }
            progress?.Report(new(ProviderOperationPhase.Committing, false));
            var result = await ((IProviderRemovalCoordinator)settings).RemoveConfirmedAsync(proposal.Provider, proposal.Configuration, cancellationToken).ConfigureAwait(false);
            if (result.Status != ProviderOperationStatus.Busy) lock (sync) { removalProposals.Remove(proposalId); proposals.Clear(); }
            return result;
        }
        finally { operations.Release(); }
    }

    private void ExpireRemoval(Guid id)
    {
        lock (sync)
        {
            if (!removalProposals.Remove(id)) return;
            removalExpiry?.Dispose();
            removalExpiry = null;
        }
    }

    public Task<ProviderOperationStatus> DeclineRemovalAsync(Guid proposalId)
    {
        if (!operations.Wait(0)) return Task.FromResult(ProviderOperationStatus.Busy);
        try
        {
            lock (sync) return Task.FromResult(removalProposals.Remove(proposalId) ? ProviderOperationStatus.Canceled : ProviderOperationStatus.Stale);
        }
        finally { operations.Release(); }
    }

    private static ActivationDisclosure Disclosure(ProviderConfiguration configuration) =>
        new(configuration, configuration.Provider == "chatgpt" ? "OpenAI" : "OpenRouter",
            ["inquiries", "selected excerpts or full article bodies", "graph information", "conversation history"],
            true, (configuration.Provider == "chatgpt"
                ? "Credentials may be refreshed and the model catalog requested. " : "") +
                "Usage may be paid or count against your plan; prices and availability may change.");

    private static ProviderOperationStatus Map(ProviderSettingsResult result) => result switch
    {
        ProviderSettingsResult.Applied => ProviderOperationStatus.Succeeded,
        ProviderSettingsResult.Busy => ProviderOperationStatus.Busy,
        ProviderSettingsResult.Canceled => ProviderOperationStatus.Canceled,
        ProviderSettingsResult.Stale => ProviderOperationStatus.Stale,
        ProviderSettingsResult.RecoveryRequired => ProviderOperationStatus.RecoveryRequired,
        _ => ProviderOperationStatus.Failed
    };

    private static PriorConfigurationState Prior(ProviderConfiguration? before, ProviderConfiguration? after,
        ProviderSettingsResult result) => result == ProviderSettingsResult.Applied
        ? after is null ? PriorConfigurationState.Offline : PriorConfigurationState.Unknown
        : before == after ? PriorConfigurationState.Unchanged
        : after is null ? PriorConfigurationState.Offline : PriorConfigurationState.Unknown;
}
