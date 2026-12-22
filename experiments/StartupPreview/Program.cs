using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Scryer.Desktop.View;
using RealSessionHost;
using Scryer;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.SequenceEqual(["--check"])) return Check().GetAwaiter().GetResult();
        if (args.Length != 0) { Console.Error.WriteLine("Use no arguments or --check."); return 2; }
        AppBuilder.Configure<PreviewApp>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
        return PreviewApp.Failed ? 1 : 0;
    }

    private static async Task<int> Check()
    {
        var (request, backend) = PreviewFactory.Create();
        await using var lifecycle = new StartupLifecycle(request, backend);
        await lifecycle.PrepareAsync();
        if (backend.Compiles != 0 || backend.Starts != 0) throw new Exception("Work before approval.");
        await lifecycle.CompileAsync(true);
        if (backend.Compiles != 1 || backend.Starts != 0 || lifecycle.PackageDetails?.Path != FixturePackage.FixturePath)
            throw new Exception("Fixture package wiring failed.");
        await lifecycle.StartAsync(true);
        var hosted = await lifecycle.TakeSessionAsync();
        using (var view = hosted.Session.Attach())
            if (view.Initial is null) throw new Exception("Fixture session unavailable.");
        await hosted.DisposeAsync();
        if (backend.Starts != 1 || !backend.Package!.Disposed) throw new Exception("Fixture cleanup failed.");
        Console.WriteLine("PASS PREVIEW factory uses synthetic backend, package and session");
        return 0;
    }
}

internal static class PreviewFactory
{
    internal static (LaunchRequest, FixtureBackend) Create() =>
        (new(new("chatgpt", "FIXTURE-model-not-real"), "FIXTURE-source-not-a-vault"), new FixtureBackend());
}

// This backend contains no filesystem, settings, credential, provider or network operations.
internal sealed class FixtureBackend : IStartupBackend
{
    internal int Compiles, Starts;
    internal FixturePackage? Package;
    public Task<RequestedSelection> ReadSavedSelectionAsync() => Task.FromResult(new RequestedSelection("chatgpt", "FIXTURE-model-not-real"));
    public Task<IStartupPackage> CompileAsync(LaunchRequest request)
    {
        Compiles++;
        return Task.FromResult<IStartupPackage>(Package = new FixturePackage());
    }
    public Task<IHostedSession> StartAsync(LaunchRequest request, IStartupPackage package)
    {
        if (!ReferenceEquals(package, Package) || Package is null || Package.Disposed)
            throw new InvalidOperationException("Not the fixture package.");
        Starts++;
        return Task.FromResult<IHostedSession>(new FixtureSession());
    }
}

internal sealed class FixturePackage : IStartupPackage
{
    internal const string FixturePath = "FIXTURE-package-not-a-file";
    internal bool Disposed;
    public string Path => FixturePath;
    public int? DocumentCount => 1;
    public int? SectionCount => 2;
    public int? WarningCount => 0;
    public void Dispose() => Disposed = true;
}

internal sealed class FixtureSession : IHostedSession
{
    private readonly SyntheticScenario scenario = new();
    internal FixtureSession() => scenario.Release();
    public IInquirySession Session => scenario.Session;
    public async ValueTask DisposeAsync()
    {
        await ((RunningInquirySession)scenario.Session).DrainAsync();
        scenario.Dispose();
    }
}

public sealed class PreviewApp : Application
{
    internal static bool Failed;
    public override void Initialize() => Styles.Add(new FluentTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        var desktop = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var (request, backend) = PreviewFactory.Create();
        var startup = new StartupWindow(request, backend, desktop, () => Failed = true,
            hosted => new SessionWindow(hosted.Session) { Title = "SYNTHETIC PREVIEW — no real operations" });
        startup.Title = "SYNTHETIC PREVIEW — startup";
        var panel = (StackPanel)((ScrollViewer)startup.Content!).Content!;
        panel.Children.Insert(0, new TextBlock
        {
            Text = "SYNTHETIC PREVIEW ONLY — no vault, credentials, provider or network. " +
                   "All source, selection, package and session details are fixtures; approvals perform no real operations.",
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeight.Bold
        });
        desktop.MainWindow = startup;
        base.OnFrameworkInitializationCompleted();
    }
}
