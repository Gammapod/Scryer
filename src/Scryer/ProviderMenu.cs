namespace Scryer;

// One explicit choice per visit; inputs are never sent to a model.
public static class ProviderMenu
{
    public static string Run(TextReader input, TextWriter output, string? provider, string? chatModel,
        string routerModel, Func<string, string, bool, string> manage, bool routerReasoningLow = false,
        bool chatStreaming = false, bool chatReasoningLow = false, bool routerReasoningAvailable = true)
    {
        output.WriteLine($"Provider: {provider ?? "offline"}; OpenRouter model: {routerModel}; ChatGPT model: {chatModel ?? "not selected"}.");
        output.WriteLine($"OpenRouter reasoning request for this model: {(routerReasoningAvailable ? routerReasoningLow ? "low" : "provider default" : "unavailable")} (provider may not honor it).");
        output.WriteLine($"ChatGPT answer provisional streaming: {(chatStreaming ? "on" : "off")}; reasoning request: {(chatReasoningLow ? "low" : "provider default")} for the displayed model. OpenRouter streaming is not implemented.");
        output.WriteLine("Streaming displays unvalidated text and session logs record it. Reasoning support is unverified.");
        output.WriteLine("1. Offline  2. OpenRouter  3. ChatGPT  4. Choose ChatGPT model");
        output.WriteLine("5. Remove saved OpenRouter key  6. Sign out ChatGPT  0. Cancel");
        output.WriteLine("7. Choose OpenRouter model (session only)");
        output.WriteLine("8. Set OpenRouter reasoning request for this model");
        output.WriteLine("9. Set ChatGPT answer provisional streaming for this model");
        output.WriteLine("10. Set ChatGPT reasoning request for this model");
        output.Write("Choice: ");
        output.Flush();
        var choice = input.ReadLine()?.Trim();
        if (choice == "10")
        {
            if (chatModel is null) return "Choose a ChatGPT model first.";
            output.WriteLine("1. Provider default  2. Request low (may be unsupported or ignored)  0. Cancel");
            return input.ReadLine()?.Trim() switch
            {
                "1" => manage("chat-reasoning", chatModel, false),
                "2" => manage("chat-reasoning", chatModel, true),
                _ => "Canceled; settings unchanged."
            };
        }
        if (choice == "9")
        {
            if (chatModel is null) return "Choose a ChatGPT model first.";
            output.WriteLine("Provisional text is unvalidated, may be rejected, and is recorded in session logs. 1. Off  2. On  0. Cancel");
            return input.ReadLine()?.Trim() switch
            {
                "1" => manage("chat-stream", chatModel, false),
                "2" => manage("chat-stream", chatModel, true),
                _ => "Canceled; settings unchanged."
            };
        }
        if (choice == "8")
        {
            output.WriteLine("1. Provider default  2. Request low (may be unsupported or ignored)  0. Cancel");
            return input.ReadLine()?.Trim() switch
            {
                "1" => manage("router-reasoning", "", false),
                "2" => manage("router-reasoning", "", true),
                _ => "Canceled; settings unchanged."
            };
        }
        if (choice == "7")
        {
            output.Write("OpenRouter model ID (blank to cancel): ");
            output.Flush();
            var model = input.ReadLine()?.Trim();
            if (string.IsNullOrEmpty(model)) return "Canceled; settings unchanged.";
            var consent = false;
            if (!ProviderManager.IsFreeRouterModel(model))
            {
                output.WriteLine("This model may incur charges. Check current pricing and account limits. Allow paid calls for this session? [y/N]");
                consent = string.Equals(input.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase);
                if (!consent) return "Canceled; settings unchanged.";
            }
            return manage("router-model", model, consent);
        }
        if (choice is "5" or "6")
        {
            output.WriteLine(choice == "5"
                ? "Remove the local key? It is not revoked; an environment key is unaffected. [y/N]"
                : "Sign out ChatGPT? This attempts network revocation. [y/N]");
            if (!string.Equals(input.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
                return "Canceled; provider and credentials unchanged.";
        }
        return choice switch
        {
            "1" => manage("offline", "", false),
            "2" => manage("connect", "openrouter", false),
            "3" => manage("connect", "chatgpt", false),
            "4" => manage("model", "chatgpt", false),
            "5" => manage("disconnect", "openrouter", true),
            "6" => manage("disconnect", "chatgpt", true),
            _ => "Canceled; provider and credentials unchanged."
        };
    }
}
