using Scryer;

static void Check(bool ok, string name) { if (!ok) throw new Exception(name); Console.WriteLine(name); }
var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Temp", "opencode", "typed-setup-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new ProviderConfigurationStore(directory);
    store.Save(new("offline", null, "saved-router"));
    var selected = new SelectedComposer();
    using var sessionLease = store.AcquireLease();
    Pending? pending = null;
    var outcome = SetupConfigurationOutcome.Committed;
    var setupMarkerObserved = false;
    var backend = new SavedProviderSettingsBackend(store, selected, _ => new SelectedComposer(), setup: (config, _) =>
    {
        pending = new(config, () =>
        {
            setupMarkerObserved = store.RecoveryRequired;
            if (outcome == SetupConfigurationOutcome.Committed)
                store.Save(store.Load() with { SelectedProvider = config.Provider, ChatGptModel = config.Model });
            return outcome;
        });
        return Task.FromResult<IPendingProviderSetup>(pending);
    }, sessionLease: sessionLease);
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
        selected.Current is not null && store.Load().ChatGptModel == config.Model && setupMarkerObserved &&
        !store.RecoveryRequired, "SETUP approval commits then activates");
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
        failedTyped.Snapshot().RecoveryRequired && otherStore.RecoveryRequired,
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
    Check(reconcileResult.Status == ProviderOperationStatus.RecoveryRequired && reconcile.Snapshot().RecoveryRequired &&
        reconcile.Snapshot().Active is null && reconcileStore.RecoveryRequired,
        "SETUP indeterminate configuration requires independent recovery");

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

    var connectionStore = new ProviderConfigurationStore(Path.Combine(directory, "connection"));
    connectionStore.Save(new("offline", null, "router"));
    using var connectionLease = connectionStore.AcquireLease();
    var connected = new HashSet<string>(StringComparer.Ordinal) { "openrouter" };
    var connectionSelected = new SelectedComposer();
    var connectionOutcome = CredentialCommitOutcome.Committed;
    var markerObserved = false;
    var connectionBackend = new SavedProviderSettingsBackend(connectionStore, connectionSelected, _ => new SelectedComposer(),
        connection: (provider, _) => Task.FromResult<IPendingProviderConnection>(
            new FakeConnection(provider, () =>
            {
                markerObserved = connectionStore.RecoveryRequired;
                if (connectionOutcome == CredentialCommitOutcome.Committed) connected.Add(provider);
                return connectionOutcome;
            })),
        hasCredential: connected.Contains, sessionLease: connectionLease);
    await using var connectionHost = new ProviderSettingsCoordinator(new FakeSession(), connectionBackend);
    var connectionTyped = new SavedProviderCapabilities(connectionHost, true);
    var existing = await connectionTyped.PrepareSavedSwitchAsync("openrouter", null, default);
    await connectionTyped.ApproveActivationAsync(existing.Proposal!.Id, null, default);
    var beforeConnection = connectionStore.Load();
    var connect = await connectionTyped.ConnectAccountAsync("chatgpt", null, default);
    var chatCapability = connectionTyped.Snapshot().Providers.Single(p => p.Provider == "chatgpt");
    Check(connect.Status == ProviderOperationStatus.Succeeded && chatCapability.HasLocalCredential &&
        chatCapability.SavedConfiguration is null && chatCapability.SupportsSavedModelChange &&
        connectionTyped.Snapshot().Active?.Provider == "openrouter" && connectionStore.Load() == beforeConnection &&
        markerObserved && !connectionStore.RecoveryRequired,
        "CONNECTION credential only preserves active and permits first model");
    Check((await connectionTyped.ConnectAccountAsync("chatgpt", null, default)).Status == ProviderOperationStatus.ExistingAccount,
        "CONNECTION existing account cannot be replaced");
    var firstModel = await connectionTyped.PrepareSavedModelChangeAsync(config, null, default);
    Check(firstModel.Status == ProviderOperationStatus.Succeeded && connectionStore.Load() == beforeConnection,
        "CONNECTION first model requires approval");
    Check((await connectionTyped.ApproveActivationAsync(firstModel.Proposal!.Id, null, default)).Status == ProviderOperationStatus.Succeeded &&
        connectionStore.Load().ChatGptModel == config.Model, "CONNECTION first model activation commits exact model");

    var unknownStore = new ProviderConfigurationStore(Path.Combine(directory, "unknown-connection"));
    var unknownBackend = new SavedProviderSettingsBackend(unknownStore, new SelectedComposer(), _ => new SelectedComposer(),
        connection: (provider, _) => Task.FromResult<IPendingProviderConnection>(new FakeConnection(provider, () => CredentialCommitOutcome.Indeterminate)),
        hasCredential: _ => false);
    await using var unknownHost = new ProviderSettingsCoordinator(new FakeSession(), unknownBackend);
    var unknownTyped = new SavedProviderCapabilities(unknownHost, true);
    Check((await unknownTyped.ConnectAccountAsync("chatgpt", null, default)).Status == ProviderOperationStatus.RecoveryRequired &&
        unknownTyped.Snapshot().RecoveryRequired &&
        (await unknownTyped.ConnectAccountAsync("chatgpt", null, default)).Status == ProviderOperationStatus.RecoveryRequired,
        "CONNECTION ambiguous commit blocks retry");
    var restarted = new SavedProviderSettingsBackend(new ProviderConfigurationStore(Path.Combine(directory, "unknown-connection")),
        new SelectedComposer(), _ => throw new Exception("must not construct composer"));
    Check(restarted.Snapshot().RecoveryRequired && restarted.Snapshot().Active is null,
        "RECOVERY marker survives backend restart");
    Check(unknownTyped.Snapshot().Providers.All(p => !p.SupportsNewAccount && !p.SupportsSavedModelChange &&
        !p.SupportsConnection && !p.SupportsExactModelEntry), "RECOVERY capabilities disabled");
    var blockedPath = Path.Combine(directory, "marker-failure");
    var blockedStore = new ProviderConfigurationStore(blockedPath);
    var commits = 0;
    var blockedBackend = new SavedProviderSettingsBackend(blockedStore, new SelectedComposer(), _ => new SelectedComposer(),
        connection: (provider, _) => Task.FromResult<IPendingProviderConnection>(new FakeConnection(provider, () =>
        { commits++; return CredentialCommitOutcome.Committed; })), hasCredential: _ => false);
    Directory.CreateDirectory(Path.Combine(blockedPath, ProviderConfigurationStore.FileName + ".recovery"));
    Check((await blockedBackend.ConnectAsync("chatgpt", null, default)).Status == ProviderOperationStatus.RecoveryRequired &&
        commits == 0, "RECOVERY marker creation failure prevents credential mutation");
    var refused = false;
    try { _ = new SavedProviderSettingsBackend(blockedStore, new SelectedComposer(), _ => new SelectedComposer()); }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { refused = true; }
    Check(refused, "RECOVERY unreadable marker fails closed on restart");
    var tamperPath = Path.Combine(directory, "marker-owner");
    var tamperStore = new ProviderConfigurationStore(tamperPath);
    var tamperBackend = new SavedProviderSettingsBackend(tamperStore, new SelectedComposer(), _ => new SelectedComposer(),
        connection: (provider, _) => Task.FromResult<IPendingProviderConnection>(new FakeConnection(provider, () =>
        {
            File.WriteAllBytes(Path.Combine(tamperPath, ProviderConfigurationStore.FileName + ".recovery"), [9]);
            return CredentialCommitOutcome.Committed;
        })), hasCredential: _ => false);
    Check((await tamperBackend.ConnectAsync("chatgpt", null, default)).Status == ProviderOperationStatus.RecoveryRequired &&
        tamperStore.RecoveryRequired, "RECOVERY changed marker is not cleared");
    Check((await unknownTyped.ConnectAccountAsync("openrouter", null, new CancellationToken(true))).Status == ProviderOperationStatus.Canceled,
        "CONNECTION pre-cancellation does not commit");

    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var lateCommits = 0;
    var late = new FakeConnection("chatgpt", () => { lateCommits++; return CredentialCommitOutcome.Committed; });
    var gatedBackend = new SavedProviderSettingsBackend(new ProviderConfigurationStore(Path.Combine(directory, "gated-connection")),
        new SelectedComposer(), _ => new SelectedComposer(), connection: async (_, _) =>
        {
            entered.SetResult();
            await release.Task;
            return late;
        }, hasCredential: _ => false);
    await using var gatedHost = new ProviderSettingsCoordinator(new FakeSession(), gatedBackend);
    var gatedTyped = new SavedProviderCapabilities(gatedHost, true);
    using var cancelConnection = new CancellationTokenSource();
    var inFlight = gatedTyped.ConnectAccountAsync("chatgpt", null, cancelConnection.Token);
    await entered.Task;
    Check(!await gatedHost.SubmitInquiryAsync("fixture") &&
        (await gatedTyped.ConnectAccountAsync("openrouter", null, default)).Status == ProviderOperationStatus.Busy,
        "CONNECTION staging excludes inquiry and settings");
    cancelConnection.Cancel();
    release.SetResult();
    Check((await inFlight).Status == ProviderOperationStatus.Canceled && late.Disposed && lateCommits == 0,
        "CONNECTION late canceled staging disposes without commit");

    var noModelCredentials = new HashSet<string> { "openrouter" };
    var noModelBackend = new SavedProviderSettingsBackend(
        new ProviderConfigurationStore(Path.Combine(directory, "remove-no-model")), new SelectedComposer(), _ => new SelectedComposer(),
        removal: new WindowsProviderCredentialRemoval(_ => Task.CompletedTask, () => noModelCredentials.Remove("openrouter")),
        hasCredential: noModelCredentials.Contains);
    await using var noModelHost = new ProviderSettingsCoordinator(new FakeSession(), noModelBackend);
    var noModelTyped = new SavedProviderCapabilities(noModelHost, true);
    var removeNoModel = await noModelTyped.PrepareRemovalAsync("openrouter", default);
    Check(removeNoModel.Status == ProviderOperationStatus.Succeeded &&
        (await noModelTyped.ConfirmRemovalAsync(removeNoModel.Proposal!.Id, null, default)).Local == LocalRemovalOutcome.Deleted &&
        !noModelTyped.Snapshot().Providers.Single(p => p.Provider == "openrouter").HasLocalCredential,
        "CONNECTION credential without model can be removed with confirmation");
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
sealed class FakeConnection(string provider, Func<CredentialCommitOutcome> commit) : IPendingProviderConnection
{
    public string Provider => provider;
    public bool Disposed;
    public CredentialCommitOutcome Commit(CancellationToken cancellationToken = default) =>
        cancellationToken.IsCancellationRequested ? CredentialCommitOutcome.Cancelled : commit();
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
