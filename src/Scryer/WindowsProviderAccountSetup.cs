using System.Diagnostics;
using System.Net;

namespace Scryer;

public sealed class ProviderExistingCredentialException : Exception;

// Host-only setup. The owner must serialize against settings/inquiries and other
// processes. The caller must display the inference disclosure and obtain explicit
// approval before invoking Commit; this class does not itself activate a composer.
public sealed class WindowsProviderAccountSetup
{
    private readonly string directory;
    private readonly HttpClient client;
    private readonly Func<Uri, CancellationToken, Task> launchBrowser;

    public WindowsProviderAccountSetup(string directory, HttpClient redirectDisabledClient,
        Func<Uri, CancellationToken, Task>? launchBrowser = null)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        this.directory = directory;
        client = redirectDisabledClient ?? throw new ArgumentNullException(nameof(redirectDisabledClient));
        this.launchBrowser = launchBrowser ?? LaunchAsync;
    }

    public async Task<PendingWindowsProviderSetup> PrepareAsync(ProviderConfiguration configuration,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        if (configuration.Provider is not ("chatgpt" or "openrouter") ||
            string.IsNullOrEmpty(configuration.Model) || configuration.Model.Length > 256 ||
            configuration.Model.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new ArgumentException("Invalid provider configuration.", nameof(configuration));
        cancellationToken.ThrowIfCancellationRequested();
        var store = new ProviderConfigurationStore(directory);
        var current = store.Load();
        if ((configuration.Provider == "chatgpt" ? current.ChatGptModel : current.OpenRouterModel) is not null)
            throw new InvalidOperationException("A configuration already exists for this provider.");

        StagedCredentialCommit commit;
        if (configuration.Provider == "openrouter")
        {
            var keyStore = new OpenRouterWindowsKeyStore(directory);
            if (keyStore.HasKey) throw new ProviderExistingCredentialException();
            var key = await new OpenRouterOAuthStaging(client, launchBrowser).StageAsync(cancellationToken).ConfigureAwait(false);
            try { commit = StagedCredentialCommit.ForOpenRouter(key, keyStore, TimeSpan.FromMinutes(10)); }
            catch { key.Dispose(); throw; }
        }
        else
        {
            var chatStore = new ChatGptWindowsCredentialStore(directory);
            if (chatStore.HasCredentials) throw new ProviderExistingCredentialException();
            var host = chatStore.GetOrCreateHostId();
            ChatGptCallbackListener? listener = null;
            for (var port = 1455; port <= 1474 && listener is null; port++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try { listener = ChatGptCallbackListener.Start(host, port); }
                catch (HttpListenerException) { }
            }
            if (listener is null) throw new InvalidOperationException("No local sign-in port was available.");
            using (listener)
            using (var keyClient = ChatGptIdentityKeys.CreateClient())
            {
                await launchBrowser(listener.Attempt.AuthorizationUri, cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
                var callback = await listener.WaitAsync(cancellationToken).ConfigureAwait(false);
                var staged = await ChatGptLoginFlow.StageAsync(listener.Attempt, callback, client, keyClient, cancellationToken).ConfigureAwait(false);
                commit = StagedCredentialCommit.ForChatGpt(staged, chatStore, TimeSpan.FromMinutes(10));
            }
        }
        if (cancellationToken.IsCancellationRequested)
        {
            commit.Dispose();
            cancellationToken.ThrowIfCancellationRequested();
        }
        return new(configuration, store, commit);
    }

    private static Task LaunchAsync(Uri uri, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        return Task.CompletedTask;
    }
}

public interface IPendingProviderSetup : IDisposable
{
    ProviderConfiguration Configuration { get; }
    SetupConfigurationOutcome Commit(CancellationToken cancellationToken = default);
}

public sealed class PendingWindowsProviderSetup : IPendingProviderSetup
{
    private readonly ProviderConfigurationStore store;
    private readonly StagedCredentialCommit credential;
    internal PendingWindowsProviderSetup(ProviderConfiguration configuration, ProviderConfigurationStore store,
        StagedCredentialCommit credential)
    {
        Configuration = configuration;
        this.store = store;
        this.credential = credential;
    }
    public ProviderConfiguration Configuration { get; }
    public SetupConfigurationOutcome Commit(CancellationToken cancellationToken = default) =>
        SetupConfigurationCommit.Commit(credential, store, Configuration.Provider, Configuration.Model, cancellationToken);
    public void Dispose() => credential.Dispose();
}
