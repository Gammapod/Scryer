using Scryer;

static void Check(bool condition, string name)
{
    if (!condition) throw new Exception(name);
    Console.WriteLine(name);
}

var backend = new FakeBackend();
var inner = new FakeSession();
using var host = new ProviderSettingsCoordinator(inner, backend);
var config = new ProviderConfiguration("chatgpt", "fixture-model");
var proposal = await host.PrepareAsync(config, CancellationToken.None);
Check(proposal is not null && backend.Active is null && backend.Calls == 0, "COORD prepare does not activate");
Check(await host.ApproveAsync(Guid.NewGuid(), true) == ProviderSettingsResult.Stale && backend.Calls == 0, "COORD stale approval rejected");
Check(await host.ApproveAsync(proposal!.Id, false) == ProviderSettingsResult.Canceled && backend.Active is null, "COORD decline preserves prior");
proposal = await host.PrepareAsync(config, CancellationToken.None);
Check(await host.ApproveAsync(proposal!.Id, true) == ProviderSettingsResult.Applied && backend.Active == config, "COORD approval activates");
backend.Fail = true;
proposal = await host.PrepareAsync(new("openrouter", "fixture:free"), CancellationToken.None);
Check(await host.ApproveAsync(proposal!.Id, true) == ProviderSettingsResult.Failed && backend.Active == config, "COORD failed activation preserves prior fixture");
backend.Fail = false;
using var cts = new CancellationTokenSource();
cts.Cancel();
Check(await host.PrepareAsync(config, cts.Token) is null && backend.Active == config, "COORD canceled setup preserves prior");
var turn = host.SubmitInquiryAsync("fixture");
Check(await host.SetOfflineAsync() == ProviderSettingsResult.Busy && backend.Active == config, "COORD turn excludes settings");
inner.Release.SetResult();
Check(await turn, "COORD turn completes");
Check(await host.SetOfflineAsync() == ProviderSettingsResult.Applied && backend.Active is null, "COORD offline after turn");
Check(await host.RemoveAsync("chatgpt") == ProviderSettingsResult.Applied, "COORD remove routed");
proposal = await host.PrepareAsync(config, CancellationToken.None);
await host.SetOfflineAsync();
Check(await host.ApproveAsync(proposal!.Id, true) == ProviderSettingsResult.Stale, "COORD offline invalidates proposal");
backend.PrepareGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
var preparing = host.PrepareAsync(config, CancellationToken.None);
Check(!await host.SubmitInquiryAsync("fixture"), "COORD settings exclude turn");
backend.PrepareGate.SetResult();
await preparing;
var drainingSession = new FakeSession();
var draining = new ProviderSettingsCoordinator(drainingSession, new FakeBackend());
var drainingTurn = draining.SubmitInquiryAsync("fixture");
var shutdown = draining.DisposeAsync().AsTask();
var repeatedShutdown = draining.DisposeAsync().AsTask();
Check(!shutdown.IsCompleted && !await draining.SubmitInquiryAsync("later"),
    "COORD shutdown rejects work and waits for turn");
drainingSession.Release.SetResult();
await drainingTurn;
await Task.WhenAll(shutdown, repeatedShutdown);
Check(shutdown.IsCompletedSuccessfully && repeatedShutdown.IsCompletedSuccessfully,
    "COORD concurrent shutdown completes after drain");
var lateBackend = new FakeBackend { PrepareGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
using var lateHost = new ProviderSettingsCoordinator(new FakeSession(), lateBackend);
using var lateCancel = new CancellationTokenSource();
var latePrepare = lateHost.PrepareAsync(config, lateCancel.Token);
lateCancel.Cancel();
lateBackend.PrepareGate.SetResult();
Check(await latePrepare is null && lateBackend.PreparedDisposals == 1 && lateBackend.Active is null,
    "COORD late canceled preparation disposed without activation");

var offerBackend = new FakeBackend { PrepareGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
var offerSession = new FakeEditorialSession();
using var offerHost = new ProviderSettingsCoordinator(offerSession, offerBackend);
var settingsWork = offerHost.PrepareAsync(config, CancellationToken.None);
var offerId = new EditorialOfferId(Guid.NewGuid());
Check((await offerHost.SelectEditorialOfferAsync(offerId)).Status == EditorialTurnSubmissionStatus.Busy &&
    offerSession.Calls == 0, "COORD settings gate blocks offer selection before dispatch");
offerBackend.PrepareGate.SetResult();
await settingsWork;
var confirmation = Guid.NewGuid();
Check((await offerHost.SelectEditorialOfferAsync(offerId, confirmation)).Status == EditorialTurnSubmissionStatus.StaleOffer &&
    offerSession.Calls == 1 && offerSession.LastId == offerId && offerSession.LastConfirmation == confirmation,
    "COORD offer selection preserves id, confirmation and result");

sealed class FakeBackend : IProviderSettingsBackend
{
    public ProviderConfiguration? Active;
    public int Calls;
    public bool Fail;
    public TaskCompletionSource? PrepareGate;
    public int PreparedDisposals;
    public ProviderSettingsSnapshot Snapshot() => new(Active, []);
    public async Task<IPreparedProvider?> PrepareAsync(ProviderConfiguration config, CancellationToken token)
    {
        if (PrepareGate is not null) await PrepareGate.Task;
        return new Prepared(config, () => PreparedDisposals++);
    }
    public Task ActivateAsync(IPreparedProvider prepared)
    {
        Calls++;
        if (Fail) throw new InvalidOperationException();
        Active = prepared.Configuration;
        return Task.CompletedTask;
    }
    public Task SetOfflineAsync() { Active = null; return Task.CompletedTask; }
    public Task RemoveAsync(string provider) => Task.CompletedTask;
}
sealed class Prepared(ProviderConfiguration configuration, Action dispose) : IPreparedProvider
{
    public ProviderConfiguration Configuration => configuration;
    public string Disclosure => "Synthetic disclosure";
    public void Dispose() => dispose();
}
sealed class FakeSession : IInquirySession
{
    public TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public InquiryView Attach() => throw new NotSupportedException();
    public async Task<bool> SubmitInquiryAsync(string inquiry) { await Release.Task; return true; }
    public Task<bool> SubmitActionAsync(InquiryAction action) => SubmitInquiryAsync("");
    public Task<bool> SelectRecordAsync(long menuId, int number) => SubmitInquiryAsync("");
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number) => SubmitInquiryAsync("");
}

sealed class FakeEditorialSession : IInquirySession, IEditorialInquirySession
{
    public int Calls;
    public EditorialOfferId LastId;
    public Guid? LastConfirmation;
    public EditorialCapabilityStatus EditorialAvailability => EditorialCapabilityStatus.Available;
    public InquiryView Attach() => throw new NotSupportedException();
    public Task<bool> SubmitInquiryAsync(string inquiry) => Task.FromResult(false);
    public Task<bool> SubmitActionAsync(InquiryAction action) => Task.FromResult(false);
    public Task<bool> SelectRecordAsync(long menuId, int number) => Task.FromResult(false);
    public Task<bool> SelectRelatedTopicAsync(long menuId, int number) => Task.FromResult(false);
    public Task<EditorialTurnSubmission> SubmitEditorialTurnAsync(string question,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.Unavailable));
    public Task<EditorialTurnSubmission> SelectEditorialOfferAsync(EditorialOfferId offerId,
        Guid? contextTransferConfirmation = null, CancellationToken cancellationToken = default)
    {
        Calls++;
        LastId = offerId;
        LastConfirmation = contextTransferConfirmation;
        return Task.FromResult(new EditorialTurnSubmission(EditorialTurnSubmissionStatus.StaleOffer));
    }
}
