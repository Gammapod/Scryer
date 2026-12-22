using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Scryer.Desktop.View;
using Scryer;

namespace PackageSessionProbe;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 1 || (args.Length == 1 && args[0] is not ("--check" or "--check-startup-failure")))
            throw new ArgumentException("Expected no arguments, --check, or --check-startup-failure.");
        ProbeApp.Check = args.Length == 1 && args[0] == "--check";
        ProbeApp.CheckStartupFailure = args.Length == 1 && args[0] == "--check-startup-failure";
        AppBuilder.Configure<ProbeApp>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
        return ProbeApp.ExitCode;
    }
}

public sealed class ProbeApp : Application
{
    internal static bool Check;
    internal static bool CheckStartupFailure;
    internal static int ExitCode;
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Scenario? scenario = null;
            try
            {
                scenario = new Scenario();
                if (CheckStartupFailure) throw new InvalidOperationException("Synthetic startup failure.");
                var window = new SessionWindow(scenario.Host.Session);
                if (Check)
                    window.Opened += (_, _) => _ = Task.Run(async () =>
                    {
                        try { await scenario.CheckAsync(window); }
                        catch (Exception ex) { ExitCode = 1; Console.Error.WriteLine(ex); }
                        finally { Dispatcher.UIThread.Post(window.Close); }
                    });
                desktop.MainWindow = window;
                window.Closed += async (_, _) =>
                {
                    try { await scenario.CloseAsync(); }
                    catch (Exception ex) { ExitCode = 1; Console.Error.WriteLine(ex); }
                    finally { desktop.Shutdown(); }
                };
            }
            catch (Exception ex)
            {
                ExitCode = 1;
                Console.Error.WriteLine(ex);
                if (scenario is null) desktop.Shutdown();
                else
                {
                    // Keep the dispatcher alive until the host has drained and released
                    // its owned package, even if no window was successfully installed.
                    var failedScenario = scenario;
                    Dispatcher.UIThread.Post(async () =>
                    {
                        try
                        {
                            await failedScenario.CloseAsync();
                            if (CheckStartupFailure)
                                Console.WriteLine(JsonSerializer.Serialize(new { checkpoint = "startup-cleaned" }));
                        }
                        catch (Exception cleanupError) { Console.Error.WriteLine(cleanupError); }
                        finally { desktop.Shutdown(); }
                    });
                }
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class Scenario
{
    private readonly string root;
    private readonly string packagePath;
    private readonly ScriptedComposer composer = new();
    private Task<bool>? pending;
    public HostedInquirySession Host { get; }

    public Scenario()
    {
        var approved = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "opencode");
        root = Path.Combine(Directory.Exists(approved) ? approved : Path.GetTempPath(), "package-session-probe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "synthetic");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "Lantern.md"),
                "---\nid: lantern\n---\n# Lantern\nThe amber lantern illuminates the harbor.\n");
            var lease = KnowledgePackageLease.Compile(source, root);
            packagePath = lease.Path;
            Host = HostedInquirySession.CreateOfflineForTesting(lease, composer, composer);
        }
        catch
        {
            Directory.Delete(root, true);
            throw;
        }
    }

    public async Task CheckAsync(SessionWindow window)
    {
        using var view = Host.Session.Attach();
        await Applied(window, view.Initial.Revision);
        Report("ready");
        if (!await Host.Session.SubmitInquiryAsync("lantern")) throw new Exception("Action refused.");
        var success = Snapshot();
        if (!composer.SawEvidence || !success.Conversation.Any(x => x.Text.Contains("A synthesized answer.")))
            throw new Exception("Synthetic package evidence or response missing.");
        await Applied(window, success.Revision);
        Report("action");
        try
        {
            await Host.Session.SubmitInquiryAsync("lantern error");
            throw new Exception("Expected composer failure.");
        }
        catch (InvalidOperationException ex) when (ex.Message == "Synthetic composer failure.") { }
        var error = Snapshot();
        if (!error.Conversation.Any(x => x.IsError)) throw new Exception("Expected an action error.");
        await Applied(window, error.Revision);
        Report("error");
        pending = Host.Session.SubmitInquiryAsync("lantern gated");
        if (!composer.Entered.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("Composer gate not reached.");
        Report("closing-with-work");
    }

    private InquirySnapshot Snapshot()
    {
        using var view = Host.Session.Attach();
        return view.Initial;
    }

    private static async Task Applied(SessionWindow window, long revision)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!await Dispatcher.UIThread.InvokeAsync(() => window.AppliedRevision >= revision))
            await Task.Delay(20, timeout.Token);
    }

    public async Task CloseAsync()
    {
        var draining = Host.DisposeAsync().AsTask();
        try
        {
            if (ProbeApp.Check && pending is not null)
            {
                if (draining.IsCompleted || !File.Exists(packagePath) || composer.Disposed)
                    throw new Exception("Resources released before active work drained.");
                composer.Release.Set();
                if (!await pending.WaitAsync(TimeSpan.FromSeconds(10))) throw new Exception("Gated action refused.");
            }
            else composer.Release.Set();
            await draining.WaitAsync(TimeSpan.FromSeconds(10));
            if (File.Exists(packagePath) || !composer.Disposed) throw new Exception("Host did not release owned resources.");
            if (ProbeApp.Check) Report("drained");
        }
        finally
        {
            composer.Release.Set();
            await draining;
            Directory.Delete(root, true);
        }
    }

    private static void Report(string checkpoint) => Console.WriteLine(JsonSerializer.Serialize(new { checkpoint }));
}

internal sealed class ScriptedComposer : IEntryComposer, ITwoCallSelector, ISingleScryComposer, IDisposable
{
    public readonly ManualResetEventSlim Entered = new();
    public readonly ManualResetEventSlim Release = new();
    public bool SawEvidence;
    public bool Disposed;

    public IReadOnlyList<string> SelectTwoCall(TwoCallRequest request) => [request.Candidates[0].Handle];
    public SingleScryResponse ComposeScry(string inquiry, IReadOnlyList<CompositionEvidence> evidence)
    {
        SawEvidence |= evidence.Any(e => e.Text.Contains("amber lantern"));
        if (inquiry.Contains("error")) throw new InvalidOperationException("Synthetic composer failure.");
        if (inquiry.Contains("gated"))
        {
            Entered.Set();
            if (!Release.Wait(TimeSpan.FromSeconds(30))) throw new TimeoutException("Synthetic gate timed out.");
        }
        return new("A synthesized answer.", [1], true);
    }
    public IReadOnlyList<string> Select(StartSelectionRequest request) => [];
    public EdgeWalkResponse Decide(EdgeWalkRequest request) => throw new NotSupportedException();
    public void Dispose() => Disposed = true;
}
