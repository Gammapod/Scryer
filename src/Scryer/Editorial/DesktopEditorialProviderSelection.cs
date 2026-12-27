namespace Scryer.Editorial;

// Stable selection façade for the guarded runner. The settings coordinator
// holds its exclusive gate while a provider call is in flight; this source
// resolves the exact currently active provider and never chooses a fallback.
internal sealed class DesktopEditorialProviderSelection(IEditorialProviderSource source)
    : IIncrementalEditorialJsonProvider, IEditorialSelectionIdentity
{
    public string? SelectionIdentity =>
        (source.CreateEditorialProvider() as IEditorialSelectionIdentity)?.SelectionIdentity;

    public Task<string> GenerateAsync(EditorialWireRequest request, CancellationToken cancellationToken)
    {
        var provider = source.CreateEditorialProvider();
        if (provider is null) throw new EditorialException(EditorialFailure.Provider);
        return provider.GenerateAsync(request, cancellationToken);
    }

    public Task<string> GenerateIncrementallyAsync(EditorialWireRequest request, Action<string> onText,
        CancellationToken cancellationToken)
    {
        var provider = source.CreateEditorialProvider();
        if (provider is null) throw new EditorialException(EditorialFailure.Provider);
        return provider is IIncrementalEditorialJsonProvider incremental
            ? incremental.GenerateIncrementallyAsync(request, onText, cancellationToken)
            : provider.GenerateAsync(request, cancellationToken);
    }
}
