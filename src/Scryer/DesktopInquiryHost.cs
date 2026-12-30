using Scryer.Editorial;

namespace Scryer;

public enum DesktopPackageOrigin { Unknown, Existing, Bundled, Compiled }

/// <summary>Caller-observed package provenance; counts are available only for a compilation.</summary>
public sealed record DesktopPackageDetails
{
    public DesktopPackageDetails(DesktopPackageOrigin origin, int? documentCount = null,
        int? sectionCount = null, int? warningCount = null)
    {
        if (!Enum.IsDefined(origin)) throw new ArgumentOutOfRangeException(nameof(origin));
        var any = documentCount.HasValue || sectionCount.HasValue || warningCount.HasValue;
        if (any && (origin != DesktopPackageOrigin.Compiled || documentCount is null || sectionCount is null ||
            warningCount is null || documentCount < 0 || sectionCount < 0 || warningCount < 0))
            throw new ArgumentException("Compilation counts must be complete, nonnegative, and belong to a compiled package.");
        Origin = origin;
        DocumentCount = documentCount;
        SectionCount = sectionCount;
        WarningCount = warningCount;
    }

    public DesktopPackageOrigin Origin { get; }
    public int? DocumentCount { get; }
    public int? SectionCount { get; }
    public int? WarningCount { get; }
}

/// <summary>An immutable startup choice to display and approve as a unit.</summary>
public sealed class DesktopInquiryStartRequest
{
    public DesktopInquiryStartRequest(string packagePath, string chatGptModel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(chatGptModel);
        if (chatGptModel.Length > 256 || chatGptModel.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            throw new ArgumentException("An exact ChatGPT model identifier is required.", nameof(chatGptModel));
        PackagePath = Path.GetFullPath(packagePath);
        ChatGptModel = chatGptModel;
    }

    public string PackagePath { get; }
    public string ChatGptModel { get; }
    public string Disclosure => $"Knowledge package: {PackagePath}\nExact model: {ChatGptModel}\n" +
        DesktopInquiryHost.StartupDisclosure;
}

/// <summary>
/// Owns one desktop inquiry session and its provider client. The caller owns
/// the existing knowledge package and must keep it available until disposal.
/// Saved selection is checked against the approved request, never used as consent.
/// Saved low-reasoning settings are used when available, as in the CLI.
/// Provisional streaming is always disabled for this host.
/// </summary>
public sealed class DesktopInquiryHost : IAsyncDisposable
{
    // Hosts must show this disclosure before obtaining the separate approval.
    public const string StartupDisclosure =
        "Using an online provider may automatically refresh credentials, request the model catalog, and make " +
        "multiple downstream provider calls during an inquiry. " +
        "Inquiries, selected excerpts or full article bodies, graph information, and conversation history " +
        "may be sent to the selected provider, OpenAI or OpenRouter. The optional editorial-turn workflow makes " +
        "multiple provider calls and keeps a separate in-memory packet history that may also be sent, " +
        "including recent research titles and Oracle topic labels. " +
        "Usage may be paid or count against your plan. " +
        "Availability, model behavior, accuracy, and cost are not guaranteed. " +
        "Provider settings can manage accounts and discover models; discovery requires separate authorization. " +
        "ChatGPT refresh failure or cancellation can require independent recovery. " +
        "Provider activation and credential removal require separate approval.";

    private readonly HttpClient client;
    private readonly RunningInquirySession running;
    private readonly ProviderSettingsCoordinator? coordinator;
    private readonly IDisposable? providerLease;
    private readonly IDisposable? editorialSources;
    private readonly object gate = new();
    private Task? disposal;

    private DesktopInquiryHost(RunningInquirySession session, HttpClient client, ProviderSettingsCoordinator? coordinator = null,
        IDisposable? providerLease = null, IDisposable? editorialSources = null)
    {
        running = session;
        this.coordinator = coordinator;
        Session = coordinator is null ? session : coordinator;
        Capabilities = coordinator?.ProviderSettings;
        this.client = client;
        this.providerLease = providerLease;
        this.editorialSources = editorialSources;
    }

    public IInquirySession Session { get; }
    public IProviderSettings? Settings => coordinator;
    public IProviderSettingsCapabilities? Capabilities { get; }

    /// <summary>
    /// Starts an explicitly approved ChatGPT selection using the authoritative
    /// desktop configuration and an exclusive lease retained until drain.
    /// </summary>
    public static DesktopInquiryHost Start(DesktopInquiryStartRequest request, bool approved)
        => Start(request, approved, null);

    public static DesktopInquiryHost Start(DesktopInquiryStartRequest request, bool approved, DesktopPackageDetails? packageDetails)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!approved) throw new InvalidOperationException("Explicit approval of the startup disclosure is required.");
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("Local settings storage is unavailable.");
        return StartWithSavedSettings(request.PackagePath, new ProviderConfiguration("chatgpt", request.ChatGptModel),
            approved: true, Path.Combine(root, "Scryer"), packageDetails);
    }

    /// <summary>Starts explicitly offline, without reading provider settings or creating a provider composer.</summary>
    public static DesktopInquiryHost StartOffline(string packagePath, bool approved)
        => StartOffline(packagePath, approved, null);

    public static DesktopInquiryHost StartOffline(string packagePath, bool approved, DesktopPackageDetails? packageDetails)
    {
        if (!approved) throw new InvalidOperationException("Explicit approval of the package is required.");
        return StartCore(packagePath, _ => null, () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }),
            packageDetails: packageDetails);
    }

    /// <summary>
    /// Opt-in platform settings host; owns the provider lease through shutdown.
    /// </summary>
    public static DesktopInquiryHost StartOfflineWithSavedSettings(string packagePath, bool approved, string settingsDirectory)
    {
        if (!approved) throw new InvalidOperationException("Explicit approval of the package is required.");
        var store = new ProviderConfigurationStore(settingsDirectory);
        return StartCoordinatedCore(packagePath,
            (selected, client, lease) => CreatePlatformSettings(settingsDirectory, selected, client, lease!),
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }), store);
    }

    /// <summary>Start the approved offline selection, rechecking it under the host lease.</summary>
    public static DesktopInquiryHost StartApprovedOfflineWithSavedSettings(string packagePath, bool approved, string settingsDirectory)
    {
        if (!approved) throw new InvalidOperationException("Explicit approval of the package is required.");
        var store = new ProviderConfigurationStore(settingsDirectory);
        return StartCoordinatedCore(packagePath, (selected, client, lease) =>
        {
            if (store.Load().SelectedProvider != "offline")
                throw new InvalidOperationException("Saved provider selection changed; no fallback.");
            return CreatePlatformSettings(settingsDirectory, selected, client, lease!);
        }, () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }), store);
    }

    /// <summary>Starts with the complete approved durable configuration, including absence, rechecked under the host lease.</summary>
    public static DesktopInquiryHost StartWithApprovedConfiguration(string packagePath,
        DurableProviderConfiguration? approvedConfiguration, bool approved, string settingsDirectory)
        => StartWithApprovedConfiguration(packagePath, approvedConfiguration, approved, settingsDirectory, null);

    public static DesktopInquiryHost StartWithApprovedConfiguration(string packagePath,
        DurableProviderConfiguration? approvedConfiguration, bool approved, string settingsDirectory, DesktopPackageDetails? packageDetails)
    {
        if (!approved) throw new InvalidOperationException("Explicit approval of the provider configuration is required.");
        return StartApprovedConfigurationCore(packagePath, approvedConfiguration, settingsDirectory,
            (selected, client, lease) => CreatePlatformSettings(settingsDirectory, selected, client, lease),
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }), packageDetails);
    }

    internal static DesktopInquiryHost StartApprovedConfigurationCore(string packagePath,
        DurableProviderConfiguration? approvedConfiguration, string settingsDirectory,
        Func<SelectedComposer, HttpClient, ProviderConfigurationStore.ProviderLease, SavedProviderSettingsBackend> createBackend,
        Func<HttpClient> createClient, DesktopPackageDetails? packageDetails = null)
    {
        var store = new ProviderConfigurationStore(settingsDirectory);
        return StartCoordinatedCore(packagePath, (selected, client, lease) =>
        {
            if (store.LoadIfPresent() != approvedConfiguration)
                throw new InvalidOperationException("Saved provider configuration changed; no fallback.");
            var backend = createBackend(selected, client, lease!);
            if (approvedConfiguration is { SelectedProvider: not "offline" } configuration)
                backend.RestoreApprovedSelection(new ProviderConfiguration(configuration.SelectedProvider,
                    configuration.SelectedProvider == "chatgpt" ? configuration.ChatGptModel! : configuration.OpenRouterModel!));
            return backend;
        }, createClient, store, packageDetails);
    }

    /// <summary>
    /// Starts the exact approved saved provider and model with coordinated settings.
    /// The host holds the settings lease until all accepted work has drained.
    /// </summary>
    public static DesktopInquiryHost StartWithSavedSettings(string packagePath, ProviderConfiguration selection,
        bool approved, string settingsDirectory)
        => StartWithSavedSettings(packagePath, selection, approved, settingsDirectory, null);

    public static DesktopInquiryHost StartWithSavedSettings(string packagePath, ProviderConfiguration selection,
        bool approved, string settingsDirectory, DesktopPackageDetails? packageDetails)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (!approved) throw new InvalidOperationException("Explicit approval of the provider selection is required.");
        return StartApprovedCoordinatedCore(packagePath, selection, settingsDirectory,
            (selected, client, lease) => CreatePlatformSettings(settingsDirectory, selected, client, lease),
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }), packageDetails);
    }

    private static SavedProviderSettingsBackend CreatePlatformSettings(string directory, SelectedComposer selected,
        HttpClient client, ProviderConfigurationStore.ProviderLease lease)
    {
        if (OperatingSystem.IsWindows()) return SavedProviderSettingsBackend.CreateWindows(directory, selected, client, lease);
        if (OperatingSystem.IsMacOS()) return SavedProviderSettingsBackend.CreateMacOpenRouter(directory, selected, client, lease);
        throw new PlatformNotSupportedException("Provider settings are unavailable on this platform.");
    }

    internal static DesktopInquiryHost StartApprovedCoordinatedCore(string packagePath, ProviderConfiguration selection,
        string settingsDirectory,
        Func<SelectedComposer, HttpClient, ProviderConfigurationStore.ProviderLease, SavedProviderSettingsBackend> createBackend,
        Func<HttpClient> createClient, DesktopPackageDetails? packageDetails = null)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(createBackend);
        var store = new ProviderConfigurationStore(settingsDirectory);
        return StartCoordinatedCore(packagePath, (selected, client, lease) =>
        {
            var backend = createBackend(selected, client, lease!);
            backend.RestoreApprovedSelection(selection);
            return backend;
        }, createClient, store, packageDetails);
    }

    internal static void ValidateSavedSelection(DesktopInquiryStartRequest request, ProviderSelection selection)
    {
        if (selection.Provider != "chatgpt" ||
            !string.Equals(selection.ChatGptModel, request.ChatGptModel, StringComparison.Ordinal))
            throw new InvalidOperationException("The saved ChatGPT selection does not match the approved model.");
    }

    // Injection seam for offline tests; production startup always uses the saved
    // ChatGPT composer above, without model or provider fallback.
    internal static DesktopInquiryHost StartCore(string packagePath,
        Func<HttpClient, IEntryComposer?> createComposer, Func<HttpClient> createClient,
        ProviderConfigurationStore? leaseStore = null, DesktopPackageDetails? packageDetails = null)
        => StartCore(packagePath, (client, _) => createComposer(client), createClient, leaseStore, packageDetails);

    // The owner is valid only until this host has drained and disposed. The
    // composer must not retain it beyond that lifetime.
    internal static DesktopInquiryHost StartCore(string packagePath,
        Func<HttpClient, ProviderConfigurationStore.ProviderLease?, IEntryComposer?> createComposer,
        Func<HttpClient> createClient, ProviderConfigurationStore? leaseStore, DesktopPackageDetails? packageDetails = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);
        ArgumentNullException.ThrowIfNull(createComposer);
        ArgumentNullException.ThrowIfNull(createClient);
        var lease = leaseStore?.AcquireLease();
        HttpClient? client = null;
        SqliteEditorialSources? editorialSources = null;
        try
        {
            if (leaseStore?.RecoveryRequired == true) throw new ProviderSetupRecoveryException();
            client = createClient();
            var composer = new SelectedComposer { Current = createComposer(client, lease) };
            var records = VaultRecordCatalog.Load(packagePath)?.CreateSession();
            editorialSources = new SqliteEditorialSources(packagePath);
            var editorialRunner = new EditorialRunner(editorialSources,
                new EditorialGuardedGeneration(() => null, () => { }));
            var session = new RunningInquirySession(update =>
                PackageWorkflow.CreateShell(packagePath, TextWriter.Null, null, composer, records,
                    handoffUpdate: update), editorialRunner, OpeningText(composer.Current is null
                        ? "No provider selected." : "A provider is selected; connection not verified.", packageDetails));
            return new DesktopInquiryHost(session, client, providerLease: lease, editorialSources: editorialSources);
        }
        catch
        {
            try { editorialSources?.Dispose(); }
            finally
            {
                try { client?.Dispose(); }
                finally { lease?.Dispose(); }
            }
            throw;
        }
    }

    // Recheck the approved selection only after acquiring the session lease.
    internal static DesktopInquiryHost StartSavedCore(DesktopInquiryStartRequest request, string directory,
        Func<HttpClient, ProviderConfigurationStore, ProviderConfigurationStore.ProviderLease, IEntryComposer> createComposer,
        Func<HttpClient> createClient)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(createComposer);
        var store = new ProviderConfigurationStore(directory);
        return StartCore(request.PackagePath, (client, lease) =>
        {
            ValidateSavedSelection(request, new ProviderSelectionStore(directory).Load());
            return createComposer(client, store, lease!);
        }, createClient, store);
    }

    internal static DesktopInquiryHost StartSavedProduction(DesktopInquiryStartRequest request, string directory,
        Func<HttpClient> createClient)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        return StartSavedCore(request, directory, (client, store, lease) =>
        {
            var options = ChatGptModelSettings.Load(directory);
            return new ChatGptSavedComposer(new ChatGptWindowsCredentialStore(directory), client, request.ChatGptModel,
                requestLowReasoning: () => options.Get(request.ChatGptModel).LowReasoning,
                configurationStore: store, lease: lease);
        }, createClient);
    }

    internal static DesktopInquiryHost StartCoordinatedCore(string packagePath,
        Func<SelectedComposer, HttpClient, IProviderSettingsBackend> createBackend, Func<HttpClient> createClient)
        => StartCoordinatedCore(packagePath, (selected, client, _) => createBackend(selected, client), createClient, null);

    internal static DesktopInquiryHost StartCoordinatedCore(string packagePath,
        Func<SelectedComposer, HttpClient, ProviderConfigurationStore.ProviderLease?, IProviderSettingsBackend> createBackend,
        Func<HttpClient> createClient, ProviderConfigurationStore? leaseStore, DesktopPackageDetails? packageDetails = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);
        ArgumentNullException.ThrowIfNull(createBackend);
        ArgumentNullException.ThrowIfNull(createClient);
        var lease = leaseStore?.AcquireLease();
        HttpClient? client = null;
        SqliteEditorialSources? editorialSources = null;
        try
        {
            if (leaseStore?.RecoveryRequired == true) throw new ProviderSetupRecoveryException();
            client = createClient();
            var selected = new SelectedComposer();
            var backend = createBackend(selected, client, lease);
            var records = VaultRecordCatalog.Load(packagePath)?.CreateSession();
            editorialSources = new SqliteEditorialSources(packagePath);
            EditorialRunner editorialRunner;
            if (backend is IEditorialProviderSource editorialSource)
            {
                var provider = new DesktopEditorialProviderSelection(editorialSource);
                editorialRunner = new EditorialRunner(editorialSources,
                    new EditorialGuardedGeneration(() => provider, editorialSource.EnsureEditorialHealthy));
            }
            else
                editorialRunner = new EditorialRunner(editorialSources,
                    new EditorialGuardedGeneration(() => null, () => { }));
            var session = new RunningInquirySession(update =>
                PackageWorkflow.CreateShell(packagePath, TextWriter.Null, null, selected, records,
                    handoffUpdate: update), editorialRunner, OpeningText(ProviderStatus(backend.Snapshot()), packageDetails));
            return new DesktopInquiryHost(session, client, new ProviderSettingsCoordinator(session, backend), lease,
                editorialSources);
        }
        catch
        {
            try { editorialSources?.Dispose(); }
            finally
            {
                try { client?.Dispose(); }
                finally { lease?.Dispose(); }
            }
            throw;
        }
    }

    private static string ProviderStatus(ProviderSettingsSnapshot snapshot)
    {
        if (snapshot.RecoveryRequired) return "Provider settings require recovery.";
        return snapshot.Active?.Provider switch
        {
            "chatgpt" => "ChatGPT selected (connection not verified).",
            "openrouter" => "OpenRouter selected (connection not verified).",
            null => "No provider selected.",
            _ => "A provider is selected (connection not verified)."
        };
    }

    private static string OpeningText(string providerStatus, DesktopPackageDetails? packageDetails)
    {
        var version = typeof(DesktopInquiryHost).Assembly
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()?.InformationalVersion.Split('+')[0] ?? "unknown";
        var packageText = packageDetails?.Origin switch
        {
            DesktopPackageOrigin.Compiled when packageDetails.DocumentCount is not null =>
                $"Compiled {packageDetails.DocumentCount} Markdown files ({packageDetails.SectionCount} sections, {packageDetails.WarningCount} warnings)." +
                (packageDetails.WarningCount > 0 ? $"{Environment.NewLine}Use the CLI --compile-vault command to inspect warnings." : ""),
            DesktopPackageOrigin.Compiled => "Using a compiled knowledge package; compilation counts are unavailable.",
            DesktopPackageOrigin.Bundled => "Using bundled knowledge package.",
            DesktopPackageOrigin.Existing => "Using an existing knowledge package.",
            _ => "Using a knowledge package; compilation details are unavailable."
        };
        return string.Join(Environment.NewLine,
            "╭─ SCRYER ─────────────────────╮",
            $"  Scryer v{version}",
            packageText,
            providerStatus,
            "Selected excerpts or full article bodies may be sent to the model provider during an inquiry.",
            "╰──────────────────────────────╯",
            "",
            "Awaiting query",
            InterfaceContext.Greeting);
    }

    public ValueTask DisposeAsync()
    {
        lock (gate) return new ValueTask(disposal ??= DrainAndDisposeAsync());
    }

    private async Task DrainAndDisposeAsync()
    {
        try
        {
            try
            {
                if (coordinator is not null) await coordinator.DisposeAsync().ConfigureAwait(false);
            }
            finally { await running.DrainAsync().ConfigureAwait(false); }
        }
        finally
        {
            try { editorialSources?.Dispose(); }
            finally
            {
                try { client.Dispose(); }
                finally { providerLease?.Dispose(); }
            }
        }
    }
}
