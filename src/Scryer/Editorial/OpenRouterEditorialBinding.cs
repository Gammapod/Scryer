using System.Net.Http;

namespace Scryer.Editorial;

/// <summary>
/// Owns a no-redirect client and an immutable exact-model editorial provider.
/// The caller must supply already-approved configuration and an already-obtained
/// key, hold the host lease for the entire binding lifetime, and dispose only
/// after all turns drain. This class does not itself establish those approvals.
/// </summary>
public sealed class OpenRouterEditorialBinding : IDisposable
{
    private readonly HttpClient client;
    private readonly EditorialGuardedGeneration generation;
    private readonly Lifetime lifetime;

    private OpenRouterEditorialBinding(HttpClient client, EditorialGuardedGeneration generation,
        string model, Lifetime lifetime)
    {
        this.client = client;
        this.generation = generation;
        Model = model;
        this.lifetime = lifetime;
    }

    public string Provider => "openrouter";
    public string Model { get; }
    public IEditorialGeneration Generation => generation;

    public static OpenRouterEditorialBinding Create(DurableProviderConfiguration approvedSelection,
        string alreadyObtainedKey, Action ensureHostHealthy, EditorialPolicy? policy = null)
    {
        ArgumentNullException.ThrowIfNull(approvedSelection);
        ArgumentNullException.ThrowIfNull(ensureHostHealthy);
        if (approvedSelection.SelectedProvider != "openrouter" ||
            string.IsNullOrWhiteSpace(approvedSelection.OpenRouterModel))
            throw new InvalidOperationException("An explicitly selected OpenRouter model is required.");
        var model = approvedSelection.OpenRouterModel;
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
        try
        {
            var provider = new OpenRouterEditorialProvider(client, alreadyObtainedKey, model);
            var lifetime = new Lifetime();
            var guarded = new EditorialGuardedGeneration(() => provider, () =>
            {
                if (Volatile.Read(ref lifetime.Disposed) != 0) throw new ObjectDisposedException(nameof(OpenRouterEditorialBinding));
                ensureHostHealthy();
            }, policy);
            return new(client, guarded, model, lifetime);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref lifetime.Disposed, 1) == 0) client.Dispose();
    }

    private sealed class Lifetime { public int Disposed; }
}
