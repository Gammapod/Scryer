namespace Scryer;

// Settings contain no credentials. A prepared ID identifies a host-owned,
// short-lived proposal, not authorization to activate it.
public sealed record ProviderConfiguration(string Provider, string Model);
public sealed record ProviderSettingsSnapshot(ProviderConfiguration? Active,
    IReadOnlyList<ProviderConfiguration> Saved)
{
    public bool RecoveryRequired { get; init; }
    // Local credential presence only; does not validate credentials remotely.
    public IReadOnlyList<string> ConnectedProviders { get; init; } = [];
    public IReadOnlyList<string> ConnectionRecoveryProviders { get; init; } = [];
}
public sealed record ProviderSetupProposal(Guid Id, ProviderConfiguration Configuration, string Disclosure)
{
    public DateTimeOffset? ExpiresAt { get; init; }
}
public enum ProviderSettingsResult { Applied, Busy, Canceled, Stale, RecoveryRequired, Failed }

public interface IProviderSettings
{
    ProviderSettingsSnapshot Snapshot();
    Task<ProviderSetupProposal?> PrepareAsync(ProviderConfiguration configuration, CancellationToken cancellationToken);
    Task<ProviderSettingsResult> ApproveAsync(Guid proposalId, bool approved);
    Task<ProviderSettingsResult> SetOfflineAsync();
    Task<ProviderSettingsResult> RemoveAsync(string provider);
}
