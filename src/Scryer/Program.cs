using Scryer;
using Scryer.Editorial;

#if SCRYER_OFFLINE_CLI_TEST
args = CliOfflineTestRuntime.Initialize(args);
static string LocalDataRoot() => CliOfflineTestRuntime.Root;
static HttpClient ProviderClient(bool allowRedirect) => CliOfflineTestRuntime.CreateClient();
const bool systemCredentialsEnabled = false;
#else
static string LocalDataRoot() => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
static HttpClient ProviderClient(bool allowRedirect) => new(new HttpClientHandler { AllowAutoRedirect = allowRedirect });
const bool systemCredentialsEnabled = true;
#endif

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

// Model listing is a standalone operation: the lease is retained across refresh
// and catalog access.
if (args.Length > 0 && args[0] == "--chatgpt-models")
{
    if (args.Length != 1)
    {
        Console.Error.WriteLine("Usage: --chatgpt-models");
        Environment.ExitCode = 1;
        return;
    }
#if SCRYER_OFFLINE_CLI_TEST
    Console.Error.WriteLine("Model listing is disabled in the offline CLI test host.");
    Environment.ExitCode = 1;
    return;
#else
    if (!OperatingSystem.IsWindows())
    {
        Console.Error.WriteLine("ChatGPT credentials currently support Windows only.");
        Environment.ExitCode = 1;
        return;
    }
    try
    {
        var root = LocalDataRoot();
        if (string.IsNullOrWhiteSpace(root)) throw new IOException("Local application-data directory unavailable.");
        Environment.ExitCode = await CliProviderLease.RunStandaloneAsync(Path.Combine(root, "Scryer"),
            (store, lease) => ChatGptModelsCommand.RunAsync(Console.Out, Console.Error, store, lease));
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine("Provider coordination unavailable or recovery required; no fallback was attempted.");
        Environment.ExitCode = 1;
    }
    return;
#endif
}

if (args.Length > 0 && CliStandaloneCredentials.IsCommand(args[0]))
{
    if (args.Length != 1)
    {
        Console.Error.WriteLine($"Usage: {args[0]}");
        Environment.ExitCode = 1;
        return;
    }
#if SCRYER_OFFLINE_CLI_TEST
    Console.Error.WriteLine("Credential operations are disabled in the offline CLI test host.");
    Environment.ExitCode = 1;
    return;
#else
    if (args[0] == "--openrouter-login"
        ? !OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS()
        : !OperatingSystem.IsWindows())
    {
        Console.Error.WriteLine("This credential command is unavailable on this platform.");
        Environment.ExitCode = 1;
        return;
    }
    var root = LocalDataRoot();
    if (string.IsNullOrWhiteSpace(root))
    {
        Console.Error.WriteLine("Could not locate the local application-data directory.");
        Environment.ExitCode = 1;
        return;
    }
    var directory = Path.Combine(root, "Scryer");
    var operations = new CliStandaloneCredentialOperations(
        async () =>
        {
            IOpenRouterKeyStore store = OperatingSystem.IsWindows()
                ? new OpenRouterWindowsKeyStore(directory) : new OpenRouterMacKeyStore();
            return await OpenRouterLogin.ConnectAsync(store, Console.Out, Console.Error);
        },
        async () => await ChatGptLoginCommand.RunAsync(Console.Out, Console.Error) == 0,
        async () => await ChatGptLogoutCommand.RunAsync(Console.Out, Console.Error) == 0);
    Environment.ExitCode = await CliStandaloneCredentials.RunAsync(args, directory, operations, Console.Error);
    return;
#endif
}

if (args.Length > 0 && args[0] == "--experiment-chatgpt-decision")
{
#if SCRYER_OFFLINE_CLI_TEST
    Console.Error.WriteLine("The live ChatGPT decision experiment is disabled in the offline CLI test host.");
    Environment.ExitCode = 1;
    return;
#else
    if (args.Length < 3 || string.IsNullOrWhiteSpace(string.Join(" ", args[2..])))
    {
        Console.Error.WriteLine("Usage: --experiment-chatgpt-decision <package-path> <query>");
        Environment.ExitCode = 1;
        return;
    }
    var root = LocalDataRoot();
    if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(root))
    {
        Console.Error.WriteLine("ChatGPT saved login is unavailable on this platform.");
        Environment.ExitCode = 1;
        return;
    }
    var directory = Path.Combine(root, "Scryer");
    using var client = ProviderClient(false);
    var credentialsStore = new ChatGptWindowsCredentialStore(directory);
    Environment.ExitCode = await ChatGptDecisionExperiment.RunAsync(directory,
        (configuration, lease) =>
        {
            if (!credentialsStore.HasCredentials) throw new ScryException("No saved ChatGPT login found.");
            return ChatGptTokenRefresh.EnsureFreshAsync(credentialsStore, configuration, lease,
                client, DateTimeOffset.UtcNow, CancellationToken.None);
        },
        async credentials => (await new ChatGptModelCatalog(client).ListAsync(credentials.AccessToken, CancellationToken.None))
            .Any(model => model.Slug == LiveDecision.Model),
        (configuration, lease, credentials) =>
        {
            var health = new CliProtectedWrites(configuration, lease);
            Console.WriteLine($"LIVE EXPERIMENT: {LiveDecision.Model}; package content is sent to ChatGPT; no fallback or generated answer.");
            var live = OfflineDecision.RunPackage(args[1], string.Join(" ", args[2..]), request =>
            {
                health.EnsureHealthy();
                try { return LiveDecision.DecideAsync(client, credentials.AccessToken, request).GetAwaiter().GetResult(); }
                finally { health.EnsureHealthy(); }
            }, p => p.Replace('\\', '/').Contains("/Vega/", StringComparison.OrdinalIgnoreCase) ||
                p.Replace('\\', '/').EndsWith("/Vega.md", StringComparison.OrdinalIgnoreCase));
            foreach (var line in live.Trace) Console.WriteLine(line);
            return Task.CompletedTask;
        }, Console.Error);
    return;
#endif
}

// Interactive sessions can connect later, even when initially offline.
if (args.Contains("--ollama-decision", StringComparer.Ordinal))
{
    Console.Error.WriteLine("--ollama-decision is retired; CLI inquiries use editorial_scry without an intent parser.");
    Environment.ExitCode = 1;
    return;
}
var providerCapable = args.Length == 0 || args[0] is not (
    "--export-mermaid" or "--experiment-oracle-packet" or "--preview-snippets" or
    "--experiment-decision" or "--experiment-package-navigation" or "--experiment-navigation" or
    "--inspect-relationships" or "--compile-vault" or "--trace-research" or
    "--compare-discoverability" or "--compare-search" or "--inspect-inquiry" or
    "--inspect-links" or "--inspect-sqlite");
// Only the interactive argument family is enabled. Other provider-capable
// standalone and development entry points remain quarantined before settings access.
var interactiveEntry = args.Length == 0 || args[0] is
    "--knowledge" or "--vault" or "--session-log" or "--dev-research-trace" or
    "--dev-selection-timing" or "--ollama-decision" or "--chatgpt-model" or
    "--openrouter-model" or "--allow-paid";
if (providerCapable && !interactiveEntry)
{
    Console.Error.WriteLine("Unsupported CLI command. No provider or fallback was used.");
    Environment.ExitCode = 1;
    return;
}
ProviderConfigurationStore.ProviderLease? acquiredProviderLease = null;
if (providerCapable)
{
    try
    {
        var root = LocalDataRoot();
        if (string.IsNullOrWhiteSpace(root)) throw new IOException("Local application-data directory unavailable.");
        acquiredProviderLease = CliProviderLease.Acquire(Path.Combine(root, "Scryer"));
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine("Provider coordination unavailable or recovery required; no fallback was attempted.");
        Environment.ExitCode = 1;
        return;
    }
}
using var providerLease = acquiredProviderLease;
var providerConfiguration = providerCapable
    ? new ProviderConfigurationStore(Path.Combine(LocalDataRoot(), "Scryer"))
    : null;
var protectedWrites = providerCapable ? new CliProtectedWrites(providerConfiguration!, providerLease!) : null;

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
        Console.Error.WriteLine("Usage: [--knowledge <sqlite-package-path> | --vault <vault-directory>] [--session-log] [--dev-research-trace] [--dev-selection-timing] [--chatgpt-model <model> | --openrouter-model <model> [--allow-paid]]");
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
TextWriter output = terminal;
using var startup = new StringWriter();
var startupRendered = false;
void ShowUnrenderedStartup()
{
    if (startupRendered) return;
    output.Write(startup.ToString());
    startupRendered = true;
}
void StartupWarning(string message)
{
    // Warnings retain their original stderr delivery, and are also included in
    // the opening response. A terminal combining streams will see both copies.
    Console.Error.WriteLine(message);
    startup.WriteLine(message);
}
static string DisplayStartupModel(string model) =>
    model.Length <= 256 && model.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.' or ':')
        ? model : "[invalid model]";
KnowledgePackageLease? package = null;
SqliteEditorialSources? editorialSources = null;
HttpClient? editorialClient = null;
try
{
    if (logEnabled)
    {
        // The explicit flag authorizes replacing the fixed session log.
        log = new StreamWriter("scryer-session.log", append: false) { AutoFlush = true };
        sessionOutput = new SessionLogWriter(terminal, log);
    }
    output = sessionOutput ?? terminal;
    var version = ApplicationVersion().Split('+')[0];
    startup.WriteLine("╭─ SCRYER ─────────────────────╮");
    startup.WriteLine($"  Scryer v{version} online");
    if (packagePath is null)
    {
        package = vaultSelected ? null : KnowledgePackageLease.UseBundled();
        if (package is null)
        {
            package = KnowledgePackageLease.Compile(vaultPath);
            startup.WriteLine($"Compiled {package.DocumentCount} Markdown files ({package.SectionCount} sections, {package.WarningCount} warnings).");
            if (package.WarningCount > 0)
                startup.WriteLine("Use --compile-vault to inspect warnings.");
        }
        else startup.WriteLine("Using bundled knowledge package.");
    }
    else package = KnowledgePackageLease.UseExisting(packagePath);
    var catalog = VaultRecordCatalog.Load(package.Path);
    var records = catalog?.CreateSession();
    if (logEnabled) startup.WriteLine("Session logging enabled: scryer-session.log (replaced on each logged launch).");
    if (researchTraceEnabled) StartupWarning("WARNING: development research trace exposes inquiries, source text, paths and other sensitive setting data on standard error.");
    using var client = ProviderClient(true);
    client.Timeout = TimeSpan.FromSeconds(30);
    using var chatGptClient = ProviderClient(false);
    var key = systemCredentialsEnabled ? Environment.GetEnvironmentVariable("OPENROUTER_API_KEY") : null;
    var localRoot = LocalDataRoot();
    var chatSettings = ChatGptModelSettings.Load(!string.IsNullOrWhiteSpace(localRoot)
        ? Path.Combine(localRoot, "Scryer") : null);
    if (!chatSettings.Available)
        startup.WriteLine("ChatGPT model settings unavailable; streaming is off and reasoning uses provider default. Settings cannot be changed until the file is repaired.");
    ProviderSelectionStore? selectionStore = !string.IsNullOrWhiteSpace(localRoot)
        ? new ProviderSelectionStore(Path.Combine(localRoot, "Scryer")) : null;
    ProviderSelection selection;
    try { selection = selectionStore?.Load() ?? new("openrouter", null); }
    catch (Exception e) when (e is not ProviderRecoveryRequiredException &&
        (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.Text.Json.JsonException))
    {
        StartupWarning("Could not read provider selection; no provider was selected.");
        selection = new(null, null);
    }
    if (chatGptModel is not null) selection = new("chatgpt", chatGptModel);
    else if (openRouterModel is not null) selection = selection with { Provider = "openrouter" };
    IOpenRouterKeyStore? openRouterStore = systemCredentialsEnabled && OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(localRoot)
        ? new OpenRouterWindowsKeyStore(Path.Combine(localRoot, "Scryer"))
        : systemCredentialsEnabled && OperatingSystem.IsMacOS() ? new OpenRouterMacKeyStore() : null;
    if (string.IsNullOrWhiteSpace(key) && openRouterStore is not null)
    {
        try
        {
            if (openRouterStore.HasKey) key = openRouterStore.Load();
            else if (selection.Provider == "openrouter" && !Console.IsInputRedirected)
            {
                // Startup text is buffered, so this live prompt can precede the
                // banner. Do not buffer the prompt, sign-in output, or input.
                output.Write("No OpenRouter connection found. Connect in your browser? [y/N] ");
                output.Flush();
                if (string.Equals(Console.ReadLine()?.Trim(), "y", StringComparison.OrdinalIgnoreCase))
                {
                    await protectedWrites!.RunAsync(() => OpenRouterLogin.ConnectAsync(openRouterStore, output, Console.Error));
                    key = openRouterStore.Load();
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or
            System.Security.Cryptography.CryptographicException or InvalidOperationException)
        {
            StartupWarning("Could not read the saved OpenRouter key. Check your account and credential store.");
        }
    }
    var diagnostics = Environment.GetEnvironmentVariable("SCRYER_DIAGNOSTICS") == "1" ? Console.Error : null;
    if (diagnostics is not null)
        StartupWarning("WARNING: composition diagnostics may expose model output and sensitive setting data.");
    var reasoningSettings = ProviderReasoningSettings.Load(!string.IsNullOrWhiteSpace(localRoot)
        ? Path.Combine(localRoot, "Scryer") : null);
    if (!reasoningSettings.Available)
        startup.WriteLine("OpenRouter model settings unavailable; requests are disabled until the settings file is repaired.");
    var initialRouterModel = openRouterModel ?? "openrouter/free";
    var routerComposer = new OpenRouterComposer(key, client, diagnostics, initialRouterModel,
        () => reasoningSettings.IsLow(initialRouterModel));
    var selectedComposer = new SelectedComposer(protectedWrites!.EnsureHealthy);
    var provisionalDisplay = new ProvisionalDisplay(output, model => chatSettings.Get(model).Streaming);
    ChatGptWindowsCredentialStore? chatStore = systemCredentialsEnabled && OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(localRoot)
        ? new ChatGptWindowsCredentialStore(Path.Combine(localRoot, "Scryer")) : null;
    if (selection.Provider == "openrouter") selectedComposer.Current = routerComposer;
    if (openRouterModel is not null)
        startup.WriteLine($"OpenRouter composition: {DisplayStartupModel(openRouterModel)}" +
            (allowPaid ? " (paid calls explicitly enabled; verify pricing and account limits)." : " (model selected; verify current pricing and account limits)."));
    if (selection.Provider == "chatgpt" && selection.ChatGptModel is not null)
    {
        if (chatStore is not null)
        {
            startup.WriteLine($"ChatGPT composition: {DisplayStartupModel(selection.ChatGptModel)} (uses your ChatGPT plan; selected excerpts or article bodies are sent to OpenAI).");
            var initialChatModel = selection.ChatGptModel;
            selectedComposer.Current = new ChatGptSavedComposer(chatStore, chatGptClient, initialChatModel,
                chunk => provisionalDisplay.Write(initialChatModel, chunk),
                () => provisionalDisplay.IsEnabled(initialChatModel),
                () => chatSettings.Get(initialChatModel).LowReasoning, providerConfiguration, providerLease);
        }
        else startup.WriteLine($"ChatGPT composition: {DisplayStartupModel(selection.ChatGptModel)} (currently unavailable on this platform).");
    }
    startup.WriteLine(selection.Provider switch
    {
        "openrouter" when !string.IsNullOrWhiteSpace(key) => "Aethernet: OpenRouter configured (connection not verified).",
        "openrouter" => "Aethernet: OpenRouter selected; no API key available. Set OPENROUTER_API_KEY or use connect.",
        "chatgpt" when selection.ChatGptModel is not null && chatStore is not null =>
            "Aethernet: ChatGPT configured (connection not verified).",
        "chatgpt" => "Aethernet: ChatGPT selected but unavailable or not configured. Use connect.",
        _ => "Aethernet: no provider selected. Use connect."
    });
    startup.WriteLine("Selected excerpts or full article bodies may be sent to the model provider.");
    if (selection.Provider == "chatgpt" && selection.ChatGptModel is { } activeChat && chatSettings.Get(activeChat).Streaming)
        startup.WriteLine("ChatGPT answer streaming is on: unvalidated text appears immediately and session logs record it.");
    startup.WriteLine("Type help for commands.");
    startup.WriteLine("╰──────────────────────────────╯");
    startup.WriteLine();
    startup.WriteLine("Awaiting query");
    startup.Write(InterfaceContext.Greeting);
    CliProviderSession? providerSession = null;
    IEntryComposer CreateRouter(string model) =>
        new OpenRouterComposer((selectedComposer.Current as OpenRouterComposer)?.ApiKey, client, diagnostics, model,
            () => reasoningSettings.IsLow(model));
    ProviderPrepared? PrepareProvider(string provider, string model, bool forceModel)
    {
        var environmentKey = systemCredentialsEnabled ? Environment.GetEnvironmentVariable("OPENROUTER_API_KEY") : null;
        if (provider == "openrouter")
        {
            if (openRouterStore is null)
                throw new ScryException("Guided OpenRouter connection management is unavailable.");
            var nextKey = environmentKey;
            if (string.IsNullOrWhiteSpace(nextKey))
            {
                if (!openRouterStore.HasKey)
                    providerSession!.RunCredentialOperation(() => OpenRouterLogin.ConnectAsync(openRouterStore, output, Console.Error));
                nextKey = openRouterStore.Load();
            }
            // A new composer avoids mutating the active composer if persistence fails.
            return new ProviderPrepared(new OpenRouterComposer(nextKey, client, diagnostics, model,
                () => reasoningSettings.IsLow(model)), null);
        }
        if (chatStore is null) throw new ScryException("ChatGPT connection management is unavailable.");
        if (!chatStore.HasCredentials || string.IsNullOrWhiteSpace(chatStore.Load().RefreshToken))
            providerSession!.RunCredentialOperation(async () => await ChatGptLoginCommand.RunAsync(output, Console.Error) == 0);
        var credentials = ChatGptTokenRefresh.EnsureFreshAsync(chatStore, providerConfiguration!, providerLease!, chatGptClient, DateTimeOffset.UtcNow, CancellationToken.None).GetAwaiter().GetResult();
        var models = new ChatGptModelCatalog(chatGptClient).ListAsync(credentials.AccessToken, CancellationToken.None).GetAwaiter().GetResult();
        var chosen = providerSession!.Manager.Selection.ChatGptModel;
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
            () => provisionalDisplay.IsEnabled(chosen), () => chatSettings.Get(chosen).LowReasoning,
            providerConfiguration, providerLease), chosen);
    }
    string RemoveCredentials(string provider)
    {
        if (provider == "openrouter")
        {
            if (openRouterStore is null) throw new ScryException("OpenRouter credential storage is unavailable.");
            var removed = false;
            protectedWrites!.Run(() => removed = openRouterStore.Delete());
            key = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
            return (removed ? "Saved OpenRouter key removed from this device." : "No saved OpenRouter key found.") +
                " This does not revoke the key; revoke it at https://openrouter.ai/keys." +
                (!string.IsNullOrWhiteSpace(key) ? " OPENROUTER_API_KEY remains set separately." : "");
        }
        if (chatStore is null) throw new ScryException("ChatGPT credential storage is unavailable.");
        if (!chatStore.HasCredentials) return "No saved ChatGPT login found.";
        providerSession!.RunCredentialOperation(async () => await ChatGptLogoutCommand.RunAsync(output, Console.Error) == 0);
        return "ChatGPT signed out; account registration retained.";
    }
    providerSession = new CliProviderSession(protectedWrites!, selectionStore ?? throw new InvalidOperationException(),
        selection, selectedComposer, openRouterModel ?? "openrouter/free", PrepareProvider, RemoveCredentials,
        CreateRouter, reasoningSettings, chatSettings, provisionalDisplay, Console.In, output,
        openRouterStore is not null, chatStore is not null);
    editorialClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };
    IEditorialJsonProvider? editorialProvider = null;
    string? editorialIdentity = null;
    IEditorialJsonProvider? SelectEditorialProvider()
    {
        var active = providerSession.Manager.Selection;
        if (active.Provider == "openrouter")
        {
            var model = providerSession.Manager.RouterModel;
            var activeRouter = selectedComposer.Current as OpenRouterComposer;
            var routerKey = activeRouter?.ApiKey;
            if (string.IsNullOrWhiteSpace(routerKey) ||
                (!ProviderManager.IsFreeRouterModel(model) && !allowPaid)) return null;
            var identity = $"openrouter:{model}";
            if (editorialIdentity != identity)
            {
                editorialProvider = new OpenRouterEditorialProvider(editorialClient, routerKey, model);
                editorialIdentity = identity;
            }
            return editorialProvider;
        }
        if (active.Provider == "chatgpt" && active.ChatGptModel is { } selectedModel &&
            chatStore is not null && providerConfiguration is not null && providerLease is not null)
        {
            var identity = $"chatgpt:{selectedModel}";
            if (editorialIdentity != identity)
            {
                editorialProvider = new CliChatGptEditorialProvider(chatStore, providerConfiguration,
                    providerLease, chatGptClient, selectedModel);
                editorialIdentity = identity;
            }
            return editorialProvider;
        }
        return null;
    }
    var editorialCommand = new CliEditorialTurnCommand(
        () => editorialSources ??= new SqliteEditorialSources(package.Path),
        SelectEditorialProvider, protectedWrites!.EnsureHealthy, Console.In, output);
    string ManageProvider(string action, string provider, bool forget)
    {
        var result = providerSession.Manage(action, provider, forget);
        editorialIdentity = null;
        if (action == "connect" && provider == "openrouter" && result == "openrouter connected." &&
            !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENROUTER_API_KEY")))
            return "OpenRouter connected using OPENROUTER_API_KEY; it takes precedence over the saved key.";
        return result;
    }
    var shell = PackageWorkflow.CreateShell(package.Path, output, null, selectedComposer, records,
        ManageProvider, researchTraceEnabled ? message => Console.Error.WriteLine($"[dev] {message}") : null,
        timingTraceEnabled ? message => Console.Error.WriteLine($"[timing] {message}") : null, provisionalDisplay,
        editorialTurn: editorialCommand.Execute, editorialCli: true, editorialExport: editorialCommand.Export);
    Action<string?>? recordInput = sessionOutput is null ? null : line =>
        sessionOutput.RecordInput(line is not null && System.Text.RegularExpressions.Regex.IsMatch(line, @"^\s*read(?:\s|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
            ? "[read input redacted]" : line);
    editorialCommand.Initialize(startup.ToString());
    startupRendered = true;
    new InteractiveSession(Console.In, output, shell, recordInput, protectedWrites!.EnsureHealthy).Run();
}

catch (EditorialException)
{
    ShowUnrenderedStartup();
    Console.Error.WriteLine("Could not start Scryer: editorial opening or package state is unavailable.");
    Environment.ExitCode = 1;
}
catch (ArgumentException)
{
    ShowUnrenderedStartup();
    Console.Error.WriteLine("Could not start Scryer: startup state is invalid.");
    Environment.ExitCode = 1;
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or ScryException or CliProviderRecoveryException)
{
    ShowUnrenderedStartup();
    Console.Error.WriteLine($"Could not start Scryer: {e.Message}");
    Environment.ExitCode = 1;
}

finally
{
    editorialClient?.Dispose();
    editorialSources?.Dispose();
    log?.Dispose();
    if (package is not null)
    {
        try { package.Dispose(); }
        catch (IOException) { Console.Error.WriteLine("Could not remove the temporary knowledge package."); }
        catch (UnauthorizedAccessException) { Console.Error.WriteLine("Could not remove the temporary knowledge package."); }
    }
}
