using Scryer;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

var calls = new List<string>();
var removal = new WindowsProviderCredentialRemoval(
    _ => { calls.Add("revoke"); return Task.CompletedTask; },
    () => { calls.Add("delete"); return true; });
Task Offline() { calls.Add("offline"); return Task.CompletedTask; }

var result = await removal.RemoveAsync("chatgpt", "chatgpt", Offline);
Check(calls.SequenceEqual(["offline", "revoke"]), "offline must precede revocation");
Check(result.Local == CredentialLocalRemoval.Cleared && result.Remote == CredentialRemoteRemoval.Revoked, "chat success clears tokens but retains file");
var cleanup = new WindowsProviderCredentialRemoval(_ => Task.CompletedTask, () => false, () => true);
result = await cleanup.RemoveAsync("chatgpt", null, Offline);
Check(result.Local == CredentialLocalRemoval.Removed && result.Remote == CredentialRemoteRemoval.Revoked, "chat cleanup follows confirmed revocation");
var cleanupFailure = new WindowsProviderCredentialRemoval(_ => Task.CompletedTask, () => false, () => throw new IOException());
result = await cleanupFailure.RemoveAsync("chatgpt", null, Offline);
Check(result.Local == CredentialLocalRemoval.Unconfirmed && result.Remote == CredentialRemoteRemoval.Revoked, "chat cleanup failure retains confirmed remote outcome");

calls.Clear();
result = await removal.RemoveAsync("openrouter", "chatgpt", Offline);
Check(calls.SequenceEqual(["delete"]), "unselected provider must not go offline");
Check(result.Local == CredentialLocalRemoval.Removed && result.Remote == CredentialRemoteRemoval.UserActionRequired, "router remote action");

calls.Clear();
result = await removal.RemoveAsync("openrouter", "openrouter", () => throw new IOException());
Check(calls.Count == 0 && result.OfflineFailed && result.Local == CredentialLocalRemoval.NotAttempted &&
    result.Remote == CredentialRemoteRemoval.NotAttempted, "offline failure must retain credentials");

var failing = new WindowsProviderCredentialRemoval(_ => throw new IOException(), () => throw new IOException());
result = await failing.RemoveAsync("chatgpt", null, Offline);
Check(result.Local == CredentialLocalRemoval.Unconfirmed && result.Remote == CredentialRemoteRemoval.Unconfirmed, "ambiguous chat failure");
result = await failing.RemoveAsync("openrouter", null, Offline);
Check(result.Local == CredentialLocalRemoval.Unconfirmed && result.Remote == CredentialRemoteRemoval.UserActionRequired, "router delete failure");

var absent = new WindowsProviderCredentialRemoval(_ => Task.CompletedTask, () => false);
result = await absent.RemoveAsync("openrouter", null, Offline);
Check(result.Local == CredentialLocalRemoval.AlreadyAbsent && result.Remote == CredentialRemoteRemoval.UserActionRequired, "absent router key");

calls.Clear();
using var cts = new CancellationTokenSource();
cts.Cancel();
try { await removal.RemoveAsync("chatgpt", "chatgpt", Offline, cts.Token); throw new Exception("expected cancellation"); }
catch (OperationCanceledException) { }
Check(calls.Count == 0, "pre-cancellation must not change state");
if (OperatingSystem.IsWindows())
{
    var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Temp", "opencode", "chat-delete-check-" + Guid.NewGuid().ToString("N"));
    try
    {
        var store = new ChatGptWindowsCredentialStore(directory);
        store.SaveNew("synthetic-client", "synthetic-subject", new("a", "i", "r", 60, []));
        try { store.DeleteCleared(); throw new Exception("active credentials deleted"); }
        catch (InvalidOperationException) { }
        Check(store.HasCredentials, "active credential retained");
        using (store.AcquireRefreshLock())
            store.ReplaceAfterRefresh(new()
            {
                ClientId = "synthetic-client", Subject = "synthetic-subject", AccessToken = "",
                IdToken = "", RefreshToken = "", ExpiresIn = 0, SavedAt = DateTimeOffset.UtcNow, Scopes = []
            });
        Check(store.DeleteCleared() && !store.HasCredentials, "cleared credential deleted under lock");
    }
    finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}
Console.WriteLine("Provider credential removal offline checks passed.");
