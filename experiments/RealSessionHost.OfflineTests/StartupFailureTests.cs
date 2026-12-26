using RealSessionHost;

internal static class StartupFailureTests
{
    internal static void Run()
    {
        foreach (var provider in new[] { "chatgpt", "openrouter" })
        {
            var text = StartupWindow.StartupFailureMessage(
                new LaunchRequest(new(provider, "synthetic-model"), "synthetic-source") { EnableSavedSettings = true });
            Check(text.Contains("desktop", StringComparison.OrdinalIgnoreCase) &&
                text.Contains("--offline", StringComparison.Ordinal) &&
                text.Contains("recovery", StringComparison.OrdinalIgnoreCase) &&
                !text.Contains("Scryer CLI", StringComparison.Ordinal) &&
                !text.Contains("--settings", StringComparison.Ordinal));
        }
        var savedOffline = StartupWindow.StartupFailureMessage(
            new LaunchRequest(new("offline", ""), "") { Bundled = true, EnableSavedSettings = true });
        Check(savedOffline.Contains("--offline", StringComparison.Ordinal) &&
            savedOffline.Contains("recovery", StringComparison.OrdinalIgnoreCase) &&
            !savedOffline.Contains("--settings", StringComparison.Ordinal));
        var local = StartupWindow.StartupFailureMessage(new LaunchRequest(new("offline", ""), "") { Bundled = true });
        Check(local.Contains("No provider", StringComparison.Ordinal) &&
            !local.Contains("provider-configuration.json", StringComparison.Ordinal));
        Console.WriteLine("PASS startup failure guidance for online and offline modes");
    }

    private static void Check(bool value)
    {
        if (!value) throw new Exception("Incorrect startup failure guidance.");
    }
}
