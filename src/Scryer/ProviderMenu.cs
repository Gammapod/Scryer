namespace Scryer;

// One explicit choice per visit; inputs are never sent to a model.
public static class ProviderMenu
{
    public static string Run(TextReader input, TextWriter output, string? provider, string? chatModel,
        string routerModel, Func<string, string, bool, string> manage)
    {
        output.WriteLine($"Provider: {provider ?? "offline"}; OpenRouter model: {routerModel}; ChatGPT model: {chatModel ?? "not selected"}.");
        output.WriteLine("Live response streaming: not implemented. Reasoning controls: not implemented.");
        output.WriteLine("1. Offline  2. OpenRouter  3. ChatGPT  4. Choose ChatGPT model");
        output.WriteLine("5. Remove saved OpenRouter key  6. Sign out ChatGPT  0. Cancel");
        output.WriteLine("7. Choose OpenRouter model (session only)");
        output.Write("Choice: ");
        output.Flush();
        var choice = input.ReadLine()?.Trim();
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
