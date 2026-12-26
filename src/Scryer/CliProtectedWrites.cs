namespace Scryer;

/// <summary>
/// Fail-closed write boundary for legacy CLI operations. The caller owns the
/// matching lease for the entire invocation, including after this object returns.
/// A failed or unconfirmed operation leaves the marker for independent recovery.
/// </summary>
public sealed class CliProtectedWrites(ProviderConfigurationStore store, ProviderConfigurationStore.ProviderLease lease)
{
    public void EnsureHealthy()
    {
        try
        {
            if (!lease.Owns(Path.Combine(store.DirectoryPath, ".provider-settings.lock")) || store.RecoveryRequired)
                throw new InvalidOperationException("Provider lease is not held or recovery is required.");
        }
        catch (Exception e) { throw new CliProviderRecoveryException(e); }
    }

    public void SaveSelection(ProviderSelectionStore selectionStore, ProviderSelection selection)
    {
        ArgumentNullException.ThrowIfNull(selectionStore);
        if (!string.Equals(selectionStore.DirectoryPath, Path.TrimEndingDirectorySeparator(store.DirectoryPath),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new CliProviderRecoveryException(new InvalidOperationException("Selection directory does not match the provider lease."));
        Run(() => selectionStore.SaveUnderProtectedWrite(selection));
    }

    public void Run(Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        try
        {
            var marker = store.BeginProtectedWrite(lease);
            operation();
            marker.Complete();
        }
        catch (Exception e) { throw new CliProviderRecoveryException(e); }
    }

    public async Task RunAsync(Func<Task<bool>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        try
        {
            var marker = store.BeginProtectedWrite(lease);
            if (!await operation().ConfigureAwait(false))
                throw new InvalidOperationException("The operation's outcome was not confirmed.");
            marker.Complete();
        }
        catch (Exception e) { throw new CliProviderRecoveryException(e); }
    }
}

/// <summary>Terminates the CLI session instead of using possibly stale credentials.</summary>
public sealed class CliProviderRecoveryException(Exception inner)
    : Exception("Provider operation could not be confirmed; recovery is required. No fallback was attempted.", inner);
