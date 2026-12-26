using Scryer;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var contract = typeof(IProviderSettingsCapabilities);
foreach (var name in new[] { "Snapshot", "GetModelDiscoveryDisclosure", "DiscoverModelsAsync",
    "ConnectAccountAsync", "PrepareSavedModelChangeAsync", "PrepareSavedSwitchAsync", "PrepareNewAccountAsync", "ApproveActivationAsync",
    "DeclineActivationAsync", "SetOfflineAsync", "PrepareRemovalAsync", "ConfirmRemovalAsync", "DeclineRemovalAsync" })
    Check(contract.GetMethod(name) is not null, $"Missing {name}");

Check(contract.GetMethod("PrepareSavedSwitchAsync")!.GetParameters()[0].ParameterType == typeof(string),
    "Saved switching must select a saved provider, not a replacement model.");
Check(contract.GetMethod("PrepareNewAccountAsync")!.GetParameters()[0].ParameterType == typeof(ProviderConfiguration),
    "New account setup must identify its configuration.");
Check(typeof(ActivationProposal).GetProperty(nameof(ActivationProposal.Disclosure))!.PropertyType == typeof(ActivationDisclosure),
    "Activation proposal must carry disclosure.");
Check(typeof(ProviderCapability).GetProperty(nameof(ProviderCapability.HasLocalCredential))!.PropertyType == typeof(bool),
    "Local credential presence must not expose a credential.");
Check(typeof(RemovalResult).GetProperty(nameof(RemovalResult.Local))!.PropertyType == typeof(LocalRemovalOutcome)
    && typeof(RemovalResult).GetProperty(nameof(RemovalResult.Remote))!.PropertyType == typeof(RemoteRevocationOutcome),
    "Local removal and remote revocation must be distinct.");
Check(Enum.IsDefined(ProviderOperationStatus.Canceled) && Enum.IsDefined(ProviderOperationStatus.Busy)
    && Enum.IsDefined(ProviderOperationStatus.LocalStorageFailure) && Enum.IsDefined(ProviderOperationStatus.RecoveryRequired),
    "Outcomes must distinguish failure, recovery and cancellation.");
Check(typeof(ActivationProposal).GetProperty(nameof(ActivationProposal.ExpiresAt)) is not null &&
    typeof(RemovalProposal).GetProperty(nameof(RemovalProposal.ExpiresAt)) is not null,
    "Proposal expiry should be exposed as an informational hint.");

var dataTypes = new[] { typeof(ProviderCapability), typeof(ProviderCapabilitiesSnapshot),
    typeof(ModelDiscoveryDisclosure), typeof(ModelDiscoveryResult), typeof(DiscoveredModel),
    typeof(ActivationDisclosure), typeof(ActivationProposal), typeof(PreparationResult),
    typeof(ActivationResult), typeof(ProviderOperationProgress), typeof(RemovalDisclosure),
    typeof(RemovalProposal), typeof(RemovalPreparationResult), typeof(RemovalResult) };
var forbidden = new[] { "token", "secret", "password", "credential", "responsebody", "apikey" };
foreach (var property in dataTypes.SelectMany(type => type.GetProperties()))
    Check(!forbidden.Any(term => property.Name.Contains(term, StringComparison.OrdinalIgnoreCase))
        || property.Name is "MayRefreshCredentials" or "IndependentEnvironmentCredentialMayRemain" or "HasLocalCredential",
        $"Potential secret-bearing field: {property.DeclaringType!.Name}.{property.Name}");

Console.WriteLine("Provider capabilities contract shape checks passed (offline; no implementation tested).");
