namespace Scryer;

/// <summary>
/// Owns the resources for a package-backed inquiry session. This boundary does
/// not configure, select, or authorize a live provider.
/// </summary>
public sealed class HostedInquirySession : IAsyncDisposable
{
    private readonly object gate = new();
    private readonly KnowledgePackageLease package;
    private readonly IDisposable? fixtureResource;
    private Task? disposal;

    public RunningInquirySession Session { get; }

    private HostedInquirySession(KnowledgePackageLease package, IDisposable? fixtureResource,
        RunningInquirySession session)
    {
        this.package = package;
        this.fixtureResource = fixtureResource;
        Session = session;
    }

    /// <summary>
    /// Creates an offline/testing session using an explicitly supplied fixture.
    /// The fixture is trusted executable code, not a network sandbox. The caller
    /// must not supply a live provider here.
    /// </summary>
    /// <remarks>
    /// After arguments are validated, ownership of the package lease and
    /// optional fixture resource transfers to this method, including on startup
    /// failure. Do not use or dispose them after transfer. Existing-package leases
    /// do not own their underlying file. No vault is discovered or compiled.
    /// </remarks>
    public static HostedInquirySession CreateOfflineForTesting(KnowledgePackageLease package,
        IEntryComposer fixture, IDisposable? fixtureResource = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(fixture);
        if (fixture is SelectedComposer or OpenRouterComposer or ChatGptComposer or ChatGptSavedComposer)
            throw new ArgumentException("A provider or mutable provider selection cannot be used as an offline fixture.", nameof(fixture));
        if (ReferenceEquals(package, fixtureResource))
            throw new ArgumentException("The package lease cannot also be the fixture resource.", nameof(fixtureResource));

        try
        {
            var records = VaultRecordCatalog.Load(package.Path)?.CreateSession();
            var composer = new SelectedComposer { Current = fixture };
            var session = new RunningInquirySession(sink => PackageWorkflow.CreateShell(
                package.Path, TextWriter.Null, null, composer, records, handoffUpdate: sink));
            return new HostedInquirySession(package, fixtureResource, session);
        }
        catch
        {
            try { fixtureResource?.Dispose(); }
            finally { package.Dispose(); }
            throw;
        }
    }

    /// <summary>
    /// Live configuration is intentionally unsupported: a future live boundary
    /// must require explicit user provider selection and authorization.
    /// </summary>
    public static HostedInquirySession CreateLive() =>
        throw new NotSupportedException("Live provider selection and authorization are not supported by this host boundary.");

    /// <summary>Stops new commands, waits for accepted work, then releases owned resources once.</summary>
    public ValueTask DisposeAsync()
    {
        lock (gate)
            return new ValueTask(disposal ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        try
        {
            await Session.DrainAsync().ConfigureAwait(false);
        }
        finally
        {
            try { fixtureResource?.Dispose(); }
            finally { package.Dispose(); }
        }
    }
}
