using Scryer;
using Scryer.Editorial;
using System.Diagnostics;

if (args.Length == 2 && args[0] == "lease-probe")
{
    try
    {
        using var lease = new ProviderConfigurationStore(args[1]).AcquireLease();
        Console.WriteLine("available");
    }
    catch (IOException) { Console.WriteLine("busy"); }
    return;
}

static async Task<string?> ProbeLeaseAsync(string directory)
{
    var info = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, UseShellExecute = false };
    info.ArgumentList.Add(typeof(NoNetworkHandler).Assembly.Location);
    info.ArgumentList.Add("lease-probe");
    info.ArgumentList.Add(directory);
    using var child = Process.Start(info) ?? throw new Exception("Could not start lease probe.");
    var result = await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20));
    await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
    if (child.ExitCode != 0) throw new Exception("Lease probe failed.");
    return result;
}

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine($"PASS DESKTOP {name}");
}

static void Reject<T>(Action action, string name) where T : Exception
{
    try { action(); }
    catch (T) { Check(true, name); return; }
    throw new Exception(name);
}

var preferred = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "opencode");
var root = Path.Combine(Directory.Exists(preferred) ? preferred : Path.GetTempPath(), "desktop-host-check-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var fixtureDir = Path.Combine(root, "fixture");
    Directory.CreateDirectory(fixtureDir);
    File.WriteAllText(Path.Combine(fixtureDir, "Lantern.md"),
        "---\nid: lantern\nstarting_research: true\n---\n# Lantern\nThe amber lantern illuminates the harbor.\n");
    using var package = KnowledgePackageLease.Compile(fixtureDir, root);
    Reject<InvalidOperationException>(() => DesktopInquiryHost.StartOffline(package.Path, false),
        "offline startup requires package approval");
    await using (var offline = DesktopInquiryHost.StartOffline(package.Path, true))
    {
        var expectedVersion = typeof(Shell).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion
            ?? typeof(Shell).Assembly.GetName().Version?.ToString();
        Check(offline.Session is IApplicationVersionSession versioned && versioned.ApplicationVersion == expectedVersion,
            "offline session exposes application informational version");
        using var offlineView = offline.Session.Attach();
        Check(offlineView.Initial.EditorialTurn is { Turn: 0, IsStaticOpening: true } opening &&
            opening.OracleOffers.IsEmpty && opening.Responses.Single().EditorialCitations.Single().ArticleTitle == "Lantern" &&
            offlineView.Initial.Conversation[0].Text == "initialize scryer." &&
            offlineView.Initial.Conversation[1].IsStaticOpening &&
            offlineView.Initial.Conversation[1].EditorialCitations.Single().ArticleTitle == "Lantern" &&
            offlineView.Initial.Conversation[1].Text.Contains(InterfaceContext.Greeting) &&
            offlineView.Initial.Conversation[1].Text.Contains("No provider selected."),
            "offline initial attach includes static opening and starting citation");
        Check(await offline.Session.SubmitActionAsync(new(InquiryActionKind.Scour, "lantern")),
            "offline host accepts local record search without provider configuration");
        using var later = offline.Session.Attach();
        Check(later.Initial.Conversation.Count(line => line.IsStaticOpening) == 2 &&
            later.Initial.Conversation.Single(line => line.IsStaticOpening && !line.EditorialCitations.IsEmpty)
                .EditorialCitations.Single().ArticleTitle == "Lantern",
            "offline static opening retained after action");
    }
    foreach (var (details, expected) in new[]
    {
        (new DesktopPackageDetails(DesktopPackageOrigin.Existing), "Using an existing knowledge package."),
        (new DesktopPackageDetails(DesktopPackageOrigin.Compiled, 2, 3, 1), "Compiled 2 Markdown files (3 sections, 1 warnings).\nUse the CLI --compile-vault command to inspect warnings."),
        (new DesktopPackageDetails(DesktopPackageOrigin.Compiled), "Using a compiled knowledge package; compilation counts are unavailable.")
    })
    {
        await using var originHost = DesktopInquiryHost.StartOffline(package.Path, true, details);
        using var originView = originHost.Session.Attach();
        Check(originView.Initial.Conversation[1].Text.Replace("\r\n", "\n").Contains(expected),
            "offline package origin and counts reach opening");
    }
    Reject<ArgumentException>(() => new DesktopPackageDetails(DesktopPackageOrigin.Bundled, 1, 2, 0),
        "non-compiled origin cannot claim compilation counts");
    var settingsStore = new ProviderConfigurationStore(Path.Combine(root, "coordinated"));
    settingsStore.Save(new("offline", "synthetic-model", null));
    var coordinatedHandler = new NoNetworkHandler();
    await using (var coordinated = DesktopInquiryHost.StartCoordinatedCore(package.Path,
        (selected, _, lease) => new SavedProviderSettingsBackend(settingsStore, selected, _ => new SelectedComposer(),
            sessionLease: lease),
        () => new HttpClient(coordinatedHandler), settingsStore))
    {
        Reject<IOException>(() => settingsStore.AcquireLease(), "settings session excludes competing lease");
        Check(await ProbeLeaseAsync(Path.Combine(root, "coordinated")) == "busy",
            "settings session excludes second process");
        var settings = coordinated.Settings ?? throw new Exception("Missing settings");
        Check(coordinated.Session is IProviderSettingsSession settingsSession &&
            ReferenceEquals(settingsSession.ProviderSettings, coordinated.Capabilities),
            "coordinated session exposes same typed settings service");
        var proposal = await settings.PrepareAsync(new("chatgpt", "synthetic-model"), CancellationToken.None);
        Check(proposal is not null && settings.Snapshot().Active is null,
            "coordinated host stages saved selection offline");
        Check(await settings.ApproveAsync(proposal!.Id, true) == ProviderSettingsResult.Applied &&
            settings.Snapshot().Active?.Provider == "chatgpt", "coordinated host activates only on approval");
        Check(await settings.SetOfflineAsync() == ProviderSettingsResult.Applied &&
            settings.Snapshot().Active is null, "coordinated host returns offline");
    }
    Check(coordinatedHandler.SendCount == 0 && coordinatedHandler.DisposeCount == 1,
        "coordinated host disposes client without network");
    using (settingsStore.AcquireLease()) Check(true, "settings lease released after disposal");
    Check(await ProbeLeaseAsync(Path.Combine(root, "coordinated")) == "available",
        "settings lease available to second process after disposal");
    var approvedDirectory = Path.Combine(root, "approved-coordinated");
    var approvedStore = new ProviderConfigurationStore(approvedDirectory);
    var approvedCalls = 0;
    var editorialCalls = 0;
    var approvedHandler = new NoNetworkHandler();
    SavedProviderSettingsBackend ApprovedBackend(SelectedComposer selected, HttpClient _, ProviderConfigurationStore.ProviderLease lease) =>
        new(approvedStore, selected, configuration =>
        {
            approvedCalls++;
            return new SelectedComposer();
        }, sessionLease: lease, createEditorialProvider: configuration =>
            new SyntheticEditorialProvider(configuration.Provider + ":" + configuration.Model,
                () => Interlocked.Increment(ref editorialCalls)));
    foreach (var provider in new[] { "chatgpt", "openrouter" })
    {
        var config = new ProviderConfiguration(provider, "exact-model");
        approvedStore.Save(new(provider, "exact-model", "exact-model"));
        await using (var approvedHost = DesktopInquiryHost.StartApprovedCoordinatedCore(package.Path, config,
            approvedDirectory, ApprovedBackend, () => new HttpClient(new NoNetworkHandler())))
        {
            Check(approvedHost.Settings!.Snapshot().Active == config && approvedHost.Capabilities is not null,
                "approved coordinated startup restores exact provider with settings");
            if (approvedHost.Session is not IEditorialInquirySession editorialSession)
                throw new Exception("Approved desktop session lacks the editorial capability.");
            var editorialResult = await editorialSession.SubmitEditorialTurnAsync("lantern editorial API");
            Check(editorialResult.Status == EditorialTurnSubmissionStatus.Completed &&
                editorialResult.Turn?.Responses.Any(r => r.Mode == EditorialResponseMode.Scry) == true &&
                editorialCalls == (provider == "chatgpt" ? 2 : 4),
                "approved desktop session uses exact provider for editorial workflow");
            Check(await ProbeLeaseAsync(approvedDirectory) == "busy",
                "approved coordinated startup retains host lease");
        }
        Check(await ProbeLeaseAsync(approvedDirectory) == "available",
            "approved coordinated startup releases host lease");
    }
    var movedPackage = package.Path + ".editorial-lifetime-check";
    File.Move(package.Path, movedPackage);
    File.Move(movedPackage, package.Path);
    Check(true, "desktop editorial SQLite source releases package after host drain");
    approvedStore.Save(new("openrouter", "exact-model", "other-model"));
    Reject<InvalidOperationException>(() => DesktopInquiryHost.StartApprovedCoordinatedCore(package.Path,
        new("openrouter", "exact-model"), approvedDirectory, ApprovedBackend, () => new HttpClient(approvedHandler)),
        "approved coordinated startup rejects changed model without fallback");
    Check(approvedCalls == 2 && approvedHandler.DisposeCount == 1 && approvedHandler.SendCount == 0 &&
        await ProbeLeaseAsync(approvedDirectory) == "available",
        "mismatch disposes client and lease without creating composer or network");
    var fullSnapshot = new DurableProviderConfiguration("chatgpt", "exact-model", "inactive");
    approvedStore.Save(fullSnapshot);
    await using (var snapshotHost = DesktopInquiryHost.StartApprovedConfigurationCore(package.Path,
        fullSnapshot, approvedDirectory, ApprovedBackend, () => new HttpClient(new NoNetworkHandler()),
        new(DesktopPackageOrigin.Compiled, 4, 5, 0)))
    {
        Check(snapshotHost.Settings!.Snapshot().Active == new ProviderConfiguration("chatgpt", "exact-model") &&
            await ProbeLeaseAsync(approvedDirectory) == "busy", "full snapshot starts exact selection under retained lease");
        using var snapshotView = snapshotHost.Session.Attach();
        Check(snapshotView.Initial.Conversation[1].Text.Contains("Compiled 4 Markdown files (5 sections, 0 warnings)."),
            "coordinated startup forwards compilation counts");
    }
    approvedStore.Save(fullSnapshot with { OpenRouterModel = "changed" });
    var backendInvoked = false;
    Reject<InvalidOperationException>(() => DesktopInquiryHost.StartApprovedConfigurationCore(package.Path,
        fullSnapshot, approvedDirectory, (selected, client, lease) =>
        {
            backendInvoked = true;
            return ApprovedBackend(selected, client, lease);
        }, () => new HttpClient(new NoNetworkHandler())), "inactive model change rejected under lease");
    Check(!backendInvoked && await ProbeLeaseAsync(approvedDirectory) == "available",
        "full snapshot mismatch does not create backend and releases lease");
    var absentDirectory = Path.Combine(root, "absent-snapshot");
    var absentStore = new ProviderConfigurationStore(absentDirectory);
    absentStore.Save(DurableProviderConfiguration.Offline);
    Reject<InvalidOperationException>(() => DesktopInquiryHost.StartApprovedConfigurationCore(package.Path,
        null, absentDirectory, (selected, client, lease) => throw new Exception("unexpected backend"),
        () => new HttpClient(new NoNetworkHandler())), "absent snapshot differs from explicit offline");
    approvedStore.Save(new("offline", "exact-model", "exact-model"));
    Reject<InvalidOperationException>(() => DesktopInquiryHost.StartApprovedCoordinatedCore(package.Path,
        new("chatgpt", "exact-model"), approvedDirectory, ApprovedBackend, () => new HttpClient(new NoNetworkHandler())),
        "approved coordinated startup rejects offline selection");
    var approvedMarker = Path.Combine(approvedDirectory, ProviderConfigurationStore.FileName + ".recovery");
    File.WriteAllText(approvedMarker, "synthetic");
    Reject<ProviderSetupRecoveryException>(() => DesktopInquiryHost.StartApprovedCoordinatedCore(package.Path,
        new("chatgpt", "exact-model"), approvedDirectory, ApprovedBackend, () => new HttpClient(new NoNetworkHandler())),
        "approved coordinated startup rejects recovery");
    Check(approvedCalls == 3 && File.Exists(approvedMarker) && await ProbeLeaseAsync(approvedDirectory) == "available",
        "approved recovery rejection preserves marker and releases lease");
    Reject<InvalidOperationException>(() => DesktopInquiryHost.StartWithSavedSettings(package.Path,
        new("chatgpt", "exact-model"), false, approvedDirectory), "coordinated online startup requires approval");
    var stagedDirectory = Path.Combine(root, "staged-drain");
    var stagedStore = new ProviderConfigurationStore(stagedDirectory);
    var enteredStage = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var releaseStage = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var pendingStage = new SyntheticPendingSetup(new("chatgpt", "fixture-model"));
    var stagedHost = DesktopInquiryHost.StartCoordinatedCore(package.Path,
        (selected, _, lease) => new SavedProviderSettingsBackend(stagedStore, selected, _ => new SelectedComposer(),
            setup: async (_, _) =>
            {
                enteredStage.TrySetResult();
                await releaseStage.Task;
                return pendingStage;
            }, sessionLease: lease), () => new HttpClient(new NoNetworkHandler()), stagedStore);
    try
    {
        var preparing = stagedHost.Capabilities!.PrepareNewAccountAsync(pendingStage.Configuration, null, default);
        await enteredStage.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var closing = stagedHost.DisposeAsync().AsTask();
        Check(!closing.IsCompleted && await ProbeLeaseAsync(stagedDirectory) == "busy",
            "settings shutdown holds lease while staging drains");
        releaseStage.TrySetResult();
        await preparing.WaitAsync(TimeSpan.FromSeconds(10));
        await closing.WaitAsync(TimeSpan.FromSeconds(10));
        Check(pendingStage.Disposed && pendingStage.Commits == 0 && await ProbeLeaseAsync(stagedDirectory) == "available",
            "settings shutdown discards late staging before lease release");
    }
    finally { releaseStage.TrySetResult(); await stagedHost.DisposeAsync(); }
    var recoveryDirectory = Path.Combine(root, "turn-recovery");
    var recoveryStore = new ProviderConfigurationStore(recoveryDirectory);
    recoveryStore.Save(new("offline", "fixture-model", null));
    using (var recoveryLease = recoveryStore.AcquireLease())
    {
        var recoverySelected = new SelectedComposer();
        var recoveryBackend = new SavedProviderSettingsBackend(recoveryStore, recoverySelected,
            _ => new SelectedComposer(), sessionLease: recoveryLease);
        var recoverySession = new RecoveryActionSession();
        await using var recoveryHost = new ProviderSettingsCoordinator(recoverySession, recoveryBackend);
        var proposal = await recoveryHost.PrepareAsync(new("chatgpt", "fixture-model"), default);
        Check(await recoveryHost.ApproveAsync(proposal!.Id, true) == ProviderSettingsResult.Applied,
            "recovery fixture activates after approval");
        var recoveryMarker = Path.Combine(recoveryDirectory, ProviderConfigurationStore.FileName + ".recovery");
        var turn = recoveryHost.SubmitInquiryAsync("synthetic");
        File.WriteAllText(recoveryMarker, "temporary");
        Check(recoveryHost.Snapshot() is { RecoveryRequired: false, Active: not null } &&
            await recoveryHost.SetOfflineAsync() == ProviderSettingsResult.Busy,
            "temporary in-flight marker does not latch and settings stay excluded");
        File.Delete(recoveryMarker);
        recoverySession.Release.TrySetResult();
        Check(await turn && recoveryHost.Snapshot() is { RecoveryRequired: false, Active: not null } &&
            recoverySelected.Current is not null, "completed temporary marker preserves active session");

        recoverySession.Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        recoverySession.Fail = true;
        turn = recoveryHost.SubmitInquiryAsync("synthetic");
        File.WriteAllText(recoveryMarker, "unresolved");
        Check(recoveryHost.Snapshot() is { RecoveryRequired: false, Active: not null },
            "unresolved marker is not interpreted before action ends");
        recoverySession.Release.TrySetResult();
        try { await turn; throw new Exception("Expected synthetic action failure."); }
        catch (SyntheticActionException) { }
        Check(recoveryHost.Snapshot() is { RecoveryRequired: true, Active: null } &&
            recoverySelected.Current is null && File.Exists(recoveryMarker),
            "failed action latches recovery and disconnects without clearing marker");
        File.Delete(recoveryMarker);
        Check(recoveryHost.Snapshot().RecoveryRequired &&
            await recoveryHost.SetOfflineAsync() == ProviderSettingsResult.RecoveryRequired,
            "recovery remains latched after external marker disappearance");
    }
    foreach (var markerBeforeDispatch in new[] { true, false })
    {
        var offerDirectory = Path.Combine(root, markerBeforeDispatch ? "offer-pre-recovery" : "offer-post-recovery");
        var offerStore = new ProviderConfigurationStore(offerDirectory);
        offerStore.Save(new("offline", "fixture-model", null));
        using var offerLease = offerStore.AcquireLease();
        var offerSelected = new SelectedComposer();
        var offerSession = new RecoveryOfferSession();
        await using var offerHost = new ProviderSettingsCoordinator(offerSession,
            new SavedProviderSettingsBackend(offerStore, offerSelected, _ => new SelectedComposer(),
                sessionLease: offerLease));
        var proposal = await offerHost.PrepareAsync(new("chatgpt", "fixture-model"), default);
        Check(await offerHost.ApproveAsync(proposal!.Id, true) == ProviderSettingsResult.Applied,
            "offer recovery fixture activates");
        var offerMarker = Path.Combine(offerDirectory, ProviderConfigurationStore.FileName + ".recovery");
        var offerId = new EditorialOfferId(Guid.Parse("bc1d5b1e-73c1-4b5d-bca9-134ac24f85f2"));
        var confirmation = Guid.Parse("d111b1a5-5aba-416c-b21a-1b57627414f2");
        if (markerBeforeDispatch) File.WriteAllText(offerMarker, "unresolved");
        var selection = offerHost.SelectEditorialOfferAsync(offerId, confirmation);
        if (!markerBeforeDispatch)
        {
            await offerSession.Entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            File.WriteAllText(offerMarker, "unresolved");
            offerSession.Release.TrySetResult();
        }
        var result = await selection.WaitAsync(TimeSpan.FromSeconds(10));
        Check(result.Status == EditorialTurnSubmissionStatus.RecoveryRequired &&
            offerHost.Snapshot() is { RecoveryRequired: true, Active: null } &&
            offerSelected.Current is null && File.Exists(offerMarker) &&
            offerSession.Submissions == 0 &&
            offerSession.Selections == (markerBeforeDispatch ? 0 : 1) &&
            (markerBeforeDispatch || (offerSession.OfferId == offerId && offerSession.Confirmation == confirmation)),
            markerBeforeDispatch ? "offer recovery blocks dispatch" : "offer recovery overrides dispatched result");
    }
    var swallowedStore = new ProviderConfigurationStore(Path.Combine(root, "swallowed-recovery"));
    swallowedStore.Save(new("offline", "fixture-model", null));
    using (var swallowedLease = swallowedStore.AcquireLease())
    {
        var swallowedSelected = new SelectedComposer();
        var swallowedSession = new RecoveryActionSession();
        await using var swallowedHost = new ProviderSettingsCoordinator(swallowedSession,
            new SavedProviderSettingsBackend(swallowedStore, swallowedSelected, _ => new SelectedComposer(),
                sessionLease: swallowedLease));
        var proposal = await swallowedHost.PrepareAsync(new("chatgpt", "fixture-model"), default);
        await swallowedHost.ApproveAsync(proposal!.Id, true);
        var turn = swallowedHost.SubmitInquiryAsync("synthetic");
        File.WriteAllText(Path.Combine(root, "swallowed-recovery", ProviderConfigurationStore.FileName + ".recovery"), "unresolved");
        swallowedSession.Release.TrySetResult();
        Check(await turn && swallowedHost.Snapshot() is { RecoveryRequired: true, Active: null } &&
            swallowedSelected.Current is null,
            "handled provider failure latches recovery even when action reports success");
    }
    var removalStore = new ProviderConfigurationStore(Path.Combine(root, "inflight-removal"));
    removalStore.Save(new("offline", "fixture-model", null));
    using (var removalLease = removalStore.AcquireLease())
    {
        var enteredRemoval = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseRemoval = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var removal = new WindowsProviderCredentialRemoval(async _ =>
        {
            enteredRemoval.TrySetResult();
            await releaseRemoval.Task;
        }, () => true, () => true);
        await using var removalHost = new ProviderSettingsCoordinator(new RecoveryActionSession(),
            new SavedProviderSettingsBackend(removalStore, new SelectedComposer(), _ => new SelectedComposer(),
                removal, sessionLease: removalLease));
        var config = new ProviderConfiguration("chatgpt", "fixture-model");
        var proposal = await removalHost.PrepareAsync(config, default);
        await removalHost.ApproveAsync(proposal!.Id, true);
        var removing = removalHost.RemoveConfirmedAsync("chatgpt", config, default);
        await enteredRemoval.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Check(removalStore.RecoveryRequired && !removalHost.Snapshot().RecoveryRequired &&
            !await removalHost.SubmitInquiryAsync("blocked"),
            "temporary settings marker does not latch while removal runs");
        releaseRemoval.TrySetResult();
        Check((await removing).Status == ProviderOperationStatus.Succeeded &&
            !removalStore.RecoveryRequired && !removalHost.Snapshot().RecoveryRequired,
            "successful settings write clears marker without recovery");
    }
    if (OperatingSystem.IsWindows())
    {
        var windowsDirectory = Path.Combine(root, "empty-windows-settings");
        await using (var windowsHost = DesktopInquiryHost.StartOfflineWithSavedSettings(package.Path, true, windowsDirectory))
        {
            Check(windowsHost.Session is IApplicationVersionSession versioned &&
                versioned.ApplicationVersion == (typeof(Shell).Assembly
                    .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                    .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion
                    ?? typeof(Shell).Assembly.GetName().Version?.ToString()),
                "settings session forwards application informational version");
            Check(windowsHost.Capabilities is not null && windowsHost.Settings!.Snapshot().Active is null,
                "Windows settings factory starts offline with synthetic empty directory");
            Check(await ProbeLeaseAsync(windowsDirectory) == "busy",
                "Windows settings host excludes second process");
        }
        Check(await ProbeLeaseAsync(windowsDirectory) == "available",
            "Windows settings host releases lease after shutdown");
        await using (var approvedOffline = DesktopInquiryHost.StartApprovedOfflineWithSavedSettings(package.Path, true, windowsDirectory))
            Check(approvedOffline.Capabilities is not null && approvedOffline.Settings!.Snapshot().Active is null,
                "approved offline startup exposes settings under lease");
        var windowsStore = new ProviderConfigurationStore(windowsDirectory);
        windowsStore.Save(new("chatgpt", "synthetic-model", null));
        Reject<InvalidOperationException>(() => DesktopInquiryHost.StartApprovedOfflineWithSavedSettings(package.Path, true, windowsDirectory),
            "approved offline startup rejects changed selection");
        Check(await ProbeLeaseAsync(windowsDirectory) == "available",
            "approved offline mismatch releases lease");
        var windowsMarker = Path.Combine(windowsDirectory, ProviderConfigurationStore.FileName + ".recovery");
        File.WriteAllText(windowsMarker, "synthetic");
        Reject<ProviderSetupRecoveryException>(() => DesktopInquiryHost.StartOfflineWithSavedSettings(package.Path, true, windowsDirectory),
            "Windows settings host rejects recovery marker");
        Check(File.Exists(windowsMarker) && await ProbeLeaseAsync(windowsDirectory) == "available",
            "Windows settings marker rejection retains marker and releases lease");
    }
    const string model = "synthetic-model-exact";
    var request = new DesktopInquiryStartRequest(package.Path, model);
    var savedDirectory = Path.Combine(root, "saved-start");
    new ProviderSelectionStore(savedDirectory).Save(new("chatgpt", model));
    var savedFactoryCalls = 0;
    await using (var savedHost = DesktopInquiryHost.StartSavedCore(request, savedDirectory,
        (_, store, lease) =>
        {
            savedFactoryCalls++;
            Check(store.OwnsLease(lease), "saved startup passes matching lease to composer");
            return new SelectedComposer();
        }, () => new HttpClient(new NoNetworkHandler())))
    {
        Check(await ProbeLeaseAsync(savedDirectory) == "busy", "saved startup excludes second process");
    }
    Check(savedFactoryCalls == 1 && await ProbeLeaseAsync(savedDirectory) == "available",
        "saved startup releases lease after session");
    new ProviderSelectionStore(savedDirectory).Save(new("chatgpt", "different"));
    Reject<InvalidOperationException>(() => DesktopInquiryHost.StartSavedCore(request, savedDirectory,
        (_, _, _) => { savedFactoryCalls++; return new SelectedComposer(); },
        () => new HttpClient(new NoNetworkHandler())), "leased startup rejects changed selection");
    Check(savedFactoryCalls == 1 && await ProbeLeaseAsync(savedDirectory) == "available",
        "selection mismatch never creates composer and releases lease");
    var marker = Path.Combine(savedDirectory, ProviderConfigurationStore.FileName + ".recovery");
    File.WriteAllText(marker, "synthetic");
    Reject<ProviderSetupRecoveryException>(() => DesktopInquiryHost.StartSavedCore(request, savedDirectory,
        (_, _, _) => { savedFactoryCalls++; return new SelectedComposer(); },
        () => new HttpClient(new NoNetworkHandler())), "recovery marker blocks saved startup");
    Check(savedFactoryCalls == 1 && File.Exists(marker) && await ProbeLeaseAsync(savedDirectory) == "available",
        "recovery rejection preserves marker and releases lease");
    File.Delete(marker);
    if (OperatingSystem.IsWindows())
    {
        new ProviderSelectionStore(savedDirectory).Save(new("chatgpt", model));
        var productionHandler = new NoNetworkHandler();
        await using (var staged = DesktopInquiryHost.StartSavedProduction(request, savedDirectory,
            () => new HttpClient(productionHandler)))
            Check(await ProbeLeaseAsync(savedDirectory) == "busy",
                "staged production composer holds lease without provider calls");
        Check(productionHandler.SendCount == 0 && productionHandler.DisposeCount == 1 &&
            await ProbeLeaseAsync(savedDirectory) == "available",
            "staged production composer releases lease without provider calls");
    }

    Check(request.PackagePath == Path.GetFullPath(package.Path) && request.ChatGptModel == model,
        "request preserves the chosen package and exact model");
    Check(request.Disclosure.Contains(request.PackagePath, StringComparison.Ordinal) &&
        request.Disclosure.Contains(model, StringComparison.Ordinal) &&
        request.Disclosure.Contains("OpenAI", StringComparison.Ordinal) &&
        request.Disclosure.Contains("OpenRouter", StringComparison.Ordinal) &&
        request.Disclosure.Contains("Exact model:", StringComparison.Ordinal) &&
        !request.Disclosure.Contains("ChatGPT model:", StringComparison.Ordinal) &&
        request.Disclosure.Contains("refresh", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("separate authorization", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("credential removal", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("multiple", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("paid", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("inquiries", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("graph information", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("conversation history", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("recent research titles", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("Oracle topic labels", StringComparison.OrdinalIgnoreCase) &&
        request.Disclosure.Contains("article bodies", StringComparison.OrdinalIgnoreCase),
        "disclosure identifies selection, recipient, shared data, multiple calls and cost");

    Reject<InvalidOperationException>(() => DesktopInquiryHost.Start(request, false),
        "startup requires explicit approval");
    Check(File.Exists(package.Path), "declined startup leaves caller-owned package intact");
    Reject<ArgumentNullException>(() => DesktopInquiryHost.Start(null!, false),
        "null startup request rejected");
    foreach (var invalid in new[] { "", " ", "model with space", "model\nother", new string('x', 257) })
        Reject<ArgumentException>(() => new DesktopInquiryStartRequest(package.Path, invalid),
            "invalid model rejected");
    Reject<ArgumentException>(() => new DesktopInquiryStartRequest("", model),
        "empty package path rejected");

    DesktopInquiryHost.ValidateSavedSelection(request, new("chatgpt", model));
    Check(true, "saved selection accepts exact approved provider and model");
    foreach (var selection in new ProviderSelection[]
    {
        new(null, model), new("openrouter", model), new("ChatGPT", model),
        new("chatgpt", null), new("chatgpt", model.ToUpperInvariant()),
        new("chatgpt", model + "-other")
    })
        Reject<InvalidOperationException>(() => DesktopInquiryHost.ValidateSavedSelection(request, selection),
            "saved selection rejects provider or exact model mismatch");

    var failureHandler = new NoNetworkHandler();
    var failureClient = new HttpClient(failureHandler);
    Reject<InvalidOperationException>(() => DesktopInquiryHost.StartCore(package.Path,
        _ => throw new InvalidOperationException("synthetic factory failure"), () => failureClient),
        "composer factory failure rejects startup");
    Check(failureHandler.DisposeCount == 1 && failureHandler.SendCount == 0 && File.Exists(package.Path),
        "failed startup disposes injected client without network or package deletion");

    var badPath = Path.Combine(root, "invalid.sqlite");
    File.WriteAllText(badPath, "not a SQLite package");
    var badHandler = new NoNetworkHandler();
    var badClient = new HttpClient(badHandler);
    var badFailed = false;
    try { _ = DesktopInquiryHost.StartCore(badPath, _ => new GatedComposer(), () => badClient); }
    catch (Exception e) when (e is ScryException or Microsoft.Data.Sqlite.SqliteException) { badFailed = true; }
    Check(badFailed && badHandler.DisposeCount == 1 && badHandler.SendCount == 0 && File.Exists(badPath),
        "package startup failure disposes client and retains caller-owned package");

    var handler = new NoNetworkHandler();
    var client = new HttpClient(handler);
    var fixture = new GatedComposer();
    var factoryCalls = 0;
    var sessionStore = new ProviderConfigurationStore(Path.Combine(root, "session-lease"));
    using (sessionStore.AcquireLease())
        Reject<IOException>(() => DesktopInquiryHost.StartCore(package.Path, _ => fixture,
            () => new HttpClient(new NoNetworkHandler()), sessionStore), "conflicting session fails before startup");
    Reject<InvalidOperationException>(() => DesktopInquiryHost.StartCore(package.Path,
        _ => throw new InvalidOperationException("synthetic"), () => new HttpClient(new NoNetworkHandler()),
        sessionStore), "failed leased startup rejects");
    using (sessionStore.AcquireLease()) Check(true, "failed startup releases session lease");
    var host = DesktopInquiryHost.StartCore(package.Path, received =>
    {
        Check(ReferenceEquals(received, client), "composer factory receives injected client");
        factoryCalls++;
        return fixture;
    }, () => client, sessionStore);
    using var view = host.Session.Attach();
    var command = host.Session.SubmitInquiryAsync("lantern");
    try
    {
        Check(fixture.Entered.Wait(TimeSpan.FromSeconds(10)), "inquiry reaches synthetic gated composer");
        var first = host.DisposeAsync().AsTask();
        var second = host.DisposeAsync().AsTask();
        Check(!first.IsCompleted && !second.IsCompleted && handler.DisposeCount == 0,
            "concurrent disposal waits for accepted inquiry");
        Reject<IOException>(() => sessionStore.AcquireLease(), "session lease held throughout drain");
        Check(await ProbeLeaseAsync(Path.Combine(root, "session-lease")) == "busy",
            "session drain excludes second process");
        Check(!await host.Session.SubmitInquiryAsync("another"), "shutdown rejects new inquiries");
        fixture.Release.Set();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));
        Check(await command.WaitAsync(TimeSpan.FromSeconds(10)), "accepted inquiry completes during drain");
        await host.DisposeAsync();
        Check(handler.DisposeCount == 1 && handler.SendCount == 0 && factoryCalls == 1,
            "concurrent and repeated disposal releases client exactly once without network");
        using (sessionStore.AcquireLease()) Check(true, "session lease released after drain");
        Check(await ProbeLeaseAsync(Path.Combine(root, "session-lease")) == "available",
            "session drain releases lease to second process");
        Check(File.Exists(package.Path), "host disposal retains caller-owned package");
        var latest = view.Initial;
        while (view.Updates.TryRead(out var update)) latest = update;
        Check(latest.Conversation.Any(line => line.Text.Contains("A synthetic answer.")),
            "synthetic answer projected after drain");
    }
    finally { fixture.Release.Set(); await host.DisposeAsync(); }
}
finally { Directory.Delete(root, true); }

sealed class SyntheticEditorialProvider(string identity, Action called) : IEditorialJsonProvider, IEditorialSelectionIdentity
{
    public string? SelectionIdentity => identity;
    public Task<string> GenerateAsync(EditorialWireRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        called();
        using var input = System.Text.Json.JsonDocument.Parse(request.InputJson);
        var task = input.RootElement.GetProperty("task").GetString();
        return Task.FromResult(task == "augury"
            ? """{"handles":["e1"],"question_type":"determinate"}"""
            : """{"text":"Synthetic desktop editorial response.","citations":["e1"],"evidence_state":"strong"}""");
    }
}

sealed class NoNetworkHandler : HttpMessageHandler
{
    public int DisposeCount;
    public int SendCount;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref SendCount);
        throw new InvalidOperationException("Network access is forbidden in desktop host checks.");
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) Interlocked.Increment(ref DisposeCount);
        base.Dispose(disposing);
    }
}

sealed class SyntheticPendingSetup(ProviderConfiguration configuration) : IPendingProviderSetup
{
    public ProviderConfiguration Configuration => configuration;
    public bool Disposed { get; private set; }
    public int Commits { get; private set; }
    public SetupConfigurationOutcome Commit(CancellationToken cancellationToken = default)
    {
        Commits++;
        throw new InvalidOperationException("Must not commit during shutdown.");
    }
    public void Dispose() => Disposed = true;
}

sealed class SyntheticActionException : Exception;

sealed class RecoveryActionSession : IInquirySession
{
    public TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool Fail;
    public InquiryView Attach() => throw new NotSupportedException();
    public async Task<bool> SubmitInquiryAsync(string input)
    {
        await Release.Task;
        if (Fail) throw new SyntheticActionException();
        return true;
    }
    public Task<bool> SubmitActionAsync(InquiryAction action) => SubmitInquiryAsync("");
    public Task<bool> SelectRecordAsync(long menuId, int number) => SubmitInquiryAsync("");
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number) => SubmitInquiryAsync("");
}

sealed class RecoveryOfferSession : IInquirySession, IEditorialInquirySession
{
    public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Submissions, Selections;
    public EditorialOfferId OfferId;
    public Guid? Confirmation;
    public EditorialCapabilityStatus EditorialAvailability => EditorialCapabilityStatus.Available;
    public InquiryView Attach() => throw new NotSupportedException();
    public Task<bool> SubmitInquiryAsync(string input) => throw new NotSupportedException();
    public Task<bool> SubmitActionAsync(InquiryAction action) => throw new NotSupportedException();
    public Task<bool> SelectRecordAsync(long menuId, int number) => throw new NotSupportedException();
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number) => throw new NotSupportedException();
    public Task<EditorialTurnSubmission> SubmitEditorialTurnAsync(string question, Guid? contextTransferConfirmation = null,
        CancellationToken cancellationToken = default)
    {
        Submissions++;
        return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.Completed));
    }
    public async Task<EditorialTurnSubmission> SelectEditorialOfferAsync(EditorialOfferId offerId,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default)
    {
        Selections++;
        OfferId = offerId;
        Confirmation = contextTransferConfirmation;
        Entered.TrySetResult();
        await Release.Task.WaitAsync(cancellationToken);
        return new(EditorialTurnSubmissionStatus.Completed);
    }
}

sealed class GatedComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public readonly ManualResetEventSlim Entered = new();
    public readonly ManualResetEventSlim Release = new();
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        Entered.Set();
        if (!Release.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException();
        return [request.Candidates[0].Handle];
    }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) =>
        new("A synthetic answer.", [1], true);
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [];
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new NotSupportedException();
}
