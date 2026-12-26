namespace Scryer;

public sealed record CliStandaloneCredentialOperations(
    Func<Task<bool>> OpenRouterLogin, Func<Task<bool>> ChatGptLogin, Func<Task<bool>> ChatGptLogout);

/// <summary>Lease and recovery boundary shared by standalone credential commands.</summary>
public static class CliStandaloneCredentials
{
    public static bool IsCommand(string? command) =>
        command is "--openrouter-login" or "--chatgpt-login" or "--chatgpt-logout";

    public static async Task<int> RunAsync(string[] args, string directory,
        CliStandaloneCredentialOperations operations, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(error);
        if (args.Length == 0 || !IsCommand(args[0]))
            throw new ArgumentException("Unknown credential command.", nameof(args));
        if (args.Length != 1)
        {
            error.WriteLine($"Usage: {args[0]}");
            return 1;
        }
        try
        {
            return await CliProviderLease.RunStandaloneAsync(directory, async (store, lease) =>
            {
                var writes = new CliProtectedWrites(store, lease);
                Func<Task<bool>> operation = args[0] switch
                {
                    "--openrouter-login" => operations.OpenRouterLogin,
                    "--chatgpt-login" => operations.ChatGptLogin,
                    "--chatgpt-logout" => operations.ChatGptLogout,
                    _ => throw new InvalidOperationException("Unknown credential command.")
                };
                await writes.RunAsync(operation).ConfigureAwait(false);
                return 0;
            }).ConfigureAwait(false);
        }
        catch (CliProviderRecoveryException)
        {
            error.WriteLine("Credential operation was not confirmed; provider recovery is required. Even cancellation may require recovery. No fallback was attempted.");
            return 1;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            error.WriteLine("Provider coordination unavailable or recovery required; no fallback was attempted.");
            return 1;
        }
    }
}
