using System.Collections.Immutable;
using Scryer;
using Scryer.Editorial;

var previousMetrics = Environment.GetEnvironmentVariable("SCRYER_EDITORIAL_METRICS");
try
{
    Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", null);
    var metricsSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
        new EditorialRunner(new Sources(), new Generation()));
    await metricsSession.SubmitEditorialTurnAsync("private metrics query");
    using var lateMetricsView = metricsSession.Attach();
    var metricsSnapshot = ((IEditorialMetricsSession)metricsSession).EditorialMetrics;
    Check(metricsSnapshot.Enabled && metricsSnapshot.RecentCompletedTurns.Length == 1 &&
        !System.Text.Json.JsonSerializer.Serialize(metricsSnapshot).Contains("private metrics query"),
        "late attachment reads session-local metrics");
}
finally { Environment.SetEnvironmentVariable("SCRYER_EDITORIAL_METRICS", previousMetrics); }

var source = new Sources();
var generation = new Generation();
var runner = new EditorialRunner(source, generation);
var session = new RunningInquirySession(_ =>
    new Shell(TextWriter.Null, null, new NullLookup()), runner);
if (session is not IEditorialInquirySession editorial)
    throw new Exception("Desktop session does not expose the editorial capability.");

var openingGeneration = new Generation();
var openingRunner = new EditorialRunner(new Sources(), openingGeneration);
var openingSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    openingRunner, "Synthetic opening.");
using (var openingView = openingSession.Attach())
{
    var initial = openingView.Initial;
    Check(initial.ResearchGraph is not null && initial.ResearchGraph.Nodes.IsEmpty && initial.ResearchGraph.Edges.IsEmpty &&
        !initial.ResearchGraph.Truncated, "static opening does not invent research graph evidence");
    Check(initial.EditorialTurn is { Turn: 0, IsStaticOpening: true } &&
        initial.EditorialTurn.Stages.All(stage => stage.Status == EditorialTurnStageStatus.Skipped) &&
        initial.EditorialTurn.OracleOffers.IsEmpty &&
        initial.Conversation.Count == 2 && initial.Conversation.All(line => line.IsStaticOpening) &&
         initial.Conversation[0].Text == "initialize scryer." &&
         initial.Conversation[1].Text == "Synthetic opening." &&
        initial.EditorialTurn.Responses.Single().Origin == EditorialResponseOrigin.StaticOpening &&
        initial.Conversation[1].EditorialOrigin == EditorialResponseOrigin.StaticOpening &&
        openingGeneration.SelectionCalls == 0 && openingGeneration.AnswerCalls == 0,
        "initial attach receives static opening without generation");
}
await openingSession.SubmitEditorialTurnAsync("later question");
using (var laterView = openingSession.Attach())
    Check(laterView.Initial.Conversation.Count(line => line.IsStaticOpening) == 2 &&
        laterView.Initial.EditorialTurn is { Turn: 1, IsStaticOpening: false },
        "static transcript survives later editorial turn");

foreach (var (nodeCount, edgeCount, expectedTruncation) in new[]
{
    (200, 500, false), (201, 500, true), (200, 501, true)
})
{
    var scaleSources = new ScaleSources(nodeCount, edgeCount);
    var scaleRunner = new EditorialRunner(scaleSources, new Generation(), new EditorialPolicy { RecentPackets = 1 });
    var scaleSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
        scaleRunner, "Synthetic seeded opening.");
    using var firstScaleView = scaleSession.Attach();
    using var secondScaleView = scaleSession.Attach();
    var firstGraph = firstScaleView.Initial.ResearchGraph!;
    var secondGraph = secondScaleView.Initial.ResearchGraph!;
    var openingCitations = firstScaleView.Initial.EditorialTurn!.Responses.Single().EditorialCitations;
    Check(firstGraph.Nodes.All(n => openingCitations.Any(c => c.ArticleId == n.Id) &&
        n.Citations.Any(c => c.Turn == 0 && c.Mode == EditorialResponseMode.Scry &&
            openingCitations[c.CitationIndex].ArticleId == n.Id)) &&
        firstScaleView.Initial.Conversation.Last().EditorialCitations.SequenceEqual(openingCitations),
        $"opening citation identities join graph and transcript ({nodeCount}, {edgeCount})");
    Check(firstGraph.Nodes.All(n => n.ResolvedCitations.SequenceEqual(
        openingCitations.Where(c => c.ArticleId == n.Id))),
        $"opening graph carries resolved citation displays ({nodeCount}, {edgeCount})");
    Check(firstGraph.Nodes.Length == Math.Min(nodeCount, 200) &&
        firstGraph.Edges.Length == Math.Min(edgeCount, 500) &&
        firstGraph.Truncated == expectedTruncation &&
        firstGraph.Nodes.Select(n => n.Title).SequenceEqual(
            Enumerable.Range(0, Math.Min(nodeCount, 200)).Select(i => $"Seed {i:D3}")) &&
        firstGraph.Nodes.All(n => n.StartingResearch && !n.Cited && n.CitationRecencyPackets is null),
        $"research graph deterministically bounds {nodeCount} starting nodes and {edgeCount} edges");
    Check(firstGraph.Nodes.SequenceEqual(secondGraph.Nodes) &&
        firstGraph.Edges.SequenceEqual(secondGraph.Edges) &&
        firstGraph.Edges.All(e => firstGraph.Nodes.Any(n => n.Id == e.From) &&
            firstGraph.Nodes.Any(n => n.Id == e.To)) &&
        firstGraph.Edges[0].Kind is null &&
        firstGraph.Edges.Skip(1).All(e => e.Kind == "related"),
        $"research graph keeps stable identities and suppresses unsafe relationship labels ({nodeCount}, {edgeCount})");
    var evict = await scaleSession.SubmitEditorialTurnAsync("synthetic empty search");
    using var evictedView = scaleSession.Attach();
    Check(evict.Status == EditorialTurnSubmissionStatus.Completed &&
        evictedView.Initial.ResearchGraph is { Nodes.IsEmpty: true, Edges.IsEmpty: true, Truncated: false },
        $"research graph evicts opening research outside rolling window ({nodeCount}, {edgeCount})");
    Check(evictedView.Initial.Conversation.First(line => line.EditorialOrigin == EditorialResponseOrigin.StaticOpening)
        .EditorialCitations.SequenceEqual(openingCitations),
        $"opening citation identities survive graph eviction ({nodeCount}, {edgeCount})");
}

var result = await editorial.SubmitEditorialTurnAsync("synthetic desktop question");
Check(editorial.EditorialAvailability == EditorialCapabilityStatus.Available,
    "configured provider reports editorial capability");
Check(result.Status == EditorialTurnSubmissionStatus.Completed, "completed turn status");
Check(result.Turn?.Status == EditorialTurnStatus.Completed, "completed summary status");
Check(result.Turn?.Stages.Any(s => s.Stage == EditorialTurnStage.Augury &&
    s.Status == EditorialTurnStageStatus.Succeeded) == true, "Augury stage projection");
Check(result.Turn?.Responses.Single().Mode == EditorialResponseMode.Scry, "accepted response projection");
Check(result.Turn?.Responses.Single().Origin == EditorialResponseOrigin.Generated, "generated origin reaches current response");
Check(source.SearchCalls == 1 && generation.SelectionCalls == 1 && generation.AnswerCalls == 1,
    "one explicit turn runs through the packet workflow");

var nullSources = new Sources { EmptySearch = true };
var nullGeneration = new Generation();
var nullSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(nullSources, nullGeneration));
var nullApi = (IEditorialInquirySession)nullSession;
var emptyPool = await nullApi.SubmitEditorialTurnAsync("empty combined pool");
Check(emptyPool.Turn?.Responses.Single().Origin == EditorialResponseOrigin.NullReading &&
    emptyPool.Turn.Responses.Single().Status == EditorialTurnResponseStatus.Accepted &&
    emptyPool.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Augury && s.Status == EditorialTurnStageStatus.Skipped && s.Reason == "no_offers") &&
    emptyPool.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Scry && s.Status == EditorialTurnStageStatus.Skipped && s.Reason == "no_selected_evidence"),
    "empty combined pool has structured null origin and skipped stages");
using (var nullLate = nullSession.Attach())
    Check(nullLate.Initial.EditorialTurn?.Responses.Single().Origin == EditorialResponseOrigin.NullReading &&
        nullLate.Initial.Conversation.Last().EditorialOrigin == EditorialResponseOrigin.NullReading,
        "late attach receives null origin in current and transcript");
nullSources.EmptySearch = false;
nullGeneration.EmptySelection = true;
var emptySelection = await nullApi.SubmitEditorialTurnAsync("empty selection");
Check(emptySelection.Turn?.Responses.Single().Origin == EditorialResponseOrigin.NullReading &&
    emptySelection.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Augury && s.Status == EditorialTurnStageStatus.Succeeded && s.Reason == "empty_selection"),
    "empty selection has structured null origin and distinct stage outcome");
nullGeneration.EmptySelection = false;
nullGeneration.ResponseText = "Null Reading: no evidence candidates were found.";
var generatedAfterNull = await nullApi.SubmitEditorialTurnAsync("generated");
using (var afterNull = nullSession.Attach())
    Check(generatedAfterNull.Turn?.Responses.Single().Origin == EditorialResponseOrigin.Generated &&
        afterNull.Initial.EditorialTurn?.Responses.Single().Origin == EditorialResponseOrigin.Generated &&
        afterNull.Initial.Conversation.Count(line => line.EditorialOrigin == EditorialResponseOrigin.NullReading) == 2 &&
        afterNull.Initial.Conversation.Last().EditorialOrigin == EditorialResponseOrigin.Generated,
        "historical null origins survive later generated response and late attach");
nullGeneration.FailSelection = true;
var failedNull = await nullApi.SubmitEditorialTurnAsync("provider failure");
Check(failedNull.Status == EditorialTurnSubmissionStatus.Failed &&
    failedNull.Turn?.Responses.IsEmpty == true &&
    failedNull.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Augury && s.Status == EditorialTurnStageStatus.Failed && s.Reason == "provider_failure") &&
    failedNull.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Scry && s.Status == EditorialTurnStageStatus.Skipped && s.Reason == "upstream_failure"),
    "provider failure is not a null reading");
var badSources = new Sources { FailSearch = true };
var badSearchSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(badSources, new Generation()));
var badSearch = await badSearchSession.SubmitEditorialTurnAsync("search failure");
Check(badSearch.Status == EditorialTurnSubmissionStatus.Failed && badSearch.Turn?.Responses.IsEmpty == true &&
    badSearch.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Dowsing && s.Status == EditorialTurnStageStatus.Failed && s.Reason == "adapter_failure") &&
    badSearch.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Augury && s.Status == EditorialTurnStageStatus.Skipped && s.Reason == "upstream_failure"),
    "search failure does not become a null reading");
var invalidSelectionSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(new Sources(), new Generation { InvalidSelection = true }));
var invalidSelection = await invalidSelectionSession.SubmitEditorialTurnAsync("invalid selection");
Check(invalidSelection.Status == EditorialTurnSubmissionStatus.Failed && invalidSelection.Turn?.Responses.IsEmpty == true &&
    invalidSelection.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Augury && s.Status == EditorialTurnStageStatus.Failed && s.Reason == "augury_selection_scope"),
    "invalid selection does not become a null reading");

var topicSources = new TopicSources();
var topicGeneration = new Generation();
var topicSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(topicSources, topicGeneration));
using var topicView = topicSession.Attach();
var topicApi = (IEditorialInquirySession)topicSession;
var topicResult = await topicApi.SubmitEditorialTurnAsync("synthetic topic question");
Check(topicResult.Turn?.Responses.Single().Citations.SequenceEqual(["Synthetic source — Section"]) == true &&
    topicResult.Turn.OracleTopics.SequenceEqual(["Synthetic neighbor"]),
    "resolved citation labels and Oracle topics reach session");
var firstCitation = topicResult.Turn!.Responses.Single().EditorialCitations.Single();
Check(firstCitation.Label == "Synthetic source — Section" && firstCitation.SubsectionTitle == "Section" &&
    firstCitation.ArticleTitle == "Synthetic source" && firstCitation.ArticleId is not null,
    "current response exposes structured citation and subsection");
using (var lateTopicView = topicSession.Attach())
{
    Check(lateTopicView.Initial.EditorialTurn?.OracleTopics.SequenceEqual(["Synthetic neighbor"]) == true &&
        lateTopicView.Initial.EditorialTurn.Responses.Single().Citations.SequenceEqual(["Synthetic source — Section"]) &&
        lateTopicView.Initial.EditorialTurn.Responses.Single().EditorialCitations.Single() == firstCitation,
        "late attach receives resolved topic projection");
    var graph = lateTopicView.Initial.ResearchGraph!;
    var cited = graph.Nodes.Single(node => node.Title == "Synthetic source");
    var suggested = graph.Nodes.Single(node => node.Title == "Synthetic neighbor");
    Check(cited.Id == firstCitation.ArticleId && cited.Citations.Any(c =>
        c.Turn == topicResult.Turn.Turn && c.Mode == EditorialResponseMode.Scry && c.CitationIndex == 0),
        "citation identity and occurrence join graph node");
    Check(cited.ResolvedCitations.SequenceEqual([firstCitation]),
        "graph carries self-contained accepted citation display");
    Check(cited.Cited && !cited.StartingResearch && suggested.Suggested &&
        !suggested.Cited && cited.CitationRecencyPackets == 0 &&
        suggested.CitationRecencyPackets is null && !graph.Truncated,
        "research graph distinguishes cited starting research and suggested neighbor");
    Check(graph.Edges.Any(edge => edge.From == cited.Id && edge.To == suggested.Id &&
        edge.Kind == "related"), "research graph preserves directed source relationship");
}

var mixedSources = new TopicSources();
var mixedSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(mixedSources, new Generation(), new EditorialPolicy { RecentPackets = 3 }));
await mixedSession.SubmitEditorialTurnAsync("first section");
try { await mixedSession.SubmitActionAsync(new InquiryAction(InquiryActionKind.Scour, "fixture")); }
catch (NotSupportedException) { }
using (var cancelled = new CancellationTokenSource())
{
    cancelled.Cancel();
    await mixedSession.SubmitEditorialTurnAsync("pre-packet", cancellationToken: cancelled.Token);
}
mixedSources.UseSecondSection = true;
await mixedSession.SubmitEditorialTurnAsync("second section");
using (var mixedLate = mixedSession.Attach())
{
    var node = mixedLate.Initial.ResearchGraph!.Nodes.Single(n => n.Title == "Synthetic source");
    Check(node.ResolvedCitations.Select(c => c.SubsectionTitle).SequenceEqual(["Section", "Other section"]) &&
        node.ResolvedCitations.All(c => c.ArticleId == node.Id),
        "graph displays correct subsections across mixed actions and late attach");
}
await mixedSession.SubmitEditorialTurnAsync("repeat second section");
using (var mixedRepeated = mixedSession.Attach())
{
    var node = mixedRepeated.Initial.ResearchGraph!.Nodes.Single(n => n.Title == "Synthetic source");
    Check(node.ResolvedCitations.Select(c => c.SubsectionTitle).SequenceEqual(["Section", "Other section", "Other section"]),
        "graph retains ordered duplicate citation occurrences");
}

var partialSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(new TopicSources(), new PartialFailureGeneration()));
var partialResult = await partialSession.SubmitEditorialTurnAsync("partial synthetic");
using (var partialView = partialSession.Attach())
{
    var node = partialView.Initial.ResearchGraph!.Nodes.Single(n => n.Title == "Synthetic source");
    Check(partialResult.Status == EditorialTurnSubmissionStatus.Partial &&
        partialResult.Turn!.Responses.Single().Mode == EditorialResponseMode.Scry &&
        partialResult.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Speculate &&
            s.Status == EditorialTurnStageStatus.Failed) &&
        node.ResolvedCitations.Select(c => c.SubsectionTitle).SequenceEqual(["Section"]) &&
        node.ResolvedCitations.Single().ArticleId == node.Id,
        "graph retains accepted citation after later stage failure");
}

var sameTitleSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(new SameTitleCitationSources(), new BothCitationsGeneration()));
await sameTitleSession.SubmitEditorialTurnAsync("same title synthetic");
using (var sameTitleView = sameTitleSession.Attach())
{
    var nodes = sameTitleView.Initial.ResearchGraph!.Nodes.Where(n => n.Title == "Shared title").ToArray();
    Check(nodes.Length == 2 && nodes[0].Id != nodes[1].Id &&
        nodes.All(n => n.ResolvedCitations.Length == 1 && n.ResolvedCitations[0].ArticleId == n.Id) &&
        nodes.All(n => n.ResolvedCitations[0].SubsectionTitle == "Shared section") &&
        nodes[0].ResolvedCitations[0].Label == nodes[1].ResolvedCitations[0].Label,
        "graph keeps same-title cited articles distinct");
}

var recencyGeneration = new Generation();
var recencySession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(new TopicSources(), recencyGeneration, new EditorialPolicy { RecentPackets = 3 }));
await recencySession.SubmitEditorialTurnAsync("first citation");
using var recencyBefore = recencySession.Attach();
var oldRecencyNode = recencyBefore.Initial.ResearchGraph!.Nodes.Single(n => n.Title == "Synthetic source");
using (var alreadyCancelled = new CancellationTokenSource())
{
    alreadyCancelled.Cancel();
    await recencySession.SubmitEditorialTurnAsync("rejected before packet", cancellationToken: alreadyCancelled.Token);
}
try { await recencySession.SubmitActionAsync(new InquiryAction(InquiryActionKind.Scour, "fixture")); }
catch (NotSupportedException) { /* The synthetic shell does not support this command. */ }
using (var unchangedRecency = recencySession.Attach())
    Check(unchangedRecency.Initial.ResearchGraph!.Nodes.Single(n => n.Id == oldRecencyNode.Id).CitationRecencyPackets == 0,
        "citation recency ignores other actions and pre-packet cancellation");
recencyGeneration.FailSelection = true;
await recencySession.SubmitEditorialTurnAsync("failed packet");
using (var failedRecency = recencySession.Attach())
    Check(failedRecency.Initial.ResearchGraph!.Nodes.Single(n => n.Id == oldRecencyNode.Id).CitationRecencyPackets == 1 &&
        oldRecencyNode.CitationRecencyPackets == 0,
        "citation recency counts failure and detaches old snapshot");
recencyGeneration.FailSelection = false;
recencyGeneration.BlockSelection = true;
using (var cts = new CancellationTokenSource())
{
    var runningRecency = recencySession.SubmitEditorialTurnAsync("cancelled packet", cancellationToken: cts.Token);
    await recencyGeneration.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
    using (var inProgressRecency = recencySession.Attach())
        Check(inProgressRecency.Initial.ResearchGraph!.Nodes.Single(n => n.Id == oldRecencyNode.Id).CitationRecencyPackets == 2,
            "citation recency counts in-progress packet on late attach");
    cts.Cancel();
    Check((await runningRecency).Status == EditorialTurnSubmissionStatus.Cancelled,
        "citation recency fixture cancellation completes");
}
using (var cancelledRecency = recencySession.Attach())
    Check(cancelledRecency.Initial.ResearchGraph!.Nodes.Single(n => n.Id == oldRecencyNode.Id).CitationRecencyPackets == 2,
        "citation recency counts cancelled packet");
recencyGeneration.BlockSelection = false;
recencyGeneration.FailSelection = true;
await recencySession.SubmitEditorialTurnAsync("window eviction");
using (var evictedRecency = recencySession.Attach())
    Check(evictedRecency.Initial.ResearchGraph!.Nodes.All(n => n.Id != oldRecencyNode.Id),
        "citation recency node follows graph window eviction");
using var offerView = topicSession.Attach();
var offer = offerView.Initial.EditorialTurn!.OracleOffers.Single();
var initialGraph = offerView.Initial.ResearchGraph!;
var sourceNode = initialGraph.Nodes.Single(node => node.Title == "Synthetic source");
var neighborNode = initialGraph.Nodes.Single(node => node.Title == "Synthetic neighbor");
Check(neighborNode.OfferIds.Contains(offer.Id) && sourceNode.Id != neighborNode.Id,
    "research graph associates the published offer with its distinct neighbor");
Check(offer.Label == "Synthetic neighbor" && offer.Inquiry == "Tell me about Synthetic neighbor",
    "late attach receives session offer with exact inquiry");
var selectedOffer = await topicApi.SelectEditorialOfferAsync(offer.Id);
Check(selectedOffer.Status == EditorialTurnSubmissionStatus.Completed &&
    topicSources.Queries.Last() == offer.Inquiry && topicGeneration.SelectionCalls == 2,
    "offer selection searches its exact inquiry and invokes Augury");
Check((await topicApi.SelectEditorialOfferAsync(offer.Id)).Status == EditorialTurnSubmissionStatus.StaleOffer,
    "consumed offer is stale");
using (var selectedGraphView = topicSession.Attach())
{
    var graph = selectedGraphView.Initial.ResearchGraph!;
    Check(graph.Nodes.Single(node => node.Title == "Synthetic source").Id == sourceNode.Id &&
        graph.Nodes.Single(node => node.Title == "Synthetic neighbor").Id == neighborNode.Id &&
        graph.Nodes.All(node => !node.OfferIds.Contains(offer.Id)),
        "research graph retains article identity while consumed offer expires");
}
using (var transferView = topicSession.Attach())
{
    var transferOffer = transferView.Initial.EditorialTurn!.OracleOffers.Single();
    topicGeneration.SelectionIdentity = "openrouter:other";
    var calls = topicSources.Queries.Count;
    var proposal = await topicApi.SelectEditorialOfferAsync(transferOffer.Id);
    Check(proposal.Status == EditorialTurnSubmissionStatus.ContextTransferRequired &&
        topicSources.Queries.Count == calls, "offer transfer denial makes no search");
    Check((await topicApi.SelectEditorialOfferAsync(transferOffer.Id,
        proposal.ContextTransfer!.ConfirmationId)).Status == EditorialTurnSubmissionStatus.Completed,
        "offer transfer needs explicit confirmation");
}
var nextTopicResult = await topicApi.SubmitEditorialTurnAsync("synthetic later question");
InquirySnapshot topicSnapshot = topicView.Initial;
while (topicView.Updates.TryRead(out var nextTopicSnapshot)) topicSnapshot = nextTopicSnapshot;
Check(nextTopicResult.Status == EditorialTurnSubmissionStatus.Completed &&
    topicSnapshot.Conversation.Any(line => line.ResponseId == HandoffResponseId.Scry &&
        line.Citations.SequenceEqual(["Synthetic source — Section"]) &&
        line.EditorialCitations.SingleOrDefault() == firstCitation),
    "historical editorial structured citations remain in transcript");

Check(new EditorialCitation("Source unavailable", null).SubsectionTitle is null &&
    new EditorialCitation("Source unavailable", null).ArticleId is null,
    "unavailable citation permits a null subsection");

var duplicateSources = new TopicSources(duplicates: true);
var duplicateGeneration = new Generation();
var duplicateSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(duplicateSources, duplicateGeneration));
var duplicateApi = (IEditorialInquirySession)duplicateSession;
await duplicateApi.SubmitEditorialTurnAsync("duplicate fixture");
using (var duplicateView = duplicateSession.Attach())
{
    var items = duplicateView.Initial.EditorialTurn!.OracleOffers;
    var neighbors = duplicateView.Initial.ResearchGraph!.Nodes
        .Where(node => node.Title == "Synthetic neighbor").ToArray();
    Check(neighbors.Length == 2 && neighbors[0].Id != neighbors[1].Id &&
        items.All(item => neighbors.Count(node => node.OfferIds.Contains(item.Id)) == 1),
        "research graph keeps same-title articles and their offers distinct");
    Check(items.Length == 2 && items[0].Label == items[1].Label && items[0].Id != items[1].Id &&
        items.All(item => item.Inquiry == "Tell me about Synthetic neighbor"),
        "duplicate labels have distinct ordered offer identities");
    duplicateGeneration.SelectionIdentity = "other:fixture";
    var proposal = await duplicateApi.SelectEditorialOfferAsync(items[0].Id);
    Check((await duplicateApi.SelectEditorialOfferAsync(items[1].Id,
        proposal.ContextTransfer!.ConfirmationId)).Status == EditorialTurnSubmissionStatus.InvalidConfirmation &&
        duplicateSources.Queries.Count == 1, "duplicate offer confirmation cannot switch item");
    var selected = await duplicateApi.SelectEditorialOfferAsync(items[0].Id);
    await duplicateApi.SelectEditorialOfferAsync(items[0].Id, selected.ContextTransfer!.ConfirmationId);
    Check(duplicateSources.Queries.Last() == items[0].Inquiry && duplicateSources.Resolved.Last() == "private-source",
        "duplicate offer searches normally without pinning neighbor");
}
using (var drainView = duplicateSession.Attach())
{
    var beforeDrain = drainView.Initial.EditorialTurn!.OracleOffers.FirstOrDefault();
    await duplicateSession.DrainAsync();
    using var afterDrain = duplicateSession.Attach();
    Check(afterDrain.Initial.EditorialTurn!.OracleOffers.IsEmpty &&
        (await duplicateApi.SelectEditorialOfferAsync(beforeDrain?.Id ?? default)).Status == EditorialTurnSubmissionStatus.Busy,
        "drain invalidates published offers and refuses selection");
    Check(afterDrain.Initial.ResearchGraph!.Nodes.All(node => node.OfferIds.IsEmpty),
        "drain removes graph offer identities");
}

foreach (var confirmedRace in new[] { false, true })
{
    var raceSources = new TopicSources();
    var raceGeneration = new Generation();
    var raceRunner = new EditorialRunner(raceSources, raceGeneration);
    var raceSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()), raceRunner);
    var raceApi = (IEditorialInquirySession)raceSession;
    await raceApi.SubmitEditorialTurnAsync("race fixture");
    using var raceView = raceSession.Attach();
    var raceOffer = raceView.Initial.EditorialTurn!.OracleOffers.Single();
    Guid? approved = null;
    if (confirmedRace)
    {
        raceGeneration.SelectionIdentity = "provider:approved";
        var proposal = await raceApi.SelectEditorialOfferAsync(raceOffer.Id);
        Check(proposal.Status == EditorialTurnSubmissionStatus.ContextTransferRequired,
            "race fixture obtains explicit transfer proposal");
        approved = proposal.ContextTransfer!.ConfirmationId;
    }
    var searchesBeforeRace = raceSources.Queries.Count;
    var callsBeforeRace = raceGeneration.SelectionCalls;
    var packetsBeforeRace = raceRunner.Packets.Length;
    // The session observes the identity twice, then the runner observes it at
    // its actual start. Change it deterministically at that third read.
    raceGeneration.ChangeIdentityOnRead(3, "provider:unapproved");
    var raced = await raceApi.SelectEditorialOfferAsync(raceOffer.Id, approved);
    Check(raced.Status == EditorialTurnSubmissionStatus.InvalidConfirmation &&
        raced.ContextTransfer is null && raceSources.Queries.Count == searchesBeforeRace &&
        raceGeneration.SelectionCalls == callsBeforeRace && raceRunner.Packets.Length == packetsBeforeRace,
        confirmedRace ? "runner rejects changed approved identity before search" :
            "late transfer fails closed without unusable confirmation");
    Check((await raceApi.SelectEditorialOfferAsync(raceOffer.Id, approved)).Status ==
        EditorialTurnSubmissionStatus.StaleOffer, "raced offer cannot be retried automatically");
}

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
Check((await blockingApi.SelectEditorialOfferAsync(default)).Status == EditorialTurnSubmissionStatus.Busy,
    "offer selection is busy during editorial turn");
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
Check(incrementalSnapshot.EditorialTurn?.Responses.Single() is
    { Status: EditorialTurnResponseStatus.Provisional, Origin: EditorialResponseOrigin.Generated },
    "incremental text is projected as provisional");
Check(incrementalSnapshot.ResearchGraph!.Nodes.All(n => n.ResolvedCitations.IsEmpty),
    "graph excludes provisional citation");
incremental.Release.TrySetResult();
var incrementalResult = await incrementalTask;
Check(incrementalResult.Turn?.Responses.Single() is
    { Text: "A provisional editorial answer.", Status: EditorialTurnResponseStatus.Accepted, Origin: EditorialResponseOrigin.Generated },
    "incremental text becomes accepted only after validation");
using (var acceptedIncremental = incrementalSession.Attach())
    Check(acceptedIncremental.Initial.ResearchGraph!.Nodes.Single(n => n.Cited)
        .ResolvedCitations.Length == 1, "graph includes citation after provisional acceptance");

var rejectedIncremental = new IncrementalGeneration { Reject = true };
var rejectedSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(new TopicSources(), rejectedIncremental));
using var rejectedView = rejectedSession.Attach();
var rejectedTask = rejectedSession.SubmitEditorialTurnAsync("rejected synthetic");
await rejectedIncremental.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
rejectedIncremental.Emit("Rejected provisional text.");
rejectedIncremental.Release.TrySetResult();
var rejectedResult = await rejectedTask;
using (var rejectedLate = rejectedSession.Attach())
    Check(rejectedResult.Status == EditorialTurnSubmissionStatus.Failed &&
        rejectedLate.Initial.ResearchGraph!.Nodes.All(n => n.ResolvedCitations.IsEmpty),
        "graph excludes rejected citation proposal");

var nullIncremental = new IncrementalGeneration();
var nullIncrementalSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
    new EditorialRunner(new Sources { EmptySearch = true }, nullIncremental));
using var nullIncrementalView = nullIncrementalSession.Attach();
var nullIncrementalTask = nullIncrementalSession.SubmitEditorialTurnAsync("synthetic null stream");
await nullIncremental.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
nullIncremental.Emit("A provisional ");
nullIncremental.Emit("editorial answer.");
InquirySnapshot nullIncrementalSnapshot = nullIncrementalView.Initial;
using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5)))
{
    while (nullIncrementalSnapshot.EditorialTurn?.Responses.Any(r =>
        r.Status == EditorialTurnResponseStatus.Provisional && r.Text == "A provisional editorial answer.") != true)
        nullIncrementalSnapshot = await nullIncrementalView.Updates.ReadAsync(timeout.Token);
}
Check(nullIncrementalSnapshot.EditorialTurn?.Responses.Single() is
    { Mode: EditorialResponseMode.Scry, Status: EditorialTurnResponseStatus.Provisional, Origin: EditorialResponseOrigin.NullReading },
    "null reading provisional stream retains origin");
nullIncremental.Release.TrySetResult();
Check((await nullIncrementalTask).Turn?.Responses.Single() is
    { Status: EditorialTurnResponseStatus.Accepted, Origin: EditorialResponseOrigin.NullReading },
    "null reading stream accepted after validation");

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
          snapshots.Last().EditorialTurn?.Responses.Single() is
              { Status: EditorialTurnResponseStatus.Interrupted, Origin: EditorialResponseOrigin.Generated }
        : submission.Status == EditorialTurnSubmissionStatus.Completed &&
          submission.Turn?.Responses.Single().Text == "Synthetic \"quoted\" 😀 answer.",
        $"mock {(openRouter ? "OpenRouter" : "ChatGPT")} fragmented escapes and termination are validated (incomplete={incomplete}, invalid={invalid})");
}

foreach (var openRouter in new[] { false, true })
{
    using var handler = new NullReadingChatHandler(openRouter);
    using var client = new HttpClient(handler);
    IEditorialJsonProvider provider = openRouter
        ? new OpenRouterEditorialProvider(client, "synthetic-key", "synthetic-model")
        : new ChatGptEditorialProvider(client, "synthetic-token", "synthetic-model");
    var topicSource = new TopicSources();
    var guarded = new EditorialGuardedGeneration(() => provider, () => { });
    var realPathSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
        new EditorialRunner(topicSource, guarded));
    var firstTurn = await realPathSession.SubmitEditorialTurnAsync("synthetic researched turn");
    Check(firstTurn.Status == EditorialTurnSubmissionStatus.Completed, "mock provider seeds direct research");
    topicSource.EmptySearch = true;
    for (var turn = 0; turn < 2; turn++)
    {
        var turnResult = await realPathSession.SubmitEditorialTurnAsync($"synthetic empty search {turn}");
        var nullStage = turnResult.Turn!.Stages.Single(s => s.Stage == EditorialTurnStage.NullReading);
        Check(turnResult.Status == EditorialTurnSubmissionStatus.Completed &&
            turnResult.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Dowsing && s.Reason == "no_offers") &&
            turnResult.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Augury && s.Reason == "empty_selection") &&
            turnResult.Turn.Stages.Any(s => s.Stage == EditorialTurnStage.Oracle && s.Status == EditorialTurnStageStatus.Succeeded) &&
            nullStage.Status == EditorialTurnStageStatus.Succeeded &&
            turnResult.Turn.Responses.Single().Origin == EditorialResponseOrigin.NullReading,
            $"mock {(openRouter ? "OpenRouter" : "ChatGPT")} repeated no-fresh-result Null Reading (reason={nullStage.Reason})");
    }
    Check(handler.NullCalls == 2 && handler.CheckedSchema,
        "mock provider receives each Null Reading once with bounded schema and instructions");
}

foreach (var (answer, httpFailure) in new[]
{
    ("""{ "text":"Bad citation.", "citations":["e1"] }""", false),
    (System.Text.Json.JsonSerializer.Serialize(new { text = new string('x', 1001), citations = Array.Empty<string>() }), false),
    ("", true)
})
{
    using var handler = new NullReadingChatHandler(false, answer, httpFailure);
    using var client = new HttpClient(handler);
    var provider = new ChatGptEditorialProvider(client, "synthetic-token", "synthetic-model");
    var guarded = new EditorialGuardedGeneration(() => provider, () => { });
    var noEvidenceSession = new RunningInquirySession(_ => new Shell(TextWriter.Null, null, new NullLookup()),
        new EditorialRunner(new Sources { EmptySearch = true }, guarded));
    var failure = await noEvidenceSession.SubmitEditorialTurnAsync("synthetic invalid null answer");
    Check(failure.Status == EditorialTurnSubmissionStatus.Failed &&
        failure.Turn!.Responses.All(r => r.Status != EditorialTurnResponseStatus.Accepted) &&
        failure.Turn.Stages.Single(s => s.Stage == EditorialTurnStage.NullReading).Reason ==
            (httpFailure ? "chatgpt_http_400_invalid_request" : "invalid_proposal") &&
        handler.NullCalls == 1,
        "mock ChatGPT null errors fail separately without retry");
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
    public bool EmptySearch { get; set; }
    public bool FailSearch { get; set; }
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
        if (FailSearch) throw new InvalidOperationException("private fixture");
        return EmptySearch ? [] : [section];
    }
    public ResolvedSource Resolve(SourceKey section, int maxCharacters) =>
        new("Synthetic evidence about a cobalt marker.", false);
}

sealed class ScaleSources : IEditorialSources, IEditorialStartingResearch
{
    public string PackageId => "scale-fixture";
    public SourceGraph Graph { get; }
    public ImmutableArray<SourceKey> StartingResearch { get; }
    public ScaleSources(int nodeCount, int edgeCount)
    {
        StartingResearch = Enumerable.Range(0, nodeCount)
            .Select(i => new SourceKey(PackageId, $"seed-{i:D3}")).ToImmutableArray();
        var nodes = StartingResearch.Select((key, i) =>
            new SourceNode(key, key.Article, $"Seed {i:D3}", "", ApocryphaPermission.Missing)).ToImmutableArray();
        var edges = Enumerable.Range(0, edgeCount).Reverse().Select(i =>
            new SourceEdge($"edge-{i:D3}", StartingResearch[0], StartingResearch[1],
                i == 0 ? "unsafe\nlabel" : i == 500 ? "excluded" : "related", "synthetic", [])).ToImmutableArray();
        Graph = new(nodes, edges);
    }
    public ImmutableArray<SourceKey> Search(string query, int limit) => [];
    public ResolvedSource Resolve(SourceKey source, int maxCharacters) =>
        throw new InvalidOperationException("Scale fixture has no resolvable sections.");
}

sealed class TopicSources : IEditorialSources
{
    public bool EmptySearch { get; set; }
    public bool UseSecondSection { get; set; }
    public List<string> Queries { get; } = [];
    public List<string> Resolved { get; } = [];
    public string PackageId => "topic-fixture";
    private readonly SourceKey article = new("topic-fixture", "private-source");
    private readonly SourceKey section = new("topic-fixture", "private-source", 1);
    private readonly SourceKey secondSection = new("topic-fixture", "private-source", 2);
    public SourceGraph Graph { get; }
    public TopicSources(bool duplicates = false)
    {
        var neighbor = new SourceKey(PackageId, "private-neighbor");
        var other = new SourceKey(PackageId, "private-other");
        Graph = new(
            [new(article, "a", "Synthetic source", "", ApocryphaPermission.Missing),
             new(section, "a", "Synthetic source", "Section", ApocryphaPermission.Missing),
             new(secondSection, "a", "Synthetic source", "Other section", ApocryphaPermission.Missing),
             new(neighbor, "b", "Synthetic neighbor", "", ApocryphaPermission.Missing),
             ..(duplicates ? new[] { new SourceNode(other, "c", "Synthetic neighbor", "", ApocryphaPermission.Missing) } : [])],
            [new("member", article, section, "membership", "fixture", [], true),
             new("member2", article, secondSection, "membership", "fixture", [], true),
             new("edge", article, neighbor, "related", "fixture", []),
             ..(duplicates ? new[] { new SourceEdge("edge2", article, other, "related", "fixture", []) } : [])]);
    }
    public ImmutableArray<SourceKey> Search(string query, int limit) { Queries.Add(query); return EmptySearch ? [] : [UseSecondSection ? secondSection : section]; }
    public ResolvedSource Resolve(SourceKey source, int maxCharacters)
    {
        Resolved.Add(source.Article);
        return new("Synthetic evidence about a cobalt marker.", false);
    }
}

sealed class SameTitleCitationSources : IEditorialSources
{
    public string PackageId => "same-title";
    private readonly SourceKey a = new("same-title", "a", 1);
    private readonly SourceKey b = new("same-title", "b", 1);
    public SourceGraph Graph { get; }
    public SameTitleCitationSources()
    {
        var aa = new SourceKey(PackageId, "a");
        var bb = new SourceKey(PackageId, "b");
        Graph = new(
            [new(aa, "a", "Shared title", "", ApocryphaPermission.Missing),
             new(a, "a", "Shared title", "Shared section", ApocryphaPermission.Missing),
             new(bb, "b", "Shared title", "", ApocryphaPermission.Missing),
             new(b, "b", "Shared title", "Shared section", ApocryphaPermission.Missing)],
            [new("ma", aa, a, "membership", "fixture", [], true),
             new("mb", bb, b, "membership", "fixture", [], true)]);
    }
    public ImmutableArray<SourceKey> Search(string query, int limit) => [a, b];
    public ResolvedSource Resolve(SourceKey source, int maxCharacters) => new("Synthetic evidence.", false);
}

sealed class BothCitationsGeneration : IEditorialGeneration, IEditorialSelectionIdentity
{
    public string? SelectionIdentity => "chatgpt:synthetic-model";
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new SelectionProposal(["e1", "e2"], Judgment.False, Judgment.False)
            { QuestionType = EditorialQuestionType.Determinate });
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new AnswerProposal("Synthetic answer.", ["e1", "e2"], Judgment.True, Judgment.False)
            { EvidenceState = EditorialEvidenceState.Strong });
}

sealed class PartialFailureGeneration : IEditorialGeneration, IEditorialSelectionIdentity
{
    public string? SelectionIdentity => "chatgpt:synthetic-model";
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new SelectionProposal(["e1"], Judgment.False, Judgment.False)
            { QuestionType = EditorialQuestionType.Interpretive });
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request, CancellationToken cancellationToken)
    {
        if (stage == EditorialStage.Speculate) throw new EditorialException(EditorialFailure.Provider);
        return Task.FromResult(new AnswerProposal("Synthetic answer.", ["e1"], Judgment.True, Judgment.False)
            { EvidenceState = EditorialEvidenceState.Strong });
    }
}

sealed class NullReadingChatHandler(bool openRouter, string? nullOutput = null, bool httpFailure = false) : HttpMessageHandler
{
    private int selections;
    public int NullCalls { get; private set; }
    public bool CheckedSchema { get; private set; }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        using var body = System.Text.Json.JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        var root = body.RootElement;
        var inputText = openRouter ? root.GetProperty("messages")[1].GetProperty("content").GetString()! :
            root.GetProperty("input")[0].GetProperty("content").GetString()!;
        using var input = System.Text.Json.JsonDocument.Parse(inputText);
        var task = input.RootElement.GetProperty("task").GetString();
        var response = task switch
        {
            "augury" => ++selections == 1 ? """{"handles":["e1"],"question_type":"determinate"}""" :
                """{"handles":[],"question_type":null}""",
            "scry" => """{"text":"Synthetic earlier answer.","citations":["e1"],"evidence_state":"weak"}""",
            "null_reading" => NullResponse(input.RootElement, root),
            _ => throw new InvalidOperationException("Unexpected task.")
        };
        if (task == "null_reading" && httpFailure)
            return new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest)
            { Content = new StringContent("""{"error":{"type":"invalid_request_error","code":"invalid_request_error","message":"synthetic error"}}""") };
        static string Event(object value) => "data: " + System.Text.Json.JsonSerializer.Serialize(value) + "\n\n";
        var stream = openRouter ?
            Event(new { choices = new[] { new { delta = new { content = response } } } }) +
            Event(new { choices = new[] { new { finish_reason = "stop", delta = new { } } } }) + "data: [DONE]\n\n" :
            Event(new { type = "response.output_text.delta", delta = response }) +
            Event(new { type = "response.completed" });
        return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(stream) };
    }
    private string NullResponse(System.Text.Json.JsonElement input, System.Text.Json.JsonElement root)
    {
        NullCalls++;
        var reason = input.GetProperty("reason").GetString();
        if ((reason != "empty_selection" && reason != "no_offers") ||
            (reason == "empty_selection" && input.GetProperty("oracle_labels")[0].GetString() != "Synthetic neighbor") ||
            input.TryGetProperty("evidence", out _) || input.TryGetProperty("question_type", out _) ||
            input.TryGetProperty("evidence_state", out _))
            throw new InvalidOperationException("Invalid synthetic Null Reading request.");
        var instructions = openRouter ? root.GetProperty("messages")[0].GetProperty("content").GetString()! :
            root.GetProperty("instructions").GetString()!;
        var format = openRouter ? root.GetProperty("response_format").GetProperty("json_schema") :
            root.GetProperty("text").GetProperty("format");
        var schema = format.GetProperty("schema");
        CheckedSchema = format.GetProperty("strict").GetBoolean() &&
            schema.GetProperty("required").GetArrayLength() == 2 &&
            !schema.GetProperty("additionalProperties").GetBoolean() &&
            schema.GetProperty("properties").GetProperty("citations").GetProperty("type").GetString() == "array" &&
            !schema.GetProperty("properties").TryGetProperty("evidence_state", out _) &&
            instructions.Contains("citations must be an empty array", StringComparison.Ordinal) &&
            instructions.Contains("1000 UTF-16 code units", StringComparison.Ordinal);
        if (!CheckedSchema) throw new InvalidOperationException("Unexpected synthetic Null Reading schema.");
        return nullOutput ?? """{"text":"No matching echo answered; consider the nearby topic.","citations":[]}""";
    }
}

sealed class Generation : IEditorialGeneration, IEditorialSelectionIdentity
{
    public bool EmptySelection { get; set; }
    public bool FailSelection { get; set; }
    public bool InvalidSelection { get; set; }
    public bool BlockSelection { get; set; }
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public string ResponseText { get; set; } = "Synthetic validated answer.";
    private string? identity = "chatgpt:synthetic-model";
    private int identityReads;
    private int changeAt;
    private string? changedIdentity;
    public string? SelectionIdentity
    {
        get
        {
            if (++identityReads == changeAt) identity = changedIdentity;
            return identity;
        }
        set => identity = value;
    }
    public void ChangeIdentityOnRead(int offset, string value)
    {
        changeAt = identityReads + offset;
        changedIdentity = value;
    }
    public int SelectionCalls { get; private set; }
    public int AnswerCalls { get; private set; }
    public async Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken)
    {
        SelectionCalls++;
        if (BlockSelection)
        {
            Entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        if (FailSelection) throw new EditorialException(EditorialFailure.Provider);
        if (InvalidSelection) return new SelectionProposal(["unoffered"], Judgment.Unknown, Judgment.Unknown)
            { QuestionType = EditorialQuestionType.Determinate };
        if (EmptySelection) return new SelectionProposal([], Judgment.Unknown, Judgment.Unknown);
        return new SelectionProposal(["e1"], Judgment.False, Judgment.False) { QuestionType = EditorialQuestionType.Determinate };
    }
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request,
        CancellationToken cancellationToken)
    {
        AnswerCalls++;
        return Task.FromResult(new AnswerProposal(ResponseText, stage == EditorialStage.NullReading ? [] : ["e1"],
            Judgment.True, Judgment.False) { EvidenceState = stage == EditorialStage.NullReading ?
                EditorialEvidenceState.None : EditorialEvidenceState.Strong });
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
        return new(["e1"], Judgment.False, Judgment.False) { QuestionType = EditorialQuestionType.Determinate };
    }
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(new AnswerProposal("Synthetic validated answer.", ["e1"], Judgment.True, Judgment.False) { EvidenceState = EditorialEvidenceState.Strong });
}

sealed class IncrementalGeneration : IIncrementalEditorialGeneration, IEditorialSelectionIdentity
{
    public bool Reject { get; set; }
    private Action<string>? emit;
    public string? SelectionIdentity => "chatgpt:synthetic-model";
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Action<string> Emit => emit ?? throw new InvalidOperationException("No active incremental response.");
    public Task<SelectionProposal> SelectAsync(EditorialRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new SelectionProposal(["e1"], Judgment.False, Judgment.False) { QuestionType = EditorialQuestionType.Determinate });
    public Task<AnswerProposal> ComposeAsync(EditorialStage stage, EditorialRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(new AnswerProposal("Synthetic validated answer.", ["e1"], Judgment.True, Judgment.False) { EvidenceState = EditorialEvidenceState.Strong });
    public async Task<AnswerProposal> ComposeIncrementallyAsync(EditorialStage stage, EditorialRequest request,
        Action<string> onText, CancellationToken cancellationToken)
    {
        emit = onText;
        Entered.TrySetResult();
        await Release.Task.WaitAsync(cancellationToken);
        return new("A provisional editorial answer.", stage == EditorialStage.NullReading ? [] : [Reject ? "invalid" : "e1"], Judgment.True, Judgment.False)
        { EvidenceState = stage == EditorialStage.NullReading ? EditorialEvidenceState.None : EditorialEvidenceState.Strong };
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
        var selection = """{"handles":["e1"],"question_type":"determinate"}""";
        var pieces = ++calls == 1
            ? new[] { selection }
            : new[] { "{\"text\":\"Synthetic \\", "\"quoted\\\" \\uD83D", "\\uDE00 answer.\",\"citations\":[\"e1\"],\"evidence_state\":\"strong\"}" };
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
