using Scryer;
using Scryer.Editorial;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine($"PASS {name}");
}
var path = Path.GetFullPath("experiments/BrowserEngine/example.sqlite");
var diagnostic = StartupDiagnostics.Probe(path);
Check(diagnostic.Contains("SQLite open and deferred transaction: pass") &&
    diagnostic.Contains("Fixture search: pass") && diagnostic.Contains("JSON reflection: pass") &&
    !diagnostic.Contains(path), "startup diagnostics are bounded and fixture-only");
Check(StartupDiagnostics.Kind(new Exception("private raw message")) == "other error" &&
    !StartupDiagnostics.Probe("missing-file-with-private-name").Contains("missing-file-with-private-name"),
    "startup diagnostics suppress exception details and paths");
var imported = PackageImport.NewPath();
try
{
    using (var input = File.OpenRead(path)) await PackageImport.CopyAsync(input, imported, default);
    Check(File.Exists(imported) && new FileInfo(imported).Length == new FileInfo(path).Length, "synthetic package bounded copy");
    await using (var selected = new OfflineEngineHost(imported, userSelected: true))
    {
        using var view = selected.Session.Attach();
        Check(view.Initial.Conversation.Any(x => x.Text.Contains("user-selected local package")) &&
            (await selected.Session.SubmitEditorialTurnAsync("keepers")).Status == EditorialTurnSubmissionStatus.Completed,
            "selected synthetic package opens and queries offline");
    }
    using (var exclusive = new FileStream(imported, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        Check(exclusive.Length > 0, "session disposal releases selected package");
}
finally { PackageImport.TryDelete(imported); }
var invalidPath = PackageImport.NewPath();
try
{
    try { await PackageImport.CopyAsync(new MemoryStream([1, 2, 3]), invalidPath, default); }
    catch (InvalidDataException) { }
    Check(!File.Exists(invalidPath), "invalid header deletes partial copy");
    var malformed = new byte[100];
    System.Text.Encoding.ASCII.GetBytes("SQLite format 3\0").CopyTo(malformed, 0);
    await PackageImport.CopyAsync(new MemoryStream(malformed), invalidPath, default);
    var rejected = false;
    try { await using var unusable = new OfflineEngineHost(invalidPath, userSelected: true); }
    catch (Exception) { rejected = true; }
    Check(rejected, "malformed SQLite package rejected");
    PackageImport.TryDelete(invalidPath);
    var big = new byte[33];
    System.Text.Encoding.ASCII.GetBytes("SQLite format 3\0").CopyTo(big, 0);
    try { await PackageImport.CopyAsync(new MemoryStream(big), invalidPath, default, 32); }
    catch (InvalidDataException) { }
    Check(!File.Exists(invalidPath), "oversize deletes partial copy");
    using var cancelCopy = new CancellationTokenSource();
    cancelCopy.Cancel();
    try { await PackageImport.CopyAsync(new MemoryStream(big), invalidPath, cancelCopy.Token); }
    catch (OperationCanceledException) { }
    Check(!File.Exists(invalidPath), "canceled import deletes partial copy");
    File.WriteAllText(invalidPath, "existing synthetic marker");
    try { await PackageImport.CopyAsync(new MemoryStream(big), invalidPath, default); }
    catch (IOException) { }
    Check(File.ReadAllText(invalidPath) == "existing synthetic marker", "import never overwrites existing file");
}
finally { PackageImport.TryDelete(invalidPath); }
await using (var host = new OfflineEngineHost(path))
{
    Check((object)host.Session is not IProviderSettingsSession &&
        host.Session.EditorialAvailability == EditorialCapabilityStatus.Available,
        "browser offline host exposes no provider settings");
    Check(typeof(OfflineFixtureProvider).IsSealed &&
        typeof(OfflineEngineHost).GetConstructors(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            .SelectMany(c => c.GetParameters()).All(p => p.ParameterType != typeof(IEditorialJsonProvider)),
        "browser offline host cannot inject arbitrary provider");
    using var view = host.Session.Attach();
    Check(view.Initial.Conversation.Any(x => x.Text.Contains("SYNTHETIC OFFLINE EXPERIMENT")),
        "offline labeled initial");
    var turn = await host.Session.SubmitEditorialTurnAsync("keepers");
    Check(turn.Status == EditorialTurnSubmissionStatus.Completed && turn.Turn is not null, "fixture query completes");
    var scry = turn.Turn!.Responses.Single(x => x.Mode == EditorialResponseMode.Scry);
    Check(scry.Text.Contains("SYNTHETIC OFFLINE FIXTURE") && scry.EditorialCitations.Length > 0 &&
        scry.EditorialCitations.Any(x => x.ArticleTitle == "lighthouse"), "real search selection and labeled citation");
    Check(turn.Turn.Stages.Any(x => x.Stage == EditorialTurnStage.Dowsing && x.Status == EditorialTurnStageStatus.Succeeded) &&
        turn.Turn.Stages.Any(x => x.Stage == EditorialTurnStage.Augury && x.Status == EditorialTurnStageStatus.Succeeded),
        "real workflow search and validated selection");
    var revisions = new List<long>();
    while (view.Updates.TryRead(out var update)) revisions.Add(update.Revision);
    Check(revisions.Count > 0 && revisions.Zip(revisions.Skip(1)).All(x => x.First < x.Second),
        "ordered session revisions");
    using var cancel = new CancellationTokenSource();
    cancel.Cancel();
    Check((await host.Session.SubmitEditorialTurnAsync("keepers", cancellationToken: cancel.Token)).Status ==
        EditorialTurnSubmissionStatus.Cancelled, "pre-cancellation");
}
await using (var host = new OfflineEngineHost(path, new OfflineFixtureProvider(fail: true)))
{
    var failed = await host.Session.SubmitEditorialTurnAsync("keepers");
    Check(failed.Status != EditorialTurnSubmissionStatus.Completed &&
        (failed.Turn?.Responses.All(x => x.Status != EditorialTurnResponseStatus.Accepted) ?? true),
        "fixture failure does not accept answer");
}
await using (var host = new OfflineEngineHost(path))
{
    var empty = await host.Session.SubmitEditorialTurnAsync("zzzxqvnonexistent");
    Check(empty.Status == EditorialTurnSubmissionStatus.Completed &&
        empty.Turn!.Responses.Any(x => x.Origin == EditorialResponseOrigin.NullReading &&
            x.Text.Contains("SYNTHETIC OFFLINE FIXTURE")), "empty search uses labeled null reading");
}
