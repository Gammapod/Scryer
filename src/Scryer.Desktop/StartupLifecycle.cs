using Scryer;
using Microsoft.Data.Sqlite;

namespace RealSessionHost;

// The caller must display the request and disclosure before each explicit approval.
internal interface IStartupBackend
{
    Task<RequestedSelection> ReadSavedSelectionAsync();
    Task<DurableProviderConfiguration?> ReadSavedConfigurationAsync() =>
        throw new NotSupportedException("Full configuration verification is unavailable.");
    Task<IStartupPackage> CompileAsync(LaunchRequest request);
    Task<IHostedSession> StartAsync(LaunchRequest request, IStartupPackage package);
}

internal interface IStartupPackage : IDisposable
{
    string Path { get; }
    int? DocumentCount { get; }
    int? SectionCount { get; }
    int? WarningCount { get; }
}

internal sealed record StartupPackageDetails(string Path, int? DocumentCount, int? SectionCount, int? WarningCount);

internal sealed class StartupLifecycle(LaunchRequest request, IStartupBackend backend) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private readonly object sync = new();
    private Task? disposal;
    private bool closing;
    private int stage; // 0 new, 1 prepared, 2 compiled, 3 started, 4 transferred/terminal
    private IStartupPackage? package;
    private IHostedSession? session;

    // Called after successful compilation, before approval; does not expose ownership.
    internal StartupPackageDetails? PackageDetails { get; private set; }

    private async Task VerifyAsync()
    {
        if (!request.EnableSavedSettings && request.Selection == new RequestedSelection("offline", "")) return;
        if (!SavedLaunch.IsValidSelection(request.Selection) ||
            (request.Snapshot is not null
                ? await backend.ReadSavedConfigurationAsync().ConfigureAwait(false) != request.Snapshot.Configuration ||
                  LegacyDesktopImport.Selection(request.Snapshot.Configuration ?? DurableProviderConfiguration.Offline) != request.Selection
                : await backend.ReadSavedSelectionAsync().ConfigureAwait(false) != request.Selection))
            throw new InvalidOperationException("Saved selection changed or is unsupported; no fallback.");
    }

    private bool IsClosing { get { lock (sync) return closing; } }

    private async Task ExecuteAsync(int expected, Func<Task> action)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (IsClosing || stage != expected) throw new InvalidOperationException("Startup is not in the required state.");
            try { await action().ConfigureAwait(false); }
            catch
            {
                stage = 4;
                await ReleaseAsync().ConfigureAwait(false);
                throw;
            }
        }
        finally { gate.Release(); }
    }

    internal Task PrepareAsync() => ExecuteAsync(0, async () =>
    {
        await VerifyAsync().ConfigureAwait(false);
        stage = 1;
    });

    internal Task CompileAsync(bool approved) => ExecuteAsync(1, async () =>
    {
        if (!approved) { stage = 4; return; }
        await VerifyAsync().ConfigureAwait(false);
        if (IsClosing) return;
        package = await backend.CompileAsync(request).ConfigureAwait(false);
        if (package is null) throw new InvalidOperationException("Compilation returned no package.");
        PackageDetails = new(package.Path, package.DocumentCount, package.SectionCount, package.WarningCount);
        stage = 2;
    });

    internal Task StartAsync(bool approved) => ExecuteAsync(2, async () =>
    {
        if (!approved) { stage = 4; await ReleaseAsync().ConfigureAwait(false); return; }
        await VerifyAsync().ConfigureAwait(false);
        if (IsClosing) return;
        session = await backend.StartAsync(request, package!).ConfigureAwait(false);
        if (session is null) throw new InvalidOperationException("Startup returned no session.");
        stage = 3;
    });

    internal async Task<IHostedSession> TakeSessionAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (IsClosing || stage != 3) throw new InvalidOperationException("No session available.");
            var result = new OwnedStartupSession(session!, package!);
            session = null;
            package = null;
            PackageDetails = null;
            stage = 4;
            return new DisposeOnce(result);
        }
        finally { gate.Release(); }
    }

    public ValueTask DisposeAsync()
    {
        lock (sync)
        {
            closing = true;
            return new ValueTask(disposal ??= DisposeCoreAsync());
        }
    }

    private async Task DisposeCoreAsync()
    {
        // Yield before taking the gate: DisposeAsync holds sync while creating this task.
        await Task.Yield();
        await gate.WaitAsync().ConfigureAwait(false);
        try { stage = 4; await ReleaseAsync().ConfigureAwait(false); }
        finally { gate.Release(); }
    }

    private async Task ReleaseAsync()
    {
        var ownedSession = session;
        var ownedPackage = package;
        session = null;
        package = null;
        PackageDetails = null;
        try { if (ownedSession is not null) await ownedSession.DisposeAsync().ConfigureAwait(false); }
        finally { ownedPackage?.Dispose(); }
    }

    private sealed class OwnedStartupSession(IHostedSession inner, IStartupPackage ownedPackage) : IHostedSession
    {
        public IInquirySession Session => inner.Session;
        public async ValueTask DisposeAsync()
        {
            try { await inner.DisposeAsync().ConfigureAwait(false); }
            finally { ownedPackage.Dispose(); }
        }
    }
}

// Package preparation is synchronous; run it away from a UI thread. It is not
// cancellable, so lifecycle disposal waits for its result and cleans it up.
internal sealed class DesktopStartupBackend : IStartupBackend
{
    private readonly Func<string?, KnowledgePackageLease?> extractBundled;

    public DesktopStartupBackend() : this(KnowledgePackageLease.UseBundled) { }

    internal DesktopStartupBackend(Func<string?, KnowledgePackageLease?> extractBundled) =>
        this.extractBundled = extractBundled ?? throw new ArgumentNullException(nameof(extractBundled));

    public Task<RequestedSelection> ReadSavedSelectionAsync() =>
        new DesktopBackend(TextReader.Null, TextWriter.Null).ReadSavedSelectionAsync();

    public Task<DurableProviderConfiguration?> ReadSavedConfigurationAsync() =>
        Task.FromResult(DesktopBackend.ReadSavedConfiguration());

    public async Task<IStartupPackage> CompileAsync(LaunchRequest request) => await Task.Run<IStartupPackage>(() =>
    {
        var temp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "opencode");
        var temporaryDirectory = Directory.Exists(temp) ? temp : null;
        if (request.Bundled)
        {
            var lease = extractBundled(temporaryDirectory)
                ?? throw new InvalidOperationException("Bundled knowledge package is unavailable.");
            try
            {
                // Check the entire SQLite file as well as the package readers' schema
                // and graph validation before exposing the lease to the lifecycle.
                using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
                    { DataSource = lease.Path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString()))
                {
                    db.Open();
                    using var check = db.CreateCommand();
                    check.CommandText = "PRAGMA integrity_check";
                    using var results = check.ExecuteReader();
                    if (!results.Read() || results.GetString(0) != "ok" || results.Read())
                        throw new InvalidDataException("Bundled knowledge package is corrupt.");
                }
                _ = SqliteKnowledgePackage.InspectRelationships(lease.Path, "");
                _ = SqliteKnowledgePackage.ReadGraph(lease.Path);
                _ = VaultRecordCatalog.Load(lease.Path);
                _ = UnifiedGraphPackage.Load(lease.Path);
                return new Package(lease);
            }
            catch
            {
                lease.Dispose();
                throw;
            }
        }
        if (request.DevelopmentCompile) DevelopmentSource.EnsureAvailable(request.SourceVaultPath);
        return new Package(KnowledgePackageLease.Compile(request.SourceVaultPath, temporaryDirectory));
    }).ConfigureAwait(false);

    public Task<IHostedSession> StartAsync(LaunchRequest request, IStartupPackage package) =>
        Task.Run<IHostedSession>(() => new BackendSession(request.EnableSavedSettings
            && request.Snapshot is not null
            ? DesktopInquiryHost.StartWithApprovedConfiguration(package.Path, request.Snapshot.Configuration,
                approved: true, SavedSettingsDirectory(), PackageDetails(request, package))
            : request.EnableSavedSettings
                ? throw new InvalidOperationException("A complete approved configuration snapshot is required.")
            : request.Selection == new RequestedSelection("offline", "")
                ? DesktopInquiryHost.StartOffline(package.Path, approved: true, PackageDetails(request, package))
                : throw new InvalidOperationException("A saved provider requires coordinated settings.")));

    private static DesktopPackageDetails PackageDetails(LaunchRequest request, IStartupPackage package)
    {
        if (request.Bundled) return new(DesktopPackageOrigin.Bundled);
        return package.DocumentCount is not null && package.SectionCount is not null && package.WarningCount is not null
            ? new(DesktopPackageOrigin.Compiled, package.DocumentCount, package.SectionCount, package.WarningCount)
            : new(DesktopPackageOrigin.Compiled);
    }

    private static string SavedSettingsDirectory()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("Local settings storage is unavailable.");
        return Path.Combine(root, "Scryer");
    }

    private sealed class Package(KnowledgePackageLease lease) : IStartupPackage
    {
        public string Path => lease.Path;
        public int? DocumentCount => lease.DocumentCount;
        public int? SectionCount => lease.SectionCount;
        public int? WarningCount => lease.WarningCount;
        public void Dispose() => lease.Dispose();
    }

    private sealed class BackendSession(DesktopInquiryHost host) : IHostedSession
    {
        public IInquirySession Session => host.Session;
        public ValueTask DisposeAsync() => host.DisposeAsync();
    }
}
