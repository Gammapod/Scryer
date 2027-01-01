using Scryer;

namespace Scryer.Desktop.View;

public static class ProviderMenuPresentation
{
    public static string? OfflineWarning(ProviderCapabilitiesSnapshot snapshot) =>
        snapshot.RecoveryRequired ? "Warning: Provider recovery required. Remain offline and seek independent review." :
        snapshot.Active is null ? "Warning: Scryer offline. Configure provider settings first." : null;

    public static string? OfflineWarningWithoutSettings(EditorialCapabilityStatus? capability) => capability switch
    {
        EditorialCapabilityStatus.Available => null,
        EditorialCapabilityStatus.Unavailable => "Warning: Editorial inquiries unavailable. Provider settings are unavailable in this session.",
        EditorialCapabilityStatus.RecoveryRequired => "Warning: Provider recovery required. Remain offline and seek independent review.",
        _ => "Warning: Provider status unavailable."
    };

    public static string DiscoveryPrompt(ModelDiscoveryDisclosure disclosure)
    {
        var credentials = disclosure.Provider.Equals("chatgpt", StringComparison.OrdinalIgnoreCase)
            ? "ChatGPT credentials"
            : disclosure.Provider.Equals("openrouter", StringComparison.OrdinalIgnoreCase)
                ? "OpenRouter credentials" : "provider credentials";
        return $"Authorize Scryer to contact {disclosure.Recipient} using your {credentials} to find available models? " +
            "This does not activate a provider.";
    }

    // Keep the host's provider identifier intact; display names need not be
    // accepted as identifiers by the settings implementation.
    public static Func<Task> SavedSwitchAction(ProviderCapability provider, Func<string, Task> switchProvider) =>
        () => switchProvider(provider.Provider);

    public static string OverviewState(ProviderCapability? provider, bool isActive, bool recoveryRequired)
    {
        if (recoveryRequired || provider?.ConnectionRecoveryRequired == true) return "Recovery required";
        if (isActive) return "Active";
        if (provider is null) return "Unavailable";
        if (provider.PlatformSupport == ProviderPlatformSupport.Unsupported) return "Unsupported on this platform";
        if (provider.PlatformSupport == ProviderPlatformSupport.Unknown) return "Platform support unknown";
        return AccountState(provider, false);
    }

    public static string? PlatformState(ProviderCapability provider) => provider.PlatformSupport switch
    {
        ProviderPlatformSupport.Supported => null,
        ProviderPlatformSupport.Unsupported => "This provider is not supported on this platform.",
        _ => "Platform support for this provider is unknown; settings actions are unavailable."
    };

    public static string AccountState(ProviderCapability provider, bool recoveryRequired)
    {
        if (recoveryRequired || provider.ConnectionRecoveryRequired) return "Recovery required; account status unavailable";
        if (provider.SavedConfiguration is not null) return "Saved configuration; credentials not verified";
        return provider.HasLocalCredential ? "Credentials saved; no model selected" : "No credentials saved";
    }

    private static bool Available(ProviderCapability provider, bool recoveryRequired) =>
        !recoveryRequired && !provider.ConnectionRecoveryRequired &&
        provider.PlatformSupport == ProviderPlatformSupport.Supported;

    public static bool CanConnect(ProviderCapability provider, bool recoveryRequired) =>
        Available(provider, recoveryRequired) && provider.SupportsConnection &&
        !provider.HasLocalCredential && provider.SavedConfiguration is null;

    public static bool CanChooseModel(ProviderCapability provider, bool recoveryRequired) =>
        Available(provider, recoveryRequired) && provider.SupportsSavedModelChange &&
        provider.SupportsExactModelEntry && (provider.HasLocalCredential || provider.SavedConfiguration is not null);

    public static bool CanRemove(ProviderCapability provider, bool recoveryRequired) =>
        Available(provider, recoveryRequired) && provider.SupportsRemoval &&
        (provider.HasLocalCredential || provider.SavedConfiguration is not null);

    public static bool CanSwitch(ProviderCapability provider, bool recoveryRequired) =>
        Available(provider, recoveryRequired) && provider.SupportsSavedSwitch &&
        provider.SavedConfiguration is not null;

    public static string ActiveName(ProviderCapabilitiesSnapshot snapshot)
    {
        if (snapshot.Active is null) return "Offline";
        return snapshot.Active.Provider.ToLowerInvariant() switch
        {
            "chatgpt" => "ChatGPT",
            "openrouter" => "OpenRouter",
            _ => snapshot.Active.Provider
        };
    }
}
