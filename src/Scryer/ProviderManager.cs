namespace Scryer;

public sealed record ProviderPrepared(IEntryComposer Composer, string? ChatGptModel);

// Owns the commit boundary. Authentication, storage and composer construction
// are injected so failure paths can be tested without accounts or network calls.
public sealed class ProviderManager(
    ProviderSelection selection,
    SelectedComposer selected,
    string routerModel,
    Action<ProviderSelection> save,
    Func<string, string, bool, ProviderPrepared?> prepare,
    Func<string, string> remove,
    Func<string, IEntryComposer> createRouter,
    ProviderReasoningSettings? reasoning = null)
{
    public ProviderReasoningSettings Reasoning { get; } = reasoning ?? new();
    public ProviderSelection Selection { get; private set; } = selection;
    public string RouterModel { get; private set; } = routerModel;

    public static bool IsFreeRouterModel(string model) =>
        model == "openrouter/free" || model.EndsWith(":free", StringComparison.Ordinal);

    public string Manage(string action, string provider, bool consent)
    {
        try
        {
            if (action == "router-reasoning")
            {
                if (!Reasoning.Available)
                    return "OpenRouter model settings are unavailable; repair the settings file before changing them.";
                Reasoning.SetLow(RouterModel, consent);
                return consent
                    ? "OpenRouter low reasoning requested for this model; support is not verified."
                    : "OpenRouter reasoning set to provider default for this model.";
            }
            if (action == "router-model")
            {
                if (provider.Length is < 1 or > 256 || provider.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
                    return "Invalid OpenRouter model; settings unchanged.";
                if (!IsFreeRouterModel(provider) && !consent)
                    return "Paid-use consent required; settings unchanged.";
                var composer = Selection.Provider == "openrouter" ? createRouter(provider) : null;
                RouterModel = provider;
                if (composer is not null) selected.Current = composer;
                return "OpenRouter model changed for this session only.";
            }
            if (action == "offline")
            {
                Commit(Selection with { Provider = null }, null);
                return "Offline selected; saved credentials retained.";
            }
            if (action == "disconnect" && provider is "openrouter" or "chatgpt")
            {
                if (Selection.Provider == provider) Commit(Selection with { Provider = null }, null);
                return consent ? remove(provider) : $"{provider} disconnected if selected; saved credentials retained.";
            }
            if ((action == "connect" && provider is "openrouter" or "chatgpt") ||
                (action == "model" && provider == "chatgpt"))
            {
                var prepared = prepare(provider, RouterModel, action == "model");
                if (prepared is null) return "Provider setup canceled or failed; the current provider was unchanged.";
                if (provider == "chatgpt" && string.IsNullOrWhiteSpace(prepared.ChatGptModel))
                    return "No ChatGPT model selected; the current provider was unchanged.";
                var next = provider == "chatgpt"
                    ? new ProviderSelection(provider, prepared.ChatGptModel)
                    : Selection with { Provider = provider };
                Commit(next, prepared.Composer);
                return $"{provider} connected.";
            }
            return "Invalid provider setting; settings unchanged.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or
            System.Security.Cryptography.CryptographicException or InvalidOperationException or ScryException or System.Text.Json.JsonException)
        {
            if (action == "router-reasoning")
                return "Could not save OpenRouter model settings; the previous setting remains in effect. Check local settings storage.";
            return "Could not update provider connection. Check credentials and network access; try again.";
        }
    }

    private void Commit(ProviderSelection next, IEntryComposer? composer)
    {
        save(next);
        Selection = next;
        selected.Current = composer;
    }
}
