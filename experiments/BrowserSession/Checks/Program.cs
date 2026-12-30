using Scryer;

static void Check(bool value, string name)
{
    if (!value) throw new Exception(name);
    Console.WriteLine($"PASS {name}");
}

var session = new SyntheticSession(TimeSpan.FromMilliseconds(50));
using var first = session.Attach();
Check(first.Initial.Revision == 0 && !first.Updates.TryRead(out _), "initial precedes updates");
var pending = session.SubmitEditorialTurnAsync("stream");
var a = await first.Updates.ReadAsync();
using var late = session.Attach();
var b = await first.Updates.ReadAsync();
var c = await first.Updates.ReadAsync();
var done = await pending;
Check(a.Revision == 1 && b.Revision == 2 && c.Revision == 3 && late.Initial.Revision == 1,
    "ordered revisions and late initial");
Check((await late.Updates.ReadAsync()).Revision == 2 && (await late.Updates.ReadAsync()).Revision == 3,
    "independent attachment updates");
var p1 = a.EditorialTurn!.Responses[0];
var p2 = b.EditorialTurn!.Responses[0];
var accepted = c.EditorialTurn!.Responses[0];
Check(p1.Status == EditorialTurnResponseStatus.Provisional && p2.Status == EditorialTurnResponseStatus.Provisional &&
    p2.Text.StartsWith(p1.Text) && accepted.Status == EditorialTurnResponseStatus.Accepted &&
    accepted.Text.StartsWith(p2.Text) && done.Status == EditorialTurnSubmissionStatus.Completed,
    "cumulative provisional replaced by accepted");
var oldOffer = c.EditorialTurn.OracleOffers[0];
var next = session.SelectEditorialOfferAsync(oldOffer.Id);
Check((await session.SelectEditorialOfferAsync(oldOffer.Id)).Status == EditorialTurnSubmissionStatus.Busy, "busy excludes selection");
var selected = await next;
Check(selected.Status == EditorialTurnSubmissionStatus.Completed &&
    (await session.SelectEditorialOfferAsync(oldOffer.Id)).Status == EditorialTurnSubmissionStatus.StaleOffer,
    "active offer selection and expiry");
var active = selected.Turn!.OracleOffers[0];
Check((await session.SubmitEditorialTurnAsync("x", Guid.NewGuid())).Status == EditorialTurnSubmissionStatus.InvalidConfirmation,
    "no automatic confirmation");
var failure = await session.SubmitEditorialTurnAsync("fail");
Check(failure.Status == EditorialTurnSubmissionStatus.Failed &&
    failure.Turn!.Responses[0].Status == EditorialTurnResponseStatus.Interrupted &&
    (await session.SelectEditorialOfferAsync(active.Id)).Status == EditorialTurnSubmissionStatus.StaleOffer,
    "failure interrupts and expires offer");
using var disposed = session.Attach();
disposed.Dispose();
await session.SubmitEditorialTurnAsync("stream");
Check(await disposed.Updates.WaitToReadAsync() == false, "detach closes attachment");
using var cancellation = new CancellationTokenSource();
var cancelling = session.SubmitEditorialTurnAsync("stream", cancellationToken: cancellation.Token);
cancellation.Cancel();
var cancelled = await cancelling;
Check(cancelled.Status == EditorialTurnSubmissionStatus.Cancelled &&
    cancelled.Turn!.Responses[0].Status == EditorialTurnResponseStatus.Interrupted, "cancellation interrupts");

var beforeTransfer = session.Attach();
var proposal = await session.SubmitEditorialTurnAsync("transfer");
var transfer = proposal.ContextTransfer!;
Check(proposal.Status == EditorialTurnSubmissionStatus.ContextTransferRequired &&
    transfer.From.SequenceEqual(["fixture/source-model"]) && transfer.To == "fixture/destination-model" &&
    !beforeTransfer.Updates.TryRead(out _), "transfer proposal has fixed identities and no turn");
Check((await session.SubmitEditorialTurnAsync("different", transfer.ConfirmationId)).Status ==
    EditorialTurnSubmissionStatus.InvalidConfirmation, "confirmation bound to exact question");
proposal = await session.SubmitEditorialTurnAsync("transfer");
transfer = proposal.ContextTransfer!;
var approved = await session.SubmitEditorialTurnAsync("transfer", transfer.ConfirmationId);
Check(approved.Status == EditorialTurnSubmissionStatus.Completed &&
    (await session.SubmitEditorialTurnAsync("transfer", transfer.ConfirmationId)).Status ==
    EditorialTurnSubmissionStatus.InvalidConfirmation, "explicit approval single use");
proposal = await session.SubmitEditorialTurnAsync("transfer");
transfer = proposal.ContextTransfer!;
// Decline is represented by no second call; a new command invalidates that proposal.
await session.SubmitEditorialTurnAsync("stream");
Check((await session.SubmitEditorialTurnAsync("transfer", transfer.ConfirmationId)).Status ==
    EditorialTurnSubmissionStatus.InvalidConfirmation, "declined proposal invalidated by next command");
var offered = await session.SubmitEditorialTurnAsync("offer transfer");
var offerId = offered.Turn!.OracleOffers[0].Id;
proposal = await session.SelectEditorialOfferAsync(offerId);
transfer = proposal.ContextTransfer!;
Check(proposal.Status == EditorialTurnSubmissionStatus.ContextTransferRequired &&
    (await session.SubmitEditorialTurnAsync("Tell me about Synthetic transfer", transfer.ConfirmationId)).Status ==
    EditorialTurnSubmissionStatus.InvalidConfirmation, "offer confirmation cannot switch to inquiry");
proposal = await session.SelectEditorialOfferAsync(offerId);
transfer = proposal.ContextTransfer!;
Check((await session.SelectEditorialOfferAsync(offerId, transfer.ConfirmationId)).Status ==
    EditorialTurnSubmissionStatus.Completed &&
    (await session.SelectEditorialOfferAsync(offerId, transfer.ConfirmationId)).Status ==
    EditorialTurnSubmissionStatus.StaleOffer, "offer approval consumes offer and confirmation");
beforeTransfer.Dispose();

var settingsSession = new SyntheticSession(TimeSpan.FromMilliseconds(50));
var settings = settingsSession.ProviderSettings;
Check(settings.Snapshot().Active is null && settings.Snapshot().Providers.Count == 2 &&
    settings.GetModelDiscoveryDisclosure("ChatGPT").Recipient.Contains("SYNTHETIC"), "settings are synthetic and initially offline");
Check((await settings.DiscoverModelsAsync("ChatGPT", false, default)).Status == ProviderOperationStatus.Canceled,
    "discovery requires explicit authorization");
using (var discoveryCancellation = new CancellationTokenSource())
{
    var discovery = settings.DiscoverModelsAsync("ChatGPT", true, discoveryCancellation.Token);
    Check((await settingsSession.SubmitEditorialTurnAsync("stream")).Status == EditorialTurnSubmissionStatus.Busy,
        "settings operation excludes inquiry");
    discoveryCancellation.Cancel();
    Check((await discovery).Status == ProviderOperationStatus.Canceled, "discovery cancellation");
}
var discovered = await settings.DiscoverModelsAsync("ChatGPT", true, default);
Check(discovered.Status == ProviderOperationStatus.Succeeded && discovered.Models.Count == 2 &&
    settings.Snapshot().Active is null, "authorized discovery does not activate");
var preparing = await settings.PrepareSavedSwitchAsync("ChatGPT", null, default);
Check(preparing.Proposal is not null && settings.Snapshot().Active is null, "preparation does not activate");
var activationId = preparing.Proposal!.Id;
Check(await settings.DeclineActivationAsync(activationId) == ProviderOperationStatus.Succeeded &&
    (await settings.ApproveActivationAsync(activationId, null, default)).Status == ProviderOperationStatus.Stale &&
    settings.Snapshot().Active is null, "decline consumes activation");
preparing = await settings.PrepareSavedSwitchAsync("ChatGPT", null, default);
activationId = preparing.Proposal!.Id;
using (var canceledApproval = new CancellationTokenSource())
{
    canceledApproval.Cancel();
    Check((await settings.ApproveActivationAsync(activationId, null, canceledApproval.Token)).Status == ProviderOperationStatus.Canceled &&
        (await settings.ApproveActivationAsync(activationId, null, default)).Status == ProviderOperationStatus.Stale,
        "cancelled activation cannot later commit");
}
preparing = await settings.PrepareSavedSwitchAsync("ChatGPT", null, default);
activationId = preparing.Proposal!.Id;
await settings.SetOfflineAsync(default);
Check((await settings.ApproveActivationAsync(activationId, null, default)).Status == ProviderOperationStatus.Stale,
    "offline invalidates proposal");
preparing = await settings.PrepareSavedModelChangeAsync(new("ChatGPT", "fixture/custom"), null, default);
activationId = preparing.Proposal!.Id;
Check((await settings.ApproveActivationAsync(activationId, null, default)).Status == ProviderOperationStatus.Succeeded &&
    settings.Snapshot().Active?.Model == "fixture/custom" &&
    (await settings.ApproveActivationAsync(activationId, null, default)).Status == ProviderOperationStatus.Stale,
    "approval applies exact model once");
var remove = await settings.PrepareRemovalAsync("ChatGPT", default);
var removeId = remove.Proposal!.Id;
Check(await settings.DeclineRemovalAsync(removeId) == ProviderOperationStatus.Succeeded &&
    (await settings.ConfirmRemovalAsync(removeId, null, default)).Status == ProviderOperationStatus.Stale &&
    settings.Snapshot().Active is not null, "removal decline consumes proposal");
remove = await settings.PrepareRemovalAsync("ChatGPT", default);
removeId = remove.Proposal!.Id;
using (var canceledRemoval = new CancellationTokenSource())
{
    canceledRemoval.Cancel();
    Check((await settings.ConfirmRemovalAsync(removeId, null, canceledRemoval.Token)).Status == ProviderOperationStatus.Canceled &&
        (await settings.ConfirmRemovalAsync(removeId, null, default)).Status == ProviderOperationStatus.Stale &&
        settings.Snapshot().Active is not null, "cancelled removal cannot later commit");
}
remove = await settings.PrepareRemovalAsync("ChatGPT", default);
var removed = await settings.ConfirmRemovalAsync(remove.Proposal!.Id, null, default);
Check(removed.Status == ProviderOperationStatus.Succeeded && removed.Local == LocalRemovalOutcome.Deleted &&
    removed.Remote == RemoteRevocationOutcome.NotAttempted && settings.Snapshot().Active is null, "confirmed removal reports offline and no remote action");
var during = settingsSession.SubmitEditorialTurnAsync("stream");
Check((await settings.PrepareSavedSwitchAsync("OpenRouter", null, default)).Status == ProviderOperationStatus.Busy,
    "inquiry excludes settings");
await during;
await settingsSession.SubmitEditorialTurnAsync("settings recovery");
Check(settings.Snapshot().RecoveryRequired &&
    (await settings.PrepareSavedSwitchAsync("OpenRouter", null, default)).Status == ProviderOperationStatus.RecoveryRequired,
    "synthetic recovery blocks changes");
await settingsSession.SubmitEditorialTurnAsync("settings reset");
Check(!settings.Snapshot().RecoveryRequired, "explicit fixture reset clears synthetic recovery");
