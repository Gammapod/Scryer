namespace Scryer;

// Experimental frontend seam; inspect capability flags and the host's actual support.
// All IDs are opaque host-issued identifiers, not credentials or bearer secrets.
public enum ProviderPlatformSupport { Supported, Unsupported, Unknown }
public enum ModelDiscoverySupport { Available, Unavailable, Unknown }
public enum ProviderOperationStatus
{
    Succeeded, Busy, Canceled, ProviderRejected, NetworkFailure, InvalidResponse,
    LocalStorageFailure, Stale, Unsupported, ExistingAccount, RecoveryRequired, Failed
}
public enum PriorConfigurationState { Unchanged, Offline, Unknown }
public enum ProviderOperationPhase { Preparing, WaitingForUser, Committing }
public enum LocalRemovalOutcome { Deleted, Cleared, NotFound, Retained, Unknown }
public enum RemoteRevocationOutcome
{
    Revoked, FailedRetryable, Failed, NotAttempted, UserActionRequired, Unknown
}

// Saved means a local entry exists, not that its credentials are usable.
public sealed record ProviderCapability(
    string Provider,
    ProviderPlatformSupport PlatformSupport,
    bool HasSavedConfiguration,
    ProviderConfiguration? SavedConfiguration,
    ModelDiscoverySupport ModelDiscovery,
    bool SupportsExactModelEntry,
    bool SupportsSavedSwitch,
    bool SupportsNewAccount,
    bool SupportsRemoval)
{
    public bool SupportsSavedModelChange { get; init; }
    public bool HasLocalCredential { get; init; }
    public bool ConnectionRecoveryRequired { get; init; }
    public bool SupportsConnection { get; init; }
}
public sealed record ProviderCapabilitiesSnapshot(
    IReadOnlyList<ProviderCapability> Providers,
    ProviderConfiguration? Active)
{
    public bool RecoveryRequired { get; init; }
}

// Host-authored, sanitized disclosure: never include provider response bodies or secrets.
public sealed record ModelDiscoveryDisclosure(
    string Provider,
    string Recipient,
    IReadOnlyList<string> PotentiallyTransmittedData,
    bool MayRefreshCredentials,
    bool MayMakeAccountRequests,
    bool AvailabilityAndPricesMayChange,
    bool RequiresNetworkAuthorization)
{
    public bool ResultsMayBeIncomplete { get; init; }
}
// Indicative catalog data, not a quote or an assessment of account/endpoint overrides.
public enum ModelPriceClassification { Unknown, Variable, Free }
public sealed record ModelPricing(
    decimal? InputUsdPerMillionTokens,
    decimal? OutputUsdPerMillionTokens,
    ModelPriceClassification Classification,
    bool InformationIncomplete);
public sealed record DiscoveredModel(string Id, string? DisplayName)
{
    public ModelPricing? Pricing { get; init; }
}
public sealed record ModelDiscoveryResult(
    ProviderOperationStatus Status,
    IReadOnlyList<DiscoveredModel> Models)
{
    public bool ResultsMayBeIncomplete { get; init; }
    public DateTimeOffset? RetrievedAt { get; init; }
}

public sealed record ActivationDisclosure(
    ProviderConfiguration Configuration,
    string Recipient,
    IReadOnlyList<string> PotentiallyTransmittedData,
    bool MayMakeAutomaticOrMultipleCalls,
    string PotentialCosts);
public sealed record ActivationProposal(Guid Id, ActivationDisclosure Disclosure)
{
    public DateTimeOffset? ExpiresAt { get; init; }
}
public sealed record PreparationResult(
    ProviderOperationStatus Status,
    ActivationProposal? Proposal,
    PriorConfigurationState PriorConfiguration);
public sealed record ActivationResult(
    ProviderOperationStatus Status,
    PriorConfigurationState PriorConfiguration);
public sealed record ProviderOperationProgress(ProviderOperationPhase Phase, bool CanCancel);

public sealed record RemovalDisclosure(
    string Provider,
    string LocalDeletion,
    string RemoteRevocation,
    bool IndependentEnvironmentCredentialMayRemain,
    string? UserAction);
public sealed record RemovalProposal(Guid Id, RemovalDisclosure Disclosure)
{
    public DateTimeOffset? ExpiresAt { get; init; }
}
public sealed record RemovalPreparationResult(ProviderOperationStatus Status, RemovalProposal? Proposal);
public sealed record RemovalResult(
    ProviderOperationStatus Status,
    LocalRemovalOutcome Local,
    RemoteRevocationOutcome Remote,
    PriorConfigurationState PriorConfiguration);

/// <summary>
/// A contract for a host that owns all settings and inquiry access.
/// The host must reject changes while an inquiry is active. Results contain no
/// credentials or unsanitized provider errors.
/// </summary>
public interface IProviderSettingsCapabilities
{
    // Local only: does not contact providers or validate saved credentials.
    ProviderCapabilitiesSnapshot Snapshot();

    // Disclosure is local; discovery is separately initiated and authorized.
    ModelDiscoveryDisclosure GetModelDiscoveryDisclosure(string provider);
    Task<ModelDiscoveryResult> DiscoverModelsAsync(
        string provider, bool networkAuthorized, CancellationToken cancellationToken);

    // Explicitly opens account authorization and saves only a create-only credential.
    // Does not select a model or authorize inference.
    Task<ActivationResult> ConnectAccountAsync(
        string provider, IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken) =>
        Task.FromResult(new ActivationResult(ProviderOperationStatus.Unsupported, PriorConfigurationState.Unchanged));

    // Uses exactly the saved provider and model, without starting OAuth.
    Task<PreparationResult> PrepareSavedSwitchAsync(
        string provider, IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken);

    // Stages an exact model for an existing saved account; approval is separate.
    Task<PreparationResult> PrepareSavedModelChangeAsync(
        ProviderConfiguration configuration, IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken) =>
        Task.FromResult(new PreparationResult(ProviderOperationStatus.Unsupported, null, PriorConfigurationState.Unchanged));

    // Explicit new account setup may open a browser; must not overwrite a saved account.
    // Exact model entry remains subject to validation and the activation disclosure.
    Task<PreparationResult> PrepareNewAccountAsync(
        ProviderConfiguration configuration, IProgress<ProviderOperationProgress>? progress,
        CancellationToken cancellationToken);

    // Approval applies only to this host-issued proposal; stale proposals fail.
    // Preparation alone is not consent to inference.
    Task<ActivationResult> ApproveActivationAsync(
        Guid proposalId, IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken);
    Task<ProviderOperationStatus> DeclineActivationAsync(Guid proposalId);

    // Offline is a valid active state and retains saved configurations.
    Task<ActivationResult> SetOfflineAsync(CancellationToken cancellationToken);

    // Removal requires a distinct proposal and explicit confirmation.
    Task<RemovalPreparationResult> PrepareRemovalAsync(string provider, CancellationToken cancellationToken);
    Task<RemovalResult> ConfirmRemovalAsync(
        Guid proposalId, IProgress<ProviderOperationProgress>? progress, CancellationToken cancellationToken);
    Task<ProviderOperationStatus> DeclineRemovalAsync(Guid proposalId);
}

// Optional service exposed by a session host. Its absence means settings are
// unavailable; inspect capability flags before offering individual actions.
public interface IProviderSettingsSession
{
    IProviderSettingsCapabilities ProviderSettings { get; }
}

// Cancellation before commit stops listening and prevents a late local commit;
// it cannot retract browser approval or guarantee no remote credential was issued.
// Once commit begins progress must indicate it is no longer cancellable. On failure
// the host retains the prior approved configuration where safe, otherwise goes offline.
// Discovery is not inference approval and does not guarantee availability or price.
// OpenRouter removal requires user key management, not a solicited management key;
// local deletion is not revocation. ChatGPT revocation may fail and retryable
// credentials may need retention. Actual outcomes must be reported separately.
