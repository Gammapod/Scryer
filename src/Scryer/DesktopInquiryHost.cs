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
    public string Disclosure => $"Knowledge package: {PackagePath}\nChatGPT model: {ChatGptModel}\n" +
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
        "Using ChatGPT may automatically refresh credentials, request the model catalog, and make " +
        "multiple downstream provider calls during an inquiry. " +
        "Inquiries, selected excerpts or full article bodies, graph information, and conversation history " +
        "may be sent to OpenAI. Usage may be paid or count against your plan. " +
        "Availability, model behavior, accuracy, and cost are not guaranteed.";

    private readonly HttpClient client;
    private readonly object gate = new();
    private Task? disposal;

    private DesktopInquiryHost(RunningInquirySession session, HttpClient client)
    {
        Session = session;
        this.client = client;
    }

    public RunningInquirySession Session { get; }

    /// <summary>
    /// Starts with the explicitly selected ChatGPT model and a separate affirmative
    /// approval of the request's disclosure. No network request is made here;
    /// credentials and exact model availability are checked when a call is made.
    /// The host UI is responsible for displaying the disclosure and capturing approval.
    /// </summary>
    public static DesktopInquiryHost Start(DesktopInquiryStartRequest request, bool approved)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!approved) throw new InvalidOperationException("Explicit approval of the startup disclosure is required.");
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Saved ChatGPT credentials are supported on Windows only.");
        var localRoot = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localRoot))
            throw new InvalidOperationException("ChatGPT credential storage is unavailable.");
        var directory = Path.Combine(localRoot, "Scryer");
        ValidateSavedSelection(request, new ProviderSelectionStore(directory).Load());
        var store = new ChatGptWindowsCredentialStore(directory);
        if (!store.HasCredentials) throw new InvalidOperationException("No saved ChatGPT credentials are available.");
        var settings = ChatGptModelSettings.Load(directory);
        return StartCore(request.PackagePath, client => new ChatGptSavedComposer(store, client, request.ChatGptModel,
                requestLowReasoning: () => settings.Get(request.ChatGptModel).LowReasoning),
            () => new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }));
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
        Func<HttpClient, IEntryComposer> createComposer, Func<HttpClient> createClient)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packagePath);
        ArgumentNullException.ThrowIfNull(createComposer);
        ArgumentNullException.ThrowIfNull(createClient);
        var client = createClient();
        try
        {
            var composer = new SelectedComposer { Current = createComposer(client) };
            var records = VaultRecordCatalog.Load(packagePath)?.CreateSession();
            var session = new RunningInquirySession(update =>
                PackageWorkflow.CreateShell(packagePath, TextWriter.Null, null, composer, records,
                    handoffUpdate: update));
            return new DesktopInquiryHost(session, client);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public ValueTask DisposeAsync()
    {
        lock (gate) return new ValueTask(disposal ??= DrainAndDisposeAsync());
    }

    private async Task DrainAndDisposeAsync()
    {
        try { await Session.DrainAsync().ConfigureAwait(false); }
        finally { client.Dispose(); }
    }
}
