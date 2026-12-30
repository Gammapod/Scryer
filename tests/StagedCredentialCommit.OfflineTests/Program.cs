using Scryer;

static void Check(bool value) { if (!value) throw new Exception("Assertion failed."); }
static void Used(StagedCredentialCommit attempt)
{
    try { attempt.Commit(); throw new Exception("Attempt was reusable."); }
    catch (InvalidOperationException) { }
}

var count = 0;
var released = 0;
using (var attempt = StagedCredentialCommit.ForTesting(() => count++, () => released++, TimeSpan.FromSeconds(5)))
{
    Check(attempt.Commit(new CancellationToken(true)) == CredentialCommitOutcome.Cancelled);
    Check(count == 0 && released == 1);
    Used(attempt);
}

using (var attempt = StagedCredentialCommit.ForTesting(() => throw new Exception("secret"), null, TimeSpan.FromSeconds(5)))
{
    Check(attempt.Commit() == CredentialCommitOutcome.Indeterminate);
    Used(attempt);
}

// Connecting an account is independent of the exact model and active selection.
var directoryForConnection = Path.Combine(Path.GetTempPath(), "scryer-connection-" + Guid.NewGuid().ToString("N"));
var configurationStore = new ProviderConfigurationStore(directoryForConnection);
var configuration = new DurableProviderConfiguration("chatgpt", "existing-model", null);
configurationStore.Save(configuration);
var originalBytes = File.ReadAllBytes(Path.Combine(directoryForConnection, ProviderConfigurationStore.FileName));
var connectionWrites = 0;
try
{
using (var connection = new PendingProviderConnection("openrouter",
    StagedCredentialCommit.ForTesting(() => connectionWrites++, null, TimeSpan.FromSeconds(5))))
{
    Check(connection.Provider == "openrouter");
    Check(connection.Commit() == CredentialCommitOutcome.Committed);
    Check(connectionWrites == 1 && configurationStore.Load() == configuration);
    Check(originalBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(directoryForConnection, ProviderConfigurationStore.FileName))));
}
using (var connection = new PendingProviderConnection("openrouter",
    StagedCredentialCommit.ForTesting(() => connectionWrites++, null, TimeSpan.FromSeconds(5))))
{
    Check(connection.Commit(new CancellationToken(true)) == CredentialCommitOutcome.Cancelled);
    Check(connectionWrites == 1);
}
using (var connection = new PendingProviderConnection("openrouter",
    StagedCredentialCommit.ForTesting(() => throw new Exception("private"), null, TimeSpan.FromSeconds(5))))
    Check(connection.Commit() == CredentialCommitOutcome.Indeterminate);
Check(configurationStore.Load() == configuration);
}
finally { if (Directory.Exists(directoryForConnection)) Directory.Delete(directoryForConnection, true); }

using (var expired = new ManualResetEventSlim())
using (var attempt = StagedCredentialCommit.ForTesting(() => count++, expired.Set, TimeSpan.FromMilliseconds(20)))
{
    Check(expired.Wait(TimeSpan.FromSeconds(5)));
    Check(attempt.Commit() == CredentialCommitOutcome.Expired && count == 0);
}

using (var started = new ManualResetEventSlim())
using (var proceed = new ManualResetEventSlim())
using (var cancel = new CancellationTokenSource())
using (var attempt = StagedCredentialCommit.ForTesting(() => { started.Set(); proceed.Wait(); count++; }, null, TimeSpan.FromSeconds(5)))
{
    var commit = Task.Run(() => attempt.Commit(cancel.Token));
    Check(started.Wait(TimeSpan.FromSeconds(5)));
    cancel.Cancel();
    var dispose = Task.Run(attempt.Dispose);
    proceed.Set();
    Check(await commit == CredentialCommitOutcome.Committed);
    await dispose;
    Check(count == 1);
}

if (OperatingSystem.IsWindows())
{
    var directory = Path.Combine(Path.GetTempPath(), "scryer-staged-tests-" + Guid.NewGuid().ToString("N"));
    try
    {
        var router = new OpenRouterWindowsKeyStore(directory);
        using (var attempt = StagedCredentialCommit.ForOpenRouter(new OpenRouterStagedKey("first"), router, TimeSpan.FromSeconds(5)))
            Check(attempt.Commit() == CredentialCommitOutcome.Committed);
        using (var attempt = StagedCredentialCommit.ForOpenRouter(new OpenRouterStagedKey("second"), router, TimeSpan.FromSeconds(5)))
            Check(attempt.Commit() == CredentialCommitOutcome.Indeterminate);
        Check(router.Load() == "first");

        var chat = new ChatGptWindowsCredentialStore(directory);
        static ChatGptStagedAuthorization Chat(string token) => new("client", "subject",
            new UnvalidatedChatGptTokens(token, "id", "refresh", 3600, ["scope"]));
        using (var attempt = StagedCredentialCommit.ForChatGpt(Chat("first"), chat, TimeSpan.FromSeconds(5)))
            Check(attempt.Commit() == CredentialCommitOutcome.Committed);
        using (var attempt = StagedCredentialCommit.ForChatGpt(Chat("second"), chat, TimeSpan.FromSeconds(5)))
            Check(attempt.Commit() == CredentialCommitOutcome.Indeterminate);
        Check(chat.Load().AccessToken == "first");
    }
    finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}
// OPENROUTER-STAGED-STORE: a platform store receives only an approved,
// create-only commit; an ambiguous write is never retried.
IOpenRouterKeyStore fakeStore = new FixtureRouterStore();
var fixture = (FixtureRouterStore)fakeStore;
using (var staged = StagedCredentialCommit.ForOpenRouter(new OpenRouterStagedKey("synthetic"), fakeStore, TimeSpan.FromSeconds(5)))
{
    Check(fixture.Writes == 0);
    Check(staged.Commit() == CredentialCommitOutcome.Committed);
    Check(fixture.Writes == 1 && fixture.Load() == "synthetic");
    Used(staged);
}
using (var staged = StagedCredentialCommit.ForOpenRouter(new OpenRouterStagedKey("other"), fakeStore, TimeSpan.FromSeconds(5)))
    Check(staged.Commit() == CredentialCommitOutcome.Indeterminate && fixture.Load() == "synthetic");
using (var staged = StagedCredentialCommit.ForOpenRouter(new OpenRouterStagedKey("cancelled"), fakeStore, TimeSpan.FromSeconds(5)))
    Check(staged.Commit(new CancellationToken(true)) == CredentialCommitOutcome.Cancelled && fixture.Writes == 2);
Console.WriteLine("OPENROUTER-STAGED-STORE platform store commit boundary passed");
Console.WriteLine("Staged credential offline checks passed.");

sealed class FixtureRouterStore : IOpenRouterKeyStore
{
    private string? key;
    public int Writes { get; private set; }
    public bool HasKey => key is not null;
    public void SaveNew(string value)
    {
        Writes++;
        if (key is not null) throw new InvalidOperationException();
        key = value;
    }
    public string Load() => key ?? throw new InvalidOperationException();
    public bool Delete() { var existed = key is not null; key = null; return existed; }
}
