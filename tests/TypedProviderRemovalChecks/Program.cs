using Scryer;

static void Check(bool value, string message) { if (!value) throw new Exception(message); }
var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "opencode", "typed-removal-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new ProviderConfigurationStore(dir);
    store.Save(new("offline", "chat", "router"));
    var selected = new SelectedComposer();
    using var sessionLease = store.AcquireLease();
    var calls = new List<string>();
    var removal = new WindowsProviderCredentialRemoval(_ => { calls.Add("revoke"); throw new IOException(); },
        () => { Check(selected.Current is null && store.Load().SelectedProvider == "offline" && store.RecoveryRequired, "offline and marker before delete"); calls.Add("delete"); return true; });
    var backend = new SavedProviderSettingsBackend(store, selected, _ => new SelectedComposer(), removal, sessionLease: sessionLease);
    var session = new FakeSession();
    await using var host = new ProviderSettingsCoordinator(session, backend);
    var typed = new SavedProviderCapabilities(host, true);
    Check(typed.Snapshot().Providers.All(x => x.SupportsRemoval), "supports removal");
    var activation = await typed.PrepareSavedSwitchAsync("openrouter", null, default);
    await typed.ApproveActivationAsync(activation.Proposal!.Id, null, default);
    var p = await typed.PrepareRemovalAsync("openrouter", default);
    Check(calls.Count == 0 && selected.Current is not null, "preparation has no effects");
    session.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    var turn = host.SubmitInquiryAsync("test");
    Check((await typed.ConfirmRemovalAsync(p.Proposal!.Id, null, default)).Status == ProviderOperationStatus.Busy, "turn serializes removal");
    session.Gate.SetResult();
    await turn;
    var switchProposal = await typed.PrepareSavedSwitchAsync("chatgpt", null, default);
    session.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    turn = host.SubmitInquiryAsync("test");
    Check(await typed.DeclineActivationAsync(switchProposal.Proposal!.Id) == ProviderOperationStatus.Canceled, "typed decline during inquiry");
    session.Gate.SetResult();
    await turn;
    var r = await typed.ConfirmRemovalAsync(p.Proposal.Id, null, default);
    Check(r.Status == ProviderOperationStatus.Succeeded && r.Local == LocalRemovalOutcome.Deleted &&
        r.Remote == RemoteRevocationOutcome.UserActionRequired && r.PriorConfiguration == PriorConfigurationState.Offline &&
        store.Load().OpenRouterModel is null, "router outcome and saved model");
    Check((await typed.ConfirmRemovalAsync(p.Proposal.Id, null, default)).Status == ProviderOperationStatus.Stale, "no replay");
    p = await typed.PrepareRemovalAsync("chatgpt", default);
    using var canceled = new CancellationTokenSource();
    canceled.Cancel();
    r = await typed.ConfirmRemovalAsync(p.Proposal!.Id, null, canceled.Token);
    Check(r.Status == ProviderOperationStatus.Canceled && calls.Count == 1, "cancellation before commit");
    p = await typed.PrepareRemovalAsync("chatgpt", default);
    Check(await typed.DeclineRemovalAsync(p.Proposal!.Id) == ProviderOperationStatus.Canceled &&
        (await typed.ConfirmRemovalAsync(p.Proposal.Id, null, default)).Status == ProviderOperationStatus.Stale, "decline");
    p = await typed.PrepareRemovalAsync("chatgpt", default);
    r = await typed.ConfirmRemovalAsync(p.Proposal!.Id, null, default);
    Check(r.Status == ProviderOperationStatus.RecoveryRequired && r.Local == LocalRemovalOutcome.Unknown &&
        r.Remote == RemoteRevocationOutcome.Unknown && store.Load().ChatGptModel == "chat" &&
        store.RecoveryRequired && typed.Snapshot().RecoveryRequired, "ambiguous removal blocks and retains model");
    var stagingBackend = new StagingBackend();
    var inquiry = new FakeSession();
    await using var stagedHost = new ProviderSettingsCoordinator(inquiry, stagingBackend, TimeSpan.FromMilliseconds(200));
    var staged = new Staged();
    var stagedProposal = await stagedHost.StageAsync(_ => Task.FromResult<IPreparedProvider?>(staged), default);
    await staged.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(5));
    Check(await stagedHost.ApproveAsync(stagedProposal!.Id, true) == ProviderSettingsResult.Stale, "expiry disposes and invalidates");
    staged = new Staged();
    stagedProposal = await stagedHost.StageAsync(_ => Task.FromResult<IPreparedProvider?>(staged), default);
    inquiry.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    turn = stagedHost.SubmitInquiryAsync("test");
    Check(await stagedHost.ApproveAsync(stagedProposal!.Id, false) == ProviderSettingsResult.Canceled &&
        staged.Disposed.Task.IsCompleted, "decline during inquiry");
    inquiry.Gate.SetResult();
    await turn;
    staged = new Staged();
    stagedProposal = await stagedHost.StageAsync(_ => Task.FromResult<IPreparedProvider?>(staged), default);
    stagingBackend.Commit = new(TaskCreationOptions.RunContinuationsAsynchronously);
    var commit = stagedHost.ApproveAsync(stagedProposal!.Id, true);
    Check(await stagedHost.ApproveAsync(stagedProposal.Id, false) == ProviderSettingsResult.Busy, "decline during commit");
    stagingBackend.Commit.SetResult();
    Check(await commit == ProviderSettingsResult.Applied && staged.Disposed.Task.IsCompleted, "commit completes");
    Console.WriteLine("Typed provider removal checks passed.");
}
finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

sealed class Staged : IPreparedProvider
{
    public TaskCompletionSource Disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public ProviderConfiguration Configuration => new("chatgpt", "fixture");
    public string Disclosure => "fixture";
    public void Dispose() => Disposed.TrySetResult();
}
sealed class StagingBackend : IProviderSettingsBackend
{
    public TaskCompletionSource? Commit;
    public ProviderSettingsSnapshot Snapshot() => new(null, Array.Empty<ProviderConfiguration>());
    public Task<IPreparedProvider?> PrepareAsync(ProviderConfiguration configuration, CancellationToken token) => throw new NotSupportedException();
    public async Task ActivateAsync(IPreparedProvider prepared) { if (Commit is not null) await Commit.Task; }
    public Task SetOfflineAsync() => Task.CompletedTask;
    public Task RemoveAsync(string provider) => Task.CompletedTask;
}

sealed class FakeSession : IInquirySession
{
    public TaskCompletionSource? Gate;
    public InquiryView Attach() => throw new NotSupportedException();
    public async Task<bool> SubmitInquiryAsync(string input) { if (Gate is not null) await Gate.Task; return true; }
    public Task<bool> SubmitActionAsync(InquiryAction action) => Task.FromResult(true);
    public Task<bool> SelectRecordAsync(long menuId, int number) => Task.FromResult(true);
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number) => Task.FromResult(true);
}
