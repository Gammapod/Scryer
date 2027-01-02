using Scryer.Desktop.View;
using Scryer;
using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

var references = typeof(SessionWindow).Assembly.GetReferencedAssemblies();
if (!references.Any(r => r.Name == "Scryer.Contracts") || references.Any(r => r.Name == "Scryer"))
    throw new Exception("View must reference the contract, not the engine.");
Console.WriteLine("CONTRACT frontend view excludes engine passed");

if (SessionWindow.ApplicationVersionHeading("1.2.3+build.42") != "SCRYER / 1.2.3+build.42" ||
    SessionWindow.ApplicationVersionHeading(null) != "SCRYER / VERSION UNAVAILABLE" ||
    SessionWindow.ApplicationVersionHeading("  ") != "SCRYER / VERSION UNAVAILABLE")
    throw new Exception("The header must use the full host-provided application version or an unavailable fallback.");
Console.WriteLine("CONTRACT application version heading passed");

var failureTurn = new EditorialTurnView(42, EditorialTurnStatus.Failed, [], []);
if (EditorialFailurePresentation.Message(failureTurn, EditorialCapabilityStatus.Available) !=
        "Turn failed. See State for details; you can try again when ready." ||
    EditorialFailurePresentation.Message(failureTurn, EditorialCapabilityStatus.RecoveryRequired) !=
        "Turn failed. Provider recovery is required; remain offline and seek independent review." ||
    EditorialFailurePresentation.Message(failureTurn with { Status = EditorialTurnStatus.Running },
        EditorialCapabilityStatus.Available) is not null ||
    EditorialFailurePresentation.Message(failureTurn with { Status = EditorialTurnStatus.Partial },
        EditorialCapabilityStatus.Available) is not null ||
    EditorialFailurePresentation.Message(failureTurn with { Status = EditorialTurnStatus.Partial,
        Stages = [new(EditorialTurnStage.Scry, EditorialTurnStageStatus.Failed, "provider_failure")] },
        EditorialCapabilityStatus.Available) is null)
    throw new Exception("Editorial failure feedback must distinguish failures, partial failures, recovery and running turns.");
Console.WriteLine("CONTRACT editorial failure feedback passed");

if (PanelMinimums.ScryerWidth(7, 18, 4, 18, 8) != 608 ||
    PanelMinimums.StateHeight(15, 15) < 5 * 15 + 15 ||
    PanelMinimums.InputHeight(15, 15) < 34 + 15 + 15)
    throw new Exception("Panel minimums must include the output width, five state lines and the input with busy message.");
Console.WriteLine("CONTRACT workspace panel minimum dimensions passed");

var graphNode = new EditorialResearchGraphNode(new EditorialResearchNodeId(Guid.NewGuid()),
    "Synthetic article", true, true, true, []);
if (ResearchGraphWindow.StateLabel(graphNode) != "cited, starting research, current offer" ||
    ResearchGraphWindow.StateLabel(graphNode with { Cited = false, StartingResearch = false, Suggested = false }) != "state unavailable")
    throw new Exception("Research graph must distinguish citations, opening research and current offers.");
Console.WriteLine("CONTRACT research graph state labels passed");

if (ResearchNodePresentation.SearchInquiry(graphNode.Title) != "Tell me about Synthetic article")
    throw new Exception("A graph node search must use the displayed article title as an ordinary inquiry.");
Console.WriteLine("CONTRACT research node inquiry presentation passed");

var ordinaryNode = graphNode with { Suggested = false };
if (!ResearchNodePresentation.ShowConnection(ordinaryNode, ordinaryNode) ||
    ResearchNodePresentation.ShowConnection(graphNode, ordinaryNode) ||
    ResearchNodePresentation.ShowConnection(ordinaryNode, graphNode) ||
    ResearchNodePresentation.ShowConnection(graphNode, graphNode))
    throw new Exception("Connections touching a current offer must be hidden even when it is cited or starting research.");
Console.WriteLine("CONTRACT research offer connection visibility passed");

if (!ResearchNodePresentation.IncludeInRecentFit(ordinaryNode with { CitationRecencyPackets = 0 }) ||
    !ResearchNodePresentation.IncludeInRecentFit(graphNode with { Cited = false, CitationRecencyPackets = null }) ||
    ResearchNodePresentation.IncludeInRecentFit(ordinaryNode with { CitationRecencyPackets = 1 }) ||
    ResearchNodePresentation.IncludeInRecentFit(ordinaryNode with { CitationRecencyPackets = null }) ||
    ResearchNodePresentation.IncludeInRecentFit(ordinaryNode with { Cited = false, CitationRecencyPackets = 0 }))
    throw new Exception("Recent fit must include latest-turn citations and current offers, not older or unknown-age citations.");
Console.WriteLine("CONTRACT recent research fit membership passed");

if (ResearchNodePresentation.RecencyStrength(0) <= ResearchNodePresentation.RecencyStrength(1) ||
    ResearchNodePresentation.RecencyStrength(1) <= ResearchNodePresentation.RecencyStrength(3) ||
    ResearchNodePresentation.RecencyStrength(3) <= ResearchNodePresentation.RecencyStrength(6) ||
    ResearchNodePresentation.RecencyStrength(6) <= 0 ||
    ResearchNodePresentation.RecencyStrength(6) >= 0.2 ||
    ResearchNodePresentation.RecencyLabel(null) != "Citation age unavailable" ||
    ResearchNodePresentation.RecencyLabel(0) != "Cited in the latest editorial turn" ||
    ResearchNodePresentation.RecencyLabel(2) != "Last cited 2 editorial turns ago")
    throw new Exception("Citation age must use bounded visible recency levels and identify unavailable ages.");
Console.WriteLine("CONTRACT research citation recency presentation passed");

// An incremental update must preserve retained article identities and keep
// distinct parallel links and same-title articles separate.
var graphIdA = new EditorialResearchNodeId(Guid.NewGuid());
var graphIdB = new EditorialResearchNodeId(Guid.NewGuid());
var graphIdC = new EditorialResearchNodeId(Guid.NewGuid());
var edgeId1 = new EditorialResearchEdgeId(Guid.NewGuid());
var edgeId2 = new EditorialResearchEdgeId(Guid.NewGuid());
var graphA = new EditorialResearchGraphNode(graphIdA, "Duplicate", true, false, false, []);
var graphB = new EditorialResearchGraphNode(graphIdB, "Duplicate", false, false, true, []);
var graphC = new EditorialResearchGraphNode(graphIdC, "Incoming", true, false, false, []);
var link1 = new EditorialResearchGraphEdge(edgeId1, graphIdA, graphIdB, "linked");
var link2 = new EditorialResearchGraphEdge(edgeId2, graphIdA, graphIdB, "linked");
var oldGraph = new EditorialResearchGraphSnapshot([graphA, graphB], [link1, link2], false);
var newGraph = new EditorialResearchGraphSnapshot([graphA, graphC],
    [link1 with { To = graphIdC }, new EditorialResearchGraphEdge(new(Guid.NewGuid()), graphIdC, graphIdC, "self")], false);
var changes = ResearchDiagramSnapshotDiff.Compare(oldGraph, newGraph);
if (!changes.RemoveNodes.SequenceEqual([graphIdB]) ||
    !changes.RemoveEdges.ToHashSet().SetEquals([edgeId1, edgeId2]) ||
    changes.AddNodes.Length != 1 || changes.AddNodes[0].Id != graphIdC ||
    changes.AddEdges.Length != 2 || changes.AddEdges[0].Id != edgeId1)
    throw new Exception("Graph diff must preserve retained IDs and distinguish removed, rewired and parallel edges.");
var anchorPositions = new Dictionary<EditorialResearchNodeId, ResearchDiagramSnapshotDiff.Position>
    { [graphIdA] = new(300, 250) };
var seed = ResearchDiagramSnapshotDiff.Seed(newGraph, [graphIdC], anchorPositions);
if (!seed.TryGetValue(graphIdC, out var incomingPosition) ||
    Math.Abs(incomingPosition.X - 300) > 200 || Math.Abs(incomingPosition.Y - 250) > 120)
    throw new Exception("Incoming graph nodes should initially appear near a retained connected neighbor.");
var invalidPositions = new Dictionary<EditorialResearchNodeId, ResearchDiagramSnapshotDiff.Position>
    { [graphIdA] = new(double.NaN, double.PositiveInfinity) };
var fallbackSeed = ResearchDiagramSnapshotDiff.Seed(newGraph, [graphIdC], invalidPositions)[graphIdC];
if (!double.IsFinite(fallbackSeed.X) || !double.IsFinite(fallbackSeed.Y))
    throw new Exception("Invalid retained coordinates must not block or poison incoming-node placement.");
Console.WriteLine("CONTRACT research graph identity diff and placement passed");

// Architectural invariant: the pure reconciliation plan classifies changes
// against rendered node data without treating action data as diagram motion.
var renderedNodes = oldGraph.Nodes.ToDictionary(n => n.Id);
ResearchDiagramSnapshotDiff.Plan MakePlan(EditorialResearchGraphSnapshot next, bool theme = false) =>
    ResearchDiagramSnapshotDiff.Reconcile(oldGraph, next, renderedNodes, theme);
var dataOnly = oldGraph with { Nodes = [graphA with {
    OfferIds = [new(Guid.NewGuid())],
    Citations = [new(7, EditorialResponseMode.Scry, 0)],
    ResolvedCitations = [new EditorialCitation("Synthetic", "Section") { ArticleId = graphIdA }]
}, graphB] };
var dataPlan = MakePlan(dataOnly);
if (dataPlan.TopologyChanged || dataPlan.SizeChanged || dataPlan.VisualChanged)
    throw new Exception("Action data alone must not interrupt diagram motion.");
var topologyPlan = MakePlan(newGraph);
if (!topologyPlan.TopologyChanged || !topologyPlan.VisualChanged ||
    !topologyPlan.Membership.RemoveEdges.SequenceEqual(changes.RemoveEdges))
    throw new Exception("Reconciliation must preserve membership diff and animate topology changes.");
var titlePlan = MakePlan(oldGraph with { Nodes = [graphA with { Title = "Longer" }, graphB] });
if (titlePlan.TopologyChanged || !titlePlan.SizeChanged || !titlePlan.VisualChanged)
    throw new Exception("A title change must trigger sizing and visual reconciliation.");
foreach (var altered in new[] {
    graphA with { StartingResearch = !graphA.StartingResearch },
    graphA with { Suggested = !graphA.Suggested },
    graphA with { Cited = !graphA.Cited },
    graphA with { CitationRecencyPackets = 2 }
})
{
    var plan = MakePlan(oldGraph with { Nodes = [altered, graphB] });
    if (plan.TopologyChanged || plan.SizeChanged || !plan.VisualChanged)
        throw new Exception("Node status changes should repaint without recomputing layout.");
}
var themePlan = MakePlan(oldGraph, true);
var reorderedPlan = MakePlan(oldGraph with { Nodes = [graphB, graphA], Truncated = true,
    Edges = [link2 with { Kind = "different" }, link1] });
if (!themePlan.VisualChanged || themePlan.TopologyChanged || themePlan.SizeChanged ||
    reorderedPlan.VisualChanged || reorderedPlan.TopologyChanged || reorderedPlan.SizeChanged)
    throw new Exception("Theme, ordering, truncation and edge labels have distinct diagram effects.");
var renderedDifferent = new Dictionary<EditorialResearchNodeId, EditorialResearchGraphNode>(renderedNodes)
    { [graphIdA] = graphA with { Title = "Prior rendered title" } };
if (!ResearchDiagramSnapshotDiff.Reconcile(oldGraph, oldGraph, renderedDifferent, false).SizeChanged)
    throw new Exception("Size comparisons must use actual rendered node data.");
var duplicateRejected = false;
try { MakePlan(oldGraph with { Nodes = [graphA, graphA] }); }
catch (ArgumentException) { duplicateRejected = true; }
if (!duplicateRejected) throw new Exception("Duplicate identities must not produce a reconciliation plan.");
Console.WriteLine("CONTRACT research diagram reconciliation plan passed");

// Architectural invariant: a superseded or cancelled layout must not
// publish or clear the ownership of a newer request, even if it finishes late.
var layoutRequests = new ResearchLayoutRequests();
var firstRequest = layoutRequests.Begin();
var secondRequest = layoutRequests.Begin();
if (!firstRequest.IsCancellationRequested || layoutRequests.IsCurrent(firstRequest) ||
    !layoutRequests.IsCurrent(secondRequest))
    throw new Exception("Starting a layout must supersede its predecessor.");
layoutRequests.Complete(firstRequest);
if (!layoutRequests.IsCurrent(secondRequest))
    throw new Exception("A late request must not clear the current layout request.");
layoutRequests.Cancel();
if (layoutRequests.IsCurrent(secondRequest))
    throw new Exception("A cancelled layout cannot publish success or failure.");
layoutRequests.Complete(secondRequest);
var retryRequest = layoutRequests.Begin();
if (!layoutRequests.IsCurrent(retryRequest))
    throw new Exception("A new layout request must be possible after cancellation.");
layoutRequests.Complete(retryRequest);
Console.WriteLine("CONTRACT research layout request ownership passed");

var forceIdA = new EditorialResearchNodeId(Guid.NewGuid());
var forceIdB = new EditorialResearchNodeId(Guid.NewGuid());
var forceNodes = new[]
{
    new ResearchGraphLayout.Node(forceIdA, 0, 0, 60, 40, true),
    new ResearchGraphLayout.Node(forceIdB, 500, 0, 60, 40, true)
};
var forceEdge = new ResearchGraphLayout.Edge(forceIdA, forceIdB);
var linkedPositions = ResearchGraphLayout.Calculate(forceNodes, [forceEdge]);
var reversedPositions = ResearchGraphLayout.Calculate(forceNodes.Reverse(),
    [forceEdge, forceEdge with { From = forceIdB, To = forceIdA },
     new ResearchGraphLayout.Edge(forceIdA, forceIdA)]);
var unlinkedPositions = ResearchGraphLayout.Calculate(forceNodes, []);
if (linkedPositions[forceIdA] != reversedPositions[forceIdA] ||
    linkedPositions[forceIdB] != reversedPositions[forceIdB] ||
    Math.Abs(linkedPositions[forceIdB].X - linkedPositions[forceIdA].X) >=
        Math.Abs(unlinkedPositions[forceIdB].X - unlinkedPositions[forceIdA].X) ||
    Math.Abs(linkedPositions[forceIdA].X + linkedPositions[forceIdB].X - 500) > 0.001)
    throw new Exception("Research targets must use graph connections, preserve retained center, and handle parallel/reversed/self edges deterministically.");
if (ResearchGraphLayout.Calculate([], []).Count != 0)
    throw new Exception("An empty research graph must produce no layout positions.");
var widerNodes = new[] { forceNodes[0] with { Width = 300 }, forceNodes[1] };
var widerPositions = ResearchGraphLayout.Calculate(widerNodes, [forceEdge]);
if (widerPositions[forceIdA] == linkedPositions[forceIdA] &&
    widerPositions[forceIdB] == linkedPositions[forceIdB])
    throw new Exception("Measured node dimensions must influence graph targets.");
var invalidForceNodes = new[] { forceNodes[0] with { X = double.NaN }, forceNodes[1] };
var rejectedInvalidLayout = false;
try { ResearchGraphLayout.Calculate(invalidForceNodes, [forceEdge]); }
catch (ArgumentException) { rejectedInvalidLayout = true; }
if (!rejectedInvalidLayout)
    throw new Exception("A non-finite layout input must not produce usable graph positions.");
using (var forceCancellation = new CancellationTokenSource())
{
    forceCancellation.Cancel();
    var cancelled = false;
    try { ResearchGraphLayout.Calculate(forceNodes, [forceEdge], forceCancellation.Token); }
    catch (OperationCanceledException) { cancelled = true; }
    if (!cancelled) throw new Exception("A cancelled research layout must not return targets.");
}
Console.WriteLine("CONTRACT research graph-aware layout passed");

// Live research inspection retains selection by identity and never revives an
// expired selection merely because an article later reappears.
var researchState = new ResearchViewState();
var researchNode = graphNode with { Title = "Same title" };
var researchOther = graphNode with { Id = new EditorialResearchNodeId(Guid.NewGuid()), Title = "Same title" };
var researchGraph = new EditorialResearchGraphSnapshot([researchNode, researchOther], [], false);
researchState.Apply(researchGraph);
researchState.Select(researchOther.Id);
researchState.Apply(researchGraph with { Nodes = [researchOther, researchNode] });
if (researchState.SelectedId != researchOther.Id || researchState.SelectionExpired)
    throw new Exception("Research selection must survive updates by identity, not title or position.");
researchState.Apply(researchGraph with { Nodes = [researchNode], Truncated = true });
if (researchState.SelectedId is not null || !researchState.SelectionExpired)
    throw new Exception("A missing selected node must explicitly expire.");
researchState.Apply(researchGraph);
if (researchState.SelectedId is not null || !researchState.SelectionExpired)
    throw new Exception("An expired selection must not silently return.");
researchState.Select(researchNode.Id);
researchState.MarkStale();
if (researchState.SelectedId != researchNode.Id || researchState.SelectionExpired || !researchState.Stale)
    throw new Exception("Research view must report stream failure without losing the visible selection.");
Console.WriteLine("CONTRACT research view selection and stale state passed");

// Feedback from an offer belongs to the uninterrupted selection that started it.
var feedbackState = new ResearchViewState();
feedbackState.Apply(researchGraph);
if (feedbackState.CaptureSelection() is not null)
    throw new Exception("Offer feedback cannot be associated with an absent selection.");
feedbackState.Select(researchNode.Id);
var originalSelection = feedbackState.CaptureSelection();
feedbackState.Apply(researchGraph with { Nodes = [researchOther, researchNode] });
if (!feedbackState.IsCurrentSelection(originalSelection))
    throw new Exception("A retained selection must accept its own delayed feedback.");
feedbackState.Select(researchOther.Id);
if (feedbackState.IsCurrentSelection(originalSelection))
    throw new Exception("Feedback must not appear under another selected echo.");
feedbackState.Select(researchNode.Id);
if (feedbackState.IsCurrentSelection(originalSelection))
    throw new Exception("Returning to an echo must not revive feedback from an earlier selection.");
var newSelection = feedbackState.CaptureSelection();
feedbackState.Apply(researchGraph with { Nodes = [researchOther] });
feedbackState.Apply(researchGraph);
feedbackState.Select(researchNode.Id);
if (feedbackState.IsCurrentSelection(newSelection))
    throw new Exception("An expired selection must not revive its delayed feedback.");
Console.WriteLine("CONTRACT research offer feedback selection ownership passed");

var detailId = new EditorialResearchNodeId(Guid.NewGuid());
var detailCitation = new EditorialCitation("Article — Section", "Section")
    { ArticleTitle = "Article", ArticleId = detailId };
var detailNode = new EditorialResearchGraphNode(detailId, "Article", true, false, false, [])
    { ResolvedCitations = [detailCitation], Citations = [new(5, EditorialResponseMode.Scry, 0)] };
var detailItems = ResearchCitationPresentation.Items(detailNode);
if (detailItems.Count != 1 || detailItems[0].Citation != detailCitation ||
    detailItems[0].Text != "Tell me more about Article: Section")
    throw new Exception("Research citations must use the host-resolved display items.");
// A node's legacy packet references are deliberately irrelevant: transcript
// turn IDs need not match them, and their existence must never invent a link.
var legacyOnlyNode = detailNode with { ResolvedCitations = [] };
if (ResearchCitationPresentation.Items(legacyOnlyNode).Count != 0)
    throw new Exception("Legacy packet references must not be joined to transcript turns.");
Console.WriteLine("CONTRACT research citations use host-resolved items passed");

// Same-title nodes retain distinct identities; even malformed host data must
// never create an action for a citation associated with another article.
var sameTitleId = new EditorialResearchNodeId(Guid.NewGuid());
var sameTitleCitation = detailCitation with { ArticleId = sameTitleId, SubsectionTitle = "Other" };
var sameTitleNode = detailNode with { Id = sameTitleId, ResolvedCitations = [sameTitleCitation] };
var mismatchedNode = detailNode with { ResolvedCitations = [sameTitleCitation] };
if (ResearchCitationPresentation.Items(sameTitleNode).Single().Citation != sameTitleCitation ||
    ResearchCitationPresentation.Items(mismatchedNode).Single().Citation is not null ||
    ResearchCitationPresentation.Items(mismatchedNode).Single().Text != "Citation unavailable." ||
    ResearchCitationPresentation.Items(detailNode with {
        ResolvedCitations = [detailCitation with { ArticleId = null }]
    }).Single().Text != "Citation unavailable.")
    throw new Exception("Graph details must preserve distinct same-title article identities and repeated occurrences.");
Console.WriteLine("CONTRACT research graph same-title citation identity passed");

var missingTitleItems = ResearchCitationPresentation.Items(detailNode with {
    ResolvedCitations = [detailCitation with { SubsectionTitle = null }]
});
if (missingTitleItems.Count != 1 || missingTitleItems[0].Citation is not null ||
    missingTitleItems[0].Text != detailCitation.Label)
    throw new Exception("A matching article with an incomplete citation title must stay non-actionable text.");
Console.WriteLine("CONTRACT incomplete research citation stays plain text passed");

var secondDetailCitation = detailCitation with { SubsectionTitle = "Culture", Label = "Article — Culture" };
var dedupeNode = detailNode with { ResolvedCitations = [
    detailCitation, secondDetailCitation, detailCitation, sameTitleCitation, sameTitleCitation
] };
var dedupeItems = ResearchCitationPresentation.Items(dedupeNode);
if (!dedupeItems.Select(item => item.Text).SequenceEqual([
        "Tell me more about Article: Section", "Tell me more about Article: Culture", "Citation unavailable."]) ||
    dedupeItems[0].Citation != detailCitation || dedupeItems[2].Citation is not null)
    throw new Exception("Recent citations must deduplicate identical inquiries across turns and stages without guessing unresolved references.");
Console.WriteLine("CONTRACT research citation inquiries deduplicated passed");

var detailsGraph = new EditorialResearchGraphSnapshot([detailNode], [], false);
var changedDetailsGraph = detailsGraph with { Nodes = [dedupeNode] };
if (ResearchView.SameGraph(detailsGraph, changedDetailsGraph) ||
    !ResearchView.SameGraph(detailsGraph, detailsGraph with { Nodes = [
        detailNode with { Citations = [new(999, EditorialResponseMode.Speculate, 3)] }
    ] }))
    throw new Exception("Graph refresh must observe resolved citation changes, not legacy packet references.");
Console.WriteLine("CONTRACT research resolved citation refresh passed");

if (EditorialExportPresentation.CanSave(false, false) ||
    EditorialExportPresentation.CanSave(true, true) ||
    !EditorialExportPresentation.CanSave(true, false) ||
    !EditorialExportPresentation.PacketScope.Contains("All retained turn packets") ||
    !EditorialExportPresentation.Disclosure.Contains("cloud-synchronized") ||
    !EditorialExportPresentation.Disclosure.Contains("never overwritten") ||
    !EditorialExportPresentation.Disclosure.Contains("questions, answers, excerpts, source identifiers and provider information") ||
    !EditorialExportPresentation.Disclosure.Contains("in-progress packet with null metrics") ||
    !EditorialExportPresentation.Disclosure.Contains("secrets") ||
    !EditorialExportPresentation.Disclosure.Contains("not a capture of exact wire") ||
    !EditorialExportPresentation.Disclosure.Contains("Direct and Adjacent graphs") ||
    !EditorialExportPresentation.Disclosure.Contains("derived metrics report are omitted") ||
    !EditorialExportPresentation.SupportsSnapshot(new EditorialExportSnapshot(3, [])) ||
    EditorialExportPresentation.SupportsSnapshot(new EditorialExportSnapshot(2, [])))
    throw new Exception("Export requires explicit scope and accurately discloses unavailable capture and save risks.");
Console.WriteLine("CONTRACT export scope and disclosure presentation passed");

var exportDirectory = Path.Combine(Path.GetTempPath(), "scryer-frontend-export-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(exportDirectory);
try
{
    var exportPath = Path.Combine(exportDirectory, "session.json");
    var packet = System.Text.Json.JsonSerializer.SerializeToElement(new { Question = "synthetic question", Metrics = (string?)null });
    var exportSnapshot = new EditorialExportSnapshot(3, [packet]);
    EditorialExportFile.SaveNew(exportPath, exportSnapshot);
    var saved = File.ReadAllText(exportPath);
    if (!saved.Contains("synthetic question") || !saved.Contains("\"Packets\""))
        throw new Exception("Synthetic packet must be included in the exported snapshot.");
    var rejected = false;
    try { EditorialExportFile.SaveNew(exportPath, exportSnapshot); }
    catch (IOException) { rejected = true; }
    if (!rejected || File.ReadAllText(exportPath) != saved)
        throw new Exception("Export must not replace an existing file.");
}
finally { Directory.Delete(exportDirectory, true); }
Console.WriteLine("CONTRACT synthetic packet export is create-only passed");

if (EditorialResponsePresentation.Label(EditorialResponseMode.Scry, EditorialTurnResponseStatus.Provisional) !=
        "[SCRY] · UNVALIDATED" ||
    EditorialResponsePresentation.Label(EditorialResponseMode.Apocrypha, EditorialTurnResponseStatus.Accepted) !=
        "[APOCRYPHA]" ||
    EditorialResponsePresentation.Label(EditorialResponseMode.Speculate, EditorialTurnResponseStatus.Interrupted) !=
        "[SPECULATE] · INTERRUPTED")
    throw new Exception("Editorial response lifecycle must be visible in the transcript.");
Console.WriteLine("CONTRACT editorial streaming statuses are presented distinctly passed");
if (EditorialResponsePresentation.TranscriptLabel(HandoffResponseId.Speculation, InquiryResponseStatus.Accepted, false) != "[SPECULATE]" ||
    EditorialResponsePresentation.TranscriptLabel(HandoffResponseId.Scry, InquiryResponseStatus.Provisional, false) != "[SCRY] · UNVALIDATED" ||
    EditorialResponsePresentation.TranscriptLabel(HandoffResponseId.Scry, InquiryResponseStatus.Rejected, true) != "[SCRY] · REJECTED")
    throw new Exception("Historical and live responses must use consistent labels and expose non-final status.");
var editorialTurn = new EditorialTurnView(42, EditorialTurnStatus.Completed, [],
    [new(EditorialResponseMode.Scry, "answer", [], EditorialTurnResponseStatus.Accepted)]);
if (!EditorialResponsePresentation.RepresentedByProjection(
        new InquiryLine(42, HandoffResponseId.Scry, "answer"), editorialTurn) ||
    EditorialResponsePresentation.RepresentedByProjection(
        new InquiryLine(41, HandoffResponseId.Scry, "older"), editorialTurn) ||
    EditorialResponsePresentation.RepresentedByProjection(
        new InquiryLine(42, HandoffResponseId.Scry, "error", IsError: true), editorialTurn) ||
    EditorialResponsePresentation.RepresentedByProjection(
        new InquiryLine(42, HandoffResponseId.Oracle, "other"), editorialTurn))
    throw new Exception("Only the accepted response represented by the current projection is suppressed.");
Console.WriteLine("CONTRACT editorial current response is displayed once passed");

// STATIC-OPENING-PRESENTATION: opening copy uses ordinary response styling
// both in the current projection and when retained as transcript history.
var openingTurn = editorialTurn with { Turn = 0, IsStaticOpening = true };
var openingLine = new InquiryLine(0, HandoffResponseId.Scry, "opening") { IsStaticOpening = true };
if (!openingTurn.IsStaticOpening || !openingLine.IsStaticOpening ||
    EditorialResponsePresentation.Label(openingTurn.Responses[0].Mode, openingTurn.Responses[0].Status) != "[SCRY]" ||
    EditorialResponsePresentation.TranscriptLabel(openingLine.ResponseId!.Value, openingLine.Status, openingLine.IsError) != "[SCRY]" ||
    !EditorialResponsePresentation.RepresentedByProjection(openingLine, openingTurn) ||
    EditorialResponsePresentation.RepresentedByProjection(openingLine, editorialTurn) ||
    EditorialResponsePresentation.TranscriptLabel(HandoffResponseId.Scry, InquiryResponseStatus.Accepted, false) != "[SCRY]")
    throw new Exception("The static opening must display like an ordinary response in projection and history.");
Console.WriteLine("CONTRACT static opening uses ordinary response presentation passed");

// NULL-READING-PRESENTATION: origin, never response text, controls the label;
// response lifecycle suffixes and the ordinary static opening remain visible.
var nullResponse = new EditorialTurnResponse(EditorialResponseMode.Scry, "arbitrary text", [])
    { Origin = EditorialResponseOrigin.NullReading };
var nullLine = new InquiryLine(42, HandoffResponseId.Scry, "different text")
    { EditorialOrigin = EditorialResponseOrigin.NullReading };
if (EditorialResponsePresentation.Label(nullResponse.Mode, nullResponse.Status, nullResponse.Origin) != "[NULL READING]" ||
    EditorialResponsePresentation.TranscriptLabel(nullLine.ResponseId!.Value, nullLine.Status, nullLine.IsError, nullLine.EditorialOrigin) != "[NULL READING]" ||
    EditorialResponsePresentation.Label(nullResponse.Mode, EditorialTurnResponseStatus.Interrupted, nullResponse.Origin) != "[NULL READING] · INTERRUPTED" ||
    EditorialResponsePresentation.TranscriptLabel(HandoffResponseId.Scry, InquiryResponseStatus.Provisional, false, EditorialResponseOrigin.NullReading) != "[NULL READING] · UNVALIDATED" ||
    EditorialResponsePresentation.Label(EditorialResponseMode.Scry, EditorialTurnResponseStatus.Accepted, EditorialResponseOrigin.StaticOpening) != "[SCRY]" ||
    EditorialResponsePresentation.TranscriptLabel(HandoffResponseId.Scry, InquiryResponseStatus.Accepted, false, EditorialResponseOrigin.StaticOpening) != "[SCRY]" ||
    EditorialResponsePresentation.Label(EditorialResponseMode.Scry, EditorialTurnResponseStatus.Accepted, EditorialResponseOrigin.Unknown) != "[SCRY]" ||
    EditorialResponsePresentation.Label(EditorialResponseMode.Scry, EditorialTurnResponseStatus.Accepted, EditorialResponseOrigin.Generated) != "[SCRY]" ||
    EditorialResponsePresentation.TranscriptLabel(HandoffResponseId.Scry, InquiryResponseStatus.Accepted, false, null) != "[SCRY]")
    throw new Exception("Only explicit Null Reading origin changes response labels; lifecycle and other origins remain distinct.");
var nullTurn = editorialTurn with { Responses = [nullResponse] };
if (!EditorialResponsePresentation.RepresentedByProjection(nullLine, nullTurn) ||
    EditorialResponsePresentation.RepresentedByProjection(nullLine, nullTurn with { Turn = 43 }))
    throw new Exception("A Null Reading appears once in its current projection and remains in earlier history.");
Console.WriteLine("CONTRACT Null Reading origin is presented in current and historical responses passed");

// EDITORIAL-DESKTOP-SESSION: current stage failures expose a safe explanation,
// while unrecognized data is never echoed into the player-facing state.
var runningStage = new EditorialTurnStageOutcome(EditorialTurnStage.NullReading, EditorialTurnStageStatus.Running, "");
var failedStage = runningStage with { Status = EditorialTurnStageStatus.Failed, Reason = "provider_failure" };
if (SessionWindow.StageLine(runningStage) != "NULLREADING..." ||
    SessionWindow.StageLine(failedStage) != "NULLREADING...Failed — Provider request failed." ||
    SessionWindow.StageLine(failedStage with { Reason = "invalid_proposal" }) !=
        "NULLREADING...Failed — Response or request validation failed." ||
    SessionWindow.StageLine(failedStage with { Reason = "private unexpected detail" }) !=
        "NULLREADING...Failed — Reason unavailable." ||
    SessionWindow.StageLine(failedStage with { Reason = "" }) !=
        "NULLREADING...Failed — Reason unavailable.")
    throw new Exception("Stage failure must replace running status with a safe explanation, without echoing unknown data.");
Console.WriteLine("CONTRACT editorial stage failure explanation passed");
if (SessionWindow.ShowTerminalBusy(InquiryActivity.Ready, false) ||
    !SessionWindow.ShowTerminalBusy(InquiryActivity.EditorialTurn, false) ||
    !SessionWindow.ShowTerminalBusy(InquiryActivity.Searching, false) ||
    SessionWindow.ShowTerminalBusy(InquiryActivity.EditorialTurn, true))
    throw new Exception("The terminal busy indicator must follow observed activity and disappear if the stream fails.");
Console.WriteLine("CONTRACT terminal busy indicator follows session activity passed");

// EDITORIAL-DESKTOP-SESSION: validated display labels remain read-only and
// historical citations are not duplicated by the current response projection.
var citedTurn = editorialTurn with
{
    Responses = [new(EditorialResponseMode.Scry, "answer", ["Source A", "Source B # Section"])],
    OracleTopics = ["Topic A", "Topic B"]
};
var historicalCitation = new InquiryLine(41, HandoffResponseId.Scry, "older") { Citations = ["Older source"] };
var projectedCitation = new InquiryLine(42, HandoffResponseId.Scry, "answer") { Citations = ["Source A"] };
if (EditorialResponsePresentation.TranscriptCitations(historicalCitation, citedTurn) != "Citations: Older source" ||
    EditorialResponsePresentation.TranscriptCitations(projectedCitation, citedTurn) is not null ||
    EditorialResponsePresentation.TranscriptCitations(historicalCitation with { Status = InquiryResponseStatus.Provisional }, citedTurn) is not null ||
    EditorialResponsePresentation.TranscriptCitations(historicalCitation with { IsError = true }, citedTurn) is not null ||
    EditorialResponsePresentation.ResponseCitations(citedTurn.Responses[0]) != "Citations: Source A, Source B # Section" ||
    EditorialResponsePresentation.ResponseCitations(citedTurn.Responses[0] with { Status = EditorialTurnResponseStatus.Interrupted }) is not null ||
    EditorialResponsePresentation.ResponseCitations(citedTurn.Responses[0] with { Status = EditorialTurnResponseStatus.Provisional }) is not null ||
    EditorialResponsePresentation.ResponseCitations(citedTurn.Responses[0] with { Citations = [] }) is not null)
    throw new Exception("Only accepted citations should display, once, with their originating response.");
Console.WriteLine("CONTRACT editorial citations preserve accepted history and projection identity passed");

var firstOffer = new EditorialOffer(new EditorialOfferId(Guid.NewGuid()), "Example topic") { Inquiry = "Tell me about Example topic" };
var duplicateOffer = new EditorialOffer(new EditorialOfferId(Guid.NewGuid()), "Example topic") { Inquiry = "Tell me about Example topic" };
var activatedOffers = new List<EditorialOfferId>();
Task ActivateOffer(EditorialOfferId id) { activatedOffers.Add(id); return Task.CompletedTask; }
var oracleLink = EditorialResponsePresentation.OracleLink(firstOffer, 1, InterfaceThemes.Player[0], true, ActivateOffer);
var secondLink = EditorialResponsePresentation.OracleLink(duplicateOffer, 2, InterfaceThemes.Player[0], true, ActivateOffer);
var unavailableLink = EditorialResponsePresentation.OracleLink(firstOffer, 1, InterfaceThemes.Player[0], false, ActivateOffer);
oracleLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
secondLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
if (oracleLink.Content is not TextBlock { Text: "1. Example topic", TextDecorations: not null } ||
    secondLink.Content is not TextBlock { Text: "2. Example topic" } ||
    !oracleLink.IsEnabled || unavailableLink.IsEnabled || unavailableLink.Opacity >= oracleLink.Opacity ||
    ToolTip.GetTip(oracleLink) is not ToolTip { Content: TextBlock { Text: "Ask: Tell me about Example topic" } } ||
    !activatedOffers.SequenceEqual([firstOffer.Id, duplicateOffer.Id]) ||
    EditorialResponsePresentation.OracleOfferMessage(EditorialTurnSubmissionStatus.StaleOffer) !=
        "This offer is no longer available." ||
    !EditorialResponsePresentation.OracleOffersEnabled(false, false, InquiryActivity.Ready, EditorialCapabilityStatus.Available) ||
    EditorialResponsePresentation.OracleOffersEnabled(true, false, InquiryActivity.Ready, EditorialCapabilityStatus.Available) ||
    EditorialResponsePresentation.OracleOffersEnabled(false, true, InquiryActivity.Ready, EditorialCapabilityStatus.Available) ||
    EditorialResponsePresentation.OracleOffersEnabled(false, false, InquiryActivity.Searching, EditorialCapabilityStatus.Available) ||
    EditorialResponsePresentation.OracleOffersEnabled(false, false, null, EditorialCapabilityStatus.Available) ||
    EditorialResponsePresentation.OracleOffersEnabled(false, false, InquiryActivity.Ready, EditorialCapabilityStatus.Unavailable) ||
    EditorialResponsePresentation.OracleOffersEnabled(false, false, InquiryActivity.Ready, EditorialCapabilityStatus.RecoveryRequired))
    throw new Exception("Oracle offers must use enabled/disabled keyboard-activatable link controls.");
Console.WriteLine("CONTRACT Oracle links preserve offer identity and disabled state passed");

var citationQueries = new List<string>();
var citationLink = EditorialResponsePresentation.CitationLink(
    new EditorialCitation("Example article — Example section", "Example section") { ArticleTitle = "Example article" },
    "Example section", InterfaceThemes.Player[0], true,
    query => { citationQueries.Add(query); return Task.CompletedTask; });
citationLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
if (citationLink.Content is not TextBlock { Text: "[Example section]" } ||
    ToolTip.GetTip(citationLink) is not ToolTip { Content: TextBlock { Text: "Ask: Tell me more about Example article: Example section" } } ||
    !citationQueries.SequenceEqual(["Tell me more about Example article: Example section"]))
    throw new Exception("Citation inquiry and hint must use both article and subsection.");
var amberLink = EditorialResponsePresentation.CitationLink(
    new EditorialCitation("Article — Section", "Section") { ArticleTitle = "Article" }, "Section", InterfaceThemes.Player[1], true,
    _ => Task.CompletedTask);
if (ToolTip.GetTip(amberLink) is not ToolTip amberTip ||
    amberTip.Background != InterfaceThemes.Player[1].Terminal ||
    amberTip.BorderBrush != InterfaceThemes.Player[1].Accent ||
    amberTip.Content is not TextBlock amberText || amberText.FontFamily != InterfaceThemes.Player[1].Font)
    throw new Exception("Inquiry hints must use the selected player theme.");
Console.WriteLine("CONTRACT citation link inquiry matches its hint passed");

var openingQueries = new List<string>();
var openingCitation = new EditorialCitation("Aethernet", "Aethernet")
    { ArticleTitle = "Aethernet", ArticleId = graphNode.Id };
var openingLink = EditorialResponsePresentation.CitationLink(openingCitation, "Aethernet",
    InterfaceThemes.Player[0], true, query => { openingQueries.Add(query); return Task.CompletedTask; });
openingLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
var openingItems = ResearchCitationPresentation.Items(graphNode with { ResolvedCitations = [openingCitation] });
if (ToolTip.GetTip(openingLink) is not ToolTip { Content: TextBlock { Text: "Ask: Tell me about Aethernet" } } ||
    !openingQueries.SequenceEqual(["Tell me about Aethernet"]) ||
    openingItems.Count != 1 || openingItems[0].Text != "Tell me about Aethernet" ||
    EditorialResponsePresentation.CitationInquiry(new EditorialCitation("Missing", null) { ArticleTitle = "Missing" }) is not null)
    throw new Exception("Matching article and subsection titles must use the article inquiry in transcript and research.");
Console.WriteLine("CONTRACT article-level citation inquiry passed");

var researchQueries = new List<string>();
var researchCitation = new EditorialCitation("Article — Section", "Section") { ArticleTitle = "Article" };
var researchInquiry = EditorialResponsePresentation.CitationInquiry(researchCitation)!;
var researchCitationLink = EditorialResponsePresentation.CitationLink(researchCitation, researchInquiry,
    InterfaceThemes.Player[0], true, query => { researchQueries.Add(query); return Task.CompletedTask; },
    bracketDisplay: false);
var researchOffers = new List<EditorialOfferId>();
var researchOfferLink = EditorialResponsePresentation.OracleLink(firstOffer, 1, InterfaceThemes.Player[0], true,
    id => { researchOffers.Add(id); return Task.CompletedTask; }, showInquiry: true);
researchCitationLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
researchOfferLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
if (researchCitationLink.Content is not TextBlock { Text: "Tell me more about Article: Section" } ||
    researchOfferLink.Content is not TextBlock { Text: "Tell me about Example topic" } ||
    !researchQueries.SequenceEqual(["Tell me more about Article: Section"]) ||
    !researchOffers.SequenceEqual([firstOffer.Id]))
    throw new Exception("Research links must show their exact inquiry and retain existing submission identities.");
Console.WriteLine("CONTRACT research links show exact inquiries passed");

// Group by identity, never title; missing identity remains separate.
var articleA = new EditorialResearchNodeId(Guid.NewGuid());
var otherArticleA = new EditorialResearchNodeId(Guid.NewGuid());
var articleB = new EditorialResearchNodeId(Guid.NewGuid());
var grouped = EditorialResponsePresentation.CitationGroups([
    new("A — Overview", "Overview") { ArticleTitle = "A", ArticleId = articleA },
    new("B — Overview", "Overview") { ArticleTitle = "B", ArticleId = articleB },
    new("A — More", "More") { ArticleTitle = "A", ArticleId = articleA },
    new("A — Other", "Other") { ArticleTitle = "A", ArticleId = otherArticleA },
    new("A — Unknown", "Unknown") { ArticleTitle = "A" },
    new("A — Unknown again", "Unknown again") { ArticleTitle = "A" },
    new("Source unavailable", null),
    new("legacy label", "Topic")
]);
if (grouped.Count != 7 || grouped[0].ArticleTitle != "A" ||
    !grouped[0].Citations.Select(c => c.SubsectionTitle).SequenceEqual(["Overview", "More"]) ||
    grouped[1].ArticleTitle != "B" || grouped[2].ArticleTitle != "A" ||
    grouped[2].Citations.Count != 1 || grouped[3].Citations.Count != 1 ||
    grouped[4].Citations.Count != 1 || grouped[5].ArticleTitle is not null ||
    grouped[6].ArticleTitle is not null ||
    EditorialResponsePresentation.CitationInquiry(new EditorialCitation("legacy label", "Topic")) is not null)
    throw new Exception("Group citations by article identity; keep unknown identities separate.");
Console.WriteLine("CONTRACT citations grouped by article identity passed");

var reveal = new TerminalReveal();
reveal.Update("A😀bc", false);
reveal.Advance();
if (reveal.Text != "A") throw new Exception("Streaming should begin promptly.");
reveal.Advance();
if (reveal.Text != "A😀") throw new Exception("Reveal must preserve text elements.");
reveal.Update("A😀bc more", false);
if (reveal.Text != "A😀") throw new Exception("Cumulative updates must not restart the reveal.");
reveal.Update("corrected", false);
if (reveal.Text != "corrected") throw new Exception("Corrections must replace stale text immediately.");
reveal.Update("final", true);
if (reveal.Text != "final" || reveal.Pending) throw new Exception("Final results must not wait for animation.");
var attached = new TerminalReveal();
attached.Update("already in progress", true);
if (attached.Pending || attached.Text != "already in progress")
    throw new Exception("An attaching view must display its initial snapshot immediately.");
var burst = new TerminalReveal();
burst.Update(new string('x', 400), false);
var fastInterval = burst.Interval;
burst.Advance();
if (burst.Text.Length != 1 || fastInterval >= reveal.Interval)
    throw new Exception("Large streaming bursts must reveal one text element per tick at an adaptive faster interval.");
while (burst.Pending) burst.Advance();
if (burst.Text.Length != 400 || burst.Interval <= fastInterval)
    throw new Exception("The reveal must drain the backlog and slow as it catches up.");
var interrupted = new TerminalReveal();
interrupted.Update("partial draft", false);
interrupted.Advance();
interrupted.Update("partial draft", true);
if (interrupted.Text != "partial draft" || interrupted.Pending)
    throw new Exception("Interrupted output must immediately display the authoritative snapshot.");
Console.WriteLine("CONTRACT terminal reveal preserves snapshot replacement passed");

var scryTyping = new TerminalReveal();
var speculateTyping = new TerminalReveal();
scryTyping.Update("abcdef", false);
scryTyping.Advance();
scryTyping.Accept("abcdefghi", false);
speculateTyping.Update("later", false);
TerminalReveal[] orderedTyping = [scryTyping, speculateTyping];
var projectionOrder = new[] { EditorialResponseMode.Speculate, EditorialResponseMode.Scry, EditorialResponseMode.Apocrypha }
    .OrderBy(EditorialResponsePresentation.RevealOrder).ToArray();
if (!projectionOrder.SequenceEqual([EditorialResponseMode.Scry, EditorialResponseMode.Apocrypha, EditorialResponseMode.Speculate]))
    throw new Exception("Projection reordering must not invert response-stage presentation or typing.");
if (scryTyping.Text != "a" || TerminalReveal.NextPendingIndex(orderedTyping) != 0)
    throw new Exception("Matching acceptance must continue the Scry reveal before later stages.");
while (scryTyping.Pending) scryTyping.Advance();
if (TerminalReveal.NextPendingIndex(orderedTyping) != 1 || speculateTyping.Text != "")
    throw new Exception("Later responses must wait for earlier response text.");
speculateTyping.Accept("later accepted", false);
if (speculateTyping.Text != "" || !speculateTyping.Pending)
    throw new Exception("Matching acceptance must not bypass a queued response.");
speculateTyping.Update("rejected fragment", true);
if (speculateTyping.Text != "rejected fragment" || speculateTyping.Pending ||
    TerminalReveal.NextPendingIndex(orderedTyping) != -1)
    throw new Exception("Interrupted response must replace its queued draft immediately.");
var correctedAcceptance = new TerminalReveal();
correctedAcceptance.Update("old draft", false);
correctedAcceptance.Advance();
correctedAcceptance.Accept("new final", false);
if (correctedAcceptance.Text != "new final" || correctedAcceptance.Pending)
    throw new Exception("A mismatched accepted final must immediately replace even unseen draft text.");
var bufferedAcceptance = new TerminalReveal();
bufferedAcceptance.Accept("buffered answer", false);
if (!bufferedAcceptance.Pending || bufferedAcceptance.Text != "")
    throw new Exception("A newly buffered accepted response should join the ordered reveal.");
var oversizedReveal = new TerminalReveal();
oversizedReveal.Update(new string('x', 2000), false);
for (var tick = 0; tick < 1200; tick++) oversizedReveal.Advance();
if (oversizedReveal.Pending || oversizedReveal.Text.Length != 2000)
    throw new Exception("Oversized output must not hold the reveal queue indefinitely.");
var staleReveal = new TerminalReveal();
staleReveal.Update("last observed draft", false);
staleReveal.Complete();
if (staleReveal.Pending || staleReveal.Text != "last observed draft")
    throw new Exception("A stopped subscription must show its last observed snapshot, not strand the animation.");
Console.WriteLine("CONTRACT ordered editorial reveal and authoritative replacement passed");

// Prompt history preserves the unfinished draft when moving back down.
var history = new TerminalPromptHistory();
history.Add("first");
history.Add("second");
if (history.Previous("draft") != "second" || history.Previous("second") != "first" ||
    history.Previous("first") != "first" || history.Next() != "second" ||
    history.Next() != "draft" || history.Next() != "draft")
    throw new Exception("Prompt history must navigate previous prompts and restore the draft.");
Console.WriteLine("CONTRACT terminal prompt history preserves draft passed");

var snapshot = new InquirySnapshot(1, InquiryActivity.Ready, ImmutableList.Create(
    new InquiryLine(1, HandoffResponseId.Record, "first") { RecordSelection = new(10, 1) },
    new InquiryLine(2, HandoffResponseId.Record, "second") { RecordSelection = new(11, 1) },
    new InquiryLine(3, HandoffResponseId.Record, "error", IsError: true) { RecordSelection = new(10, 2) },
    new InquiryLine(4, HandoffResponseId.Record, "draft", Status: InquiryResponseStatus.Provisional) { RecordSelection = new(10, 3) }
), []);
var links = OpenedRecordLinks.FromSnapshot(snapshot);
if (links.Count != 2 || links[new(10, 1)] != "first" || links[new(11, 1)] != "second")
    throw new Exception("Only accepted records should map to their exact originating rows.");
Console.WriteLine("CONTRACT opened record links preserve origin passed");

if (InterfaceThemes.Player.Length < 2 ||
    InterfaceThemes.Player.Select(t => t.Name).Distinct().Count() != InterfaceThemes.Player.Length ||
    InterfaceThemes.Player.Any(t => t.Background.ToString() == InterfaceThemes.DebugBackground.ToString()))
    throw new Exception("Player themes must remain distinct from the debug palette.");
Console.WriteLine("CONTRACT player and debug theme sets passed");

var offline = new ProviderCapabilitiesSnapshot([], null);
if (ProviderMenuPresentation.OfflineWarning(offline) != "Warning: Scryer offline. Configure provider settings first." ||
    ProviderMenuPresentation.OfflineWarning(new ProviderCapabilitiesSnapshot([], new("openrouter", "model"))) is not null ||
    ProviderMenuPresentation.OfflineWarning(offline with { RecoveryRequired = true }) !=
        "Warning: Provider recovery required. Remain offline and seek independent review." ||
    ProviderMenuPresentation.OfflineWarningWithoutSettings(EditorialCapabilityStatus.Unavailable) !=
        "Warning: Editorial inquiries unavailable. Provider settings are unavailable in this session." ||
    ProviderMenuPresentation.OfflineWarningWithoutSettings(EditorialCapabilityStatus.Available) is not null ||
    ProviderMenuPresentation.OfflineWarningWithoutSettings(null) != "Warning: Provider status unavailable.")
    throw new Exception("Provider header must distinguish offline, active and recovery-required status.");
var discoveryDisclosure = new ModelDiscoveryDisclosure("chatgpt", "OpenAI", ["credential", "network address"],
    true, true, true, true);
if (ProviderMenuPresentation.DiscoveryPrompt(discoveryDisclosure) !=
        "Authorize Scryer to contact OpenAI using your ChatGPT credentials to find available models? This does not activate a provider." ||
    !ProviderMenuPresentation.DiscoveryPrompt(discoveryDisclosure with { Provider = "openrouter", Recipient = "OpenRouter" })
        .Contains("contact OpenRouter using your OpenRouter credentials"))
    throw new Exception("Discovery prompts must identify the recipient and credentials without repeating disclosure details.");
if (ProviderMenuPresentation.OverviewState(null, false, false) != "Unavailable" ||
    ProviderMenuPresentation.OverviewState(null, true, false) != "Active" ||
    ProviderMenuPresentation.OverviewState(null, false, true) != "Recovery required")
    throw new Exception("Provider overview must distinguish unavailable, active and recovery states.");
var chat = new ProviderCapabilitiesSnapshot([], new("chatgpt", "example"));
var router = new ProviderCapabilitiesSnapshot([], new("openrouter", "example"));
var other = new ProviderCapabilitiesSnapshot([], new("other", "example"));
if (ProviderMenuPresentation.ActiveName(offline) != "Offline" ||
    ProviderMenuPresentation.ActiveName(chat) != "ChatGPT" ||
    ProviderMenuPresentation.ActiveName(router) != "OpenRouter" ||
    ProviderMenuPresentation.ActiveName(other) != "other")
    throw new Exception("Provider label must reflect the host's active selection, including unknown providers.");
Console.WriteLine("CONTRACT provider label reflects active selection passed");

var capability = new ProviderCapability("chatgpt", ProviderPlatformSupport.Supported, false, null,
    ModelDiscoverySupport.Unavailable, true, false, false, true)
{
    HasLocalCredential = true, SupportsConnection = true, SupportsSavedModelChange = true
};
if (ProviderMenuPresentation.AccountState(capability, false) != "Credentials saved; no model selected" ||
    !ProviderMenuPresentation.CanRemove(capability, false) ||
    !ProviderMenuPresentation.CanChooseModel(capability, false) ||
    ProviderMenuPresentation.CanConnect(capability, false))
    throw new Exception("Credential-only accounts must permit model selection and removal, not another connection.");
if (ProviderMenuPresentation.CanRemove(capability, true) ||
    ProviderMenuPresentation.CanChooseModel(capability, true) ||
    ProviderMenuPresentation.CanConnect(capability with { HasLocalCredential = false }, true))
    throw new Exception("Recovery must block credential and model changes.");
if (ProviderMenuPresentation.AccountState(capability, true) != "Recovery required; account status unavailable")
    throw new Exception("Recovery must not imply that suppressed credentials were removed.");
var recoverableSaved = capability with { SavedConfiguration = new("chatgpt", "example"), SupportsSavedSwitch = true, ConnectionRecoveryRequired = true };
var switchableSaved = recoverableSaved with { ConnectionRecoveryRequired = false };
if (ProviderMenuPresentation.CanSwitch(recoverableSaved, false) ||
    !ProviderMenuPresentation.CanSwitch(switchableSaved, false) ||
    ProviderMenuPresentation.CanSwitch(switchableSaved, true) ||
    ProviderMenuPresentation.CanSwitch(switchableSaved with { SavedConfiguration = null }, false) ||
    ProviderMenuPresentation.CanSwitch(switchableSaved with { SupportsSavedSwitch = false }, false))
    throw new Exception("Saved switching must require an available host capability and configuration, without recovery.");
var switchedProviders = new List<string>();
var switchAction = ProviderMenuPresentation.SavedSwitchAction(switchableSaved,
    provider => { switchedProviders.Add(provider); return Task.CompletedTask; });
await switchAction();
if (!switchedProviders.SequenceEqual(["chatgpt"]))
    throw new Exception("The overview switch must pass the exact host-issued provider identifier, not its display name.");
Console.WriteLine("CONTRACT credential-only and recovery presentation passed");

// A host can advertise only OpenRouter or include ChatGPT as unsupported.
var openRouterOnly = new ProviderCapabilitiesSnapshot(
    [new ProviderCapability("OpenRouter", ProviderPlatformSupport.Supported, false, null,
        ModelDiscoverySupport.Available, true, true, false, true)
    { SupportsConnection = true, SupportsSavedModelChange = true }], null);
var openRouter = openRouterOnly.Providers.Single();
var unsupportedChat = capability with { PlatformSupport = ProviderPlatformSupport.Unsupported };
var unknownChat = capability with { PlatformSupport = ProviderPlatformSupport.Unknown };
if (ProviderMenuPresentation.ActiveName(openRouterOnly) != "Offline" ||
    ProviderMenuPresentation.PlatformState(openRouter) is not null ||
    !ProviderMenuPresentation.CanConnect(openRouter, false) ||
    ProviderMenuPresentation.CanChooseModel(openRouter, false) ||
    ProviderMenuPresentation.PlatformState(unsupportedChat) != "This provider is not supported on this platform." ||
    ProviderMenuPresentation.PlatformState(unknownChat) != "Platform support for this provider is unknown; settings actions are unavailable." ||
    ProviderMenuPresentation.CanChooseModel(unsupportedChat, false) ||
    ProviderMenuPresentation.CanRemove(unsupportedChat, false) ||
    ProviderMenuPresentation.CanChooseModel(unknownChat, false) ||
    ProviderMenuPresentation.CanRemove(unknownChat, false) ||
    ProviderMenuPresentation.CanConnect(unknownChat with { HasLocalCredential = false }, false))
    throw new Exception("OpenRouter-only and unsupported or unknown platform states must remain distinct and capability-gated.");
Console.WriteLine("CONTRACT OpenRouter-only provider platform presentation passed");

var metrics = new EditorialMetricsSnapshot(true, 10,
    [new(7, 123.5,
        [new(EditorialTurnStage.Augury, EditorialTurnStageStatus.Failed, 1, 99, null),
         new(EditorialTurnStage.Scry, EditorialTurnStageStatus.Skipped, null, null, null)],
        [new(1, EditorialTurnStage.Augury, EditorialTurnStageStatus.Failed, 2, 80,
            "example", "model/example", 42, null, 0, null, null)])],
    new(1, 123.5, 123.5, 123.5), null);
var usageCalls = new[]
{
    new EditorialMetricCall(1, EditorialTurnStage.Scry, EditorialTurnStageStatus.Succeeded, 0, 1, null, null, 100, 20, null, 10, null),
    new EditorialMetricCall(2, EditorialTurnStage.Augury, EditorialTurnStageStatus.Succeeded, 0, 1, null, null, 200, null, null, null, null)
};
var usageMetrics = metrics with { RecentTurns = [
    new EditorialMetricTurn(1, 1, [], [usageCalls[0]]),
    new EditorialMetricTurn(2, 1, [], [.. usageCalls]),
    new EditorialMetricTurn(3, 1, [], []) { Completion = EditorialMetricTurnCompletion.Interrupted }
] };
var usageSummary = ProviderUsagePresentation.Summarize(usageMetrics);
if (usageSummary.EndedTurns != 3 || usageSummary.InputTurns != 2 || usageSummary.AverageInput != 200 ||
    usageSummary.OutputTurns != 1 || usageSummary.AverageOutput != 20 ||
    ProviderUsagePresentation.Summarize(usageMetrics with { Enabled = false }).AverageInput is not null)
    throw new Exception("Observed usage must average only complete measured turns, with independent input and output coverage.");
Console.WriteLine("CONTRACT provider recent usage coverage passed");
var pricedModel = new DiscoveredModel("synthetic/paid", null)
    { Pricing = new ModelPricing(0.3m, 1.2m, ModelPriceClassification.Variable, true) };
var zeroModel = new DiscoveredModel("synthetic/zero", null)
    { Pricing = new ModelPricing(0, 0, ModelPriceClassification.Unknown, true) };
var unknownModel = new DiscoveredModel("synthetic/unknown", null);
if (!OpenRouterPricePresentation.TryFilter("", "", false, out var allPrices) ||
    !OpenRouterPricePresentation.Matches(unknownModel, allPrices) ||
    !OpenRouterPricePresentation.TryFilter("$1.00", "", false, out var cheapPrices) ||
    !OpenRouterPricePresentation.Matches(pricedModel, cheapPrices) ||
    OpenRouterPricePresentation.Matches(unknownModel, cheapPrices) ||
    !OpenRouterPricePresentation.TryFilter("", "", true, out var zeroPrices) ||
    !OpenRouterPricePresentation.Matches(zeroModel, zeroPrices) ||
    OpenRouterPricePresentation.Matches(unknownModel, zeroPrices) ||
    OpenRouterPricePresentation.TryFilter("-1", "", false, out _) ||
    OpenRouterPricePresentation.TryFilter("$", "", false, out _) ||
    OpenRouterPricePresentation.FormatPrice(1.2m) != "$1.20" ||
    !OpenRouterPricePresentation.ShowFreeUsageNotice("synthetic/zero", [zeroModel]) ||
    !OpenRouterPricePresentation.ShowFreeUsageNotice("example/model:free", []) ||
    OpenRouterPricePresentation.ShowFreeUsageNotice("synthetic/unknown", [unknownModel]) ||
    OpenRouterPricePresentation.ShowFreeUsageNotice("synthetic/paid", [pricedModel]) ||
    !OpenRouterPricePresentation.Describe(pricedModel).Contains("0.0042") ||
    OpenRouterPricePresentation.Estimate(unknownModel) != "Unavailable")
    throw new Exception("Price filtering must preserve unknowns, reject invalid ranges, and estimate the disclosed illustrative workload.");
Console.WriteLine("CONTRACT OpenRouter price filter and estimate passed");
var latestMetrics = metrics.RecentCompletedTurns[0] with { Outcome = EditorialTurnStatus.Failed };
var priorCalls = new EditorialMetricComparisonCalls(1, [new(EditorialTurnStageStatus.Succeeded, 1)],
    new(1, 50, 50, 50), new(1, 30), null, null);
metrics = metrics with
{
    RecentTurns = [new EditorialMetricTurn(6, 20, [], []) { Completion = EditorialMetricTurnCompletion.Interrupted }, latestMetrics],
    Comparison = new(latestMetrics, 1, [new(EditorialTurnStage.Augury, 1,
        [new(EditorialTurnStageStatus.Succeeded, 1)], new(1, 60, 60, 60), priorCalls)], priorCalls)
};
var report = EditorialMetricsPresentation.Build(metrics, true, true);
var metricsText = string.Join("\n", report.Introduction.Concat(report.Details));
var augury = report.Rows.Single(r => r.Stage == "Augury");
var scry = report.Rows.Single(r => r.Stage == "Scry");
if (!metricsText.Contains("excluding latest") || !metricsText.Contains("in progress") ||
    !metricsText.Contains("Turn 6 · Interrupted") || !metricsText.Contains("model/example") ||
    augury.Status != "Failed" || !augury.StageTime.Contains("n=1") ||
    !augury.Tokens.Contains("42 / Unavailable") || !augury.Tokens.Contains("30 (n=1)") ||
    !augury.FirstFragment.Contains("Unavailable") || scry.Status != "Skipped" ||
    !scry.StageTime.Contains("Skipped"))
    throw new Exception("Comparison must preserve latest outcomes, previous sample counts, missing and skipped values.");
if (!string.Join("\n", EditorialMetricsPresentation.Build(null, false, false).Introduction).Contains("unsupported") ||
    !string.Join("\n", EditorialMetricsPresentation.Build(null, true, false).Introduction).Contains("snapshot unavailable") ||
    !string.Join("\n", EditorialMetricsPresentation.Build(metrics with { Enabled = false }, true, false).Introduction).Contains("disabled or unavailable") ||
    !string.Join("\n", EditorialMetricsPresentation.Build(metrics with { Comparison = metrics.Comparison! with { Latest = null } }, true, false).Introduction).Contains("No ended"))
    throw new Exception("Metrics availability and empty states must be explicit.");
if (string.Join("\n", EditorialMetricsPresentation.Build(metrics with { Enabled = false }, true, false).Introduction)
    .Contains("SCRYER_EDITORIAL_METRICS", StringComparison.Ordinal))
    throw new Exception("Metrics availability must not suggest obsolete environment configuration.");
Console.WriteLine("CONTRACT editorial metrics report states and values passed");

var graphTurns = new[]
{
    new EditorialMetricTurn(3, 1000, [], []) { Outcome = EditorialTurnStatus.Completed },
    new EditorialMetricTurn(4, 2000, [], []) { Completion = EditorialMetricTurnCompletion.Interrupted },
    new EditorialMetricTurn(5, 0, [], []) { Outcome = EditorialTurnStatus.Failed }
};
var graph = EditorialMetricsPresentation.TurnHistory(graphTurns);
if (graph.Count != 3 || graph[0].Turn != 3 || graph[0].RelativeHeight != 0.5 ||
    graph[1].RelativeHeight != 1 || graph[1].Outcome != "Interrupted" || graph[1].IsComplete ||
    graph[2].RelativeHeight != 0 || graph[2].Outcome != "Failed" ||
    EditorialMetricsPresentation.TurnHistory([]).Count != 0 ||
    EditorialMetricsPresentation.TurnHistory([graphTurns[2]])[0].RelativeHeight != 0)
    throw new Exception("Turn chart must preserve order, zero baseline and distinct incomplete outcomes.");
Console.WriteLine("CONTRACT turn duration chart presentation passed");

var lineTurns = new[]
{
    new EditorialMetricTurn(10, 1000, [new(EditorialTurnStage.Scry, EditorialTurnStageStatus.Succeeded, 100, 600, null)], []),
    new EditorialMetricTurn(11, 1000, [new(EditorialTurnStage.Scry, EditorialTurnStageStatus.Skipped, 100, 101, null)], []),
    new EditorialMetricTurn(12, 1000, [new(EditorialTurnStage.Scry, EditorialTurnStageStatus.Failed, 100, 800, null)], [])
        { Completion = EditorialMetricTurnCompletion.Interrupted },
    new EditorialMetricTurn(13, 1000, [], [])
};
var stagePoints = EditorialStageChart.Points(lineTurns, EditorialTurnStage.Scry);
if (stagePoints.Count != 4 || stagePoints[0].Milliseconds != 500 ||
    stagePoints[1].Milliseconds is not null || stagePoints[1].Outcome != "Skipped" ||
    stagePoints[2].Milliseconds != 700 || stagePoints[2].Outcome != "Failed" || !stagePoints[2].TurnInterrupted ||
    stagePoints[3].Milliseconds is not null || stagePoints[3].Outcome != "Not observed")
    throw new Exception("Stage chart must preserve turn order and gaps, and identify failed/interrupted observations.");
Console.WriteLine("CONTRACT stage duration line chart points passed");

var selectedDetail = string.Join("\n", EditorialStageDetail.Lines(metrics, 7, EditorialTurnStage.Augury));
if (!selectedDetail.Contains("Turn 7 · Augury · Failed") ||
    !selectedDetail.Contains("42") || !selectedDetail.Contains("Output: Unavailable") ||
    !selectedDetail.Contains("Reasoning: Unavailable") || !selectedDetail.Contains("model/example") ||
    !selectedDetail.Contains("excluding the latest turn") || !selectedDetail.Contains("n=1") ||
    !selectedDetail.Contains("can include the selected turn") ||
    !string.Join("\n", EditorialStageDetail.Lines(metrics, 6, EditorialTurnStage.Scry)).Contains("No generation call") ||
    !string.Join("\n", EditorialStageDetail.Lines(metrics, 123, EditorialTurnStage.Scry)).Contains("no longer"))
    throw new Exception("Selected point must preserve stage identity, sample coverage, missing usage and expired selection.");
Console.WriteLine("CONTRACT selected stage point details passed");

var chartTurns = new[]
{
    new EditorialMetricTurn(1, 1000, [new(EditorialTurnStage.Scry, EditorialTurnStageStatus.Succeeded, 0, 500, null)], []),
    new EditorialMetricTurn(2, 1000, [new(EditorialTurnStage.Scry, EditorialTurnStageStatus.Succeeded, 0, 700, null)], [])
};
(int Turn, EditorialTurnStage Stage)? chartSelection = null;
var chartControl = (StackPanel)EditorialStageChart.Create(chartTurns, Brushes.White,
    new HashSet<EditorialTurnStage> { EditorialTurnStage.Scry }, (turn, stage) => chartSelection = (turn, stage));
var chartScroll = chartControl.Children.OfType<ScrollViewer>().Single();
var chartCanvas = (Canvas)chartScroll.Content!;
var drawnLines = chartCanvas.Children.OfType<Avalonia.Controls.Shapes.Line>().ToArray();
var chartPoints = chartCanvas.Children.OfType<Button>().ToArray();
if (drawnLines.Length == 0 || drawnLines.Any(line => line.IsHitTestVisible) || chartPoints.Length != 2)
    throw new Exception("Chart decoration must not intercept point input.");
chartPoints[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
if (chartSelection != (2, EditorialTurnStage.Scry))
    throw new Exception("Selecting a point must retain its exact turn and stage.");
Console.WriteLine("CONTRACT stage chart decoration preserves point selection passed");
