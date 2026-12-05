using Scryer;

if (DevelopmentCommands.TryRun(args, Console.Out, Console.Error, out var developmentExitCode))
{
    Environment.ExitCode = developmentExitCode;
    return;
}

string? packagePath = null;
var vaultPath = "Contents";
var vaultSelected = false;
var logEnabled = false;
string? ollamaDecisionModel = null;
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--knowledge" && i + 1 < args.Length && packagePath is null)
        packagePath = args[++i];
    else if (args[i] == "--vault" && i + 1 < args.Length && !vaultSelected)
    {
        vaultPath = args[++i];
        vaultSelected = true;
    }
    else if (args[i] == "--session-log" && !logEnabled)
        logEnabled = true;
    else if (args[i] == "--ollama-decision" && i + 1 < args.Length && ollamaDecisionModel is null &&
             !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith('-') &&
             !args[i + 1].EndsWith(":cloud", StringComparison.OrdinalIgnoreCase))
        ollamaDecisionModel = args[++i];
    else
    {
        Console.Error.WriteLine("Usage: [--knowledge <sqlite-package-path> | --vault <vault-directory>] [--session-log] [--ollama-decision <local-model>]");
        Environment.ExitCode = 1;
        return;
    }
}
if (packagePath is not null && vaultSelected)
{
    Console.Error.WriteLine("Choose either --knowledge or --vault, not both.");
    Environment.ExitCode = 1;
    return;
}
StreamWriter? log = null;
SessionLogWriter? sessionOutput = null;
var terminal = Console.Out;
KnowledgePackageLease? package = null;
try
{
    if (logEnabled)
    {
        // The explicit flag authorizes replacing the fixed session log.
        log = new StreamWriter("scryer-session.log", append: false) { AutoFlush = true };
        sessionOutput = new SessionLogWriter(terminal, log);
    }
    TextWriter output = sessionOutput ?? terminal;
    if (packagePath is null)
    {
        package = KnowledgePackageLease.Compile(vaultPath);
        output.WriteLine($"Compiled {package.DocumentCount} Markdown files ({package.SectionCount} sections, {package.WarningCount} metadata warnings).");
        if (package.WarningCount > 0)
            output.WriteLine("Use --compile-vault to inspect metadata warnings.");
    }
    else package = KnowledgePackageLease.UseExisting(packagePath);
    output.WriteLine("SCRYER ONLINE — SQLite prototype");
    output.WriteLine("Type help for commands. Matching excerpts may be sent to the model provider.");
    if (logEnabled) output.WriteLine("Session logging enabled: scryer-session.log (replaced on each logged launch).");
    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    using var decisionClient = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
    var key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
    var diagnostics = Environment.GetEnvironmentVariable("SCRYER_DIAGNOSTICS") == "1" ? Console.Error : null;
    if (diagnostics is not null)
        diagnostics.WriteLine("WARNING: composition diagnostics may expose model output and sensitive setting data.");
    IIntentParser intentParser = ollamaDecisionModel is null
        ? new OpenRouterParser(key, client)
        : new OllamaDecisionParser(decisionClient, ollamaDecisionModel);
    if (ollamaDecisionModel is not null)
        output.WriteLine($"Intent parser: local Ollama ({ollamaDecisionModel}); scry composition still uses OpenRouter.");
    var shell = new Shell(output, intentParser,
        new ScryLookup(new SqliteKnowledgeSearch(package.Path), new OpenRouterComposer(key, client, diagnostics)));
    Action<string?>? recordInput = sessionOutput is null ? null : sessionOutput.RecordInput;
    new InteractiveSession(Console.In, output, shell, recordInput).Run();
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
{
    Console.Error.WriteLine($"Could not start Scryer: {e.Message}");
    Environment.ExitCode = 1;
}
finally
{
    log?.Dispose();
    if (package is not null)
    {
        try { package.Dispose(); }
        catch (IOException) { Console.Error.WriteLine("Could not remove the temporary knowledge package."); }
        catch (UnauthorizedAccessException) { Console.Error.WriteLine("Could not remove the temporary knowledge package."); }
    }
}
