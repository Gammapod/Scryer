using Scryer;

namespace Scryer.Desktop.View;

public static class ProviderMenuPresentation
{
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
