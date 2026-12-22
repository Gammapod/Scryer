using Scryer;

var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "opencode",
    "saved-backend-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new ProviderConfigurationStore(dir);
    store.Save(new("offline", "chat-fixture", "router-fixture:free"));
    var selected = new SelectedComposer();
    var fixtureComposer = new SelectedComposer();
    var backend = new SavedProviderSettingsBackend(store, selected, _ => fixtureComposer);
    var fake = new FakeSession();
    await using var host = new ProviderSettingsCoordinator(fake, backend);
    Check(host.Snapshot().Saved.Count == 2 && host.Snapshot().Active is null, "SAVED offline snapshot retains both configurations");
    var target = new ProviderConfiguration("openrouter", "router-fixture:free");
    var proposal = await host.PrepareAsync(target, CancellationToken.None);
    Check(proposal is not null && selected.Current is null && store.Load().SelectedProvider == "offline", "SAVED prepare does not activate or persist");
    Check(await host.ApproveAsync(proposal!.Id, false) == ProviderSettingsResult.Canceled && selected.Current is null, "SAVED decline preserves offline");
    proposal = await host.PrepareAsync(target, CancellationToken.None);
    Check(await host.ApproveAsync(proposal!.Id, true) == ProviderSettingsResult.Applied &&
        ReferenceEquals(selected.Current, fixtureComposer) && store.Load().SelectedProvider == "openrouter", "SAVED approval commits exact selection");
    if (OperatingSystem.IsWindows())
    {
        proposal = await host.PrepareAsync(new("chatgpt", "chat-fixture"), CancellationToken.None);
        using (var locked = new FileStream(Path.Combine(dir, ProviderConfigurationStore.FileName),
            FileMode.Open, FileAccess.Read, FileShare.Read))
            Check(await host.ApproveAsync(proposal!.Id, true) == ProviderSettingsResult.Failed &&
                selected.Current is null && host.Snapshot().Active is null,
                "SAVED ambiguous commit failure goes offline");
    }
    Check(await host.SetOfflineAsync() == ProviderSettingsResult.Applied && selected.Current is null &&
        store.Load().SelectedProvider == "offline" && host.Snapshot().Saved.Count == 2, "SAVED offline disconnects and retains configurations");
    Check(await host.RemoveAsync("chatgpt") == ProviderSettingsResult.Failed, "SAVED unsupported removal fails explicitly");
    var rejected = false;
    try { await host.PrepareAsync(new("chatgpt", "other"), CancellationToken.None); }
    catch (InvalidOperationException) { rejected = true; }
    Check(rejected && selected.Current is null, "SAVED mismatch does not activate");
    var typed = new SavedProviderCapabilities(host, true);
    Check(typed.Snapshot().Providers.Count == 2 && typed.Snapshot().Active is null, "CAPABILITIES local snapshot lists saved providers");
    Check((await typed.PrepareNewAccountAsync(target, null, CancellationToken.None)).Status == ProviderOperationStatus.Unsupported &&
        (await typed.DiscoverModelsAsync("openrouter", true, CancellationToken.None)).Status == ProviderOperationStatus.Unsupported &&
        (await typed.PrepareRemovalAsync("chatgpt", CancellationToken.None)).Status == ProviderOperationStatus.Unsupported,
        "CAPABILITIES unsupported features do not pretend success");
    var typedProposal = await typed.PrepareSavedSwitchAsync("openrouter", null, CancellationToken.None);
    Check(typedProposal.Status == ProviderOperationStatus.Succeeded &&
        typedProposal.Proposal!.Disclosure.Configuration == target && selected.Current is null,
        "CAPABILITIES saved proposal discloses exact configuration");
    Check((await typed.ApproveActivationAsync(typedProposal.Proposal!.Id, null, CancellationToken.None)).Status == ProviderOperationStatus.Succeeded &&
        typed.Snapshot().Active == target, "CAPABILITIES approval activates saved configuration");
    Check((await typed.ApproveActivationAsync(typedProposal.Proposal.Id, null, CancellationToken.None)).Status == ProviderOperationStatus.Stale,
        "CAPABILITIES approval cannot be replayed");
    Check((await typed.SetOfflineAsync(CancellationToken.None)).Status == ProviderOperationStatus.Succeeded &&
        typed.Snapshot().Active is null, "CAPABILITIES offline leaves no active provider");
    typedProposal = await typed.PrepareSavedSwitchAsync("chatgpt", null, CancellationToken.None);
    Check(await typed.DeclineActivationAsync(typedProposal.Proposal!.Id) == ProviderOperationStatus.Canceled &&
        typed.Snapshot().Active is null, "CAPABILITIES decline preserves offline");
    using var canceled = new CancellationTokenSource();
    canceled.Cancel();
    Check((await typed.PrepareSavedSwitchAsync("chatgpt", null, canceled.Token)).Status == ProviderOperationStatus.Canceled,
        "CAPABILITIES canceled preparation reports canceled");
    fake.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    var turn = host.SubmitInquiryAsync("synthetic");
    Check((await typed.PrepareSavedSwitchAsync("chatgpt", null, CancellationToken.None)).Status == ProviderOperationStatus.Busy,
        "CAPABILITIES active turn blocks switching");
    fake.Gate.SetResult();
    await turn;
}
finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine(name);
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
