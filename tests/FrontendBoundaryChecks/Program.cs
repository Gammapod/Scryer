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

var firstOffer = new EditorialOffer(new EditorialOfferId(Guid.NewGuid()), "Example topic");
var duplicateOffer = new EditorialOffer(new EditorialOfferId(Guid.NewGuid()), "Example topic");
var activatedOffers = new List<EditorialOfferId>();
Task ActivateOffer(EditorialOfferId id) { activatedOffers.Add(id); return Task.CompletedTask; }
var oracleLink = EditorialResponsePresentation.OracleLink(firstOffer, 1, Brushes.White, true, ActivateOffer);
var secondLink = EditorialResponsePresentation.OracleLink(duplicateOffer, 2, Brushes.White, true, ActivateOffer);
var unavailableLink = EditorialResponsePresentation.OracleLink(firstOffer, 1, Brushes.White, false, ActivateOffer);
oracleLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
secondLink.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
if (oracleLink.Content is not TextBlock { Text: "1. Example topic", TextDecorations: not null } ||
    secondLink.Content is not TextBlock { Text: "2. Example topic" } ||
    !oracleLink.IsEnabled || unavailableLink.IsEnabled || unavailableLink.Opacity >= oracleLink.Opacity ||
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
burst.Advance();
if (burst.Text.Length <= 1) throw new Exception("Large streaming bursts must catch up.");
Console.WriteLine("CONTRACT terminal reveal preserves snapshot replacement passed");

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
if (ProviderMenuPresentation.CanSwitch(recoverableSaved, false))
    throw new Exception("A provider requiring recovery must not offer switching.");
Console.WriteLine("CONTRACT credential-only and recovery presentation passed");
