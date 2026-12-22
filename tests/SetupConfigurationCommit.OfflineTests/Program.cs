using Scryer;

static void Check(bool condition) { if (!condition) throw new Exception("Assertion failed."); }
static StagedCredentialCommit Stage(Action save) =>
    StagedCredentialCommit.ForTesting(save, null, TimeSpan.FromMinutes(1));

var current = DurableProviderConfiguration.Offline;
var credentialExists = false;
var writes = 0;
using (var stage = Stage(() => credentialExists = true))
{
    var result = SetupConfigurationCommit.CommitCore(stage, () => current, next =>
    {
        Check(credentialExists);
        writes++;
        current = next;
    }, "openrouter", "model", default);
    Check(result == SetupConfigurationOutcome.Committed && writes == 1);
}
using (var stage = Stage(() => throw new Exception("must not execute")))
    Check(SetupConfigurationCommit.CommitCore(stage, () => current, _ => throw new Exception(),
        "openrouter", "other", default) == SetupConfigurationOutcome.ModelAlreadyConfigured);

// Both a failure before writing and a failure after writing are indistinguishable.
foreach (var writeBeforeThrow in new[] { false, true })
{
    current = DurableProviderConfiguration.Offline;
    credentialExists = false;
    using var stage = Stage(() => credentialExists = true);
    var result = SetupConfigurationCommit.CommitCore(stage, () => current, next =>
    {
        if (writeBeforeThrow) current = next;
        throw new Exception("sensitive storage error");
    }, "chatgpt", "model", default);
    Check(result == SetupConfigurationOutcome.ConfigurationIndeterminate && credentialExists);
    // Reconciliation is separate from activation and requires durable offline.
    current = current with { SelectedProvider = "offline" };
    Check(SetupConfigurationCommit.RecoverCore(() => current, next => current = next,
        "chatgpt", "model") == SetupConfigurationOutcome.RecoveredOffline);
    Check(credentialExists && current.ChatGptModel == "model" && current.SelectedProvider == "offline");
}
using (var stage = Stage(() => throw new Exception("ambiguous credential")))
    Check(SetupConfigurationCommit.CommitCore(stage, () => DurableProviderConfiguration.Offline,
        _ => throw new Exception("must not execute"), "chatgpt", "model", default)
        == SetupConfigurationOutcome.CredentialIndeterminate);
using (var stage = Stage(() => throw new Exception("must not execute")))
    Check(SetupConfigurationCommit.CommitCore(stage, () => throw new Exception("load"), _ => { },
        "chatgpt", "model", default) == SetupConfigurationOutcome.ConfigurationUnavailable);
using (var stage = Stage(() => throw new Exception("must not execute")))
    Check(SetupConfigurationCommit.CommitCore(stage, () => DurableProviderConfiguration.Offline, _ => { },
        "chatgpt", "model", new CancellationToken(true)) == SetupConfigurationOutcome.Cancelled);
Check(SetupConfigurationCommit.RecoverCore(() => new("offline", "existing", null),
    _ => throw new Exception("must not execute"), "chatgpt", "model")
    == SetupConfigurationOutcome.ModelAlreadyConfigured);
Check(SetupConfigurationCommit.RecoverCore(() => new("chatgpt", "model", null),
    _ => throw new Exception("must not execute"), "chatgpt", "model")
    == SetupConfigurationOutcome.ConfigurationUnavailable);

var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "Temp", "opencode", "scryer-setup-" + Guid.NewGuid().ToString("N"));
try
{
    var store = new ProviderConfigurationStore(directory);
    store.Save(new("openrouter", null, "old"));
    using var stage = Stage(() => { });
    Check(SetupConfigurationCommit.Commit(stage, store, "chatgpt", "new") == SetupConfigurationOutcome.Committed);
    Check(store.Load() == new DurableProviderConfiguration("chatgpt", "new", "old"));
    if (OperatingSystem.IsWindows())
    {
        var launches = 0;
        using var client = new HttpClient();
        var setup = new WindowsProviderAccountSetup(directory, client, (_, _) =>
        {
            launches++;
            throw new Exception("browser must not launch");
        });
        try
        {
            await setup.PrepareAsync(new("chatgpt", "new"), CancellationToken.None);
            throw new Exception("existing setup accepted");
        }
        catch (InvalidOperationException) { }
        Check(launches == 0);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        try
        {
            await setup.PrepareAsync(new("openrouter", "other"), canceled.Token);
            throw new Exception("canceled setup accepted");
        }
        catch (OperationCanceledException) { }
        Check(launches == 0);
    }
}
finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
Console.WriteLine("Setup configuration offline checks passed.");
