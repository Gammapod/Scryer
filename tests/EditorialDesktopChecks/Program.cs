using System.Collections.Immutable;
using Scryer;
using Scryer.Editorial;

var source = new Sources();
var generation = new Generation();
var runner = new EditorialRunner(source, generation);
var session = new RunningInquirySession(_ =>
    new Shell(TextWriter.Null, null, new NullLookup()), runner);
if (session is not IEditorialInquirySession editorial)
    throw new Exception("Desktop session does not expose the editorial capability.");

var result = await editorial.SubmitEditorialTurnAsync("synthetic desktop question");
Check(editorial.EditorialAvailability == EditorialCapabilityStatus.Available,
    "configured provider reports editorial capability");
Check(result.Status == EditorialTurnSubmissionStatus.Completed, "completed turn status");
Check(result.Turn?.Status == EditorialTurnStatus.Completed, "completed summary status");
Check(result.Turn?.Stages.Any(s => s.Stage == EditorialTurnStage.Augury &&
    s.Status == EditorialTurnStageStatus.Succeeded) == true, "Augury stage projection");
Check(result.Turn?.Responses.Single().Mode == EditorialResponseMode.Scry, "accepted response projection");
Check(source.SearchCalls == 1 && generation.SelectionCalls == 1 && generation.AnswerCalls == 1,
    "one explicit turn runs through the packet workflow");

generation.SelectionIdentity = "openrouter:synthetic-model";
var transfer = await editorial.SubmitEditorialTurnAsync("synthetic changed-provider question");
Check(transfer.Status == EditorialTurnSubmissionStatus.ContextTransferRequired &&
    transfer.ContextTransfer?.From.SequenceEqual(["chatgpt:synthetic-model"]) == true &&
    transfer.ContextTransfer.To == "openrouter:synthetic-model", "provider change requires explicit transfer");
Check(source.SearchCalls == 1 && generation.SelectionCalls == 1,
    "transfer denial makes no new search or provider call");
var mismatchedConfirmation = await editorial.SubmitEditorialTurnAsync("different synthetic question",
    contextTransferConfirmation: transfer.ContextTransfer!.ConfirmationId);
Check(mismatchedConfirmation.Status == EditorialTurnSubmissionStatus.InvalidConfirmation,
    "transfer confirmation is bound to its question");
transfer = await editorial.SubmitEditorialTurnAsync("synthetic changed-provider question");
var confirmed = await editorial.SubmitEditorialTurnAsync("synthetic changed-provider question",
    contextTransferConfirmation: transfer.ContextTransfer!.ConfirmationId);
Check(confirmed.Status == EditorialTurnSubmissionStatus.Completed && confirmed.Turn?.Turn == 2,
    "confirmed transfer runs the next packet turn");

var missing = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()));
var unavailable = await ((IEditorialInquirySession)missing).SubmitEditorialTurnAsync("not configured");
Check(unavailable.Status == EditorialTurnSubmissionStatus.Unavailable, "unconfigured session stays unavailable");
Check(((IEditorialInquirySession)missing).EditorialAvailability == EditorialCapabilityStatus.Unavailable,
    "unconfigured session reports editorial capability unavailable");

var blocking = new BlockingGeneration();
var blockingRunner = new EditorialRunner(new Sources(), blocking);
var blockingSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()), blockingRunner);
var blockingApi = (IEditorialInquirySession)blockingSession;
using var blockingView = blockingSession.Attach();
var pending = blockingApi.SubmitEditorialTurnAsync("synthetic blocking question");
await blocking.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
InquirySnapshot latest = blockingView.Initial;
using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
{
    while (latest.EditorialTurn?.Stages.Any(s =>
        s.Stage == EditorialTurnStage.Augury && s.Status == EditorialTurnStageStatus.Running) != true)
        latest = await blockingView.Updates.ReadAsync(timeout.Token);
}
Check(latest.Activity == InquiryActivity.EditorialTurn &&
    latest.EditorialTurn?.Stages.Any(s => s.Stage == EditorialTurnStage.Augury &&
        s.Status == EditorialTurnStageStatus.Running) == true,
    "snapshot publishes sanitized in-flight stage progress");
var busy = await blockingApi.SubmitEditorialTurnAsync("synthetic concurrent question");
Check(busy.Status == EditorialTurnSubmissionStatus.Busy, "concurrent editorial turn is rejected as busy");
blocking.Release.TrySetResult();
Check((await pending).Status == EditorialTurnSubmissionStatus.Completed, "accepted turn completes after release");

var incremental = new IncrementalGeneration();
var incrementalSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(new Sources(), incremental));
using var incrementalView = incrementalSession.Attach();
var incrementalTask = ((IEditorialInquirySession)incrementalSession)
    .SubmitEditorialTurnAsync("synthetic incremental question");
await incremental.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
incremental.Emit("A provisional ");
incremental.Emit("editorial answer.");
InquirySnapshot incrementalSnapshot = incrementalView.Initial;
using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
{
    while (incrementalSnapshot.EditorialTurn?.Responses.Any(r =>
        r.Status == EditorialTurnResponseStatus.Provisional && r.Text == "A provisional editorial answer.") != true)
        incrementalSnapshot = await incrementalView.Updates.ReadAsync(timeout.Token);
}
Check(incrementalSnapshot.EditorialTurn?.Responses.Single().Status == EditorialTurnResponseStatus.Provisional,
    "incremental text is projected as provisional");
incremental.Release.TrySetResult();
var incrementalResult = await incrementalTask;
Check(incrementalResult.Turn?.Responses.Single() is
    { Text: "A provisional editorial answer.", Status: EditorialTurnResponseStatus.Accepted },
    "incremental text becomes accepted only after validation");

var cancellingGeneration = new BlockingGeneration();
var cancellingSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(new Sources(), cancellingGeneration));
using var cancellation = new CancellationTokenSource();
var cancelling = ((IEditorialInquirySession)cancellingSession)
    .SubmitEditorialTurnAsync("synthetic cancellation question", cancellationToken: cancellation.Token);
await cancellingGeneration.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
cancellation.Cancel();
Check((await cancelling).Status == EditorialTurnSubmissionStatus.Cancelled,
    "cancelled editorial turn drains before returning");
cancellingGeneration.Release.TrySetResult();
Check((await ((IEditorialInquirySession)cancellingSession)
    .SubmitEditorialTurnAsync("synthetic after cancellation")).Status == EditorialTurnSubmissionStatus.Completed,
    "session accepts a new turn after cancellation drain");

var invalidIdentityGeneration = new Generation { SelectionIdentity = new string('x', 513) };
var invalidIdentitySession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(new Sources(), invalidIdentityGeneration));
using var invalidIdentityView = invalidIdentitySession.Attach();
var invalidIdentityResult = await ((IEditorialInquirySession)invalidIdentitySession)
    .SubmitEditorialTurnAsync("synthetic invalid identity");
InquirySnapshot? finalInvalidSnapshot = null;
while (invalidIdentityView.Updates.TryRead(out var candidateInvalidSnapshot))
    finalInvalidSnapshot = candidateInvalidSnapshot;
Check(invalidIdentityResult.Status == EditorialTurnSubmissionStatus.Failed &&
    finalInvalidSnapshot?.EditorialTurn?.Status == EditorialTurnStatus.Failed,
    "pre-packet failure publishes terminal sanitized status");

foreach (var openRouter in new[] { false, true })
foreach (var (incomplete, invalid) in new[] { (false, false), (true, false), (false, true) })
{
    using var handler = new SyntheticChatHandler(incomplete, openRouter, invalid);
    using var client = new HttpClient(handler);
    IEditorialJsonProvider provider = openRouter
        ? new OpenRouterEditorialProvider(client, "synthetic-key", "synthetic-model")
        : new ChatGptEditorialProvider(client, "synthetic-token", "synthetic-model");
    var guarded = new EditorialGuardedGeneration(() => provider, () => { });
    var syntheticSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
        new EditorialRunner(new Sources(), guarded));
    using var view = syntheticSession.Attach();
    var submission = await ((IEditorialInquirySession)syntheticSession)
        .SubmitEditorialTurnAsync("synthetic streamed answer");
    var snapshots = new List<InquirySnapshot>();
    while (view.Updates.TryRead(out var snapshot)) snapshots.Add(snapshot);
    var provisional = snapshots.SelectMany(s => s.EditorialTurn?.Responses ?? [])
        .Where(r => r.Status == EditorialTurnResponseStatus.Provisional).Select(r => r.Text).ToArray();
    Check(provisional.Length > 0 && provisional.All(text => "Synthetic \"quoted\" 😀 answer.".StartsWith(text, StringComparison.Ordinal))
        && provisional.Distinct().Count() >= 2,
        $"mock {(openRouter ? "OpenRouter" : "ChatGPT")} streams answer text without structured JSON (incomplete={incomplete}, invalid={invalid})");
    Check(incomplete || invalid
        ? submission.Status == EditorialTurnSubmissionStatus.Failed &&
          snapshots.Last().EditorialTurn?.Responses.Single().Status == EditorialTurnResponseStatus.Interrupted
        : submission.Status == EditorialTurnSubmissionStatus.Completed &&
          submission.Turn?.Responses.Single().Text == "Synthetic \"quoted\" 😀 answer.",
        $"mock {(openRouter ? "OpenRouter" : "ChatGPT")} fragmented escapes and termination are validated (incomplete={incomplete}, invalid={invalid})");
}

Console.WriteLine("Desktop editorial API checks passed.");

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception($"Failed: {name}.");
    Console.WriteLine($"PASS DESKTOP EDITORIAL {name}");
}

sealed class Sources : IEditorialSources
{
    public int SearchCalls { get; private set; }
    public string PackageId => "synthetic-package";
    private readonly SourceKey article = new("synthetic-package", "fixture");
    private readonly SourceKey section = new("synthetic-package", "fixture", 1);
    public SourceGraph Graph { get; }
    public Sources()
    {
        var nodes = ImmutableArray.Create(
            new SourceNode(article, "fixture", "Synthetic fixture", "", ApocryphaPermission.Missing),
            new SourceNode(section, "fixture", "Synthetic fixture", "Marker", ApocryphaPermission.Missing));
        var edges = ImmutableArray.Create(new SourceEdge("membership", article, section, "membership",
            "synthetic", [section], true));
        Graph = new(nodes, edges);
    }
    public ImmutableArray<SourceKey> Search(string query, int limit)
    {
        SearchCalls++;
        return [section];
    }
    public ResolvedSource Resolve(SourceKey section, int maxCharacters) =>
        new("Synthetic evidence about a cobalt marker.", false);
}

sealed class Generation : IEditorialGeneration, IEditorialSelectionIdentity
{
    public string? SelectionIdentity { get; set; } = "chatgpt:synthetic-model";
    public int SelectionCalls { get; private set; }
    public int AnswerCalls { get; private set; }
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken)
    {
        SelectionCalls++;
        return Task.FromResult(new SelectionProposal(["e1"], Judgment.False, Judgment.False));
    }
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request,
        CancellationToken cancellationToken)
    {
        AnswerCalls++;
        return Task.FromResult(new AnswerProposal("Synthetic validated answer.", ["e1"],
            Judgment.True, Judgment.False));
    }
}

sealed class BlockingGeneration : IEditorialGeneration, IEditorialSelectionIdentity
{
    public string? SelectionIdentity => "chatgpt:synthetic-model";
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public async Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken)
    {
        Entered.TrySetResult();
        await Release.Task.WaitAsync(cancellationToken);
        return new(["e1"], Judgment.False, Judgment.False);
    }
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(new AnswerProposal("Synthetic validated answer.", ["e1"], Judgment.True, Judgment.False));
}

sealed class IncrementalGeneration : IIncrementalEditorialGeneration, IEditorialSelectionIdentity
{
    private Action<string>? emit;
    public string? SelectionIdentity => "chatgpt:synthetic-model";
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Action<string> Emit => emit ?? throw new InvalidOperationException("No active incremental response.");
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new SelectionProposal(["e1"], Judgment.False, Judgment.False));
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(new AnswerProposal("Synthetic validated answer.", ["e1"], Judgment.True, Judgment.False));
    public async Task<AnswerProposal> ComposeIncrementallyAsync(EditorialStage stage, EditorialRequest request,
        Action<string> onText, CancellationToken cancellationToken)
    {
        emit = onText;
        Entered.TrySetResult();
        await Release.Task.WaitAsync(cancellationToken);
        return new("A provisional editorial answer.", ["e1"], Judgment.True, Judgment.False);
    }
}

sealed class NullLookup : ILookup
{
    public string Lookup(string inquiry) => "synthetic lookup";
}

sealed class SyntheticChatHandler(bool incomplete, bool openRouter, bool invalid) : HttpMessageHandler
{
    private int calls;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        static string Event(object value) => "data: " + System.Text.Json.JsonSerializer.Serialize(value) + "\n\n";
        var selection = """{"handles":["e1"],"is_followup":false,"hypothetical":false}""";
        var pieces = ++calls == 1
            ? new[] { selection }
            : new[] { "{\"text\":\"Synthetic \\", "\"quoted\\\" \\uD83D", "\\uDE00 answer.\",\"citations\":[\"e1\"],\"sufficient\":true,\"interpretation\":false}" };
        if (invalid && calls != 1) pieces[^1] = pieces[^1].Replace("\"e1\"", "\"invalid\"");
        var body = openRouter
            ? string.Concat(pieces.Select(part => Event(new { choices = new[] { new { delta = new { content = part } } } })))
            : string.Concat(pieces.Select(part => Event(new { type = "response.output_text.delta", delta = part })));
        if (calls == 1 || !incomplete)
            body += openRouter
                ? Event(new { choices = new[] { new { finish_reason = "stop", delta = new { } } } }) + "data: [DONE]\n\n"
                : Event(new { type = "response.completed" });
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = new StringContent(body)
        });
    }
}
