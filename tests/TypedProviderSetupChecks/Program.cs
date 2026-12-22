using Scryer;

static void Check(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine(name); }
var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Temp", "opencode", "typed-setup-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new ProviderConfigurationStore(directory);
    store.Save(new("offline", null, "saved-router"));
    var selected = new SelectedComposer();
    Pending? pending = null;
    var outcome = SetupConfigurationOutcome.Committed;
    var backend = new SavedProviderSettingsBackend(store, selected, _ => new SelectedComposer(), setup: (config, _) =>
    {
        pending = new(config, () =>
        {
            if (outcome == SetupConfigurationOutcome.Committed)
                store.Save(store.Load() with { SelectedProvider = config.Provider, ChatGptModel = config.Model });
            return outcome;
        });
        return Task.FromResult<IPendingProviderSetup>(pending);
    });
    await using var host = new ProviderSettingsCoordinator(new FakeSession(), backend);
    var typed = new SavedProviderCapabilities(host, true);
    Check(typed.Snapshot().Providers.All(p => p.SupportsNewAccount && p.SupportsExactModelEntry),
        "SETUP capabilities advertise available setup");
    var config = new ProviderConfiguration("chatgpt", "fixture-model");
    var proposal = await typed.PrepareNewAccountAsync(config, null, default);
    Check(proposal.Status == ProviderOperationStatus.Succeeded && proposal.Proposal?.ExpiresAt is not null &&
        pending is { Commits: 0 } && store.Load().ChatGptModel is null, "SETUP prepare is staged with expiry");
    Check(await typed.DeclineActivationAsync(proposal.Proposal!.Id) == ProviderOperationStatus.Canceled &&
        pending!.Disposed && pending.Commits == 0, "SETUP decline disposes without commit");
    proposal = await typed.PrepareNewAccountAsync(config, null, default);
    Check((await typed.ApproveActivationAsync(proposal.Proposal!.Id, null, default)).Status == ProviderOperationStatus.Succeeded &&
        selected.Current is not null && store.Load().ChatGptModel == config.Model, "SETUP approval commits then activates");
    Check((await typed.PrepareNewAccountAsync(config, null, default)).Status == ProviderOperationStatus.ExistingAccount,
        "SETUP existing account cannot be overwritten");
    await typed.SetOfflineAsync(default);

    // A separate fixture simulates a credential write whose result is unknown.
    var otherDir = Path.Combine(directory, "failure");
    var otherStore = new ProviderConfigurationStore(otherDir);
    otherStore.Save(new("offline", null, "router"));
    var otherSelected = new SelectedComposer();
    var failing = new SavedProviderSettingsBackend(otherStore, otherSelected, _ => new SelectedComposer(), setup:
        (c, _) => Task.FromResult<IPendingProviderSetup>(new Pending(c, () => SetupConfigurationOutcome.CredentialIndeterminate)));
    await using var failedHost = new ProviderSettingsCoordinator(new FakeSession(), failing);
    var failedTyped = new SavedProviderCapabilities(failedHost, true);
    var prior = await failedTyped.PrepareSavedSwitchAsync("openrouter", null, default);
    await failedTyped.ApproveActivationAsync(prior.Proposal!.Id, null, default);
    var failedProposal = await failedTyped.PrepareNewAccountAsync(config, null, default);
    var failedResult = await failedTyped.ApproveActivationAsync(failedProposal.Proposal!.Id, null, default);
    Check(failedResult.Status == ProviderOperationStatus.RecoveryRequired && otherSelected.Current is null &&
        failedTyped.Snapshot().RecoveryRequired && otherStore.Load().SelectedProvider == "offline",
        "SETUP ambiguous commit disconnects and reports recovery");
    Check((await failedTyped.SetOfflineAsync(default)).Status == ProviderOperationStatus.RecoveryRequired,
        "SETUP unresolved recovery blocks stale writes");

    var reconcileStore = new ProviderConfigurationStore(Path.Combine(directory, "reconcile"));
    var reconcileBackend = new SavedProviderSettingsBackend(reconcileStore, new SelectedComposer(), _ => new SelectedComposer(),
        setup: (c, _) => Task.FromResult<IPendingProviderSetup>(new Pending(c, () => SetupConfigurationOutcome.ConfigurationIndeterminate)));
    await using var reconcileHost = new ProviderSettingsCoordinator(new FakeSession(), reconcileBackend);
    var reconcile = new SavedProviderCapabilities(reconcileHost, true);
    var reconcileProposal = await reconcile.PrepareNewAccountAsync(config, null, default);
    var reconcileResult = await reconcile.ApproveActivationAsync(reconcileProposal.Proposal!.Id, null, default);
    Check(reconcileResult.Status == ProviderOperationStatus.RecoveryRequired && !reconcile.Snapshot().RecoveryRequired &&
        reconcile.Snapshot().Active is null && reconcileStore.Load().ChatGptModel == config.Model &&
        reconcileStore.Load().SelectedProvider == "offline", "SETUP confirmed credential reconciles model offline");
    Check((await reconcile.PrepareSavedSwitchAsync("chatgpt", null, default)).Status == ProviderOperationStatus.Succeeded,
        "SETUP reconciled model needs fresh approval");

    var cancelBackend = new SavedProviderSettingsBackend(new ProviderConfigurationStore(Path.Combine(directory, "cancel")),
        new SelectedComposer(), _ => new SelectedComposer(), setup: async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            throw new Exception("unreachable");
        });
    var cancelHost = new ProviderSettingsCoordinator(new FakeSession(), cancelBackend);
    var cancelTyped = new SavedProviderCapabilities(cancelHost, true);
    var waiting = cancelTyped.PrepareNewAccountAsync(config, null, default);
    await cancelHost.DisposeAsync();
    Check(waiting.IsCompleted && (await waiting).Status != ProviderOperationStatus.Succeeded,
        "SETUP shutdown cancels waiting preparation");
}
finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

sealed class Pending(ProviderConfiguration configuration, Func<SetupConfigurationOutcome> commit) : IPendingProviderSetup
{
    public ProviderConfiguration Configuration => configuration;
    public int Commits;
    public bool Disposed;
    public SetupConfigurationOutcome Commit(CancellationToken cancellationToken = default) { Commits++; return commit(); }
    public void Dispose() => Disposed = true;
}
sealed class FakeSession : IInquirySession
{
    public InquiryView Attach() => throw new NotSupportedException();
    public Task<bool> SubmitInquiryAsync(string inquiry) => Task.FromResult(true);
    public Task<bool> SubmitActionAsync(InquiryAction action) => Task.FromResult(true);
    public Task<bool> SelectRecordAsync(long menuId, int number) => Task.FromResult(true);
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number) => Task.FromResult(true);
}
