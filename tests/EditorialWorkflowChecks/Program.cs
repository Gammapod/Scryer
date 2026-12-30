using System.Collections.Immutable;
using Scryer;
using Scryer.Editorial;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}

var sources = new Sources();
var generation = new Generation();
var runner = new EditorialRunner(sources, generation);
var first = await runner.RunAsync("first");
Check(first.Status == TurnStatus.Completed && first.EvidenceState == EditorialEvidenceState.Partial &&
    first.Responses.All(r => r.Origin == EditorialResponseOrigin.Generated), "first turn");
sources.Fresh = false;
var second = await runner.RunAsync("second");
Check(generation.LastAugury!.Evidence.Single().Text == "", "history preview leaked");
Check(second.Selected.Single() == sources.Section && second.DirectEvidence.Single() == sources.Section, "reselection");
Check(second.Stages.Single(s => s.Stage == EditorialStage.Speculate).Status == StageStatus.Succeeded, "determinate partial");
generation.Empty = true;
var emptySelection = await runner.RunAsync("third");
Check(emptySelection.Responses.Single().Origin == EditorialResponseOrigin.NullReading &&
    emptySelection.Stages.Single(s => s.Stage == EditorialStage.Augury) is { Status: StageStatus.Succeeded, Reason: "empty_selection" } &&
    emptySelection.EvidenceState == EditorialEvidenceState.None, "empty selection");
var noCandidates = await new EditorialRunner(new Sources { Fresh = false }, new Generation()).RunAsync("empty");
Check(noCandidates.Responses.Single().Origin == EditorialResponseOrigin.NullReading &&
    noCandidates.Stages.Single(s => s.Stage == EditorialStage.Augury) is { Status: StageStatus.Skipped, Reason: "no_offers" }, "empty pool");
var wire = EditorialJsonProtocol.CreateRequest(EditorialStage.Augury, generation.LastAugury!, new());
Check(wire.ResponseSchemaJson.Contains("question_type") && !wire.ResponseSchemaJson.Contains("is_followup"), "schema");
var selection = EditorialJsonProtocol.ParseSelection("""{"handles":["e1"],"question_type":"interpretive"}""", generation.LastAugury!, new());
Check(selection.QuestionType == EditorialQuestionType.Interpretive, "selection parse");
var answerRequest = generation.LastScry!;
var answer = EditorialJsonProtocol.ParseAnswer(EditorialStage.Scry, """{"text":"A synthetic answer.","citations":["e1"],"evidence_state":"strong"}""", answerRequest, new());
Check(answer.EvidenceState == EditorialEvidenceState.Strong, "answer parse");
foreach (var type in Enum.GetValues<EditorialQuestionType>())
foreach (var state in Enum.GetValues<EditorialEvidenceState>())
{
    var packet = first with { QuestionType = type, EvidenceState = state };
    var expected = state != EditorialEvidenceState.None &&
        (type == EditorialQuestionType.Interpretive || state == EditorialEvidenceState.Partial);
    Check(new EditorialPolicy().Speculation(packet, true).Run == expected, "speculation table");
}
try
{
    EditorialJsonProtocol.ParseSelection("""{"handles":["e1"],"question_type":null}""", generation.LastAugury!, new());
    throw new Exception("invalid selection accepted");
}
catch (EditorialException) { }
var failedGeneration = new Generation { Fail = true };
var failed = await new EditorialRunner(new Sources(), failedGeneration).RunAsync("failure");
Check(failed.Status == TurnStatus.Failed && failed.Responses.IsEmpty &&
    failed.Stages.Single(s => s.Stage == EditorialStage.Augury) is { Status: StageStatus.Failed, Reason: "provider_failure" } &&
    failed.Stages.Single(s => s.Stage == EditorialStage.Scry) is { Status: StageStatus.Skipped, Reason: "upstream_failure" }, "failure is not null reading");
var manySources = new ManySources();
var manyGeneration = new ManyGeneration();
var manyRunner = new EditorialRunner(manySources, manyGeneration);
await manyRunner.RunAsync("old");
var manyPacket = await manyRunner.RunAsync("fresh");
var augury = manyPacket.Projections.Single(p => p.Stage == EditorialStage.Augury);
Check(augury.Sources.Length == 21, "fresh candidates must not crowd out history at twenty");
Check(augury.Sources.Select(s => s.Source).Distinct().Count() == 21, "overlap must be deduplicated");
Check(augury.Request.Evidence.Take(8).All(e => e.Text.Length > 0) &&
      augury.Request.Evidence.Skip(8).All(e => e.Text.Length == 0), "eight preview boundary");
Check(augury.Sources[^1].Source == manySources.Key(20) && manyPacket.Selected.Single() == manySources.Key(20),
    "prior-only candidate remains selectable");
var largeWire = EditorialJsonProtocol.CreateRequest(EditorialStage.Augury, augury.Request, new());
Check(largeWire.InputJson.Contains("\"e21\""), "protocol must allow more than twenty combined entries");
Console.WriteLine("Editorial workflow checks passed.");

sealed class Sources : IEditorialSources
{
    public bool Fresh { get; set; } = true;
    public string PackageId => "fixture";
    public SourceKey Article => new("fixture", "a");
    public SourceKey Section => new("fixture", "a", 1);
    public SourceGraph Graph => new(
        [new(Article, "a", "Article", "", ApocryphaPermission.Allowed),
         new(Section, "a", "Article", "Heading", ApocryphaPermission.Allowed)],
        [new("member", Article, Section, "membership", "fixture", [], true)]);
    public ImmutableArray<SourceKey> Search(string query, int limit) => Fresh ? [Section] : [];
    public ResolvedSource Resolve(SourceKey section, int maxCharacters) => new("Synthetic body.", false);
}

sealed class Generation : IEditorialGeneration
{
    public bool Empty { get; set; }
    public bool Fail { get; set; }
    public EditorialRequest? LastAugury { get; private set; }
    public EditorialRequest? LastScry { get; private set; }
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken token)
    {
        LastAugury = request;
        if (Fail) throw new EditorialException(EditorialFailure.Provider);
        return Task.FromResult(new SelectionProposal(Empty ? [] : ["e1"], Judgment.Unknown, Judgment.Unknown)
        { QuestionType = Empty ? null : EditorialQuestionType.Determinate });
    }
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken token)
    {
        if (stage == EditorialStage.Scry) LastScry = request;
        return Task.FromResult(new AnswerProposal("An original response.", stage == EditorialStage.NullReading ? [] : ["e1"])
        { EvidenceState = stage == EditorialStage.Scry ? EditorialEvidenceState.Partial : EditorialEvidenceState.None });
    }
}

sealed class ManySources : IEditorialSources
{
    public string PackageId => "many";
    public SourceKey Key(int i) => new("many", $"a{i:D2}", 1);
    private SourceKey Article(int i) => new("many", $"a{i:D2}");
    public SourceGraph Graph => new(
        Enumerable.Range(0, 21).SelectMany(i => new[]
        {
            new SourceNode(Article(i), $"a{i}", $"Title {i}", "", ApocryphaPermission.Denied),
            new SourceNode(Key(i), $"a{i}", $"Title {i}", "Section", ApocryphaPermission.Denied)
        }).ToImmutableArray(),
        Enumerable.Range(0, 21).Select(i => new SourceEdge($"m{i}", Article(i), Key(i),
            "membership", "fixture", [], true)).ToImmutableArray());
    public ImmutableArray<SourceKey> Search(string query, int limit) => query == "old"
        ? [Key(19), Key(20)] : Enumerable.Range(0, 20).Select(Key).ToImmutableArray();
    public ResolvedSource Resolve(SourceKey section, int maxCharacters) => new("Small body.", false);
}

sealed class ManyGeneration : IEditorialGeneration
{
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken token) =>
        Task.FromResult(new SelectionProposal(request.Query == "old" ? ["e1", "e2"] : ["e21"],
            Judgment.Unknown, Judgment.Unknown) { QuestionType = EditorialQuestionType.Determinate });
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken token) =>
        Task.FromResult(new AnswerProposal("A synthetic answer.", request.Evidence.Select(e => e.Handle).ToImmutableArray())
        { EvidenceState = stage == EditorialStage.Scry ? EditorialEvidenceState.Weak : EditorialEvidenceState.None });
}
