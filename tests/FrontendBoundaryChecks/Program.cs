using Scryer.Desktop.View;
using Scryer;
using System.Collections.Immutable;

var references = typeof(SessionWindow).Assembly.GetReferencedAssemblies();
if (!references.Any(r => r.Name == "Scryer.Contracts") || references.Any(r => r.Name == "Scryer"))
    throw new Exception("View must reference the contract, not the engine.");
Console.WriteLine("CONTRACT frontend view excludes engine passed");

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
