using Scryer;

namespace Scryer.Desktop.View;

public static class ProviderMenuPresentation
{
    // The host determines which integrations exist in this build. Keep unknown
    // future providers hidden until their presentation is deliberately designed.
    public static IReadOnlyList<string> VisibleProviderNames(ProviderCapabilitiesSnapshot snapshot) =>
        new[] { "ChatGPT", "OpenRouter" }
            .Where(name => snapshot.Providers.Any(provider =>
                string.Equals(provider.Provider, name, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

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
