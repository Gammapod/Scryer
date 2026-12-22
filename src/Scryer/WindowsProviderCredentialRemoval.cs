namespace Scryer;

public enum CredentialLocalRemoval { NotAttempted, Removed, Cleared, AlreadyAbsent, Unconfirmed }
public enum CredentialRemoteRemoval { NotAttempted, Revoked, UserActionRequired, Unconfirmed }

public sealed record ProviderCredentialRemovalResult(
    CredentialLocalRemoval Local, CredentialRemoteRemoval Remote, bool OfflineFailed);

// The caller must serialize selection changes and removal, including the
// selected-provider check and offline callback, against all provider use.
public sealed class WindowsProviderCredentialRemoval
{
    private readonly Func<CancellationToken, Task> revokeChatGpt;
    private readonly Func<bool> deleteOpenRouter;
    private readonly Func<bool>? deleteClearedChatGpt;

    public WindowsProviderCredentialRemoval(Func<CancellationToken, Task> revokeChatGpt, Func<bool> deleteOpenRouter,
        Func<bool>? deleteClearedChatGpt = null)
    {
        this.revokeChatGpt = revokeChatGpt ?? throw new ArgumentNullException(nameof(revokeChatGpt));
        this.deleteOpenRouter = deleteOpenRouter ?? throw new ArgumentNullException(nameof(deleteOpenRouter));
        this.deleteClearedChatGpt = deleteClearedChatGpt;
    }

    // The client must have automatic redirects disabled, as required by ChatGptSignOut.
    public static WindowsProviderCredentialRemoval CreateWindows(string directory, HttpClient client)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(client);
        var chat = new ChatGptWindowsCredentialStore(directory);
        var router = new OpenRouterWindowsKeyStore(directory);
        return new(token => ChatGptSignOut.RevokeAsync(chat, client, token), router.Delete, chat.DeleteCleared);
    }

    // selectedProvider is a snapshot taken under the caller's serialization.
    // setOffline must disconnect and persist offline before returning successfully.
    // On any offline failure no credential operation is attempted; the caller
    // should keep the application offline and retry/reconcile selection.
    public async Task<ProviderCredentialRemovalResult> RemoveAsync(string provider, string? selectedProvider,
        Func<Task> setOffline, CancellationToken cancellationToken = default)
    {
        if (provider is not ("chatgpt" or "openrouter"))
            throw new ArgumentOutOfRangeException(nameof(provider));
        ArgumentNullException.ThrowIfNull(setOffline);
        cancellationToken.ThrowIfCancellationRequested();
        if (provider == selectedProvider)
        {
            try { await setOffline(); }
            catch (Exception)
            {
                return new(CredentialLocalRemoval.NotAttempted, CredentialRemoteRemoval.NotAttempted, true);
            }
        }

        // Cancellation before starting leaves credentials untouched.
        cancellationToken.ThrowIfCancellationRequested();
        if (provider == "chatgpt")
        {
            try
            {
                await revokeChatGpt(cancellationToken);
            }
            catch (Exception)
            {
                // RevokeAsync retains credentials on remote failure, but may
                // fail after remote success while performing local cleanup.
                return new(CredentialLocalRemoval.Unconfirmed, CredentialRemoteRemoval.Unconfirmed, false);
            }
            if (deleteClearedChatGpt is null)
                return new(CredentialLocalRemoval.Cleared, CredentialRemoteRemoval.Revoked, false);
            try
            {
                return new(deleteClearedChatGpt() ? CredentialLocalRemoval.Removed : CredentialLocalRemoval.AlreadyAbsent,
                    CredentialRemoteRemoval.Revoked, false);
            }
            catch (Exception)
            {
                return new(CredentialLocalRemoval.Unconfirmed, CredentialRemoteRemoval.Revoked, false);
            }
        }

        try
        {
            return new(deleteOpenRouter() ? CredentialLocalRemoval.Removed : CredentialLocalRemoval.AlreadyAbsent,
                CredentialRemoteRemoval.UserActionRequired, false);
        }
        catch (Exception)
        {
            return new(CredentialLocalRemoval.Unconfirmed, CredentialRemoteRemoval.UserActionRequired, false);
        }
    }
}
