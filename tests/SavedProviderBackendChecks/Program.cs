using Scryer;
using System.Diagnostics;

if (args.Length == 2 && args[0] == "lease-child")
{
    using var childLease = CliProviderLease.Acquire(args[1]);
    Console.WriteLine("ready");
    Console.ReadLine();
    return;
}
var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "opencode",
    "saved-backend-" + Guid.NewGuid().ToString("N"));
try
{
    await CliSessionTests.RunAsync(dir);
    await CliStandaloneCredentialTests.RunAsync(dir);
    await ChatGptDecisionExperimentChecks.RunAsync(dir);
    await MacOpenRouterBackendChecks.RunAsync(Path.Combine(dir, "mac-router"));
    var store = new ProviderConfigurationStore(dir);
    var restoreDir = Path.Combine(dir, "restore-startup");
    var restoreStore = new ProviderConfigurationStore(restoreDir);
    var savedRestore = new DurableProviderConfiguration("openrouter", null, "synthetic/model");
    restoreStore.Save(savedRestore);
    using (var restoreLease = restoreStore.AcquireLease())
    {
        var selectedRestore = new SelectedComposer();
        var composerRestore = new SelectedComposer();
        var backendRestore = new SavedProviderSettingsBackend(restoreStore, selectedRestore, _ => composerRestore,
            sessionLease: restoreLease);
        restoreStore.Save(savedRestore with { SelectedProvider = "offline" });
        var stale = false;
        try { backendRestore.RestoreApprovedSelection(new("openrouter", "synthetic/model")); }
        catch (InvalidOperationException) { stale = true; }
        Check(stale && selectedRestore.Current is null, "RESTORE changed saved selection does not activate");
        restoreStore.Save(savedRestore);
        var markerPath = Path.Combine(restoreDir, ProviderConfigurationStore.FileName + ".recovery");
        File.WriteAllText(markerPath, "synthetic");
        var recoveryBlocked = false;
        try { backendRestore.RestoreApprovedSelection(new("openrouter", "synthetic/model")); }
        catch (ProviderSetupRecoveryException) { recoveryBlocked = true; }
        Check(recoveryBlocked && selectedRestore.Current is null, "RESTORE recovery marker does not activate");
        File.Delete(markerPath);
        backendRestore = new SavedProviderSettingsBackend(restoreStore, selectedRestore, _ => composerRestore,
            sessionLease: restoreLease);
        var mismatch = false;
        try { backendRestore.RestoreApprovedSelection(new("openrouter", "synthetic/other")); }
        catch (InvalidOperationException) { mismatch = true; }
        Check(mismatch && selectedRestore.Current is null, "RESTORE mismatch does not activate");
        backendRestore.RestoreApprovedSelection(new("openrouter", "synthetic/model"));
        Check(ReferenceEquals(selectedRestore.Current, composerRestore) && restoreStore.Load() == savedRestore,
            "RESTORE exact approved saved selection activates without write");
    }
    var childInfo = new ProcessStartInfo("dotnet") { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false };
    childInfo.ArgumentList.Add(typeof(Program).Assembly.Location);
    childInfo.ArgumentList.Add("lease-child");
    childInfo.ArgumentList.Add(dir);
    using (var child = Process.Start(childInfo)!)
    {
        try
        {
            Check(await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)) == "ready", "LEASE child acquired");
            var denied = false;
            try { using var competing = store.AcquireLease(); }
            catch (IOException) { denied = true; }
            Check(denied, "LEASE excludes another process");
        }
        finally { await child.StandardInput.WriteLineAsync("release"); await child.WaitForExitAsync(); }
        Check(child.ExitCode == 0, "LEASE child exited");
    }
    using (store.AcquireLease()) Check(true, "LEASE available after release");
    using (var sessionLease = CliProviderLease.Acquire(dir))
    {
        await Task.Yield(); // The owner survives asynchronous provider work.
        var denied = false;
        try { using var competing = store.AcquireLease(); }
        catch (IOException) { denied = true; }
        Check(denied, "CLI LEASE held across asynchronous session work");
    }
    using (store.AcquireLease()) Check(true, "CLI LEASE released after session");
    var recoveryDir = Path.Combine(dir, "cli-recovery");
    Directory.CreateDirectory(recoveryDir);
    File.WriteAllText(Path.Combine(recoveryDir, ProviderConfigurationStore.FileName + ".recovery"), "synthetic");
    var recoveryRejected = false;
    try { using var sessionLease = CliProviderLease.Acquire(recoveryDir); }
    catch (ProviderRecoveryRequiredException) { recoveryRejected = true; }
    Check(recoveryRejected, "CLI LEASE rejects existing recovery marker");
    using (new ProviderConfigurationStore(recoveryDir).AcquireLease())
        Check(true, "CLI LEASE released on recovery rejection");
    var standaloneDir = Path.Combine(dir, "standalone");
    var standaloneStore = new ProviderConfigurationStore(standaloneDir);
    var standaloneResult = await CliProviderLease.RunStandaloneAsync(standaloneDir, async (configuration, owned) =>
    {
        await Task.Yield();
        var excluded = false;
        try { using var competing = standaloneStore.AcquireLease(); }
        catch (IOException) { excluded = true; }
        new CliProtectedWrites(configuration, owned).EnsureHealthy();
        Check(excluded, "CLI STANDALONE retains lease across async work");
        return 17;
    });
    Check(standaloneResult == 17, "CLI STANDALONE returns operation result");
    using (standaloneStore.AcquireLease()) Check(true, "CLI STANDALONE releases lease after completion");
    var emptyModelsDir = Path.Combine(dir, "empty-models");
    var modelError = new StringWriter();
    var emptyModelsResult = await CliProviderLease.RunStandaloneAsync(emptyModelsDir,
        (configuration, owned) => ChatGptModelsCommand.RunAsync(new StringWriter(), modelError, configuration, owned));
    Check(emptyModelsResult != 0 && !new ProviderConfigurationStore(emptyModelsDir).RecoveryRequired,
        "CLI MODELS empty synthetic credential store fails without refresh marker");
    var standaloneInvoked = false;
    try
    {
        await CliProviderLease.RunStandaloneAsync(recoveryDir, (_, _) =>
        {
            standaloneInvoked = true;
            return Task.FromResult(0);
        });
    }
    catch (ProviderRecoveryRequiredException) { }
    Check(!standaloneInvoked, "CLI STANDALONE marker rejects operation before callback");
    var sameTurnDir = Path.Combine(dir, "same-turn");
    var sameTurnStore = new ProviderConfigurationStore(sameTurnDir);
    using (var sameTurnLease = CliProviderLease.Acquire(sameTurnDir))
    {
        var health = new CliProtectedWrites(sameTurnStore, sameTurnLease);
        var healthyProvider = new HealthyTurnComposer();
        var healthySelected = new SelectedComposer(health.EnsureHealthy) { Current = healthyProvider };
        Check(healthySelected.Select(new("synthetic", [])).SequenceEqual(["ok"]) && healthyProvider.Calls == 1,
            "CLI GUARD permits healthy provider action");
        var fakeProvider = new FailingTurnComposer(Path.Combine(sameTurnDir, ProviderConfigurationStore.FileName + ".recovery"));
        var guarded = new SelectedComposer(health.EnsureHealthy) { Current = fakeProvider };
        try { guarded.Select(new("first", [])); }
        catch (ScryException) { }
        catch (CliProviderRecoveryException) { }
        Check(fakeProvider.Calls == 1 && sameTurnStore.RecoveryRequired,
            "CLI GUARD failed first provider action leaves recovery marker");
        Action[] followOns =
        [
            () => guarded.Select(new("next", [])),
            () => guarded.Decide(new("next", [], [])),
            () => guarded.SelectTwoCall(new("next", [])),
            () => guarded.ComposeScry("next", []),
            () => guarded.ComposeScry("next", [], []),
            () => guarded.Speculate("next", [], []),
            () => guarded.Apocrypha("next", [], []),
            () => guarded.Oracle(null!),
            () => guarded.Oracle(null!, [])
        ];
        foreach (var action in followOns)
        {
            var blocked = false;
            try { action(); }
            catch (CliProviderRecoveryException) { blocked = true; }
            catch (ScryException) { }
            Check(blocked && fakeProvider.Calls == 1,
                "CLI GUARD blocks same-turn follow-on " + Array.IndexOf(followOns, action));
        }
    }
    var automaticDir = Path.Combine(dir, "automatic-turn");
    var automaticStore = new ProviderConfigurationStore(automaticDir);
    using (var automaticLease = CliProviderLease.Acquire(automaticDir))
    {
        var health = new CliProtectedWrites(automaticStore, automaticLease);
        var provider = new FailingTurnComposer(Path.Combine(automaticDir, ProviderConfigurationStore.FileName + ".recovery"));
        var selectedForTurn = new SelectedComposer(health.EnsureHealthy) { Current = provider };
        var automaticLookup = new AutomaticFallbackLookup(selectedForTurn);
        var output = new StringWriter();
        var shell = new Shell(output, null, automaticLookup);
        var stopped = false;
        try { shell.Execute("scry synthetic"); }
        catch (CliProviderRecoveryException) { stopped = true; }
        Check(stopped && provider.Calls == 1 && automaticLookup.FallbackAttempts == 0,
            "CLI GUARD aborts automatic same-turn follow-on after ambiguous refresh");
    }
    var releasedDir = Path.Combine(dir, "released-guard");
    var releasedStore = new ProviderConfigurationStore(releasedDir);
    var releasedLease = CliProviderLease.Acquire(releasedDir);
    var releasedHealth = new CliProtectedWrites(releasedStore, releasedLease);
    var releasedProvider = new FailingTurnComposer(Path.Combine(releasedDir, ProviderConfigurationStore.FileName + ".recovery"));
    var releasedSelected = new SelectedComposer(releasedHealth.EnsureHealthy) { Current = releasedProvider };
    releasedLease.Dispose();
    var releasedBlocked = false;
    try { releasedSelected.Select(new("synthetic", [])); }
    catch (CliProviderRecoveryException) { releasedBlocked = true; }
    Check(releasedBlocked && releasedProvider.Calls == 0 && !releasedStore.RecoveryRequired,
        "CLI GUARD disposed lease blocks provider before invocation");
    var turnDir = Path.Combine(dir, "cli-turn");
    var turnStore = new ProviderConfigurationStore(turnDir);
    using (var turnLease = CliProviderLease.Acquire(turnDir))
    {
        var health = new CliProtectedWrites(turnStore, turnLease);
        var lookup = new MarkerLookup(Path.Combine(turnDir, ProviderConfigurationStore.FileName + ".recovery"));
        var output = new StringWriter();
        var interactive = new InteractiveSession(new StringReader("scry first\nscry second\n"), output,
            new Shell(output, null, lookup), ensureProviderHealthy: health.EnsureHealthy);
        var stopped = false;
        try { interactive.Run(); }
        catch (CliProviderRecoveryException) { stopped = true; }
        Check(stopped && lookup.Calls == 1 && turnStore.RecoveryRequired,
            "CLI TURN recovery after swallowed provider error stops next turn");
    }
    var cliDir = Path.Combine(dir, "cli-writes");
    var cliStore = new ProviderConfigurationStore(cliDir);
    using (var cliLease = CliProviderLease.Acquire(cliDir))
    {
        var writes = new CliProtectedWrites(cliStore, cliLease);
        var invoked = false;
        writes.Run(() =>
        {
            invoked = cliStore.RecoveryRequired;
            File.WriteAllText(Path.Combine(cliDir, "synthetic-selection"), "saved");
        });
        Check(invoked && !cliStore.RecoveryRequired, "CLI WRITE marker surrounds successful mutation");
        var legacySelection = new ProviderSelectionStore(cliDir);
        writes.SaveSelection(legacySelection, new(null, null));
        Check(legacySelection.Load().Provider is null && !cliStore.RecoveryRequired,
            "CLI WRITE legacy selection commits under owned marker");
        var mismatchRejected = false;
        try { writes.SaveSelection(new ProviderSelectionStore(Path.Combine(dir, "wrong-selection")), new(null, null)); }
        catch (CliProviderRecoveryException) { mismatchRejected = true; }
        Check(mismatchRejected && !Directory.Exists(Path.Combine(dir, "wrong-selection")),
            "CLI WRITE selection rejects mismatched directory");
        await writes.RunAsync(async () =>
        {
            await Task.Yield();
            return cliStore.RecoveryRequired;
        });
        Check(!cliStore.RecoveryRequired, "CLI WRITE marker surrounds asynchronous operation");
        var rejectedWrite = false;
        try { await writes.RunAsync(() => Task.FromResult(false)); }
        catch (CliProviderRecoveryException) { rejectedWrite = true; }
        Check(rejectedWrite && cliStore.RecoveryRequired, "CLI WRITE unconfirmed outcome retains marker");
        invoked = false;
        try { writes.Run(() => invoked = true); }
        catch (CliProviderRecoveryException) { }
        Check(!invoked && cliStore.RecoveryRequired, "CLI WRITE recovery blocks subsequent mutation");
    }
    var wrongDir = Path.Combine(dir, "cli-wrong-lease");
    var wrongStore = new ProviderConfigurationStore(wrongDir);
    using (var otherLease = CliProviderLease.Acquire(Path.Combine(dir, "cli-other")))
    {
        var invoked = false;
        try { new CliProtectedWrites(wrongStore, otherLease).Run(() => invoked = true); }
        catch (CliProviderRecoveryException) { }
        Check(!invoked && !wrongStore.RecoveryRequired, "CLI WRITE rejects mismatched lease");
    }
    store.Save(new("offline", "chat-fixture", "router-fixture:free"));
    var staleDir = Path.Combine(dir, "stale");
    var staleStore = new ProviderConfigurationStore(staleDir);
    staleStore.Save(new("offline", "old", null));
    var staleBackend = new SavedProviderSettingsBackend(staleStore, new SelectedComposer(), _ => new SelectedComposer());
    using (var candidate = await staleBackend.PrepareAsync(new("chatgpt", "old"), default))
    {
        using (staleStore.AcquireLease()) staleStore.Save(new("offline", "new", null));
        var rejectedStale = false;
        try { await staleBackend.ActivateAsync(candidate!); }
        catch (InvalidOperationException) { rejectedStale = true; }
        Check(rejectedStale && staleStore.Load().ChatGptModel == "new", "LEASE stale proposal cannot overwrite");
    }
    var quarantined = false;
    try { _ = SavedProviderSettingsBackend.CreateWindows(dir, new SelectedComposer(), new HttpClient()); }
    catch (NotSupportedException) { quarantined = true; }
    Check(quarantined, "LEASE production factory quarantined");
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
        var failureDir = Path.Combine(dir, "saved-write-failure");
        var failureStore = new ProviderConfigurationStore(failureDir);
        failureStore.Save(new("offline", "chat-fixture", null));
        var failureSelected = new SelectedComposer();
        await using var failureHost = new ProviderSettingsCoordinator(new FakeSession(),
            new SavedProviderSettingsBackend(failureStore, failureSelected, _ => fixtureComposer));
        var failureProposal = await failureHost.PrepareAsync(new("chatgpt", "chat-fixture"), CancellationToken.None);
        using (var locked = new FileStream(Path.Combine(failureDir, ProviderConfigurationStore.FileName),
            FileMode.Open, FileAccess.Read, FileShare.Read))
            Check(await failureHost.ApproveAsync(failureProposal!.Id, true) == ProviderSettingsResult.RecoveryRequired &&
                failureSelected.Current is null && failureHost.Snapshot().RecoveryRequired,
                "SAVED ambiguous commit failure goes offline");
        Check(new SavedProviderSettingsBackend(new ProviderConfigurationStore(failureDir), new SelectedComposer(),
            _ => fixtureComposer).Snapshot().RecoveryRequired, "SAVED failure survives restart");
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
    var changed = new ProviderConfiguration("openrouter", "vendor/new-model:paid");
    Check(typed.Snapshot().Providers.Single(x => x.Provider == "openrouter").SupportsSavedModelChange,
        "MODEL capability advertises saved change");
    var before = store.Load();
    var modelProposal = await typed.PrepareSavedModelChangeAsync(changed, null, CancellationToken.None);
    Check(modelProposal.Status == ProviderOperationStatus.Succeeded &&
        modelProposal.Proposal!.Disclosure.Configuration == changed && store.Load() == before && selected.Current is null,
        "MODEL preparation discloses exact model without mutation");
    Check(await typed.DeclineActivationAsync(modelProposal.Proposal!.Id) == ProviderOperationStatus.Canceled &&
        store.Load() == before && selected.Current is null, "MODEL decline preserves configuration");
    Check((await typed.PrepareSavedModelChangeAsync(new("openrouter", "bad model"), null, CancellationToken.None)).Status == ProviderOperationStatus.Failed &&
        store.Load() == before, "MODEL invalid identifier rejected");
    modelProposal = await typed.PrepareSavedModelChangeAsync(changed, null, CancellationToken.None);
    Check((await typed.ApproveActivationAsync(modelProposal.Proposal!.Id, null, CancellationToken.None)).Status == ProviderOperationStatus.Succeeded &&
        store.Load().OpenRouterModel == changed.Model && store.Load().ChatGptModel == before.ChatGptModel &&
        typed.Snapshot().Active == changed, "MODEL approval persists and activates exact model");
    Check((await typed.ApproveActivationAsync(modelProposal.Proposal.Id, null, CancellationToken.None)).Status == ProviderOperationStatus.Stale,
        "MODEL approval cannot replay");
    modelProposal = await typed.PrepareSavedModelChangeAsync(new("openrouter", "another"), null, CancellationToken.None);
    Check((await typed.SetOfflineAsync(CancellationToken.None)).Status == ProviderOperationStatus.Succeeded &&
        (await typed.ApproveActivationAsync(modelProposal.Proposal!.Id, null, CancellationToken.None)).Status == ProviderOperationStatus.Stale &&
        store.Load().OpenRouterModel == changed.Model, "MODEL offline invalidates pending change");
    fake.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    turn = host.SubmitInquiryAsync("synthetic");
    Check((await typed.PrepareSavedModelChangeAsync(changed, null, CancellationToken.None)).Status == ProviderOperationStatus.Busy,
        "MODEL inquiry excludes preparation");
    fake.Gate.SetResult();
    await turn;
    if (OperatingSystem.IsWindows())
    {
        modelProposal = await typed.PrepareSavedModelChangeAsync(new("openrouter", "write-fails"), null, CancellationToken.None);
        using (var locked = new FileStream(Path.Combine(dir, ProviderConfigurationStore.FileName),
            FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var result = await typed.ApproveActivationAsync(modelProposal.Proposal!.Id, null, CancellationToken.None);
            Check(result.Status == ProviderOperationStatus.RecoveryRequired && typed.Snapshot().RecoveryRequired &&
                selected.Current is null, "MODEL ambiguous write fails closed and blocks stale writes");
        }
        Check((await typed.PrepareSavedModelChangeAsync(changed, null, CancellationToken.None)).Status == ProviderOperationStatus.RecoveryRequired,
            "MODEL recovery blocks further changes");
    }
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
sealed class MarkerLookup(string marker) : ILookup
{
    public int Calls { get; private set; }
    public string Lookup(string inquiry)
    {
        Calls++;
        File.WriteAllText(marker, "synthetic");
        throw new ScryException("synthetic failure");
    }
}
sealed class FailingTurnComposer(string marker) : IEntryComposer, ITwoCallSelector, ISingleScryComposer,
    ISpeculationComposer, IApocryphaComposer, IOracleComposer
{
    public int Calls { get; private set; }
    private T Fail<T>()
    {
        Calls++;
        File.WriteAllText(marker, "synthetic");
        throw new ScryException("synthetic ambiguous refresh");
    }
    public IReadOnlyList<string> Select(StartSelectionRequest request) => Fail<IReadOnlyList<string>>();
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => Fail<EdgeWalkResponse>();
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => Fail<IReadOnlyList<string>>();
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) => Fail<SingleScryResponse>();
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence, IReadOnlyList<SessionExchange> history) => Fail<SingleScryResponse>();
    public string Speculate(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null) => Fail<string>();
    public string Apocrypha(string? query, IReadOnlyList<SessionExchange> history, IReadOnlyList<CompositionEvidence> evidence, string? startLabel = null) => Fail<string>();
    public string Oracle(OfflineOraclePacket.Packet packet) => Fail<string>();
    public string Oracle(OfflineOraclePacket.Packet packet, IReadOnlyList<SessionExchange> history) => Fail<string>();
}
sealed class AutomaticFallbackLookup(SelectedComposer composer) : ILookup
{
    public int FallbackAttempts { get; private set; }
    public string Lookup(string inquiry)
    {
        try { composer.Select(new(inquiry, [])); }
        catch (ScryException)
        {
            FallbackAttempts++;
            return composer.Speculate(inquiry, [], []);
        }
        return "";
    }
}
sealed class HealthyTurnComposer : IEntryComposer
{
    public int Calls { get; private set; }
    public IReadOnlyList<string> Select(StartSelectionRequest request) { Calls++; return ["ok"]; }
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new NotSupportedException();
}
