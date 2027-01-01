namespace Scryer;

// This is an integration seam, not an implementation of OAuth or durable storage.
// The host adapter must stage without changing active/saved configuration and
// implement each commit atomically, or fail closed offline if recovery is unsafe.
// Snapshot must be safe to call concurrently and return a detached snapshot.
public interface IProviderSettingsBackend
{
    ProviderSettingsSnapshot Snapshot();
    Task<IPreparedProvider?> PrepareAsync(ProviderConfiguration configuration, CancellationToken cancellationToken);
    Task ActivateAsync(IPreparedProvider prepared);
    Task SetOfflineAsync();
    Task RemoveAsync(string provider);
}

// Called under the coordinator gate after an accepted session action has ended.
// It must not inspect in-progress settings writes or provider operations.
internal interface IProviderPostActionRecovery
{
    bool ReconcileAfterAction();
}

public interface IProviderRemovalBackend
{
    bool SupportsRemoval { get; }
    Task<RemovalResult> RemoveConfirmedAsync(string provider, CancellationToken cancellationToken);
}

public interface IProviderSetupBackend
{
    bool SupportsNewAccount { get; }
    Task<IPreparedProvider?> PrepareNewAsync(ProviderConfiguration configuration, CancellationToken cancellationToken);
}

public interface IProviderSetupCoordinator
{
    bool SupportsNewAccount { get; }
    Task<ProviderSetupProposal?> PrepareNewAsync(ProviderConfiguration configuration, CancellationToken cancellationToken);
}

public interface IProviderModelChangeBackend
{
    Task<IPreparedProvider?> PrepareModelChangeAsync(ProviderConfiguration configuration, CancellationToken cancellationToken);
}

public interface IProviderConnectionBackend
{
    bool SupportsConnection { get; }
    Task<ActivationResult> ConnectAsync(string provider, IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken);
}

public interface IProviderConnectionCoordinator
{
    bool SupportsConnection { get; }
    Task<ActivationResult> ConnectAsync(string provider, IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken);
}

public interface IProviderDiscoveryBackend
{
    bool SupportsDiscovery(string provider);
    Task<ModelDiscoveryResult> DiscoverAsync(string provider, CancellationToken cancellationToken);
}

public interface IProviderDiscoveryCoordinator
{
    bool SupportsDiscovery(string provider);
    Task<ModelDiscoveryResult> DiscoverAsync(string provider, bool networkAuthorized, CancellationToken cancellationToken);
}

public interface IProviderModelChangeCoordinator
{
    bool SupportsSavedModelChange { get; }
    Task<ProviderSetupProposal?> PrepareModelChangeAsync(ProviderConfiguration configuration, CancellationToken cancellationToken);
}

public sealed class ProviderSetupRecoveryException : Exception;

public interface IProviderRemovalCoordinator
{
    bool SupportsRemoval { get; }
    Task<RemovalResult> RemoveConfirmedAsync(string provider, ProviderConfiguration? configuration, CancellationToken cancellationToken);
}

public interface IPreparedProvider : IDisposable
{
    ProviderConfiguration Configuration { get; }
    string Disclosure { get; }
}

// All access to the enclosed session and backend must go through this wrapper.
// Calls are rejected while another action/settings operation is in progress.
public sealed class ProviderSettingsCoordinator(IInquirySession session, IProviderSettingsBackend backend, TimeSpan? proposalLifetime = null, SavedProviderPlatform? platform = null)
    : IInquirySession, IEditorialInquirySession, IEditorialMetricsSession, IEditorialExportSession, IApplicationVersionSession, IProviderSettings, IProviderSettingsSession, IProviderRemovalCoordinator, IProviderSetupCoordinator, IProviderModelChangeCoordinator, IProviderConnectionCoordinator, IProviderDiscoveryCoordinator, IDisposable, IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly object sync = new();
    private readonly CancellationTokenSource shutdownCancellation = new();
    private IPreparedProvider? pending;
    private Guid proposalId;
    private Guid committingId;
    private Timer? expiry;
    private long stagedAt;
    private readonly TimeSpan lifetime = ValidateLifetime(proposalLifetime);
    private bool disposed;
    private Task? shutdown;
    private IProviderSettingsCapabilities? capabilities;
    private readonly SavedProviderPlatform providerPlatform = platform ??
        (OperatingSystem.IsWindows() ? SavedProviderPlatform.Windows :
         OperatingSystem.IsMacOS() ? SavedProviderPlatform.MacOS : SavedProviderPlatform.Unsupported);
    // Generic injected coordinators retain their existing platform-independent
    // seam; a platform policy can be explicitly supplied by the host. Production
    // platform backends independently reject unsupported provider operations.
    private bool SupportsProvider(string provider) => platform is null
        ? provider is "chatgpt" or "openrouter"
        : SavedProviderCapabilities.SupportsProvider(providerPlatform, provider);
    public EditorialCapabilityStatus EditorialAvailability =>
        session is IEditorialInquirySession editorial
            ? editorial.EditorialAvailability : EditorialCapabilityStatus.Unavailable;

    public IProviderSettingsCapabilities ProviderSettings =>
        LazyInitializer.EnsureInitialized(ref capabilities,
            () => new SavedProviderCapabilities(this, providerPlatform));

    public InquiryView Attach() => session.Attach();
    public string? ApplicationVersion => (session as IApplicationVersionSession)?.ApplicationVersion;
    public EditorialMetricsSnapshot EditorialMetrics =>
        session is IEditorialMetricsSession metrics ? metrics.EditorialMetrics : new(false, 0, [], null, null);
    public EditorialExportSnapshot ExportSnapshot =>
        session is IEditorialExportSession export ? export.ExportSnapshot : new(3, []);
    public ProviderSettingsSnapshot Snapshot() => backend.Snapshot();
    public bool SupportsRemoval => backend is IProviderRemovalBackend { SupportsRemoval: true };
    public bool SupportsNewAccount => backend is IProviderSetupBackend { SupportsNewAccount: true };
    public bool SupportsConnection => backend is IProviderConnectionBackend { SupportsConnection: true };
    public bool SupportsDiscovery(string provider) => SupportsProvider(provider) && backend is IProviderDiscoveryBackend discovery && discovery.SupportsDiscovery(provider);
    public async Task<ModelDiscoveryResult> DiscoverAsync(string provider, bool networkAuthorized, CancellationToken cancellationToken)
    {
        if (!networkAuthorized) return new(ProviderOperationStatus.Canceled, []);
        if (!SupportsProvider(provider) || backend is not IProviderDiscoveryBackend discovery || !discovery.SupportsDiscovery(provider))
            return new(ProviderOperationStatus.Unsupported, []);
        if (!Enter()) return new(ProviderOperationStatus.Busy, []);
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, shutdownCancellation.Token);
            if (linked.IsCancellationRequested) return new(ProviderOperationStatus.Canceled, []);
            var result = await discovery.DiscoverAsync(provider, linked.Token).ConfigureAwait(false);
            if (result.Status == ProviderOperationStatus.RecoveryRequired) return result;
            return linked.IsCancellationRequested ? new(ProviderOperationStatus.Canceled, []) : result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || shutdownCancellation.IsCancellationRequested)
            { return new(ProviderOperationStatus.Canceled, []); }
        catch { return new(ProviderOperationStatus.Failed, []); }
        finally { gate.Release(); }
    }
    public async Task<ActivationResult> ConnectAsync(string provider, IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (!SupportsProvider(provider) || backend is not IProviderConnectionBackend { SupportsConnection: true } connection)
            return new(ProviderOperationStatus.Unsupported, PriorConfigurationState.Unchanged);
        if (!Enter()) return new(ProviderOperationStatus.Busy, PriorConfigurationState.Unchanged);
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, shutdownCancellation.Token);
            if (linked.IsCancellationRequested) return new(ProviderOperationStatus.Canceled, PriorConfigurationState.Unchanged);
            ClearProposal();
            return await connection.ConnectAsync(provider, progress, linked.Token).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }
    public bool SupportsSavedModelChange => backend is IProviderModelChangeBackend;
    public Task<ProviderSetupProposal?> PrepareModelChangeAsync(ProviderConfiguration configuration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (!SupportsProvider(configuration.Provider) || backend is not IProviderModelChangeBackend modelChange) throw new NotSupportedException();
        return StageAsync(token => modelChange.PrepareModelChangeAsync(configuration, token), cancellationToken, configuration);
    }
    public Task<ProviderSetupProposal?> PrepareNewAsync(ProviderConfiguration configuration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (!SupportsProvider(configuration.Provider) || backend is not IProviderSetupBackend { SupportsNewAccount: true } setup)
            throw new NotSupportedException();
        return StageAsync(token => setup.PrepareNewAsync(configuration, token), cancellationToken, configuration);
    }

    public async Task<RemovalResult> RemoveConfirmedAsync(string provider, ProviderConfiguration? configuration, CancellationToken cancellationToken)
    {
        if (!SupportsProvider(provider) || backend is not IProviderRemovalBackend { SupportsRemoval: true } removal)
            return new(ProviderOperationStatus.Unsupported, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Unchanged);
        if (!Enter())
            return new(ProviderOperationStatus.Busy, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Unchanged);
        try
        {
            if (cancellationToken.IsCancellationRequested)
                return new(ProviderOperationStatus.Canceled, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Unchanged);
            var snapshot = backend.Snapshot();
            if (configuration is not null ? !snapshot.Saved.Contains(configuration) :
                !snapshot.ConnectedProviders.Contains(provider) || snapshot.Saved.Any(x => x.Provider == provider))
                return new(ProviderOperationStatus.Stale, LocalRemovalOutcome.Retained, RemoteRevocationOutcome.NotAttempted, PriorConfigurationState.Unchanged);
            ClearProposal();
            return await removal.RemoveConfirmedAsync(provider, cancellationToken).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }
    public Task<bool> SubmitInquiryAsync(string inquiry) => RunInquiry(() => session.SubmitInquiryAsync(inquiry));
    public Task<bool> SubmitActionAsync(InquiryAction action) => RunInquiry(() => session.SubmitActionAsync(action));
    public Task<bool> SelectRecordAsync(long menuId, int number) => RunInquiry(() => session.SelectRecordAsync(menuId, number));
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number) => RunInquiry(() => session.SelectRelatedTopicAsync(menuId, number));
    public async Task<EditorialTurnSubmission> SubmitEditorialTurnAsync(string question,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default)
        => await RunEditorial((editorial, token) =>
            editorial.SubmitEditorialTurnAsync(question, contextTransferConfirmation, token), cancellationToken);

    public async Task<EditorialTurnSubmission> SelectEditorialOfferAsync(EditorialOfferId offerId,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default)
        => await RunEditorial((editorial, token) =>
            editorial.SelectEditorialOfferAsync(offerId, contextTransferConfirmation, token), cancellationToken);

    private async Task<EditorialTurnSubmission> RunEditorial(
        Func<IEditorialInquirySession, CancellationToken, Task<EditorialTurnSubmission>> action,
        CancellationToken cancellationToken)
    {
        if (session is not IEditorialInquirySession editorial)
            return new(EditorialTurnSubmissionStatus.Unavailable);
        if (!Enter()) return new(EditorialTurnSubmissionStatus.Busy);
        try
        {
            if (backend is IProviderPostActionRecovery before && before.ReconcileAfterAction())
            {
                ClearProposal();
                return new(EditorialTurnSubmissionStatus.RecoveryRequired);
            }
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, shutdownCancellation.Token);
            if (linked.IsCancellationRequested) return new(EditorialTurnSubmissionStatus.Cancelled);
            var result = await action(editorial, linked.Token)
                .ConfigureAwait(false);
            if (backend is IProviderPostActionRecovery recovery && recovery.ReconcileAfterAction())
            {
                ClearProposal();
                return new(EditorialTurnSubmissionStatus.RecoveryRequired);
            }
            return linked.IsCancellationRequested
                ? new(EditorialTurnSubmissionStatus.Cancelled)
                : result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || shutdownCancellation.IsCancellationRequested)
        {
            return new(EditorialTurnSubmissionStatus.Cancelled);
        }
        catch (Exception)
        {
            return new(EditorialTurnSubmissionStatus.Failed);
        }
        finally { gate.Release(); }
    }

    private bool Enter()
    {
        lock (sync) return !disposed && gate.Wait(0);
    }

    private async Task<bool> RunInquiry(Func<Task<bool>> action)
    {
        if (!Enter()) return false;
        try { return await action().ConfigureAwait(false); }
        finally
        {
            try
            {
                if (backend is IProviderPostActionRecovery recovery && recovery.ReconcileAfterAction())
                    ClearProposal();
            }
            finally { gate.Release(); }
        }
    }

    private static TimeSpan ValidateLifetime(TimeSpan? value)
    {
        var result = value ?? TimeSpan.FromMinutes(5);
        if (result <= TimeSpan.Zero || result > TimeSpan.FromDays(1)) throw new ArgumentOutOfRangeException(nameof(value));
        return result;
    }

    public Task<ProviderSetupProposal?> PrepareAsync(ProviderConfiguration configuration, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (!SupportsProvider(configuration.Provider)) throw new NotSupportedException();
        return StageAsync(token => backend.PrepareAsync(configuration, token), cancellationToken, configuration);
    }

    // Staging runs under the same exclusive gate as inquiries and settings commits.
    // The returned resource must remain inert until backend.ActivateAsync is called.
    public Task<ProviderSetupProposal?> StageAsync(Func<CancellationToken, Task<IPreparedProvider?>> stage,
        CancellationToken cancellationToken) => StageAsync(stage, cancellationToken, null);

    private async Task<ProviderSetupProposal?> StageAsync(Func<CancellationToken, Task<IPreparedProvider?>> stage,
        CancellationToken cancellationToken, ProviderConfiguration? expected)
    {
        ArgumentNullException.ThrowIfNull(stage);
        if (!Enter()) return null;
        try
        {
            ClearProposal();
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, shutdownCancellation.Token);
            linked.Token.ThrowIfCancellationRequested();
            var prepared = await stage(linked.Token).ConfigureAwait(false);
            if (prepared is null) return null;
            if (linked.IsCancellationRequested)
            {
                prepared.Dispose();
                return null;
            }
            if (prepared.Configuration is null || !SupportsProvider(prepared.Configuration.Provider) || (expected is not null && prepared.Configuration != expected) || string.IsNullOrWhiteSpace(prepared.Disclosure))
            {
                prepared.Dispose();
                throw new InvalidOperationException("Invalid prepared provider proposal.");
            }
            var id = Guid.NewGuid();
            lock (sync)
            {
                pending = prepared;
                proposalId = id;
                stagedAt = System.Diagnostics.Stopwatch.GetTimestamp();
                expiry = new Timer(_ => ExpireProposal(id), null, lifetime, Timeout.InfiniteTimeSpan);
            }
            return new(id, prepared.Configuration, prepared.Disclosure) { ExpiresAt = DateTimeOffset.UtcNow + lifetime };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || shutdownCancellation.IsCancellationRequested) { return null; }
        finally { gate.Release(); }
    }

    public async Task<ProviderSettingsResult> ApproveAsync(Guid id, bool approved)
    {
        ExpireIfDue(id);
        if (!approved)
        {
            IPreparedProvider? declined;
            lock (sync)
            {
                if (committingId == id) return ProviderSettingsResult.Busy;
                if (pending is null || proposalId != id) return ProviderSettingsResult.Stale;
                declined = TakeProposal();
            }
            declined?.Dispose();
            return ProviderSettingsResult.Canceled;
        }
        if (!Enter()) return ProviderSettingsResult.Busy;
        try
        {
            ExpireIfDue(id);
            IPreparedProvider? claimed;
            lock (sync)
            {
                if (pending is null || proposalId != id) return ProviderSettingsResult.Stale;
                claimed = TakeProposal();
                committingId = id;
            }
            try { await backend.ActivateAsync(claimed!).ConfigureAwait(false); return ProviderSettingsResult.Applied; }
            catch (ProviderSetupRecoveryException) { return ProviderSettingsResult.RecoveryRequired; }
            catch { return ProviderSettingsResult.Failed; }
            finally
            {
                lock (sync) committingId = Guid.Empty;
                claimed?.Dispose();
            }
        }
        finally { gate.Release(); }
    }

    public Task<ProviderSettingsResult> SetOfflineAsync() => Mutate(backend.SetOfflineAsync);
    public Task<ProviderSettingsResult> RemoveAsync(string provider)
    {
        if (!SupportsProvider(provider)) throw new ArgumentException("Unsupported provider.", nameof(provider));
        return Mutate(() => backend.RemoveAsync(provider));
    }

    private async Task<ProviderSettingsResult> Mutate(Func<Task> action)
    {
        if (!Enter()) return ProviderSettingsResult.Busy;
        try
        {
            ClearProposal();
            try { await action().ConfigureAwait(false); return ProviderSettingsResult.Applied; }
            catch (ProviderSetupRecoveryException) { return ProviderSettingsResult.RecoveryRequired; }
            catch { return ProviderSettingsResult.Failed; }
        }
        finally { gate.Release(); }
    }

    private void ClearProposal()
    {
        IPreparedProvider? old;
        lock (sync) old = TakeProposal();
        old?.Dispose();
    }

    // Caller holds sync. Removal from pending is the approval/decline boundary.
    private IPreparedProvider? TakeProposal()
    {
        var old = pending;
        pending = null;
        proposalId = Guid.Empty;
        expiry?.Dispose();
        expiry = null;
        return old;
    }

    private void ExpireProposal(Guid id)
    {
        IPreparedProvider? old;
        lock (sync)
        {
            if (pending is null || proposalId != id) return;
            old = TakeProposal();
        }
        // Timer callbacks must never let a cleanup exception terminate the process.
        try { old?.Dispose(); } catch { }
    }

    private void ExpireIfDue(Guid id)
    {
        IPreparedProvider? old = null;
        lock (sync)
        {
            if (pending is not null && proposalId == id &&
                System.Diagnostics.Stopwatch.GetElapsedTime(stagedAt) >= lifetime)
                old = TakeProposal();
        }
        old?.Dispose();
    }

    // Synchronous disposal remains available when idle; use DisposeAsync to wait
    // for accepted work. Neither form cancels an active inquiry or setup.
    public void Dispose()
    {
        lock (sync)
        {
            if (disposed) return;
            if (!gate.Wait(0)) throw new InvalidOperationException("Drain active work before disposal.");
            disposed = true;
        }
        shutdownCancellation.Cancel();
        try { ClearProposal(); }
        finally { gate.Release(); }
    }

    public ValueTask DisposeAsync()
    {
        Task result;
        bool cancel;
        lock (sync)
        {
            if (shutdown is not null) return new(shutdown);
            if (disposed) return ValueTask.CompletedTask;
            disposed = true;
            shutdown = ShutdownAsync();
            result = shutdown;
            cancel = true;
        }
        if (cancel) shutdownCancellation.Cancel();
        return new(result);
    }

    private async Task ShutdownAsync()
    {
        // Do not run proposal disposal while holding sync.
        await Task.Yield();
        await gate.WaitAsync().ConfigureAwait(false);
        try { ClearProposal(); }
        finally { gate.Release(); }
    }
}
