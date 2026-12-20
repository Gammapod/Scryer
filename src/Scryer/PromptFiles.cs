namespace Scryer;

public static class PromptFiles
{
    public static string Instructions(string task) => Instructions(task, Read);

    internal static string Instructions(string task, Func<string, string> read) => string.Join("\n\n",
        (task == "oracle"
            ? new[] { "contract.md", "entry-output.md", "oracle.md" }
            : task == "speculate"
            ? new[] { "contract.md", "entry-output.md", "speculate.md" }
            : task == "apocrypha"
                ? new[] { "contract.md", "entry-output.md", "apocrypha.md" }
            : task == "scry-edge-walk"
                ? new[] { "contract.md", "scry-factual.md", "scry-edge-walk.md" }
                : new[] { "contract.md", "scry-factual.md", "entry-output.md" })
        .Select(read));

    public static string Read(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "prompts", name);
        if (File.Exists(path)) return File.ReadAllText(path);
        using var stream = typeof(PromptFiles).Assembly.GetManifestResourceStream("Scryer.Prompts." + name)
            ?? throw new IOException("Prompt resource is unavailable.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
