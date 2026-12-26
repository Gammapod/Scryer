namespace Scryer;

/// <summary>
/// Owns provider coordination for an entire provider-capable CLI invocation.
/// Acquire before reading selections or credentials and dispose only after all
/// provider work and cached credentials have finished.
/// </summary>
public static class CliProviderLease
{
    public static ProviderConfigurationStore.ProviderLease Acquire(string directory)
    {
        var store = new ProviderConfigurationStore(directory);
        var lease = store.AcquireLease();
        try
        {
            if (store.RecoveryRequired) throw new ProviderRecoveryRequiredException();
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    /// <summary>Run a standalone operation with one owned lease, including its async lifetime.</summary>
    public static async Task<int> RunStandaloneAsync(string directory,
        Func<ProviderConfigurationStore, ProviderConfigurationStore.ProviderLease, Task<int>> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        using var lease = Acquire(directory);
        var store = new ProviderConfigurationStore(directory);
        return await operation(store, lease).ConfigureAwait(false);
    }
}
