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

        var commit = await StageCredentialAsync(configuration.Provider, cancellationToken).ConfigureAwait(false);
        return new(configuration, store, commit);
    }

    /// <summary>
    /// Stages only a new credential. Committing it does not select a model, change
    /// the durable configuration, or authorize inference. The caller must serialize
    /// this operation with all credential access and handle indeterminate writes.
    /// </summary>
    public async Task<PendingProviderConnection> PrepareConnectionAsync(string provider,
        CancellationToken cancellationToken)
    {
        if (provider is not ("chatgpt" or "openrouter"))
            throw new ArgumentException("Unsupported provider.", nameof(provider));
        var commit = await StageCredentialAsync(provider, cancellationToken).ConfigureAwait(false);
        return new(provider, commit);
    }

    private async Task<StagedCredentialCommit> StageCredentialAsync(string provider, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        StagedCredentialCommit commit;
        if (provider == "openrouter")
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
        return commit;
    }

    private static Task LaunchAsync(Uri uri, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        return Task.CompletedTask;
    }
}

/// <summary>
/// A single-use create-only account connection; it never writes model settings.
/// An indeterminate result requires independent credential recovery, not retry.
/// </summary>
public interface IPendingProviderConnection : IDisposable
{
    string Provider { get; }
    CredentialCommitOutcome Commit(CancellationToken cancellationToken = default);
}

public sealed class PendingProviderConnection : IPendingProviderConnection
{
    private readonly StagedCredentialCommit credential;

    internal PendingProviderConnection(string provider, StagedCredentialCommit credential)
    {
        Provider = provider;
        this.credential = credential;
    }

    public string Provider { get; }
    public CredentialCommitOutcome Commit(CancellationToken cancellationToken = default) =>
        credential.Commit(cancellationToken);
    public void Dispose() => credential.Dispose();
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
