using Scryer;
using Scryer.Editorial;

// Experimental composition only. The caller supplies an already-local synthetic package.
internal sealed class OfflineEngineHost : IAsyncDisposable
{
    private readonly SqliteEditorialSources sources;
    private readonly RunningInquirySession running;
    private Task? disposal;
    private readonly object gate = new();

    // This offline browser experiment accepts only its sealed synthetic fixture,
    // never a real provider adapter or credentials.
    internal OfflineEngineHost(string packagePath, OfflineFixtureProvider? fixture = null, Action<string>? phase = null,
        bool userSelected = false)
    {
        phase?.Invoke("editorial source");
        sources = new SqliteEditorialSources(packagePath);
        try
        {
            phase?.Invoke("guarded runner");
            var selected = fixture ?? new OfflineFixtureProvider();
            var guarded = new EditorialGuardedGeneration(() => selected, () => { });
            var runner = new EditorialRunner(sources, guarded);
            var composer = new SelectedComposer();
            phase?.Invoke("session and opening");
            running = new RunningInquirySession(
                update => PackageWorkflow.CreateShell(packagePath, TextWriter.Null, null, composer, null, handoffUpdate: update),
                runner,
                "SYNTHETIC OFFLINE EXPERIMENT. " +
                (userSelected ? "A user-selected local package is open. " : "The bundled synthetic test package is open. ") +
                "Responses are scripted fixtures, not ChatGPT or a provider. Answers do not answer the question; citations demonstrate source selection, not support. No provider network or credentials are used.");
        }
        catch { sources.Dispose(); throw; }
    }

    internal RunningInquirySession Session => running;

    public ValueTask DisposeAsync()
    {
        lock (gate) return new ValueTask(disposal ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        try { await running.DrainAsync(); }
        finally { sources.Dispose(); }
    }
}
