using System.Net;
using Scryer;

static void Check(bool value, string name)
{
    if (!value) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}

var keys = new FakeKeys();
var handler = new FakeHandler();
using var client = new HttpClient(handler);
handler.Body = """{"data":[{"id":"vendor/model","name":"Model"}]}""";
var result = await OpenRouterModelDiscovery.ListAsync(client, keys, default);
Check(result.Status == ProviderOperationStatus.Succeeded && result.ResultsMayBeIncomplete && result.Models.Single().Id == "vendor/model" &&
    handler.Uri == "https://openrouter.ai/api/v1/models?limit=100&offset=0" && handler.Authorization == "Bearer synthetic",
    "DISCOVERY bounded request and sanitized result");
Check(result.RetrievedAt is not null && result.Models.Single().Pricing is { InputUsdPerMillionTokens: null, OutputUsdPerMillionTokens: null, Classification: ModelPriceClassification.Unknown, InformationIncomplete: true },
    "DISCOVERY missing pricing remains unknown");
handler.Body = """
{"data":[
  {"id":"a","name":"A","pricing":{"prompt":"0.0000015","completion":"0.000002","request":"0.1"}},
  {"id":"b","name":"B","pricing":{"prompt":"0","completion":"0"}},
  {"id":"c","name":"C","pricing":{"prompt":"dynamic","completion":"-1"}},
  {"id":"d","name":"D","pricing":{"prompt":"1e-100","completion":"1e100"}},
  {"id":"e","name":"E","pricing":{"prompt":"0","prompt":"1","completion":"0"}},
  {"id":"f","name":"F","pricing":{"prompt":"0","completion":"0","image":"0.5"}}
]}
""";
var prices = (await OpenRouterModelDiscovery.ListAsync(client, keys, default)).Models.Select(m => m.Pricing!).ToArray();
Check(prices[0] is { InputUsdPerMillionTokens: 1.5m, OutputUsdPerMillionTokens: 2m, Classification: ModelPriceClassification.Variable, InformationIncomplete: true } &&
    prices[1].Classification == ModelPriceClassification.Unknown &&
    prices[2] is { InputUsdPerMillionTokens: null, OutputUsdPerMillionTokens: null, Classification: ModelPriceClassification.Unknown } &&
    prices[3] is { InputUsdPerMillionTokens: null, OutputUsdPerMillionTokens: null } &&
    prices[4].InputUsdPerMillionTokens is null &&
    prices[5].Classification == ModelPriceClassification.Variable,
    "DISCOVERY pricing conservative rates and other costs");
handler.Body = """{"data":[{"id":"bad\u202evalue","name":"bad"}]}""";
Check((await OpenRouterModelDiscovery.ListAsync(client, keys, default)).Status == ProviderOperationStatus.InvalidResponse,
    "DISCOVERY unsafe identifier rejected");
handler.Body = "{\"data\":[" + new string(' ', 1024 * 1024) + "]}";
Check((await OpenRouterModelDiscovery.ListAsync(client, keys, default)).Status == ProviderOperationStatus.InvalidResponse,
    "DISCOVERY response bound");
handler.Status = HttpStatusCode.Unauthorized;
Check((await OpenRouterModelDiscovery.ListAsync(client, keys, default)).Status == ProviderOperationStatus.ProviderRejected,
    "DISCOVERY rejection sanitized");
handler.Status = HttpStatusCode.OK;
handler.ThrowTimeout = true;
Check((await OpenRouterModelDiscovery.ListAsync(client, keys, default)).Status == ProviderOperationStatus.NetworkFailure,
    "DISCOVERY timeout is not cancellation");
using var cancel = new CancellationTokenSource();
cancel.Cancel();
Check((await OpenRouterModelDiscovery.ListAsync(client, keys, cancel.Token)).Status == ProviderOperationStatus.Canceled,
    "DISCOVERY user cancellation");
using (var waitingClient = new HttpClient(new WaitingHandler()))
using (var waitingCancel = new CancellationTokenSource())
{
    var waiting = OpenRouterModelDiscovery.ListAsync(waitingClient, keys, waitingCancel.Token);
    waitingCancel.Cancel();
    Check((await waiting).Status == ProviderOperationStatus.Canceled, "DISCOVERY cancels in-flight HTTP");
}

var backend = new FakeBackend();
var coordinator = new ProviderSettingsCoordinator(new FakeSession(), backend);
var caps = new SavedProviderCapabilities(coordinator, true);
Check(caps.GetModelDiscoveryDisclosure("openrouter").ResultsMayBeIncomplete &&
    caps.GetModelDiscoveryDisclosure("openrouter").RequiresNetworkAuthorization,
    "DISCOVERY separate incomplete disclosure");
var chatDisclosure = caps.GetModelDiscoveryDisclosure("chatgpt");
Check(chatDisclosure.RequiresNetworkAuthorization && chatDisclosure.MayRefreshCredentials &&
    string.Join(" ", chatDisclosure.PotentiallyTransmittedData).Contains("refresh credential") &&
    string.Join(" ", chatDisclosure.PotentiallyTransmittedData).Contains("network address") &&
    string.Join(" ", chatDisclosure.PotentiallyTransmittedData).Contains("may require recovery"),
    "DISCOVERY ChatGPT disclosure includes credential and network");
Check((await caps.DiscoverModelsAsync("openrouter", false, default)).Status == ProviderOperationStatus.Canceled && backend.Calls == 0,
    "DISCOVERY no authorization no call");
Check((await caps.DiscoverModelsAsync("chatgpt", true, default)).Status == ProviderOperationStatus.Unsupported,
    "DISCOVERY ChatGPT unavailable");
var task = caps.DiscoverModelsAsync("openrouter", true, default);
Check(!await coordinator.SubmitInquiryAsync("test") && (await coordinator.SetOfflineAsync()) == ProviderSettingsResult.Busy,
    "DISCOVERY host gate");
var shutdown = coordinator.DisposeAsync().AsTask();
Check(!shutdown.IsCompleted, "DISCOVERY shutdown drains");
backend.Release.SetResult(new(ProviderOperationStatus.RecoveryRequired, []));
Check((await task).Status == ProviderOperationStatus.RecoveryRequired, "DISCOVERY recovery beats shutdown cancellation");
await shutdown;

var canceledBackend = new FakeBackend();
var canceledCoordinator = new ProviderSettingsCoordinator(new FakeSession(), canceledBackend);
var canceledCapabilities = new SavedProviderCapabilities(canceledCoordinator, true);
using (var cts = new CancellationTokenSource())
{
    var pending = canceledCapabilities.DiscoverModelsAsync("openrouter", true, cts.Token);
    cts.Cancel();
    canceledBackend.Release.SetResult(new(ProviderOperationStatus.Succeeded, [new("synthetic/id", "Synthetic")]));
    Check((await pending).Status == ProviderOperationStatus.Canceled, "DISCOVERY late success discarded after cancellation");
}
await canceledCoordinator.DisposeAsync();

var root = Path.Combine(Path.GetTempPath(), "scryer-discovery-" + Guid.NewGuid().ToString("N"));
var store = new ProviderConfigurationStore(root);
using (var lease = store.AcquireLease())
{
    var called = false;
    var saved = new SavedProviderSettingsBackend(store, new SelectedComposer(), _ => throw new NotSupportedException(),
        sessionLease: lease, discoverRouter: _ =>
        {
            called = true;
            return Task.FromResult(new ModelDiscoveryResult(ProviderOperationStatus.Succeeded, []));
        });
    File.WriteAllText(Path.Combine(root, ProviderConfigurationStore.FileName + ".recovery"), "synthetic");
    Check((await saved.DiscoverAsync("openrouter", default)).Status == ProviderOperationStatus.RecoveryRequired &&
        !called && saved.Snapshot().RecoveryRequired, "DISCOVERY marker blocks network and goes offline");
}
File.Delete(Path.Combine(root, ProviderConfigurationStore.FileName + ".recovery"));
File.Delete(Path.Combine(root, ".provider-settings.lock"));
Directory.Delete(root);

var root2 = Path.Combine(Path.GetTempPath(), "scryer-discovery-" + Guid.NewGuid().ToString("N"));
var store2 = new ProviderConfigurationStore(root2);
using (var lease = store2.AcquireLease())
{
    var saved = new SavedProviderSettingsBackend(store2, new SelectedComposer(), _ => throw new NotSupportedException(),
        sessionLease: lease, discoverRouter: _ =>
        {
            File.WriteAllText(Path.Combine(root2, ProviderConfigurationStore.FileName + ".recovery"), "synthetic");
            return Task.FromResult(new ModelDiscoveryResult(ProviderOperationStatus.Succeeded, [new("synthetic/id", "Synthetic")]));
        });
    Check((await saved.DiscoverAsync("openrouter", default)).Status == ProviderOperationStatus.RecoveryRequired &&
        saved.Snapshot().RecoveryRequired, "DISCOVERY post-action marker suppresses results");
}
File.Delete(Path.Combine(root2, ProviderConfigurationStore.FileName + ".recovery"));
File.Delete(Path.Combine(root2, ".provider-settings.lock"));
Directory.Delete(root2);

await ChatGptEndToEnd.RunAsync();

foreach (var error in new[] { "cancel", "io" })
{
    var directory = Path.Combine(Path.GetTempPath(), "scryer-discovery-" + Guid.NewGuid().ToString("N"));
    var settings = new ProviderConfigurationStore(directory);
    using (var lease = settings.AcquireLease())
    using (var cts = new CancellationTokenSource())
    {
        var saved = new SavedProviderSettingsBackend(settings, new SelectedComposer(), _ => throw new NotSupportedException(),
            sessionLease: lease, discoverRouter: _ =>
            {
                File.WriteAllText(Path.Combine(directory, ProviderConfigurationStore.FileName + ".recovery"), "synthetic");
                if (error == "cancel") { cts.Cancel(); throw new OperationCanceledException(cts.Token); }
                throw new IOException("synthetic");
            });
        var outcome = await saved.DiscoverAsync("openrouter", cts.Token);
        Check(outcome.Status == ProviderOperationStatus.RecoveryRequired && saved.Snapshot().RecoveryRequired,
            $"DISCOVERY marker takes precedence over {error}");
    }
    Directory.Delete(directory, true);
}

sealed class FakeKeys : IOpenRouterKeyStore
{
    public bool HasKey => true;
    public string Load() => "synthetic";
    public void SaveNew(string key) => throw new NotSupportedException();
    public bool Delete() => throw new NotSupportedException();
}
sealed class FakeHandler : HttpMessageHandler
{
    public string Body = "";
    public string? Uri;
    public string? Authorization;
    public bool ThrowTimeout;
    public HttpStatusCode Status = HttpStatusCode.OK;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Uri = request.RequestUri!.ToString();
        Authorization = request.Headers.Authorization?.ToString();
        cancellationToken.ThrowIfCancellationRequested();
        if (ThrowTimeout) throw new OperationCanceledException();
        return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Body) });
    }
}
sealed class FakeBackend : IProviderSettingsBackend, IProviderDiscoveryBackend
{
    public int Calls;
    public TaskCompletionSource<ModelDiscoveryResult> Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool SupportsDiscovery(string provider) => provider == "openrouter";
    public Task<ModelDiscoveryResult> DiscoverAsync(string provider, CancellationToken token) { Calls++; return Release.Task; }
    public ProviderSettingsSnapshot Snapshot() => new(null, []);
    public Task<IPreparedProvider?> PrepareAsync(ProviderConfiguration config, CancellationToken token) => throw new NotSupportedException();
    public Task ActivateAsync(IPreparedProvider prepared) => throw new NotSupportedException();
    public Task SetOfflineAsync() => Task.CompletedTask;
    public Task RemoveAsync(string provider) => Task.CompletedTask;
}
sealed class WaitingHandler : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new InvalidOperationException();
    }
}
sealed class FakeSession : IInquirySession
{
    public InquiryView Attach() => throw new NotSupportedException();
    public Task<bool> SubmitInquiryAsync(string inquiry) => Task.FromResult(true);
    public Task<bool> SubmitActionAsync(InquiryAction action) => Task.FromResult(true);
    public Task<bool> SelectRecordAsync(long menuId, int number) => Task.FromResult(true);
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number) => Task.FromResult(true);
}
