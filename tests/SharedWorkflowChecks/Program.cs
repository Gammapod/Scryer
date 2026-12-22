using Scryer;
using ScourStore;

var approvedTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "opencode");
var root = Path.Combine(Directory.Exists(approvedTemp) ? approvedTemp : Path.GetTempPath(),
    "scryer-workflow-check-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var vault = Path.Combine(root, "fixture");
    Directory.CreateDirectory(vault);
    File.WriteAllText(Path.Combine(vault, "Lantern.md"),
        "---\nid: lantern\n---\n# Lantern\nThe amber lantern illuminates the harbor.\n");
    var package = Path.Combine(root, "package.sqlite");
    SqliteKnowledgePackage.Create(package, VaultCompiler.Compile(vault));

    var scripted = new ScriptedComposer();
    var output = new StringWriter();
    var timing = new List<string>();
    var shell = PackageWorkflow.CreateShell(package, output, null,
        new SelectedComposer { Current = scripted }, null, timingTrace: timing.Add);
    shell.Execute("scry lantern");
    Check(scripted.Request is not null && scripted.Request.Candidates.Any(c => c.Title.Contains("Lantern")),
        "package search reaches selector");
    Check(scripted.Evidence.Any(e => e.Text.Contains("amber lantern")) &&
        output.ToString().Contains("A synthesized answer."), "selected package evidence reaches synthesis and output");
    Check(timing.Count > 0, "timing callback is wired");

    var sessionComposer = new ScriptedComposer();
    var session = new RunningInquirySession(sink => PackageWorkflow.CreateShell(package, TextWriter.Null, null,
        new SelectedComposer { Current = sessionComposer }, null, handoffUpdate: sink));
    using var view = session.Attach();
    Check(await session.SubmitInquiryAsync("lantern"), "session inquiry accepted");
    var latest = view.Initial;
    while (view.Updates.TryRead(out var update)) latest = update;
    Check(sessionComposer.Evidence.Any(e => e.Text.Contains("amber lantern")) &&
        latest.Conversation.Any(line => line.Text.Contains("A synthesized answer.")),
        "package workflow projects session response");
    await session.DrainAsync();

    var lease = KnowledgePackageLease.Compile(vault, root);
    var leasePath = lease.Path;
    var leasedSession = new RunningInquirySession(sink => PackageWorkflow.CreateShell(leasePath, TextWriter.Null,
        null, new SelectedComposer { Current = new ScriptedComposer() }, null, handoffUpdate: sink));
    Check(await leasedSession.SubmitInquiryAsync("lantern"), "owned package supports a session");
    await leasedSession.DrainAsync();
    lease.Dispose();
    Check(!File.Exists(leasePath) && File.Exists(package), "drained host disposes owned package only");

    var missingComposer = new ScriptedComposer();
    var missingSession = new RunningInquirySession(sink => PackageWorkflow.CreateShell(
        Path.Combine(root, "missing.sqlite"), TextWriter.Null, null,
        new SelectedComposer { Current = missingComposer }, null, handoffUpdate: sink));
    using var missingView = missingSession.Attach();
    Check(await missingSession.SubmitInquiryAsync("lantern"), "missing package action completes");
    var missingLatest = missingView.Initial;
    while (missingView.Updates.TryRead(out var update)) missingLatest = update;
    Check(missingComposer.Request is null &&
        missingLatest.Conversation.Any(line => line.IsError), "missing package reports error before composer");
    await missingSession.DrainAsync();

    var records = RecordStore.FromPlaintext([
        new("r", "Synthetic memo", "memo", "sender", "quartzneedle record payload")
    ]).CreateSession();
    var recordComposer = new ScriptedComposer();
    var recordOutput = new StringWriter();
    var recordShell = PackageWorkflow.CreateShell(package, recordOutput, null,
        new SelectedComposer { Current = recordComposer }, records);
    recordShell.Execute("scour type:memo");
    recordShell.Execute("read r");
    Check(records.IsOpen("r") && recordOutput.ToString().Contains("quartzneedle record payload"),
        "record session is wired to shell");
    recordShell.Execute("scry quartzneedle");
    Check(recordComposer.Request is not null &&
        recordComposer.Evidence.Any(e => e.Text.Contains("quartzneedle record payload")),
        "opened record is searchable through workflow");
    Console.WriteLine("PASS shared package workflow checks");
}
finally
{
    Directory.Delete(root, true);
}

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine($"PASS SHARED {message}");
}

sealed class ScriptedComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer
{
    public TwoCallRequest? Request { get; private set; }
    public IReadOnlyList<CompositionEvidence> Evidence { get; private set; } = [];
    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request)
    {
        Request = request;
        return [request.Candidates[0].Handle];
    }
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    {
        Evidence = evidence.ToArray();
        return new("A synthesized answer.", [1], true);
    }
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [];
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new NotImplementedException();
}
