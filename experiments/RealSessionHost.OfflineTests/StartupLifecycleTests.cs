using RealSessionHost;
using Scryer;

internal static class StartupLifecycleTests
{
    private static readonly RequestedSelection Selection = new("chatgpt", "fake-model");
    private static readonly LaunchRequest Request = new(Selection, "synthetic-vault");

    public static async Task RunAsync()
    {
        await OfflineDoesNotReadSelectionAsync();
        await SavedOfflineRechecksAsync();
        await ProductionBackendRejectsMissingSnapshotAsync();
        await FullSnapshotRechecksAsync();
        await MismatchedSelectionStopsAsync();
        await DeclinedCompileStopsAsync();
        await DeclinedStartDisposesPackageAsync();
        await TransferOwnsSessionAndPackageAsync();
        await DisposeDuringCompileAsync();
        await DisposeDuringStartAsync();
        await OutOfOrderCallsStopAsync();
        await ChangedSelectionBeforeCompileAsync();
        await ChangedSelectionBeforeStartAsync();
        await CompileFailureAsync();
        await StartFailureAsync();
        await ConcurrentDisposeWithoutTransferAsync();
    }

    private static async Task FullSnapshotRechecksAsync()
    {
        var original = new DurableProviderConfiguration("chatgpt", "fake-model", "inactive");
        foreach (var beforeCompile in new[] { true, false })
        {
            var backend = new Backend { Configuration = original };
            var request = Request with { EnableSavedSettings = true, Snapshot = new(original) };
            await using var lifecycle = new StartupLifecycle(request, backend);
            await lifecycle.PrepareAsync();
            if (!beforeCompile) await lifecycle.CompileAsync(true);
            backend.Configuration = original with { OpenRouterModel = "changed" };
            await ExpectFailureAsync(() => beforeCompile ? lifecycle.CompileAsync(true) : lifecycle.StartAsync(true), "inactive model changed");
            Check(backend.Starts == 0 && backend.Compiles == (beforeCompile ? 0 : 1) &&
                backend.Package.Disposals == (beforeCompile ? 0 : 1), "full snapshot mismatch stops and cleans up");
        }
        foreach (var initial in new DurableProviderConfiguration?[] { null, DurableProviderConfiguration.Offline })
        {
            var backend = new Backend { Configuration = initial };
            var request = new LaunchRequest(new("offline", ""), "synthetic") { EnableSavedSettings = true, Snapshot = new(initial) };
            await using var lifecycle = new StartupLifecycle(request, backend);
            await lifecycle.PrepareAsync();
            backend.Configuration = initial is null ? DurableProviderConfiguration.Offline : null;
            await ExpectFailureAsync(() => lifecycle.CompileAsync(true), "offline presence changed");
            Check(backend.Compiles == 0, "absent and explicit offline differ");
        }
    }

    private static async Task OfflineDoesNotReadSelectionAsync()
    {
        var bundled = OfflineLaunch.Resolve(false, ".");
        Check(bundled.Bundled && bundled.Selection == new RequestedSelection("offline", ""),
            "explicit offline bundled request");
        Check(!OfflineLaunch.TryResolve(["--offline", "--settings"], ".", out _) &&
            !OfflineLaunch.TryResolve(["--settings"], ".", out _) &&
            !OfflineLaunch.TryResolve(["--offline", "--settings", "--settings"], ".", out _) &&
            !OfflineLaunch.TryResolve(["--offline", "--unknown"], ".", out _),
            "explicit offline settings parsing");
        var backend = new Backend();
        await using var lifecycle = new StartupLifecycle(new(new("offline", ""), "synthetic-vault"), backend);
        await lifecycle.PrepareAsync();
        await lifecycle.CompileAsync(true);
        await lifecycle.StartAsync(true);
        Check(backend.Reads == 0 && backend.Compiles == 1 && backend.Starts == 1,
            "offline must bypass saved selection without bypassing approvals");
        Console.WriteLine("PASS LIFECYCLE offline starts without saved selection after approvals");
    }

    private static async Task SavedOfflineRechecksAsync()
    {
        var offline = new RequestedSelection("offline", "");
        var backend = new Backend { Saved = offline };
        await using var lifecycle = new StartupLifecycle(new LaunchRequest(offline, "synthetic") { EnableSavedSettings = true }, backend);
        await lifecycle.PrepareAsync();
        await lifecycle.CompileAsync(true);
        backend.Saved = Selection;
        await ExpectFailureAsync(() => lifecycle.StartAsync(true), "saved offline changed before start");
        Check(backend.Reads == 3 && backend.Starts == 0 && backend.Package.Disposals == 1,
            "saved offline must be rechecked and fail closed");
    }

    private static async Task ProductionBackendRejectsMissingSnapshotAsync()
    {
        var request = new LaunchRequest(new("offline", ""), "synthetic") { EnableSavedSettings = true };
        await ExpectFailureAsync(() => new DesktopStartupBackend().StartAsync(request, new Package()),
            "production settings startup without complete snapshot");
        Console.WriteLine("PASS LIFECYCLE production settings startup requires complete snapshot");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Startup lifecycle: " + message);
    }

    private static async Task IgnoreDeclineAsync(Func<Task> action)
    {
        try { await action(); }
        catch (InvalidOperationException) { }
        catch (OperationCanceledException) { }
    }

    private static async Task MismatchedSelectionStopsAsync()
    {
        var backend = new Backend { Saved = Selection with { Model = "other" } };
        await using var lifecycle = new StartupLifecycle(Request, backend);
        var threw = false;
        try { await lifecycle.PrepareAsync(); }
        catch (InvalidOperationException) { threw = true; }
        Check(threw && backend.Compiles == 0 && backend.Starts == 0, "mismatch must throw before compile or start");
        Console.WriteLine("PASS LIFECYCLE mismatch stops before compile");
    }

    private static async Task DeclinedCompileStopsAsync()
    {
        var backend = new Backend();
        await using var lifecycle = new StartupLifecycle(Request, backend);
        await lifecycle.PrepareAsync();
        await IgnoreDeclineAsync(() => lifecycle.CompileAsync(false));
        Check(backend.Compiles == 0 && backend.Starts == 0, "declined compile must not invoke backend");
        Console.WriteLine("PASS LIFECYCLE declined compile never invokes backend");
    }

    private static async Task DeclinedStartDisposesPackageAsync()
    {
        var backend = new Backend();
        await using (var lifecycle = new StartupLifecycle(Request, backend))
        {
            await lifecycle.PrepareAsync();
            await lifecycle.CompileAsync(true);
            await IgnoreDeclineAsync(() => lifecycle.StartAsync(false));
            Check(backend.Starts == 0, "declined start must not invoke backend");
        }
        Check(backend.Package.Disposals == 1, "declined start must release package exactly once");
        Console.WriteLine("PASS LIFECYCLE declined start releases package");
    }

    private static async Task TransferOwnsSessionAndPackageAsync()
    {
        var backend = new Backend();
        var lifecycle = new StartupLifecycle(Request, backend);
        await lifecycle.PrepareAsync();
        await lifecycle.CompileAsync(true);
        await lifecycle.StartAsync(true);
        var session = await lifecycle.TakeSessionAsync();
        var threw = false;
        try { await lifecycle.TakeSessionAsync(); }
        catch (InvalidOperationException) { threw = true; }
        Check(threw, "session must transfer only once");
        await lifecycle.DisposeAsync();
        Check(backend.Package.Disposals == 0 && backend.Hosted.Disposals == 0, "transfer must detach ownership");
        await session.DisposeAsync();
        Check(backend.Package.Disposals == 1 && backend.Hosted.Disposals == 1, "transferred session must dispose both resources");
        Check(backend.LastRequest == Request && ReferenceEquals(backend.LastPackage, backend.Package), "backend must receive exact request and package");
        Console.WriteLine("PASS LIFECYCLE session transfer owns both resources once");
    }

    private static async Task DisposeDuringCompileAsync()
    {
        var backend = new Backend { BlockCompile = true };
        var lifecycle = new StartupLifecycle(Request, backend);
        await lifecycle.PrepareAsync();
        var compiling = lifecycle.CompileAsync(true);
        await backend.CompileEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var disposing = lifecycle.DisposeAsync().AsTask();
        Check(!disposing.IsCompleted, "dispose must wait for in-flight compilation");
        backend.ReleaseCompile.TrySetResult();
        await IgnoreDeclineAsync(() => compiling);
        await disposing.WaitAsync(TimeSpan.FromSeconds(5));
        Check(backend.Package.Disposals == 1 && backend.Starts == 0, "dispose must release completed package without start");
        Console.WriteLine("PASS LIFECYCLE dispose waits for compile and releases package");
    }

    private static async Task DisposeDuringStartAsync()
    {
        var backend = new Backend { BlockStart = true };
        var lifecycle = new StartupLifecycle(Request, backend);
        await lifecycle.PrepareAsync();
        await lifecycle.CompileAsync(true);
        var starting = lifecycle.StartAsync(true);
        await backend.StartEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var disposing = lifecycle.DisposeAsync().AsTask();
        Check(!disposing.IsCompleted, "close must wait for in-flight start");
        var handoff = ExpectFailureAsync(async () => { await lifecycle.TakeSessionAsync(); }, "handoff while closing");
        Check(!handoff.IsCompleted, "handoff must wait for in-flight start");
        backend.ReleaseStart.TrySetResult();
        await starting.WaitAsync(TimeSpan.FromSeconds(5));
        await disposing.WaitAsync(TimeSpan.FromSeconds(5));
        await handoff.WaitAsync(TimeSpan.FromSeconds(5));
        Check(backend.Starts == 1 && backend.Hosted.Disposals == 1 && backend.Package.Disposals == 1,
            "close during start must release returned session and package exactly once");
        await lifecycle.DisposeAsync();
        Check(backend.Hosted.Disposals == 1 && backend.Package.Disposals == 1, "repeated close must not release resources again");
        Console.WriteLine("PASS LIFECYCLE close during start prevents handoff and releases resources");
    }

    private static async Task OutOfOrderCallsStopAsync()
    {
        var backend = new Backend();
        await using var lifecycle = new StartupLifecycle(Request, backend);
        await ExpectFailureAsync(() => lifecycle.CompileAsync(true), "compile before prepare");
        await ExpectFailureAsync(() => lifecycle.StartAsync(true), "start before prepare");
        await ExpectFailureAsync(async () => { await lifecycle.TakeSessionAsync(); }, "handoff before start");
        Check(backend.Reads == 0 && backend.Compiles == 0 && backend.Starts == 0,
            "out-of-order calls must not invoke backend");
        await lifecycle.PrepareAsync();
        await ExpectFailureAsync(() => lifecycle.StartAsync(true), "start before compile");
        Check(backend.Compiles == 0 && backend.Starts == 0, "start requires a compiled package");
        await lifecycle.CompileAsync(true);
        Check(lifecycle.PackageDetails is { Path: "synthetic-package.sqlite", DocumentCount: 1, SectionCount: 2, WarningCount: 0 },
            "package details must be available before start approval");
        await ExpectFailureAsync(async () => { await lifecycle.TakeSessionAsync(); }, "handoff before start approval");
        Check(backend.Starts == 0, "handoff must not implicitly start");
        await lifecycle.StartAsync(true);
        var session = await lifecycle.TakeSessionAsync();
        Check(lifecycle.PackageDetails is null, "handoff must clear lifecycle package details");
        await lifecycle.DisposeAsync();
        Check(backend.Hosted.Disposals == 0 && backend.Package.Disposals == 0, "close after handoff must not dispose transferred resources");
        await session.DisposeAsync();
        Check(backend.Hosted.Disposals == 1 && backend.Package.Disposals == 1, "recipient owns transferred resources");
        Console.WriteLine("PASS LIFECYCLE ordering and handoff boundaries");
    }

    private static async Task ExpectFailureAsync(Func<Task> action, string message)
    {
        try { await action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Startup lifecycle: expected failure: " + message);
    }

    private static async Task ChangedSelectionBeforeCompileAsync()
    {
        foreach (var changed in new[] { Selection with { Provider = "other" }, Selection with { Model = "other" } })
        {
            var backend = new Backend();
            await using var lifecycle = new StartupLifecycle(Request, backend);
            await lifecycle.PrepareAsync();
            Check(backend.Reads == 1, "prepare must read selection once");
            backend.Saved = changed;
            await ExpectFailureAsync(() => lifecycle.CompileAsync(true), "changed selection before compile");
            Check(backend.Reads == 2 && backend.Compiles == 0 && backend.Starts == 0,
                "compile must recheck exact selection with no fallback");
            await ExpectFailureAsync(() => lifecycle.CompileAsync(true), "retry after mismatch");
            Check(backend.Reads == 2 && backend.Compiles == 0 && backend.Starts == 0,
                "mismatch must be terminal without fallback");
            Check(backend.Package.Disposals == 0 && backend.Hosted.Disposals == 0, "uncreated resources must not be disposed");
        }
        Console.WriteLine("PASS LIFECYCLE changed provider or model before compile rechecks without fallback");
    }

    private static async Task ChangedSelectionBeforeStartAsync()
    {
        foreach (var changed in new[] { Selection with { Provider = "other" }, Selection with { Model = "other" } })
        {
            var backend = new Backend();
            await using var lifecycle = new StartupLifecycle(Request, backend);
            await lifecycle.PrepareAsync();
            await lifecycle.CompileAsync(true);
            Check(backend.Reads == 2 && backend.Compiles == 1 && backend.LastRequest == Request, "compile must recheck and use exact request");
            backend.Saved = changed;
            await ExpectFailureAsync(() => lifecycle.StartAsync(true), "changed selection before start");
            Check(backend.Reads == 3 && backend.Starts == 0 && backend.Package.Disposals == 1,
                "start must recheck exact selection and release package without fallback");
            await ExpectFailureAsync(() => lifecycle.StartAsync(true), "retry after mismatch");
            Check(backend.Reads == 3 && backend.Compiles == 1 && backend.Starts == 0 && backend.Package.Disposals == 1,
                "start mismatch must be terminal and clean up once");
        }
        Console.WriteLine("PASS LIFECYCLE changed provider or model before start rechecks and cleans up");
    }

    private static async Task CompileFailureAsync()
    {
        var backend = new Backend { FailCompile = true };
        await using (var lifecycle = new StartupLifecycle(Request, backend))
        {
            await lifecycle.PrepareAsync();
            await ExpectFailureAsync(() => lifecycle.CompileAsync(true), "synthetic compile failure");
            Check(backend.Reads == 2 && backend.Compiles == 1 && backend.Starts == 0 && backend.LastRequest == Request,
                "compile failure must not start or fall back");
            await ExpectFailureAsync(() => lifecycle.CompileAsync(true), "retry after compile failure");
        }
        Check(backend.Compiles == 1 && backend.Package.Disposals == 0 && backend.Hosted.Disposals == 0,
            "failed compile transfers no resources and must not retry");
        Console.WriteLine("PASS LIFECYCLE compile failure is terminal without fallback");
    }

    private static async Task StartFailureAsync()
    {
        var backend = new Backend { FailStart = true };
        await using (var lifecycle = new StartupLifecycle(Request, backend))
        {
            await lifecycle.PrepareAsync();
            await lifecycle.CompileAsync(true);
            await ExpectFailureAsync(() => lifecycle.StartAsync(true), "synthetic start failure");
            Check(backend.Reads == 3 && backend.Compiles == 1 && backend.Starts == 1 &&
                backend.LastRequest == Request && ReferenceEquals(backend.LastPackage, backend.Package),
                "failed start must use exact request and package without fallback");
            Check(backend.Package.Disposals == 1 && backend.Hosted.Disposals == 0, "failed start must release package");
            await ExpectFailureAsync(() => lifecycle.StartAsync(true), "retry after start failure");
        }
        Check(backend.Starts == 1 && backend.Package.Disposals == 1, "failed start must clean up once");
        Console.WriteLine("PASS LIFECYCLE start failure releases package without fallback");
    }

    private static async Task ConcurrentDisposeWithoutTransferAsync()
    {
        var backend = new Backend();
        backend.Hosted.BlockDispose = true;
        var lifecycle = new StartupLifecycle(Request, backend);
        await lifecycle.PrepareAsync();
        await lifecycle.CompileAsync(true);
        await lifecycle.StartAsync(true);
        var first = lifecycle.DisposeAsync().AsTask();
        await backend.Hosted.DisposeEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var others = Enumerable.Range(0, 8).Select(_ => lifecycle.DisposeAsync().AsTask()).ToArray();
        Check(!first.IsCompleted && others.All(task => !task.IsCompleted), "concurrent disposals must await session cleanup");
        backend.Hosted.ReleaseDispose.TrySetResult();
        await Task.WhenAll(others.Append(first)).WaitAsync(TimeSpan.FromSeconds(5));
        await lifecycle.DisposeAsync();
        Check(backend.Hosted.Disposals == 1 && backend.Package.Disposals == 1,
            "repeated and concurrent disposal must release both resources exactly once");
        await ExpectFailureAsync(async () => { await lifecycle.TakeSessionAsync(); }, "transfer after disposal");
        Console.WriteLine("PASS LIFECYCLE concurrent and repeated disposal releases untransferred resources once");
    }

    private sealed class Backend : IStartupBackend
    {
        public RequestedSelection Saved { get; set; } = Selection;
        public DurableProviderConfiguration? Configuration { get; set; }
        public bool BlockCompile { get; init; }
        public bool BlockStart { get; init; }
        public bool FailCompile { get; init; }
        public bool FailStart { get; init; }
        public int Reads { get; private set; }
        public int Compiles { get; private set; }
        public int Starts { get; private set; }
        public LaunchRequest? LastRequest { get; private set; }
        public IStartupPackage? LastPackage { get; private set; }
        public Package Package { get; } = new();
        public Hosted Hosted { get; } = new();
        public TaskCompletionSource CompileEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseCompile { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource StartEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseStart { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<RequestedSelection> ReadSavedSelectionAsync() { Reads++; return Task.FromResult(Saved); }
        public Task<DurableProviderConfiguration?> ReadSavedConfigurationAsync() { Reads++; return Task.FromResult(Configuration); }
        public async Task<IStartupPackage> CompileAsync(LaunchRequest request)
        {
            Compiles++;
            LastRequest = request;
            CompileEntered.TrySetResult();
            if (BlockCompile) await ReleaseCompile.Task;
            if (FailCompile) throw new InvalidOperationException("Synthetic compile failure");
            return Package;
        }
        public async Task<IHostedSession> StartAsync(LaunchRequest request, IStartupPackage package)
        {
            Starts++;
            LastRequest = request;
            LastPackage = package;
            StartEntered.TrySetResult();
            if (BlockStart) await ReleaseStart.Task;
            if (FailStart) throw new InvalidOperationException("Synthetic start failure");
            return Hosted;
        }
    }

    private sealed class Package : IStartupPackage
    {
        public string Path => "synthetic-package.sqlite";
        public int? DocumentCount => 1;
        public int? SectionCount => 2;
        public int? WarningCount => 0;
        public int Disposals { get; private set; }
        public void Dispose() => Disposals++;
    }

    private sealed class Hosted : IHostedSession
    {
        public IInquirySession Session => null!;
        public int Disposals { get; private set; }
        public bool BlockDispose { get; set; }
        public TaskCompletionSource DisposeEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReleaseDispose { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async ValueTask DisposeAsync()
        {
            Disposals++;
            DisposeEntered.TrySetResult();
            if (BlockDispose) await ReleaseDispose.Task;
        }
    }
}
