using Scryer;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL " + name);
    Console.WriteLine("PASS " + name);
}

using var session = new SyntheticSession();
using var attachment = session.Attach();
var initial = attachment.Initial;
var nodes = initial.ResearchGraph!.Nodes;
Check(nodes.Length == 2 && nodes[0].Title == nodes[1].Title && nodes[0].Id != nodes[1].Id,
    "duplicate titles retain distinct identities");
Check(nodes[0].ResolvedCitations.Single().ArticleId == nodes[0].Id, "accepted citation identity");
Check(nodes[1].OfferIds.SequenceEqual([SyntheticSession.Offer]) &&
    initial.EditorialTurn!.OracleOffers.Single().Id == SyntheticSession.Offer, "published offer identity");
Check((await session.SelectEditorialOfferAsync(SyntheticSession.Offer)).Status ==
    EditorialTurnSubmissionStatus.Unavailable && session.LastOffer == SyntheticSession.Offer, "offer action forwarded");
session.Next();
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
var changed = await attachment.Updates.ReadAsync(timeout.Token);
Check(changed.Revision == 1 && changed.ResearchGraph!.Nodes.Select(n => n.Id)
    .SequenceEqual([SyntheticSession.A, SyntheticSession.B]), "retained identities");
Check(changed.ResearchGraph!.Nodes[0].ResolvedCitations.Single().SubsectionTitle == "Revised section",
    "citation refresh");
Check(changed.EditorialTurn!.OracleOffers.IsEmpty && changed.ResearchGraph.Nodes[1].OfferIds.IsEmpty &&
    (await session.SelectEditorialOfferAsync(SyntheticSession.Offer)).Status == EditorialTurnSubmissionStatus.StaleOffer,
    "offer expiry fixture");
session.Next();
var departure = await attachment.Updates.ReadAsync(timeout.Token);
Check(departure.Revision == 2 && departure.ResearchGraph!.Nodes.Single().Id == SyntheticSession.A, "departure");
session.Next();
var reentry = await attachment.Updates.ReadAsync(timeout.Token);
Check(reentry.Revision == 3 && reentry.ResearchGraph!.Nodes.Any(n => n.Id == SyntheticSession.B),
    "reentry identity");
await session.SubmitEditorialTurnAsync("synthetic inquiry");
Check(session.LastQuestion == "synthetic inquiry", "citation inquiry recorded");
