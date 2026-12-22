using System.Diagnostics;

namespace Scryer;

/// <summary>The outcome of a single create-only credential persistence attempt.</summary>
public enum CredentialCommitOutcome
{
    Committed,
    Cancelled,
    Expired,
    // A storage exception can occur even after the destination was created.
    // Do not retry or delete it automatically; inspect the store independently.
    Indeterminate
}

/// <summary>
/// Host-owned, single-use credential commit. It does not change provider configuration
/// or activate a composer. Dispose promptly; managed secret strings cannot be zeroed.
/// </summary>
public sealed class StagedCredentialCommit : IDisposable
{
    private readonly object gate = new();
    private readonly long started = Stopwatch.GetTimestamp();
    private readonly TimeSpan lifetime;
    private Action? save;
    private Action? release;
    private bool consumed;
    private bool expired;
    private readonly Timer timer;

    private StagedCredentialCommit(Action save, Action? release, TimeSpan lifetime)
    {
        if (lifetime <= TimeSpan.Zero || lifetime > TimeSpan.FromMinutes(10))
            throw new ArgumentOutOfRangeException(nameof(lifetime));
        this.save = save;
        this.release = release;
        this.lifetime = lifetime;
        timer = new Timer(_ => Expire(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        timer.Change(lifetime, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Takes ownership of the staged key on successful construction.</summary>
    public static StagedCredentialCommit ForOpenRouter(OpenRouterStagedKey staged,
        OpenRouterWindowsKeyStore store, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(staged);
        ArgumentNullException.ThrowIfNull(store);
        return new(() => store.SaveNew(staged.Key), staged.Dispose, lifetime);
    }

    /// <summary>Takes ownership of the staged authorization reference on successful construction.</summary>
    public static StagedCredentialCommit ForChatGpt(ChatGptStagedAuthorization staged,
        ChatGptWindowsCredentialStore store, TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(staged);
        ArgumentNullException.ThrowIfNull(store);
        return new(() => store.SaveNew(staged.ClientId, staged.Subject, staged.Tokens), null, lifetime);
    }

    internal static StagedCredentialCommit ForTesting(Action save, Action? release, TimeSpan lifetime) =>
        new(save, release, lifetime);

    /// <summary>
    /// The cancellation/expiry check immediately before invoking the synchronous store is
    /// the point of no return: cancellation after it does not undo or mask the result.
    /// All outcomes consume the attempt. Never log the underlying storage exception.
    /// </summary>
    public CredentialCommitOutcome Commit(CancellationToken cancellationToken = default)
    {
        lock (gate)
        {
            if (expired) return CredentialCommitOutcome.Expired;
            if (consumed) throw new InvalidOperationException("Credential attempt is no longer available.");
            consumed = true;
            try
            {
                if (cancellationToken.IsCancellationRequested) return CredentialCommitOutcome.Cancelled;
                if (Stopwatch.GetElapsedTime(started) >= lifetime) return CredentialCommitOutcome.Expired;
                try
                {
                    save!();
                    return CredentialCommitOutcome.Committed;
                }
                catch (Exception)
                {
                    // A failed write or cleanup can have an ambiguous durable outcome.
                    return CredentialCommitOutcome.Indeterminate;
                }
            }
            finally { Release(); }
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            consumed = true;
            Release();
        }
    }

    private void Release()
    {
        timer.Dispose();
        save = null;
        var cleanup = release;
        release = null;
        cleanup?.Invoke();
    }

    private void Expire()
    {
        lock (gate)
        {
            if (consumed) return;
            consumed = true;
            expired = true;
            Release();
        }
    }
}
