using System.Net;
using Scryer;

var directory = Path.Combine(Path.GetTempPath(), "refresh-lease-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
try
{
    var settings = new ProviderConfigurationStore(directory);
    var credentials = new ChatGptWindowsCredentialStore(directory);
    var handler = new Handler();
    using var client = new HttpClient(handler);
    using var lease = settings.AcquireLease();
    handler.OnSend = () =>
    {
        Check(settings.RecoveryRequired, "marker exists before request");
        try { using var other = new ProviderConfigurationStore(directory).AcquireLease(); throw new Exception("lease not held"); }
        catch (IOException) { }
    };
    var refreshed = await ChatGptTokenRefresh.EnsureFreshAsync(credentials, settings, lease, client, DateTimeOffset.UtcNow, default);
    Check(refreshed.RefreshToken == "new-refresh" && credentials.Record.RefreshToken == "new-refresh" &&
        !settings.RecoveryRequired && handler.Calls == 1, "rotation commits and clears marker");

    handler.Response = "invalid json";
    await Fails(() => ChatGptTokenRefresh.EnsureFreshAsync(credentials, settings, lease, client, DateTimeOffset.UtcNow.AddDays(1), default));
    Check(settings.RecoveryRequired, "ambiguous response retains marker");
    var calls = handler.Calls;
    await Fails(() => ChatGptTokenRefresh.EnsureFreshAsync(credentials, settings, lease, client, DateTimeOffset.UtcNow.AddDays(1), default));
    Check(handler.Calls == calls, "existing marker blocks request");

    var otherDirectory = Path.Combine(directory, "other");
    var otherSettings = new ProviderConfigurationStore(otherDirectory);
    using var otherLease = otherSettings.AcquireLease();
    await Fails(() => ChatGptTokenRefresh.EnsureFreshAsync(credentials, otherSettings, otherLease, client, DateTimeOffset.UtcNow, default));
    await Fails(() => ChatGptTokenRefresh.EnsureFreshAsync(credentials, settings, otherLease, client, DateTimeOffset.UtcNow, default));
    Check(handler.Calls == calls, "mismatched store or lease blocks request");

    var saveDirectory = Path.Combine(directory, "save");
    var saveSettings = new ProviderConfigurationStore(saveDirectory);
    var saveCredentials = new ChatGptWindowsCredentialStore(saveDirectory) { FailSave = true };
    using var saveLease = saveSettings.AcquireLease();
    handler.Response = """{"access_token":"new-access","refresh_token":"new-refresh","token_type":"Bearer","expires_in":3600}""";
    handler.OnSend = () => Check(saveSettings.RecoveryRequired, "save marker exists before request");
    await Fails(() => ChatGptTokenRefresh.EnsureFreshAsync(saveCredentials, saveSettings, saveLease, client, DateTimeOffset.UtcNow, default));
    Check(saveSettings.RecoveryRequired && saveCredentials.Record.RefreshToken == "refresh", "save failure retains marker");

    var tamperDirectory = Path.Combine(directory, "tamper");
    var tamperSettings = new ProviderConfigurationStore(tamperDirectory);
    var tamperCredentials = new ChatGptWindowsCredentialStore(tamperDirectory);
    using var tamperLease = tamperSettings.AcquireLease();
    handler.OnSend = () => File.WriteAllBytes(Path.Combine(tamperDirectory, ProviderConfigurationStore.FileName + ".recovery"), [42]);
    await Fails(() => ChatGptTokenRefresh.EnsureFreshAsync(tamperCredentials, tamperSettings, tamperLease, client, DateTimeOffset.UtcNow, default));
    Check(tamperSettings.RecoveryRequired, "changed marker is not cleared");

    var releasedDirectory = Path.Combine(directory, "released");
    var releasedSettings = new ProviderConfigurationStore(releasedDirectory);
    var releasedCredentials = new ChatGptWindowsCredentialStore(releasedDirectory);
    var releasedLease = releasedSettings.AcquireLease();
    handler.OnSend = releasedLease.Dispose;
    await Fails(() => ChatGptTokenRefresh.EnsureFreshAsync(releasedCredentials, releasedSettings, releasedLease, client, DateTimeOffset.UtcNow, default));
    Check(releasedSettings.RecoveryRequired && releasedCredentials.Record.RefreshToken == "refresh", "released lease blocks replacement");

    var networkDirectory = Path.Combine(directory, "network");
    var networkSettings = new ProviderConfigurationStore(networkDirectory);
    var networkCredentials = new ChatGptWindowsCredentialStore(networkDirectory);
    using var networkLease = networkSettings.AcquireLease();
    handler.OnSend = () => throw new HttpRequestException("synthetic");
    await Fails(() => ChatGptTokenRefresh.EnsureFreshAsync(networkCredentials, networkSettings, networkLease, client, DateTimeOffset.UtcNow, default));
    Check(networkSettings.RecoveryRequired && networkCredentials.Record.RefreshToken == "refresh", "network failure retains marker");

    var freshDirectory = Path.Combine(directory, "fresh");
    var freshSettings = new ProviderConfigurationStore(freshDirectory);
    var freshCredentials = new ChatGptWindowsCredentialStore(freshDirectory);
    freshCredentials.Record = new() { ClientId = "client", Subject = "subject", AccessToken = "access", IdToken = "id", RefreshToken = "refresh", ExpiresIn = 3600, SavedAt = DateTimeOffset.UtcNow, Scopes = ["chatgpt.tokens.use.direct"] };
    using var freshLease = freshSettings.AcquireLease();
    calls = handler.Calls;
    await ChatGptTokenRefresh.EnsureFreshAsync(freshCredentials, freshSettings, freshLease, client, DateTimeOffset.UtcNow, default);
    Check(!freshSettings.RecoveryRequired && handler.Calls == calls, "fresh credential has no marker or request");
    await Fails(() => ChatGptTokenRefresh.EnsureFreshAsync(freshCredentials, client, DateTimeOffset.UtcNow, default));
    Check(handler.Calls == calls, "legacy overload fails closed");

    var composerDirectory = Path.Combine(directory, "composer");
    var composerSettings = new ProviderConfigurationStore(composerDirectory);
    var composerCredentials = new ChatGptWindowsCredentialStore(composerDirectory);
    var composerLease = composerSettings.AcquireLease();
    handler.OnSend = () => Check(composerSettings.RecoveryRequired, "composer refresh holds marker");
    var composer = new ChatGptSavedComposer(composerCredentials, client, "model", configurationStore: composerSettings, lease: composerLease);
    Check(composer.Speculate("query", [], []) == "new-access" && !composerSettings.RecoveryRequired,
        "composer uses lease-bearing refresh and replacement");
    var catalogCalls = ChatGptModelCatalog.Calls;
    var composerMarker = Path.Combine(composerDirectory, ProviderConfigurationStore.FileName + ".recovery");
    File.WriteAllBytes(composerMarker, [123]);
    await Fails(() => Task.FromResult(composer.Speculate("query", [], [])));
    Check(ChatGptModelCatalog.Calls == catalogCalls, "recovery marker blocks composer catalog");
    File.Delete(composerMarker);
    composerLease.Dispose();
    await Fails(() => Task.FromResult(composer.Speculate("query", [], [])));
    var legacyComposer = new ChatGptSavedComposer(composerCredentials, client, "model");
    await Fails(() => Task.FromResult(legacyComposer.Speculate("query", [], [])));
    Check(ChatGptModelCatalog.Calls == catalogCalls, "expired and missing composer lease block catalog");
    Console.WriteLine("Refresh lease checks passed.");
}
finally { Directory.Delete(directory, true); }

static void Check(bool condition, string name) { if (!condition) throw new Exception(name); }
static async Task Fails(Func<Task> action) { try { await action(); } catch (Exception) { return; } throw new Exception("Expected failure"); }

sealed class Handler : HttpMessageHandler
{
    public int Calls;
    public Action? OnSend;
    public string Response = """{"access_token":"new-access","refresh_token":"new-refresh","token_type":"Bearer","expires_in":3600}""";
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        OnSend?.Invoke();
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Response) });
    }
}
