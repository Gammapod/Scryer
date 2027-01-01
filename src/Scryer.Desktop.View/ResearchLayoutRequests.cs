namespace Scryer.Desktop.View;

/// <summary>
/// UI-thread-confined ownership of asynchronous target-layout requests.
/// A cancelled or superseded request cannot publish a result or a failure.
/// Each request remains responsible for disposing its own cancellation source.
/// </summary>
public sealed class ResearchLayoutRequests
{
    private CancellationTokenSource? current;

    public CancellationTokenSource Begin()
    {
        Cancel();
        return current = new CancellationTokenSource();
    }

    public void Cancel() => current?.Cancel();

    public bool IsCurrent(CancellationTokenSource request) =>
        ReferenceEquals(current, request) && !request.IsCancellationRequested;

    public void Complete(CancellationTokenSource request)
    {
        if (ReferenceEquals(current, request)) current = null;
        request.Dispose();
    }
}
