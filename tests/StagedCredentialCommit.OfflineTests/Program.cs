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
Console.WriteLine("Staged credential offline checks passed.");
