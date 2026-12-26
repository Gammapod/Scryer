using Scryer;

internal static class CliStandaloneCredentialTests
{
    public static async Task RunAsync(string root)
    {
        foreach (var command in new[] { "--openrouter-login", "--chatgpt-login", "--chatgpt-logout" })
        {
            foreach (var outcome in new[] { "success", "unconfirmed", "exception" })
            {
                var directory = Path.Combine(root, command[2..] + "-" + outcome);
                var store = new ProviderConfigurationStore(directory);
                var error = new StringWriter();
                var calls = 0;
                async Task<bool> Operation(string actual)
                {
                    calls++;
                    Check(actual == command && store.RecoveryRequired, "routing and marker");
                    var excluded = false;
                    try { using var competing = store.AcquireLease(); }
                    catch (IOException) { excluded = true; }
                    Check(excluded, "lease held across auth");
                    await Task.Yield();
                    if (outcome == "exception") throw new OperationCanceledException("synthetic");
                    return outcome == "success";
                }
                var operations = new CliStandaloneCredentialOperations(
                    () => Operation("--openrouter-login"),
                    () => Operation("--chatgpt-login"),
                    () => Operation("--chatgpt-logout"));
                var result = await CliStandaloneCredentials.RunAsync([command], directory, operations, error);
                Check(calls == 1 && (result == 0) == (outcome == "success"), "exit status");
                Check(store.RecoveryRequired == (outcome != "success"), "marker outcome");
                if (outcome != "success")
                    Check(error.ToString().Contains("recovery", StringComparison.OrdinalIgnoreCase) &&
                        error.ToString().Contains("No fallback", StringComparison.OrdinalIgnoreCase), "failure disclosure");
                using (store.AcquireLease()) { }
                Console.WriteLine($"CLI STANDALONE {command} {outcome}");
            }
        }
        var invalidDirectory = Path.Combine(root, "invalid-command-args");
        var invoked = false;
        Task<bool> Unexpected() { invoked = true; return Task.FromResult(true); }
        var unexpected = new CliStandaloneCredentialOperations(Unexpected, Unexpected, Unexpected);
        var invalidResult = await CliStandaloneCredentials.RunAsync(["--chatgpt-login", "extra"], invalidDirectory,
            unexpected, new StringWriter());
        Check(invalidResult != 0 && !invoked && !Directory.Exists(invalidDirectory), "invalid args avoid settings");

        var blockedDirectory = Path.Combine(root, "standalone-blocked-marker");
        Directory.CreateDirectory(blockedDirectory);
        File.WriteAllText(Path.Combine(blockedDirectory, ProviderConfigurationStore.FileName + ".recovery"), "synthetic");
        var blockedError = new StringWriter();
        var blockedResult = await CliStandaloneCredentials.RunAsync(["--chatgpt-logout"], blockedDirectory,
            unexpected, blockedError);
        Check(blockedResult != 0 && !invoked && blockedError.ToString().Contains("recovery", StringComparison.OrdinalIgnoreCase),
            "pre-existing recovery blocks auth");

        var busyDirectory = Path.Combine(root, "standalone-busy");
        var busyStore = new ProviderConfigurationStore(busyDirectory);
        using (busyStore.AcquireLease())
        {
            var busyResult = await CliStandaloneCredentials.RunAsync(["--openrouter-login"], busyDirectory,
                unexpected, new StringWriter());
            Check(busyResult != 0 && !invoked && !busyStore.RecoveryRequired, "busy lease blocks auth");
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("CLI standalone credentials: " + message);
    }
}
