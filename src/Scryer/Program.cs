using Scryer;

if (args.Length > 0 && args[0] == "--chatgpt-logout")
{
    if (args.Length != 1)
    {
        Console.Error.WriteLine("Usage: --chatgpt-logout");
        Environment.ExitCode = 1;
    }
    else Environment.ExitCode = await ChatGptLogoutCommand.RunAsync(Console.Out, Console.Error);
    return;
}

if (args.Length > 0 && args[0] == "--chatgpt-models")
{
    if (args.Length != 1)
    {
        Console.Error.WriteLine("Usage: --chatgpt-models");
        Environment.ExitCode = 1;
    }
    else Environment.ExitCode = await ChatGptModelsCommand.RunAsync(Console.Out, Console.Error);
    return;
}

if (args.Length > 0 && args[0] == "--chatgpt-login")
{
    if (args.Length != 1)
    {
        Console.Error.WriteLine("Usage: --chatgpt-login");
        Environment.ExitCode = 1;
    }
    else Environment.ExitCode = await ChatGptLoginCommand.RunAsync(Console.Out, Console.Error);
    return;
}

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
string? chatGptModel = null;
string? openRouterModel = null;
var allowPaid = false;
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
    else if (args[i] == "--chatgpt-model" && i + 1 < args.Length && chatGptModel is null &&
             !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith('-'))
        chatGptModel = args[++i];
    else if (args[i] == "--openrouter-model" && i + 1 < args.Length && openRouterModel is null &&
             !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith('-'))
        openRouterModel = args[++i];
    else if (args[i] == "--allow-paid" && !allowPaid)
        allowPaid = true;
    else
    {
        Console.Error.WriteLine("Usage: [--knowledge <sqlite-package-path> | --vault <vault-directory>] [--session-log] [--ollama-decision <local-model>] [--chatgpt-model <model> | --openrouter-model <model> [--allow-paid]]");
        Environment.ExitCode = 1;
        return;
    }
}
if (chatGptModel is not null && (openRouterModel is not null || allowPaid))
{
    Console.Error.WriteLine("Choose ChatGPT or OpenRouter composition, not both.");
    Environment.ExitCode = 1;
    return;
}
if (allowPaid && openRouterModel is null)
{
    Console.Error.WriteLine("--allow-paid requires --openrouter-model.");
    Environment.ExitCode = 1;
    return;
}
if (openRouterModel is not null && openRouterModel != "openrouter/free" &&
    !openRouterModel.EndsWith(":free", StringComparison.Ordinal) && !allowPaid)
{
    Console.Error.WriteLine("This OpenRouter model may be paid; add --allow-paid to explicitly consent.");
    Environment.ExitCode = 1;
    return;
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
        output.WriteLine($"Compiled {package.DocumentCount} Markdown files ({package.SectionCount} sections, {package.WarningCount} warnings).");
        if (package.WarningCount > 0)
            output.WriteLine("Use --compile-vault to inspect warnings.");
    }
    else package = KnowledgePackageLease.UseExisting(packagePath);
    output.WriteLine("SCRYER ONLINE — SQLite prototype");
    output.WriteLine("Type help for commands. Selected excerpts or full article bodies may be sent to the model provider.");
    if (logEnabled) output.WriteLine("Session logging enabled: scryer-session.log (replaced on each logged launch).");
    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    using var decisionClient = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
    using var chatGptClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
    var key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
    var diagnostics = Environment.GetEnvironmentVariable("SCRYER_DIAGNOSTICS") == "1" ? Console.Error : null;
    if (diagnostics is not null)
        diagnostics.WriteLine("WARNING: composition diagnostics may expose model output and sensitive setting data.");
    IIntentParser intentParser = ollamaDecisionModel is null
        ? new OpenRouterParser(key, client)
        : new OllamaDecisionParser(decisionClient, ollamaDecisionModel);
    if (ollamaDecisionModel is not null)
        output.WriteLine(chatGptModel is null
            ? $"Intent parser: local Ollama ({ollamaDecisionModel}); scry composition still uses OpenRouter."
            : $"Intent parser: local Ollama ({ollamaDecisionModel}).");
    IEntryComposer composer = new OpenRouterComposer(key, client, diagnostics, openRouterModel ?? "openrouter/free");
    if (openRouterModel is not null)
        output.WriteLine($"OpenRouter composition: {openRouterModel}" +
            (allowPaid ? " (paid calls explicitly enabled; verify pricing and account limits)." : " (free model selected)."));
    if (chatGptModel is not null)
    {
        output.WriteLine($"ChatGPT composition: {chatGptModel} (uses your ChatGPT plan; selected excerpts or article bodies are sent to OpenAI).");
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        composer = new ChatGptSavedComposer(new ChatGptWindowsCredentialStore(Path.Combine(root, "Scryer")), chatGptClient, chatGptModel);
    }
    var search = new SqliteKnowledgeSearch(package.Path);
    var shell = new Shell(output, intentParser,
        new ScryLookup(search, composer), new Speculation(search, (ISpeculationComposer)composer));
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
