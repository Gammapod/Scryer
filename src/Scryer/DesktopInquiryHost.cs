using Scryer.Editorial;

namespace Scryer;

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
        "multiple provider calls and keeps a separate in-memory packet history that may also be sent. " +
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
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!approved) throw new InvalidOperationException("Explicit approval of the startup disclosure is required.");
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("Local settings storage is unavailable.");
        return StartWithSavedSettings(request.PackagePath, new ProviderConfiguration("chatgpt", request.ChatGptModel),
            approved: true, Path.Combine(root, "Scryer"));
    }

    /// <summary>Starts explicitly offline, without reading provider settings or creating a provider composer.</summary>
    public static DesktopInquiryHost StartOffline(string packagePath, bool approved)
    {
        if (!approved) throw new InvalidOperationException("Explicit approval of the package is required.");
        return StartCore(packagePath, _ => null, () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }));
    }

    /// <summary>
    /// Opt-in Windows settings host; owns the provider lease through shutdown.
    /// </summary>
    public static DesktopInquiryHost StartOfflineWithSavedSettings(string packagePath, bool approved, string settingsDirectory)
    {
        if (!approved) throw new InvalidOperationException("Explicit approval of the package is required.");
        var store = new ProviderConfigurationStore(settingsDirectory);
        return StartCoordinatedCore(packagePath,
            (selected, client, lease) => SavedProviderSettingsBackend.CreateWindows(settingsDirectory, selected, client, lease!),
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
            return SavedProviderSettingsBackend.CreateWindows(settingsDirectory, selected, client, lease!);
        }, () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }), store);
    }

    /// <summary>Starts with the complete approved durable configuration, including absence, rechecked under the host lease.</summary>
    public static DesktopInquiryHost StartWithApprovedConfiguration(string packagePath,
        DurableProviderConfiguration? approvedConfiguration, bool approved, string settingsDirectory)
    {
        if (!approved) throw new InvalidOperationException("Explicit approval of the provider configuration is required.");
        return StartApprovedConfigurationCore(packagePath, approvedConfiguration, settingsDirectory,
            (selected, client, lease) => SavedProviderSettingsBackend.CreateWindows(settingsDirectory, selected, client, lease),
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }));
    }

    internal static DesktopInquiryHost StartApprovedConfigurationCore(string packagePath,
        DurableProviderConfiguration? approvedConfiguration, string settingsDirectory,
        Func<SelectedComposer, HttpClient, ProviderConfigurationStore.ProviderLease, SavedProviderSettingsBackend> createBackend,
        Func<HttpClient> createClient)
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
        }, createClient, store);
    }

    /// <summary>
    /// Starts the exact approved saved provider and model with coordinated settings.
    /// The host holds the settings lease until all accepted work has drained.
    /// </summary>
    public static DesktopInquiryHost StartWithSavedSettings(string packagePath, ProviderConfiguration selection,
        bool approved, string settingsDirectory)
    {
        ArgumentNullException.ThrowIfNull(selection);
        if (!approved) throw new InvalidOperationException("Explicit approval of the provider selection is required.");
        return StartApprovedCoordinatedCore(packagePath, selection, settingsDirectory,
            (selected, client, lease) => SavedProviderSettingsBackend.CreateWindows(settingsDirectory, selected, client, lease),
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }));
    }

    internal static DesktopInquiryHost StartApprovedCoordinatedCore(string packagePath, ProviderConfiguration selection,
        string settingsDirectory,
        Func<SelectedComposer, HttpClient, ProviderConfigurationStore.ProviderLease, SavedProviderSettingsBackend> createBackend,
        Func<HttpClient> createClient)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(createBackend);
        var store = new ProviderConfigurationStore(settingsDirectory);
        return StartCoordinatedCore(packagePath, (selected, client, lease) =>
        {
            var backend = createBackend(selected, client, lease!);
            backend.RestoreApprovedSelection(selection);
            return backend;
        }, createClient, store);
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
        ProviderConfigurationStore? leaseStore = null)
        => StartCore(packagePath, (client, _) => createComposer(client), createClient, leaseStore);

    // The owner is valid only until this host has drained and disposed. The
    // composer must not retain it beyond that lifetime.
    internal static DesktopInquiryHost StartCore(string packagePath,
        Func<HttpClient, ProviderConfigurationStore.ProviderLease?, IEntryComposer?> createComposer,
        Func<HttpClient> createClient, ProviderConfigurationStore? leaseStore)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);
        ArgumentNullException.ThrowIfNull(createComposer);
        ArgumentNullException.ThrowIfNull(createClient);
        var lease = leaseStore?.AcquireLease();
        HttpClient? client = null;
        try
        {
            if (leaseStore?.RecoveryRequired == true) throw new ProviderSetupRecoveryException();
            client = createClient();
            var composer = new SelectedComposer { Current = createComposer(client, lease) };
            var records = VaultRecordCatalog.Load(packagePath)?.CreateSession();
            var session = new RunningInquirySession(update =>
                PackageWorkflow.CreateShell(packagePath, TextWriter.Null, null, composer, records,
                    handoffUpdate: update));
            return new DesktopInquiryHost(session, client, providerLease: lease);
        }
        catch
        {
            try { client?.Dispose(); }
            finally { lease?.Dispose(); }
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
        Func<HttpClient> createClient, ProviderConfigurationStore? leaseStore)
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
            EditorialRunner? editorialRunner = null;
            if (backend is IEditorialProviderSource editorialSource)
            {
                var provider = new DesktopEditorialProviderSelection(editorialSource);
                editorialSources = new SqliteEditorialSources(packagePath);
                editorialRunner = new EditorialRunner(editorialSources,
                    new EditorialGuardedGeneration(() => provider, editorialSource.EnsureEditorialHealthy));
            }
            var session = new RunningInquirySession(update =>
                PackageWorkflow.CreateShell(packagePath, TextWriter.Null, null, selected, records,
                    handoffUpdate: update), editorialRunner);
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
