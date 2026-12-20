using Scryer;

static string ApplicationVersion() =>
    typeof(Shell).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
        .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion
    ?? typeof(Shell).Assembly.GetName().Version?.ToString() ?? "unknown";

if (args.Length > 0 && args[0] == "--version")
{
    if (args.Length != 1)
    {
        Console.Error.WriteLine("Usage: --version");
        Environment.ExitCode = 1;
    }
    else Console.WriteLine($"Scryer {ApplicationVersion()}");
    return;
}

if (args.Length > 0 && args[0] == "--openrouter-login")
{
    if (args.Length != 1)
    {
        Console.Error.WriteLine("Usage: --openrouter-login");
        Environment.ExitCode = 1;
    }
    else
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root))
        {
            Console.Error.WriteLine("Could not locate the local application-data directory.");
            Environment.ExitCode = 1;
        }
        else
        {
            IOpenRouterKeyStore? store = OperatingSystem.IsWindows()
                ? new OpenRouterWindowsKeyStore(Path.Combine(root, "Scryer"))
                : OperatingSystem.IsMacOS() ? new OpenRouterMacKeyStore() : null;
            if (store is null)
            {
                Console.Error.WriteLine("Guided OpenRouter sign-in currently supports Windows and macOS only.");
                Environment.ExitCode = 1;
            }
            else Environment.ExitCode = await OpenRouterLogin.ConnectAsync(store, Console.Out, Console.Error) ? 0 : 1;
        }
    }
    return;
}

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
var researchTraceEnabled = false;
var timingTraceEnabled = false;
string? ollamaDecisionModel = null;
string? decisionWorkerPath = null;
string? decisionModelPath = null;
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
    else if (args[i] == "--dev-research-trace" && !researchTraceEnabled)
        researchTraceEnabled = true;
    else if (args[i] == "--dev-selection-timing" && !timingTraceEnabled)
        timingTraceEnabled = true;
    else if (args[i] == "--ollama-decision" && i + 1 < args.Length && ollamaDecisionModel is null &&
             !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith('-') &&
             !args[i + 1].EndsWith(":cloud", StringComparison.OrdinalIgnoreCase))
        ollamaDecisionModel = args[++i];
    else if (args[i] == "--decision-worker" && i + 1 < args.Length && decisionWorkerPath is null &&
             !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith('-'))
        decisionWorkerPath = args[++i];
    else if (args[i] == "--decision-model" && i + 1 < args.Length && decisionModelPath is null &&
             !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith('-'))
        decisionModelPath = args[++i];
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
        Console.Error.WriteLine("Usage: [--knowledge <sqlite-package-path> | --vault <vault-directory>] [--session-log] [--dev-research-trace] [--dev-selection-timing] [--ollama-decision <local-model>] [--decision-worker <executable> --decision-model <path>] [--chatgpt-model <model> | --openrouter-model <model> [--allow-paid]]");
        Environment.ExitCode = 1;
        return;
    }
}
if ((decisionWorkerPath is null) != (decisionModelPath is null))
{
    Console.Error.WriteLine("--decision-worker and --decision-model must be supplied together.");
    Environment.ExitCode = 1;
    return;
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
if (openRouterModel is not null && !ProviderManager.IsFreeRouterModel(openRouterModel) && !allowPaid)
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
    using var decisionWorker = decisionWorkerPath is null ? null : DecisionWorker.Start(decisionWorkerPath, decisionModelPath!);
    if (decisionWorker is not null)
        output.WriteLine("Answer coverage observer ready; accepted inquiries and answers are sent to the local worker.");
    var version = ApplicationVersion().Split('+')[0];
    output.WriteLine("╭─ SCRYER ─────────────────────╮");
    output.WriteLine($"  Scryer v{version} online");
    if (packagePath is null)
    {
        package = vaultSelected ? null : KnowledgePackageLease.UseBundled();
        if (package is null)
        {
            package = KnowledgePackageLease.Compile(vaultPath);
            output.WriteLine($"Compiled {package.DocumentCount} Markdown files ({package.SectionCount} sections, {package.WarningCount} warnings).");
            if (package.WarningCount > 0)
                output.WriteLine("Use --compile-vault to inspect warnings.");
        }
        else output.WriteLine("Using bundled knowledge package.");
    }
    else package = KnowledgePackageLease.UseExisting(packagePath);
    var catalog = VaultRecordCatalog.Load(package.Path);
    var records = catalog?.CreateSession();
    if (logEnabled) output.WriteLine("Session logging enabled: scryer-session.log (replaced on each logged launch).");
    if (researchTraceEnabled) Console.Error.WriteLine("WARNING: development research trace exposes inquiries, source text, paths and other sensitive setting data on standard error.");
    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    using var decisionClient = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
    using var chatGptClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
    var key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
    var localRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    var chatSettings = ChatGptModelSettings.Load(!string.IsNullOrWhiteSpace(localRoot)
        ? Path.Combine(localRoot, "Scryer") : null);
    if (!chatSettings.Available)
        output.WriteLine("ChatGPT model settings unavailable; streaming is off and reasoning uses provider default. Settings cannot be changed until the file is repaired.");
    ProviderSelectionStore? selectionStore = !string.IsNullOrWhiteSpace(localRoot)
        ? new ProviderSelectionStore(Path.Combine(localRoot, "Scryer")) : null;
    ProviderSelection selection;
    try { selection = selectionStore?.Load() ?? new("openrouter", null); }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException)
    {
        Console.Error.WriteLine("Could not read provider selection; no provider was selected.");
        selection = new(null, null);
    }
    if (chatGptModel is not null) selection = new("chatgpt", chatGptModel);
    else if (openRouterModel is not null) selection = selection with { Provider = "openrouter" };
    IOpenRouterKeyStore? openRouterStore = OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(localRoot)
        ? new OpenRouterWindowsKeyStore(Path.Combine(localRoot, "Scryer"))
        : OperatingSystem.IsMacOS() ? new OpenRouterMacKeyStore() : null;
    if (string.IsNullOrWhiteSpace(key) && openRouterStore is not null)
    {
        try
        {
            if (openRouterStore.HasKey) key = openRouterStore.Load();
            else if (selection.Provider == "openrouter" && !Console.IsInputRedirected)
            {
                output.Write("No OpenRouter connection found. Connect in your browser? [y/N] ");
                output.Flush();
                if (string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase) &&
                    await OpenRouterLogin.ConnectAsync(openRouterStore, output, Console.Error))
                    key = openRouterStore.Load();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or
            System.Security.Cryptography.CryptographicException or InvalidOperationException)
        {
            Console.Error.WriteLine("Could not read the saved OpenRouter key. Check your account and credential store.");
        }
    }
    var diagnostics = Environment.GetEnvironmentVariable("SCRYER_DIAGNOSTICS") == "1" ? Console.Error : null;
    if (diagnostics is not null)
        diagnostics.WriteLine("WARNING: composition diagnostics may expose model output and sensitive setting data.");
    IIntentParser? intentParser = ollamaDecisionModel is null
        ? null
        : new OllamaDecisionParser(decisionClient, ollamaDecisionModel);
    if (ollamaDecisionModel is not null)
        output.WriteLine(selection.Provider == "openrouter"
            ? $"Intent parser: local Ollama ({ollamaDecisionModel}); scry composition still uses OpenRouter."
            : $"Intent parser: local Ollama ({ollamaDecisionModel}).");
    var reasoningSettings = ProviderReasoningSettings.Load(!string.IsNullOrWhiteSpace(localRoot)
        ? Path.Combine(localRoot, "Scryer") : null);
    if (!reasoningSettings.Available)
        output.WriteLine("OpenRouter model settings unavailable; requests are disabled until the settings file is repaired.");
    var initialRouterModel = openRouterModel ?? "openrouter/free";
    var routerComposer = new OpenRouterComposer(key, client, diagnostics, initialRouterModel,
        () => reasoningSettings.IsLow(initialRouterModel));
    var selectedComposer = new SelectedComposer();
    var provisionalDisplay = new ProvisionalDisplay(output, model => chatSettings.Get(model).Streaming);
    ChatGptWindowsCredentialStore? chatStore = OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(localRoot)
        ? new ChatGptWindowsCredentialStore(Path.Combine(localRoot, "Scryer")) : null;
    if (selection.Provider == "openrouter") selectedComposer.Current = routerComposer;
    if (openRouterModel is not null)
        output.WriteLine($"OpenRouter composition: {openRouterModel}" +
            (allowPaid ? " (paid calls explicitly enabled; verify pricing and account limits)." : " (free model selected)."));
    if (selection.Provider == "chatgpt" && selection.ChatGptModel is not null)
    {
        if (chatStore is not null)
        {
            output.WriteLine($"ChatGPT composition: {selection.ChatGptModel} (uses your ChatGPT plan; selected excerpts or article bodies are sent to OpenAI).");
            var initialChatModel = selection.ChatGptModel;
            selectedComposer.Current = new ChatGptSavedComposer(chatStore, chatGptClient, initialChatModel,
                chunk => provisionalDisplay.Write(initialChatModel, chunk),
                () => provisionalDisplay.IsEnabled(initialChatModel),
                () => chatSettings.Get(initialChatModel).LowReasoning);
        }
        else output.WriteLine($"ChatGPT composition: {selection.ChatGptModel} (currently unavailable on this platform).");
    }
    output.WriteLine(selection.Provider switch
    {
        "openrouter" when !string.IsNullOrWhiteSpace(key) => "Aethernet: OpenRouter configured (connection not verified).",
        "openrouter" => "Aethernet: OpenRouter selected; no API key available. Set OPENROUTER_API_KEY or use connect.",
        "chatgpt" when selection.ChatGptModel is not null && chatStore is not null =>
            "Aethernet: ChatGPT configured (connection not verified).",
        "chatgpt" => "Aethernet: ChatGPT selected but unavailable or not configured. Use connect.",
        _ => "Aethernet: no provider selected. Use connect."
    });
    output.WriteLine("Selected excerpts or full article bodies may be sent to the model provider.");
    if (selection.Provider == "chatgpt" && selection.ChatGptModel is { } activeChat && chatSettings.Get(activeChat).Streaming)
        output.WriteLine("ChatGPT answer streaming is on: unvalidated text appears immediately and session logs record it.");
    output.WriteLine("Type help for commands.");
    output.WriteLine("╰──────────────────────────────╯");
    output.WriteLine();
    output.WriteLine("Awaiting query");
    output.WriteLine(InterfaceContext.Greeting);
    var search = new SqliteKnowledgeSearch(package.Path);
    IKnowledgeSearch scrySearch = records is null ? search :
        new RecordKnowledgeSearch(search, () => records.OpenedRecords()
            .Select(r => new PrimaryRecordSource(r.Descriptor.Id, r.Descriptor.Name, r.Descriptor.Type, r.Payload)).ToArray());
    ProviderManager? providerManager = null;
    IEntryComposer CreateRouter(string model) =>
        new OpenRouterComposer((selectedComposer.Current as OpenRouterComposer)?.ApiKey, client, diagnostics, model,
            () => reasoningSettings.IsLow(model));
    ProviderPrepared? PrepareProvider(string provider, string model, bool forceModel)
    {
        var environmentKey = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
        if (provider == "openrouter")
        {
            if (openRouterStore is null)
                throw new ScryException("Guided OpenRouter connection management is unavailable.");
            var nextKey = environmentKey;
            if (string.IsNullOrWhiteSpace(nextKey))
            {
                if (!openRouterStore.HasKey &&
                    !OpenRouterLogin.ConnectAsync(openRouterStore, output, Console.Error).GetAwaiter().GetResult())
                    return null;
                nextKey = openRouterStore.Load();
            }
            // A new composer avoids mutating the active composer if persistence fails.
            return new ProviderPrepared(new OpenRouterComposer(nextKey, client, diagnostics, model,
                () => reasoningSettings.IsLow(model)), null);
        }
        if (chatStore is null) throw new ScryException("ChatGPT connection management is unavailable.");
        if (!chatStore.HasCredentials || string.IsNullOrWhiteSpace(chatStore.Load().RefreshToken))
            if (ChatGptLoginCommand.RunAsync(output, Console.Error).GetAwaiter().GetResult() != 0)
                return null;
        var credentials = ChatGptTokenRefresh.EnsureFreshAsync(chatStore, chatGptClient, DateTimeOffset.UtcNow, CancellationToken.None).GetAwaiter().GetResult();
        var models = new ChatGptModelCatalog(chatGptClient).ListAsync(credentials.AccessToken, CancellationToken.None).GetAwaiter().GetResult();
        var chosen = providerManager!.Selection.ChatGptModel;
        if (forceModel || chosen is null || !models.Any(m => m.Slug == chosen))
        {
            if (models.Count == 0) return null;
            output.WriteLine("Choose a ChatGPT model (or press Enter to cancel):");
            for (var i = 0; i < models.Count; i++) output.WriteLine($"{i + 1}. {models[i].DisplayName}");
            output.Write("Model number: ");
            output.Flush();
            if (!int.TryParse(Console.ReadLine(), out var number) || number < 1 || number > models.Count)
                return null;
            chosen = models[number - 1].Slug;
        }
        return new ProviderPrepared(new ChatGptSavedComposer(chatStore, chatGptClient, chosen,
            chunk => provisionalDisplay.Write(chosen, chunk),
            () => provisionalDisplay.IsEnabled(chosen), () => chatSettings.Get(chosen).LowReasoning), chosen);
    }
    string RemoveCredentials(string provider)
    {
        if (provider == "openrouter")
        {
            if (openRouterStore is null) throw new ScryException("OpenRouter credential storage is unavailable.");
            var removed = openRouterStore.Delete();
            key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
            return (removed ? "Saved OpenRouter key removed from this device." : "No saved OpenRouter key found.") +
                " This does not revoke the key; revoke it at https://openrouter.ai/keys." +
                (!string.IsNullOrWhiteSpace(key) ? " OPENROUTER_API_KEY remains set separately." : "");
        }
        if (chatStore is null) throw new ScryException("ChatGPT credential storage is unavailable.");
        if (!chatStore.HasCredentials) return "No saved ChatGPT login found.";
        var result = ChatGptLogoutCommand.RunAsync(output, Console.Error).GetAwaiter().GetResult();
        return result == 0 ? "ChatGPT signed out; account registration retained." :
            "ChatGPT revocation was not confirmed; credentials were retained for retry.";
    }
    providerManager = new ProviderManager(selection, selectedComposer, openRouterModel ?? "openrouter/free",
        next => (selectionStore ?? throw new InvalidOperationException()).Save(next),
        PrepareProvider, RemoveCredentials, CreateRouter, reasoningSettings);
    string ManageProvider(string action, string provider, bool forget)
    {
        if (action == "menu")
            return ProviderMenu.Run(Console.In, output, providerManager.Selection.Provider,
                providerManager.Selection.ChatGptModel, providerManager.RouterModel, ManageProvider,
                providerManager.Reasoning.Available && providerManager.Reasoning.IsLow(providerManager.RouterModel),
                providerManager.Selection.ChatGptModel is { } chatModel && provisionalDisplay.IsEnabled(chatModel),
                providerManager.Selection.ChatGptModel is { } chatReasonModel && chatSettings.Get(chatReasonModel).LowReasoning,
                providerManager.Reasoning.Available);
        if (action is "chat-stream" or "chat-reasoning")
        {
            if (providerManager.Selection.ChatGptModel != provider)
                return "Choose a ChatGPT model first.";
            try
            {
                var current = chatSettings.Get(provider);
                chatSettings.Save(provider, action == "chat-stream" ? current with { Streaming = forget }
                    : current with { LowReasoning = forget });
                return action == "chat-stream"
                    ? $"ChatGPT answer provisional streaming {(forget ? "on" : "off")} for this model."
                    : $"ChatGPT reasoning request set to {(forget ? "low" : "provider default")} for this model; provider support is not verified.";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
            { return "Could not save ChatGPT model settings; previous settings remain in effect."; }
        }
        if (selectionStore is null && action is not ("router-model" or "router-reasoning"))
            return "Could not locate the local application-data directory.";
        if (provider == "openrouter" && openRouterStore is null)
            return "Guided OpenRouter connection management currently supports Windows and macOS only.";
        if (provider == "chatgpt" && chatStore is null)
            return "Guided ChatGPT connection management currently supports Windows only.";
        var result = providerManager.Manage(action, provider, forget);
        if (action == "connect" && provider == "openrouter" && result == "openrouter connected." &&
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENROUTER_API_KEY")))
            return "OpenRouter connected using OPENROUTER_API_KEY; it takes precedence over the saved key.";
        return result;
    }
    var shell = new Shell(output, intentParser,
        new ScryLookup(scrySearch, selectedComposer, new SqliteEdgeWalkGraph(search), timingTrace: timingTraceEnabled ? message => Console.Error.WriteLine($"[timing] {message}") : null), new Speculation(search, selectedComposer), ManageProvider,
        researchTraceEnabled ? message => Console.Error.WriteLine($"[dev] {message}") : null,
        new Apocrypha(search, selectedComposer), oraclePreview:
            (query, paths) => OfflineOraclePacket.FromPackage(package.Path, query, paths), oracle: selectedComposer,
        trailPreview: (trail, omitted) => OracleTrailPreview.FromPackage(package.Path, trail, omitted),
        improvePreview: packet => OfflineOraclePacket.ImprovePreviewFallback(package.Path, packet), records: records,
        oracleGraph: (query, evidence) => OracleGraphProjection.FromPackage(package.Path, query, evidence,
            records?.OpenedRecords().Select(r => new OracleGraphProjection.OpenRecord(
                r.Descriptor.Id, r.Descriptor.Name, r.Descriptor.Type, r.Descriptor.Sender)).ToArray() ?? []),
        provisionalDisplay: provisionalDisplay, answerCoverageObserver: decisionWorker);
    Action<string?>? recordInput = sessionOutput is null ? null : line =>
        sessionOutput.RecordInput(line is not null && System.Text.RegularExpressions.Regex.IsMatch(line, @"^\s*read(?:\s|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            ? "[read input redacted]" : line);
    new InteractiveSession(Console.In, output, shell, recordInput).Run();
}

catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or ScryException)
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

// Keep the SQLite relationship graph when the search source is decorated.
file sealed class SqliteEdgeWalkGraph(SqliteKnowledgeSearch search) : IEdgeWalkGraph
{
    public bool HasCompleteEdges => true;
    public CompositionEvidence GetApocryphaArticle(string path) => search.GetApocryphaArticle(path);
    public void Validate() => _ = search.GetEdges("");
    public CompositionEvidence GetArticle(string path) => search.GetArticle(path);
    public IReadOnlyList<EdgeWalkLink> GetEdges(string path) => search.GetEdges(path);
    public IReadOnlyList<EdgeWalkLink> GetAllEdges(string path) => search.GetAllEdges(path);
    public IReadOnlySet<string> RelatedPaths(IReadOnlyCollection<string> anchors, IReadOnlyCollection<string> candidates)
        => search.RelatedPaths(anchors, candidates);
    public string? GetArticleId(string path) => search.GetArticleId(path);
    public string[] GetAliases(string path) => search.GetAliases(path);
}
