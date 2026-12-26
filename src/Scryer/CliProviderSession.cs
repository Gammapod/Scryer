namespace Scryer;

/// <summary>Shared interactive provider routing; the caller owns the lease and session lifetime.</summary>
public sealed class CliProviderSession
{
    private readonly CliProtectedWrites writes;
    private readonly TextReader input;
    private readonly TextWriter output;
    private readonly ChatGptModelSettings chatSettings;
    private readonly ProvisionalDisplay provisionalDisplay;
    private readonly bool openRouterAvailable;
    private readonly bool chatGptAvailable;
    public ProviderManager Manager { get; }

    public CliProviderSession(CliProtectedWrites writes, ProviderSelectionStore selectionStore,
        ProviderSelection selection, SelectedComposer selected, string routerModel,
        Func<string, string, bool, ProviderPrepared?> prepare, Func<string, string> remove,
        Func<string, IEntryComposer> createRouter, ProviderReasoningSettings reasoning,
        ChatGptModelSettings chatSettings, ProvisionalDisplay provisionalDisplay, TextReader input, TextWriter output,
        bool openRouterAvailable, bool chatGptAvailable)
    {
        this.writes = writes;
        this.input = input;
        this.output = output;
        this.chatSettings = chatSettings;
        this.provisionalDisplay = provisionalDisplay;
        this.openRouterAvailable = openRouterAvailable;
        this.chatGptAvailable = chatGptAvailable;
        Manager = new ProviderManager(selection, selected, routerModel,
            next => writes.SaveSelection(selectionStore, next), prepare, remove, createRouter, reasoning);
    }

    public string Manage(string action, string provider, bool forget)
    {
        if (action == "menu")
            return ProviderMenu.Run(input, output, Manager.Selection.Provider,
                Manager.Selection.ChatGptModel, Manager.RouterModel, Manage,
                Manager.Reasoning.Available && Manager.Reasoning.IsLow(Manager.RouterModel),
                Manager.Selection.ChatGptModel is { } chatModel && provisionalDisplay.IsEnabled(chatModel),
                Manager.Selection.ChatGptModel is { } chatReasonModel && chatSettings.Get(chatReasonModel).LowReasoning,
                Manager.Reasoning.Available);
        if (action is "chat-stream" or "chat-reasoning")
        {
            if (Manager.Selection.ChatGptModel != provider) return "Choose a ChatGPT model first.";
            var current = chatSettings.Get(provider);
            writes.Run(() => chatSettings.Save(provider, action == "chat-stream" ? current with { Streaming = forget }
                : current with { LowReasoning = forget }));
            return action == "chat-stream"
                ? $"ChatGPT answer provisional streaming {(forget ? "on" : "off")} for this model."
                : $"ChatGPT reasoning request set to {(forget ? "low" : "provider default")} for this model; provider support is not verified.";
        }
        if (provider == "openrouter" && !openRouterAvailable)
            return "Guided OpenRouter connection management currently supports Windows and macOS only.";
        if (provider == "chatgpt" && !chatGptAvailable)
            return "Guided ChatGPT connection management currently supports Windows only.";
        string result = "";
        writes.EnsureHealthy();
        try
        {
            if (action == "router-reasoning")
                writes.Run(() =>
                {
                    result = Manager.Manage(action, provider, forget);
                    if (result.StartsWith("Could not save", StringComparison.Ordinal))
                        throw new InvalidOperationException("Settings write was not confirmed.");
                });
            else result = Manager.Manage(action, provider, forget);
        }
        finally { writes.EnsureHealthy(); }
        return result;
    }

    public void RunCredentialOperation(Func<Task<bool>> operation) =>
        writes.RunAsync(operation).GetAwaiter().GetResult();
}
