using System.Net;
using Scryer;

internal static class ChatGptEndToEnd
{
    internal static async Task RunAsync()
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.WriteLine("SKIP DISCOVERY ChatGPT Windows credential integration");
            return;
        }
        await Scenario("success");
        await Scenario("cancel-refresh");
        await Scenario("cancel-catalog");
        await Scenario("shutdown-refresh");
    }

    private static async Task Scenario(string scenario)
    {
        var directory = Path.Combine(Path.GetTempPath(), "scryer-chat-discovery-" + Guid.NewGuid().ToString("N"));
        var store = new ProviderConfigurationStore(directory);
        using var lease = store.AcquireLease();
        var credentials = new ChatGptWindowsCredentialStore(directory);
        credentials.SaveNew("synthetic-client", "synthetic-subject",
            new UnvalidatedChatGptTokens("old-access", "synthetic-id", "old-refresh", 1, ["chatgpt.tokens.use.direct"]));
        using (credentials.AcquireRefreshLock())
            credentials.ReplaceAfterRefresh(new ChatGptSavedCredentials
            {
                ClientId = "synthetic-client", Subject = "synthetic-subject", IdToken = "synthetic-id",
                AccessToken = "old-access", RefreshToken = "old-refresh", ExpiresIn = 1,
                SavedAt = DateTimeOffset.UnixEpoch, Scopes = ["chatgpt.tokens.use.direct"]
            });
        var handler = new Handler(store, scenario);
        using var client = new HttpClient(handler);
        var backend = SavedProviderSettingsBackend.CreateWindows(directory, new SelectedComposer(), client, lease);
        var coordinator = new ProviderSettingsCoordinator(new FakeSession(), backend);
        var caps = new SavedProviderCapabilities(coordinator, true);
        try
        {
            Assert(caps.Snapshot().Providers.Single(x => x.Provider == "chatgpt").ModelDiscovery == ModelDiscoverySupport.Available,
                "ChatGPT capability available");
            Assert((await caps.DiscoverModelsAsync("chatgpt", false, default)).Status == ProviderOperationStatus.Canceled &&
                handler.RefreshCalls == 0, "ChatGPT denial makes no request");
            using (var preCanceled = new CancellationTokenSource())
            {
                preCanceled.Cancel();
                Assert((await caps.DiscoverModelsAsync("chatgpt", true, preCanceled.Token)).Status == ProviderOperationStatus.Canceled &&
                    handler.RefreshCalls == 0 && !store.RecoveryRequired, "ChatGPT pre-cancellation makes no request");
            }
            using var cancel = new CancellationTokenSource();
            var discovery = caps.DiscoverModelsAsync("chatgpt", true, cancel.Token);
            if (scenario != "success")
            {
                await handler.Started.Task;
                Assert(!await coordinator.SubmitInquiryAsync("synthetic") &&
                    (await coordinator.SetOfflineAsync()) == ProviderSettingsResult.Busy,
                    "ChatGPT discovery excludes inquiry and settings");
                Task? shutdown = null;
                if (scenario == "shutdown-refresh") shutdown = coordinator.DisposeAsync().AsTask();
                else cancel.Cancel();
                var result = await discovery;
                if (scenario == "cancel-catalog")
                    Assert(result.Status == ProviderOperationStatus.Canceled && !store.RecoveryRequired &&
                        !caps.Snapshot().RecoveryRequired && handler.CatalogCalls == 1,
                        "ChatGPT catalog cancellation after committed rotation stays healthy");
                else
                    Assert(result.Status == ProviderOperationStatus.RecoveryRequired && store.RecoveryRequired &&
                        caps.Snapshot().RecoveryRequired && handler.CatalogCalls == 0,
                        scenario == "shutdown-refresh" ? "ChatGPT shutdown rotation retains recovery" :
                        "ChatGPT canceled rotation retains marker and takes precedence");
                if (shutdown is not null) await shutdown;
            }
            else
            {
                var result = await discovery;
                Assert(result.Status == ProviderOperationStatus.Succeeded &&
                    result.Models.Single().Id == "synthetic-model" && handler.RefreshCalls == 1 && handler.CatalogCalls == 1 &&
                    !store.RecoveryRequired && credentials.Load().RefreshToken == "new-refresh" &&
                    caps.Snapshot().Active is null && !caps.Snapshot().Providers.Single(x => x.Provider == "chatgpt").HasSavedConfiguration,
                    "ChatGPT refresh and catalog succeed without selection");
            }
        }
        finally
        {
            await coordinator.DisposeAsync();
            lease.Dispose();
            Directory.Delete(directory, true);
        }
    }

    private static void Assert(bool condition, string name)
    {
        if (!condition) throw new Exception(name);
        Console.WriteLine("PASS DISCOVERY " + name);
    }

    private sealed class Handler(ProviderConfigurationStore store, string scenario) : HttpMessageHandler
    {
        public int RefreshCalls;
        public int CatalogCalls;
        public TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (request.RequestUri?.Host == "auth.openai.com")
            {
                RefreshCalls++;
                Assert(store.RecoveryRequired, "ChatGPT marker exists before refresh request");
                if (scenario is "cancel-refresh" or "shutdown-refresh")
                {
                    Started.TrySetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                }
                return new(HttpStatusCode.OK) { Content = new StringContent(
                    """{"access_token":"new-access","refresh_token":"new-refresh","token_type":"Bearer","expires_in":3600}""") };
            }
            if (request.RequestUri?.Host != "api.openai.com" || request.RequestUri.AbsolutePath != "/v1/models" ||
                request.Headers.Authorization?.ToString() != "Bearer new-access")
                throw new InvalidOperationException("Unexpected synthetic request.");
            CatalogCalls++;
            if (scenario == "cancel-catalog")
            {
                Started.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            return new(HttpStatusCode.OK) { Content = new StringContent(
                """{"models":[{"visibility":"list","slug":"synthetic-model","display_name":"Synthetic Model"}]}""") };
        }
    }
}
