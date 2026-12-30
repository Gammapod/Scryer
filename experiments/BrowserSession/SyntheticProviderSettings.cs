using System.Diagnostics;
using Scryer;

// UI fixture: these provider names and credential flags are simulated; no secrets or network exist.
internal sealed class SyntheticProviderSettings(object gate, Func<bool> inquiryBusy, TimeSpan delay) : IProviderSettingsCapabilities
{
    private readonly Dictionary<string, ProviderConfiguration> saved = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ChatGPT"] = new("ChatGPT", "fixture/model-one"),
        ["OpenRouter"] = new("OpenRouter", "fixture/model-two")
    };
    private ProviderConfiguration? active;
    private (ActivationProposal Proposal, long Started)? activation;
    private (RemovalProposal Proposal, long Started)? removal;
    private bool recovery;
    internal bool Busy { get; private set; }
    private ProviderOperationStatus? Blocked(CancellationToken token) =>
        token.IsCancellationRequested ? ProviderOperationStatus.Canceled :
        recovery ? ProviderOperationStatus.RecoveryRequired :
        Busy || inquiryBusy() ? ProviderOperationStatus.Busy : null;
    private static bool Expired(long start) => Stopwatch.GetElapsedTime(start) >= TimeSpan.FromMinutes(5);
    private static PreparationResult Preparation(ProviderOperationStatus status) => new(status, null, PriorConfigurationState.Unchanged);
    private static ActivationResult Activation(ProviderOperationStatus status) => new(status, PriorConfigurationState.Unchanged);
    private static RemovalResult Removal(ProviderOperationStatus status) => new(status, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Unchanged);
    internal void SetFixtureRecovery(bool value)
    {
        lock (gate) { recovery = value; if (value) { active = null; activation = null; removal = null; } }
    }

    public ProviderCapabilitiesSnapshot Snapshot()
    {
        lock (gate)
        {
            ProviderCapability Capability(string name)
            {
                saved.TryGetValue(name, out var config);
                return new(name, ProviderPlatformSupport.Supported, config is not null, config,
                    config is null ? ModelDiscoverySupport.Unavailable : ModelDiscoverySupport.Available,
                    true, config is not null, false, config is not null)
                { SupportsSavedModelChange = config is not null, HasLocalCredential = config is not null };
            }
            return new([Capability("ChatGPT"), Capability("OpenRouter")], active) { RecoveryRequired = recovery };
        }
    }
    public ModelDiscoveryDisclosure GetModelDiscoveryDisclosure(string provider) =>
        new(provider, "SYNTHETIC FIXTURE ONLY — no network request", ["No data is sent; fixture labels only"], false, false, false, true)
        { ResultsMayBeIncomplete = true };

    public async Task<ModelDiscoveryResult> DiscoverModelsAsync(string provider, bool networkAuthorized, CancellationToken token)
    {
        lock (gate)
        {
            var blocked = Blocked(token);
            if (blocked is not null) return new(blocked.Value, []);
            if (!networkAuthorized) return new(ProviderOperationStatus.Canceled, []);
            if (!saved.ContainsKey(provider)) return new(ProviderOperationStatus.Unsupported, []);
            Busy = true;
        }
        try
        {
            await Task.Delay(delay, token);
            lock (gate)
            {
                if (token.IsCancellationRequested) return new(ProviderOperationStatus.Canceled, []);
                if (recovery) return new(ProviderOperationStatus.RecoveryRequired, []);
                return new(ProviderOperationStatus.Succeeded,
                    [new("fixture/model-one", "Synthetic model one"), new("fixture/model-two", "Synthetic model two")])
                    { ResultsMayBeIncomplete = true };
            }
        }
        catch (OperationCanceledException) { return new(ProviderOperationStatus.Canceled, []); }
        finally { lock (gate) Busy = false; }
    }
    public Task<PreparationResult> PrepareSavedSwitchAsync(string provider, IProgress<ProviderOperationProgress>? progress, CancellationToken token)
    {
        lock (gate)
        {
            var blocked = Blocked(token);
            if (blocked is not null) return Task.FromResult(Preparation(blocked.Value));
            if (!saved.TryGetValue(provider, out var config)) return Task.FromResult(Preparation(ProviderOperationStatus.Unsupported));
            return Task.FromResult(Prepare(config));
        }
    }
    public Task<PreparationResult> PrepareSavedModelChangeAsync(ProviderConfiguration config, IProgress<ProviderOperationProgress>? progress, CancellationToken token)
    {
        lock (gate)
        {
            var blocked = Blocked(token);
            if (blocked is not null) return Task.FromResult(Preparation(blocked.Value));
            if (!saved.TryGetValue(config.Provider, out var previous) || string.IsNullOrWhiteSpace(config.Model) ||
                config.Model.Length > 128 || config.Model.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || "-_. /:".Contains(ch))) || config.Model.Contains(' '))
                return Task.FromResult(Preparation(ProviderOperationStatus.Unsupported));
            return Task.FromResult(Prepare(new(previous.Provider, config.Model)));
        }
    }
    private PreparationResult Prepare(ProviderConfiguration config)
    {
        removal = null;
        var proposal = new ActivationProposal(Guid.NewGuid(), new(config, "SYNTHETIC FIXTURE ONLY — no provider",
            ["No data is transmitted"], false, "No real costs; no inference")) { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5) };
        activation = (proposal, Stopwatch.GetTimestamp());
        return new(ProviderOperationStatus.Succeeded, proposal, PriorConfigurationState.Unchanged);
    }
    public Task<PreparationResult> PrepareNewAccountAsync(ProviderConfiguration config, IProgress<ProviderOperationProgress>? progress, CancellationToken token) =>
        Task.FromResult(Preparation(ProviderOperationStatus.Unsupported));
    public Task<ActivationResult> ApproveActivationAsync(Guid id, IProgress<ProviderOperationProgress>? progress, CancellationToken token)
    {
        lock (gate)
        {
            var blocked = Blocked(token);
            if (blocked is not null) { if (blocked == ProviderOperationStatus.Canceled) activation = null; return Task.FromResult(Activation(blocked.Value)); }
            if (activation is not { } pending || pending.Proposal.Id != id || Expired(pending.Started))
                return Task.FromResult(Activation(ProviderOperationStatus.Stale));
            activation = null;
            var config = pending.Proposal.Disclosure.Configuration;
            saved[config.Provider] = config;
            active = config;
            return Task.FromResult(Activation(ProviderOperationStatus.Succeeded));
        }
    }
    public Task<ProviderOperationStatus> DeclineActivationAsync(Guid id)
    {
        lock (gate)
        {
            if (activation is not { } pending || pending.Proposal.Id != id || Expired(pending.Started)) return Task.FromResult(ProviderOperationStatus.Stale);
            activation = null;
            return Task.FromResult(ProviderOperationStatus.Succeeded);
        }
    }
    public Task<ActivationResult> SetOfflineAsync(CancellationToken token)
    {
        lock (gate)
        {
            var blocked = Blocked(token);
            if (blocked is not null) return Task.FromResult(Activation(blocked.Value));
            activation = null; removal = null; active = null;
            return Task.FromResult(Activation(ProviderOperationStatus.Succeeded));
        }
    }
    public Task<RemovalPreparationResult> PrepareRemovalAsync(string provider, CancellationToken token)
    {
        lock (gate)
        {
            var blocked = Blocked(token);
            if (blocked is not null) return Task.FromResult(new RemovalPreparationResult(blocked.Value, null));
            if (!saved.TryGetValue(provider, out var config)) return Task.FromResult(new RemovalPreparationResult(ProviderOperationStatus.Unsupported, null));
            activation = null;
            var proposal = new RemovalProposal(Guid.NewGuid(), new(config.Provider, "Remove synthetic in-memory entry only", "No remote action exists", false, null))
                { ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5) };
            removal = (proposal, Stopwatch.GetTimestamp());
            return Task.FromResult(new RemovalPreparationResult(ProviderOperationStatus.Succeeded, proposal));
        }
    }
    public Task<RemovalResult> ConfirmRemovalAsync(Guid id, IProgress<ProviderOperationProgress>? progress, CancellationToken token)
    {
        lock (gate)
        {
            var blocked = Blocked(token);
            if (blocked is not null) { if (blocked == ProviderOperationStatus.Canceled) removal = null; return Task.FromResult(Removal(blocked.Value)); }
            if (removal is not { } pending || pending.Proposal.Id != id || Expired(pending.Started)) return Task.FromResult(Removal(ProviderOperationStatus.Stale));
            removal = null;
            saved.Remove(pending.Proposal.Disclosure.Provider);
            var wasActive = string.Equals(active?.Provider, pending.Proposal.Disclosure.Provider, StringComparison.OrdinalIgnoreCase);
            if (wasActive) active = null;
            return Task.FromResult(new RemovalResult(ProviderOperationStatus.Succeeded, LocalRemovalOutcome.Deleted, RemoteRevocationOutcome.NotAttempted,
                wasActive ? PriorConfigurationState.Offline : PriorConfigurationState.Unchanged));
        }
    }
    public Task<ProviderOperationStatus> DeclineRemovalAsync(Guid id)
    {
        lock (gate)
        {
            if (removal is not { } pending || pending.Proposal.Id != id || Expired(pending.Started)) return Task.FromResult(ProviderOperationStatus.Stale);
            removal = null;
            return Task.FromResult(ProviderOperationStatus.Succeeded);
        }
    }
}
