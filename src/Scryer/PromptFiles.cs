namespace Scryer;

public static class PromptFiles
{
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
