using Scryer;

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    Console.WriteLine($"PASS DRAIN {message}");
}

var idle = new RunningInquirySession(sink => new Shell(TextWriter.Null, null, new StubLookup(), handoffUpdate: sink));
await idle.DrainAsync().WaitAsync(TimeSpan.FromSeconds(5));
Check(!await idle.SubmitInquiryAsync("after drain"), "Idle drain must reject commands.");
Check(!await idle.SelectRecordAsync(1, 1), "Drain must reject record selections.");
Check(!await idle.SelectRelatedTopicAsync(1, 1), "Drain must reject related selections.");

var lookup = new BlockingLookup();
var session = new RunningInquirySession(sink => new Shell(TextWriter.Null, null, lookup, handoffUpdate: sink));
using var view = session.Attach();
var command = session.SubmitInquiryAsync("synthetic inquiry");
try
{
    Check(lookup.Entered.Wait(TimeSpan.FromSeconds(5)), "Lookup did not start.");
    var drain = session.DrainAsync();
    var secondDrain = session.DrainAsync();
    Check(!drain.IsCompleted && !secondDrain.IsCompleted, "Drain must wait for the active shell call.");
    Check(!await session.SubmitInquiryAsync("rejected"), "Drain must reject new commands.");
    Check(!await session.SelectRecordAsync(1, 1), "Drain must reject record selections while busy.");
    Check(!await session.SelectRelatedTopicAsync(1, 1), "Drain must reject related selections while busy.");
    lookup.Release.Set();
    await drain.WaitAsync(TimeSpan.FromSeconds(5));
    await secondDrain.WaitAsync(TimeSpan.FromSeconds(5));
    var failed = false;
    try { await command.WaitAsync(TimeSpan.FromSeconds(5)); }
    catch (NotSupportedException) { failed = true; }
    Check(failed, "The unsupported synthetic lookup should fault its command, not drain.");
    Check(lookup.Exited, "Drain returned before lookup exited.");
    Check(!await session.SubmitInquiryAsync("still rejected"), "Drain must remain closed.");
    var last = view.Initial;
    while (view.Updates.TryRead(out var next)) last = next;
    Check(last.Activity == InquiryActivity.Ready, "Drain must wait for the final Ready publication.");
}
finally
{
    lookup.Release.Set();
}

var resource = new TrackedLookup();
var successful = new RunningInquirySession(sink =>
{
    resource.FinishProjection = () => sink(new HandoffUpdate.Ready(1));
    return new Shell(TextWriter.Null, null, resource, handoffUpdate: sink);
});
var successfulCommand = successful.SubmitInquiryAsync("successful synthetic inquiry");
try
{
    Check(resource.Entered.Wait(TimeSpan.FromSeconds(5)), "Successful lookup did not start.");
    var drain = successful.DrainAsync();
    Check(!drain.IsCompleted && !resource.Disposed, "Resource must remain alive while the shell is using it.");
    resource.Release.Set();
    await drain.WaitAsync(TimeSpan.FromSeconds(5));
    resource.Dispose();
    Check(resource.Disposed && resource.Exited, "The host should be able to dispose after drain.");
    Check(await successfulCommand.WaitAsync(TimeSpan.FromSeconds(5)), "Synthetic action should succeed.");
    Check(!await successful.SubmitInquiryAsync("after disposal"), "Disposed host must not be re-entered.");
}
finally
{
    resource.Release.Set();
}

Console.WriteLine("Inquiry drain checks passed.");

sealed class BlockingLookup : ILookup
{
    public readonly ManualResetEventSlim Entered = new();
    public readonly ManualResetEventSlim Release = new();
    public volatile bool Exited;
    public string Lookup(string inquiry)
    {
        Entered.Set();
        if (!Release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
        Exited = true;
        return "Synthetic response.";
    }
}

sealed class TrackedLookup : ILookup, IDisposable
{
    public readonly ManualResetEventSlim Entered = new();
    public readonly ManualResetEventSlim Release = new();
    public Action FinishProjection = null!;
    public volatile bool Exited;
    public bool Disposed { get; private set; }

    public string Lookup(string inquiry)
    {
        if (Disposed) throw new ObjectDisposedException(nameof(TrackedLookup));
        Entered.Set();
        if (!Release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
        if (Disposed) throw new ObjectDisposedException(nameof(TrackedLookup));
        FinishProjection();
        Exited = true;
        return "Synthetic response.";
    }

    public void Dispose()
    {
        if (!Exited) throw new InvalidOperationException("Disposed while lookup was active.");
        Disposed = true;
    }
}
