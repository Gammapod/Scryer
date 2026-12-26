using System.Net;
using Scryer;

internal static class ChatGptDecisionExperimentChecks
{
    public static async Task RunAsync(string root)
    {
        foreach (var mode in new[] { "success", "refresh-marker", "catalog-marker", "experiment-marker", "missing-model", "released" })
        {
            var directory = Path.Combine(root, "decision-" + mode);
            var configuration = new ProviderConfigurationStore(directory);
            var marker = Path.Combine(directory, ProviderConfigurationStore.FileName + ".recovery");
            var stage = 0;
            var error = new StringWriter();
            void Held()
            {
                var excluded = false;
                try { using var competitor = configuration.AcquireLease(); }
                catch (IOException) { excluded = true; }
                Check(excluded, "lease held across stage");
            }
            var result = await ChatGptDecisionExperiment.RunAsync(directory,
                async (store, lease) =>
                {
                    Held();
                    stage++;
                    await Task.Yield();
                    if (mode == "refresh-marker") File.WriteAllText(marker, "synthetic");
                    if (mode == "released") lease.Dispose();
                    return SyntheticCredentials();
                },
                async credentials =>
                {
                    Held();
                    stage++;
                    await Task.Yield();
                    if (mode == "catalog-marker") File.WriteAllText(marker, "synthetic");
                    return mode != "missing-model";
                },
                async (store, lease, credentials) =>
                {
                    Held();
                    stage++;
                    await Task.Yield();
                    if (mode == "experiment-marker") File.WriteAllText(marker, "synthetic");
                }, error);
            Check((result == 0) == (mode == "success"), "status " + mode);
            var expectedStages = mode is "refresh-marker" or "released" ? 1 :
                mode is "catalog-marker" or "missing-model" ? 2 : 3;
            Check(stage == expectedStages, "no follow-on stage " + mode);
            Check(configuration.RecoveryRequired == mode.EndsWith("-marker"), "marker retained " + mode);
            if (mode != "success") Check(error.ToString().Length > 0, "failure reported " + mode);
            using (configuration.AcquireLease()) { }
            Console.WriteLine("CLI DECISION " + mode);
        }

        var blocked = Path.Combine(root, "decision-preexisting");
        Directory.CreateDirectory(blocked);
        File.WriteAllText(Path.Combine(blocked, ProviderConfigurationStore.FileName + ".recovery"), "synthetic");
        var called = false;
        var blockedResult = await ChatGptDecisionExperiment.RunAsync(blocked,
            (_, _) => { called = true; return Task.FromResult(SyntheticCredentials()); },
            _ => Task.FromResult(true), (_, _, _) => Task.CompletedTask, new StringWriter());
        Check(blockedResult != 0 && !called, "pre-existing recovery blocks refresh");
        var busy = Path.Combine(root, "decision-busy");
        var busyStore = new ProviderConfigurationStore(busy);
        using (busyStore.AcquireLease())
        {
            var busyResult = await ChatGptDecisionExperiment.RunAsync(busy,
                (_, _) => { called = true; return Task.FromResult(SyntheticCredentials()); },
                _ => Task.FromResult(true), (_, _, _) => Task.CompletedTask, new StringWriter());
            Check(busyResult != 0 && !called, "competing lease blocks refresh");
        }
        var legacyError = new StringWriter();
        Check(DevelopmentCommands.TryRun(["--experiment-chatgpt-decision", "synthetic", "query"],
            new StringWriter(), legacyError, out var legacyCode) && legacyCode != 0 &&
            legacyError.ToString().Contains("lease-owning", StringComparison.Ordinal),
            "legacy development entry point cannot bypass lease");

        if (OperatingSystem.IsWindows())
            await RealRefreshWithMockHttp(Path.Combine(root, "decision-mocked-refresh"));
    }

    private static async Task RealRefreshWithMockHttp(string directory)
    {
        var credentials = new ChatGptWindowsCredentialStore(directory);
        credentials.SaveNew("client", "subject",
            new UnvalidatedChatGptTokens("access", "id", "refresh", 3600, ["chatgpt.tokens.use.direct"]));
        var configuration = new ProviderConfigurationStore(directory);
        var handler = new RefreshHandler(() => Check(configuration.RecoveryRequired, "marker before synthetic HTTP"));
        using var client = new HttpClient(handler);
        var ran = false;
        var result = await ChatGptDecisionExperiment.RunAsync(directory,
            (store, lease) => ChatGptTokenRefresh.EnsureFreshAsync(credentials, store, lease, client,
                DateTimeOffset.UtcNow.AddHours(2), CancellationToken.None),
            refreshed => Task.FromResult(refreshed.AccessToken == "new-access"),
            (_, _, refreshed) => { ran = refreshed.RefreshToken == "new-refresh"; return Task.CompletedTask; },
            new StringWriter());
        Check(result == 0 && ran && handler.Calls == 1 && !configuration.RecoveryRequired,
            "lease-bearing refresh completes before synthetic catalog and experiment");
        using (configuration.AcquireLease()) { }
        Console.WriteLine("CLI DECISION real refresh with mocked HTTP");
    }

    private static ChatGptSavedCredentials SyntheticCredentials() => new()
    {
        ClientId = "synthetic", Subject = "synthetic", AccessToken = "synthetic",
        IdToken = "synthetic", RefreshToken = "synthetic", ExpiresIn = 3600,
        SavedAt = DateTimeOffset.UtcNow, Scopes = ["chatgpt.tokens.use.direct"]
    };

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("ChatGPT decision experiment: " + message);
    }

    private sealed class RefreshHandler(Action onSend) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            onSend();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"access_token":"new-access","refresh_token":"new-refresh","token_type":"Bearer","expires_in":3600}""")
            });
        }
    }
}
