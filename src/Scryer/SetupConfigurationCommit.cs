namespace Scryer;

/// <summary>Durable outcome; every outcome except Committed requires the host to stay offline.</summary>
public enum SetupConfigurationOutcome
{
    Committed,
    Cancelled,
    Expired,
    ConfigurationUnavailable,
    ModelAlreadyConfigured,
    CredentialIndeterminate,
    ConfigurationIndeterminate,
    RecoveredOffline
}

/// <summary>
/// Coordinates setup without activating a provider. The caller must serialize this operation,
/// recovery, and all credential/configuration access across instances and processes.
/// Never log storage exceptions or credential material.
/// </summary>
public static class SetupConfigurationCommit
{
    /// <summary>
    /// Commits the create-only credential before configuration. The staged attempt remains
    /// caller-owned. A failed configuration write can have succeeded; retain the credential
    /// and inspect durable state before recovery. Cancellation after credential persistence
    /// starts cannot interrupt the configuration write.
    /// </summary>
    public static SetupConfigurationOutcome Commit(StagedCredentialCommit credential,
        ProviderConfigurationStore store, string provider, string model,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credential);
        ArgumentNullException.ThrowIfNull(store);
        return CommitCore(credential, store.Load, store.Save, provider, model, cancellationToken);
    }

    /// <summary>
    /// Retry configuration only after the caller has independently verified that the intended
    /// credential exists and belongs to this setup. No credential is read, written, or deleted.
    /// Requires durable offline selection and never selects a provider. An identical
    /// durable configuration is accepted; another existing model is never replaced.
    /// The caller must obtain fresh inference approval before later activation.
    /// </summary>
    public static SetupConfigurationOutcome RecoverConfiguration(ProviderConfigurationStore store,
        string provider, string model)
    {
        ArgumentNullException.ThrowIfNull(store);
        return RecoverCore(store.Load, store.Save, provider, model);
    }

    internal static SetupConfigurationOutcome CommitCore(StagedCredentialCommit credential,
        Func<DurableProviderConfiguration> load, Action<DurableProviderConfiguration> save,
        string provider, string model, CancellationToken cancellationToken)
    {
        Validate(provider, model);
        if (cancellationToken.IsCancellationRequested) return SetupConfigurationOutcome.Cancelled;
        DurableProviderConfiguration current;
        try { current = load(); }
        catch (Exception) { return SetupConfigurationOutcome.ConfigurationUnavailable; }
        if (GetModel(current, provider) is not null) return SetupConfigurationOutcome.ModelAlreadyConfigured;

        CredentialCommitOutcome result;
        try { result = credential.Commit(cancellationToken); }
        catch (Exception) { return SetupConfigurationOutcome.CredentialIndeterminate; }
        switch (result)
        {
            case CredentialCommitOutcome.Cancelled: return SetupConfigurationOutcome.Cancelled;
            case CredentialCommitOutcome.Expired: return SetupConfigurationOutcome.Expired;
            case CredentialCommitOutcome.Indeterminate: return SetupConfigurationOutcome.CredentialIndeterminate;
            case CredentialCommitOutcome.Committed: break;
            default: return SetupConfigurationOutcome.CredentialIndeterminate;
        }
        return Save(save, WithModel(current, provider, model));
    }

    internal static SetupConfigurationOutcome RecoverCore(Func<DurableProviderConfiguration> load,
        Action<DurableProviderConfiguration> save, string provider, string model)
    {
        Validate(provider, model);
        DurableProviderConfiguration current;
        try { current = load(); }
        catch (Exception) { return SetupConfigurationOutcome.ConfigurationUnavailable; }
        if (current.SelectedProvider != "offline") return SetupConfigurationOutcome.ConfigurationUnavailable;
        var existing = GetModel(current, provider);
        if (existing is not null)
            return existing == model
                ? SetupConfigurationOutcome.RecoveredOffline
                : SetupConfigurationOutcome.ModelAlreadyConfigured;
        try
        {
            save(provider == "chatgpt"
                ? current with { ChatGptModel = model }
                : current with { OpenRouterModel = model });
            return SetupConfigurationOutcome.RecoveredOffline;
        }
        catch (Exception) { return SetupConfigurationOutcome.ConfigurationIndeterminate; }
    }

    private static SetupConfigurationOutcome Save(Action<DurableProviderConfiguration> save,
        DurableProviderConfiguration next)
    {
        try { save(next); return SetupConfigurationOutcome.Committed; }
        catch (Exception) { return SetupConfigurationOutcome.ConfigurationIndeterminate; }
    }

    private static string? GetModel(DurableProviderConfiguration current, string provider) =>
        provider == "chatgpt" ? current.ChatGptModel : current.OpenRouterModel;

    private static DurableProviderConfiguration WithModel(DurableProviderConfiguration current,
        string provider, string model) => provider == "chatgpt"
        ? current with { SelectedProvider = provider, ChatGptModel = model }
        : current with { SelectedProvider = provider, OpenRouterModel = model };

    private static void Validate(string provider, string model)
    {
        if (provider is not ("chatgpt" or "openrouter"))
            throw new ArgumentException("Unknown setup provider.", nameof(provider));
        if (string.IsNullOrEmpty(model) || model.Length > 256 ||
            model.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new ArgumentException("Invalid model identifier.", nameof(model));
    }
}
