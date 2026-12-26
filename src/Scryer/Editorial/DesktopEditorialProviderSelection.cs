namespace Scryer.Editorial;

// Stable selection façade for the guarded runner. The settings coordinator
// holds its exclusive gate while a provider call is in flight; this source
// resolves the exact currently active provider and never chooses a fallback.
internal sealed class DesktopEditorialProviderSelection(IEditorialProviderSource source)
    : IEditorialJsonProvider, IEditorialSelectionIdentity
{
    public string? SelectionIdentity =>
        (source.CreateEditorialProvider() as IEditorialSelectionIdentity)?.SelectionIdentity;

    public Task<string> GenerateAsync(EditorialWireRequest request, CancellationToken cancellationToken)
    {
        var provider = source.CreateEditorialProvider();
        if (provider is null) throw new EditorialException(EditorialFailure.Provider);
        return provider.GenerateAsync(request, cancellationToken);
    }
}
