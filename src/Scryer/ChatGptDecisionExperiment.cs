namespace Scryer;

/// <summary>Owns the lease across refresh, catalog validation and the entire experiment.</summary>
public static class ChatGptDecisionExperiment
{
    public static async Task<int> RunAsync(string directory,
        Func<ProviderConfigurationStore, ProviderConfigurationStore.ProviderLease, Task<ChatGptSavedCredentials>> refresh,
        Func<ChatGptSavedCredentials, Task<bool>> modelAvailable,
        Func<ProviderConfigurationStore, ProviderConfigurationStore.ProviderLease, ChatGptSavedCredentials, Task> runExperiment, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(refresh);
        ArgumentNullException.ThrowIfNull(modelAvailable);
        ArgumentNullException.ThrowIfNull(runExperiment);
        try
        {
            return await CliProviderLease.RunStandaloneAsync(directory, async (store, lease) =>
            {
                var health = new CliProtectedWrites(store, lease);
                health.EnsureHealthy();
                ChatGptSavedCredentials credentials;
                try { credentials = await refresh(store, lease).ConfigureAwait(false); }
                finally { health.EnsureHealthy(); }
                bool available;
                try { available = await modelAvailable(credentials).ConfigureAwait(false); }
                finally { health.EnsureHealthy(); }
                if (!available) throw new ScryException("The selected model is not available to this ChatGPT account.");
                try { await runExperiment(store, lease, credentials).ConfigureAwait(false); }
                finally { health.EnsureHealthy(); }
                return 0;
            }).ConfigureAwait(false);
        }
        catch (CliProviderRecoveryException)
        {
            error.WriteLine("Provider recovery is required; no fallback was attempted.");
            return 1;
        }
        catch (ScryException e) { error.WriteLine(e.Message); return 1; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or
            System.Security.Cryptography.CryptographicException or PlatformNotSupportedException or System.Text.Json.JsonException or
            HttpRequestException or OperationCanceledException)
        {
            error.WriteLine("ChatGPT experiment is unavailable. Check provider coordination and saved login; no fallback was attempted.");
            return 1;
        }
    }
}
