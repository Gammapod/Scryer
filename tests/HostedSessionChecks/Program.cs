using Scryer;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine($"PASS HOSTED {name}");
}

var preferred = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "opencode");
var root = Path.Combine(Directory.Exists(preferred) ? preferred : Path.GetTempPath(), "hosted-check-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var fixtureDir = Path.Combine(root, "fixture");
    Directory.CreateDirectory(fixtureDir);
    File.WriteAllText(Path.Combine(fixtureDir, "Lantern.md"),
        "---\nid: lantern\n---\n# Lantern\nThe amber lantern illuminates the harbor.\n");

    var fixture = new GatedComposer();
    var lease = KnowledgePackageLease.Compile(fixtureDir, root);
    var packagePath = lease.Path;
    var host = HostedInquirySession.CreateOfflineForTesting(lease, fixture, fixture);
    using var view = host.Session.Attach();
    var command = host.Session.SubmitInquiryAsync("lantern");
    try
    {
        Check(fixture.Entered.Wait(TimeSpan.FromSeconds(10)), "package action reaches scripted composer");
        var first = host.DisposeAsync().AsTask();
        var second = host.DisposeAsync().AsTask();
        Check(!first.IsCompleted && !second.IsCompleted && File.Exists(packagePath) && fixture.DisposeCount == 0,
            "concurrent disposal waits for in-flight action");
        Check(!await host.Session.SubmitInquiryAsync("another"), "shutdown refuses new actions");
        fixture.Release.Set();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));
        Check(await command.WaitAsync(TimeSpan.FromSeconds(10)), "scripted action completes");
        Check(!File.Exists(packagePath) && fixture.DisposeCount == 1, "owned resources released once after drain");
        var latest = view.Initial;
        while (view.Updates.TryRead(out var update)) latest = update;
        Check(latest.Conversation.Any(line => line.Text.Contains("A synthetic answer.")),
            "host session projects answer");
    }
    finally { fixture.Release.Set(); await host.DisposeAsync(); }

    var badLease = KnowledgePackageLease.Compile(fixtureDir, root);
    var badPath = badLease.Path;
    File.WriteAllText(badPath, "not a SQLite package");
    var badResource = new GatedComposer();
    var failed = false;
    try { _ = HostedInquirySession.CreateOfflineForTesting(badLease, badResource, badResource); }
    catch (Exception e) when (e is ScryException or Microsoft.Data.Sqlite.SqliteException) { failed = true; }
    Check(failed && !File.Exists(badPath) && badResource.DisposeCount == 1,
        "startup failure releases transferred resources");

    var rejectedLease = KnowledgePackageLease.Compile(fixtureDir, root);
    var rejectedPath = rejectedLease.Path;
    var rejected = false;
    try { _ = HostedInquirySession.CreateOfflineForTesting(rejectedLease, new SelectedComposer()); }
    catch (ArgumentException) { rejected = true; }
    Check(rejected && File.Exists(rejectedPath), "invalid fixture retains caller ownership");
    rejectedLease.Dispose();

    var liveLease = KnowledgePackageLease.Compile(fixtureDir, root);
    var livePath = liveLease.Path;
    using var client = new HttpClient();
    foreach (var provider in new IEntryComposer[]
    {
        new OpenRouterComposer(null, client),
        new ChatGptComposer("synthetic", "synthetic", client),
        new ChatGptSavedComposer(null!, client, "synthetic")
    })
    {
        var rejectedProvider = false;
        try { _ = HostedInquirySession.CreateOfflineForTesting(liveLease, provider); }
        catch (ArgumentException) { rejectedProvider = true; }
        Check(rejectedProvider && File.Exists(livePath),
            "known live provider rejected before ownership transfer");
    }
    liveLease.Dispose();

    var liveRejected = false;
    try { _ = HostedInquirySession.CreateLive(); }
    catch (NotSupportedException) { liveRejected = true; }
    Check(liveRejected, "live creation fails closed");
}
finally { Directory.Delete(root, true); }

sealed class GatedComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer, IDisposable
{
    public readonly ManualResetEventSlim Entered = new();
    public readonly ManualResetEventSlim Release = new();
    public int DisposeCount;
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        Entered.Set();
        if (!Release.Wait(TimeSpan.FromSeconds(15))) throw new TimeoutException();
        return [request.Candidates[0].Handle];
    }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence) =>
        new("A synthetic answer.", [1], true);
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [];
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new NotSupportedException();
    public void Dispose() => Interlocked.Increment(ref DisposeCount);
}
