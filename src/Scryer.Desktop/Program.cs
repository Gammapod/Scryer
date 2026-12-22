using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Scryer.Desktop.View;
using Scryer;

namespace RealSessionHost;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        LaunchRequest? request;
        string? startupError = null;
        if (args.Length > 0 && args[0] == "--offline")
        {
            try
            {
                if (!OfflineLaunch.TryResolve(args, Environment.CurrentDirectory, out request))
                {
                    Console.Error.WriteLine("Usage: Scryer.Desktop --offline [--settings] [--dev-compile]");
                    return 2;
                }
            }
            catch (DevelopmentSourceException ex) { request = null; startupError = ex.Message; }
        }
        else if (args.Length == 0 || (args.Length == 2 && args[0] == "--vault" && RequestedSelection.Valid(args[1])) ||
            (args.Length == 1 && args[0] == "--dev-compile"))
        {
            try
            {
                var read = new DesktopStartupBackend().ReadSavedSelectionAsync;
                request = args.Length == 0 ? SavedLaunch.ResolveBundled(read) : args[0] == "--dev-compile"
                    ? SavedLaunch.ResolveDevelopment(Environment.CurrentDirectory, read)
                    : SavedLaunch.Resolve(args[1], read);
            }
            catch (DevelopmentSourceException ex)
            {
                request = null;
                startupError = ex.Message;
            }
            catch (Exception)
            {
                request = null;
                startupError = SavedLaunch.Guidance;
            }
        }
        else if (!LaunchRequest.TryParse(args, out request) || request.Selection.Provider != "chatgpt")
        {
            Console.Error.WriteLine("Usage: Scryer.Desktop [--offline [--settings] [--dev-compile] | --dev-compile | --vault <source-path> | --provider chatgpt --model <exact-model> --vault <source-path>]");
            return 2;
        }
        HostApp.Request = request;
        HostApp.StartupError = startupError;
        try
        {
            AppBuilder.Configure<HostApp>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
            return HostApp.ShutdownFailed ? 1 : 0;
        }
        finally { HostApp.Request = null; HostApp.StartupError = null; }
    }

    internal static int Run(string[] args, TextReader input, TextWriter output, IHostBackend backend)
    {
        if (!LaunchRequest.TryParse(args, out var request) || request.Selection.Provider != "chatgpt")
        {
            output.WriteLine("Usage: Scryer.Desktop --provider <exact-provider> --model <exact-model> --vault <source-path>");
            return 2;
        }
        var selection = request.Selection;

        try
        {
            var saved = backend.ReadSavedSelectionAsync().GetAwaiter().GetResult();
            if (saved != selection)
            {
                output.WriteLine("Saved provider/model does not exactly match the requested selection. Not started.");
                return 1;
            }
        }
        catch (Exception)
        {
            output.WriteLine("Saved provider/model could not be verified. Not started.");
            return 1;
        }

        output.WriteLine($"Requested provider: {selection.Provider}");
        output.WriteLine($"Requested model: {selection.Model}");
        output.WriteLine($"Source vault: {request.SourceVaultPath}");
        output.WriteLine("This experimental session will use your saved configuration and account, and may read your vault.");
        output.WriteLine("Your inquiries, conversation context and relevant vault content may be sent to the provider.");
        output.WriteLine("Provider usage may incur charges on your account. An action may trigger multiple or automatic downstream provider calls.");
        output.WriteLine(DesktopInquiryHost.StartupDisclosure);
        output.WriteLine("The backend must verify that the saved selection exactly matches the requested provider and model; no fallback is permitted.");
        output.Write("Type YES to consent and continue; anything else exits: ");
        output.Flush();
        if (input.ReadLine() != "YES")
        {
            output.WriteLine("Not started.");
            return 1;
        }

        IHostedSession? hosted = null;
        try
        {
            // OpenVerifiedAsync must fail before creating a session if saved selection differs.
            hosted = new DisposeOnce(backend.OpenVerifiedAsync(request).GetAwaiter().GetResult());
            HostApp.Hosted = hosted;
            AppBuilder.Configure<HostApp>().UsePlatformDetect().StartWithClassicDesktopLifetime([]);
            return HostApp.ShutdownFailed ? 1 : 0;
        }
        catch (Exception)
        {
            output.WriteLine("Session could not start or shut down. Check the vault path, saved ChatGPT login and exact model selection; no fallback was attempted.");
            return 1;
        }
        finally
        {
            if (hosted is not null)
            {
                try { hosted.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
                catch (Exception) { output.WriteLine("Session shutdown failed."); }
            }
            HostApp.Hosted = null;
        }
    }
}

internal sealed class DevelopmentSourceException(string message) : Exception(message);

internal static class OfflineLaunch
{
    internal static bool TryResolve(string[] args, string workingDirectory, out LaunchRequest? request)
    {
        request = null;
        if (args.Length == 0 || args[0] != "--offline" ||
            args.Skip(1).Any(x => x is not ("--settings" or "--dev-compile")) ||
            args.Distinct(StringComparer.Ordinal).Count() != args.Length) return false;
        request = Resolve(args.Contains("--dev-compile", StringComparer.Ordinal), workingDirectory) with
        { EnableSavedSettings = args.Contains("--settings", StringComparer.Ordinal) };
        return true;
    }

    internal static LaunchRequest Resolve(bool development, string workingDirectory) => development
        ? new(new("offline", ""), DevelopmentSource.Resolve(workingDirectory)) { DevelopmentCompile = true }
        : new(new("offline", ""), "") { Bundled = true };
}

internal static class DevelopmentSource
{
    internal static string Resolve(string workingDirectory)
    {
        var source = Path.GetFullPath(Path.Combine(workingDirectory, "Contents"));
        EnsureAvailable(source);
        return source;
    }

    internal static void EnsureAvailable(string source)
    {
        if (!Directory.Exists(source))
            throw new DevelopmentSourceException($"Development source directory unavailable: {source}. " +
                "Launch from the workspace root containing Contents. No fallback was attempted.");
    }
}

internal static class SavedLaunch
{
    internal const string Guidance = "Saved provider/model is missing, invalid, unsupported, or could not be read. " +
        "No fallback was attempted. Run the Scryer CLI, use connect to select ChatGPT and its exact model, " +
        "then close and relaunch the desktop. Provider/model settings are currently CLI-only.";

    internal static LaunchRequest ResolveDevelopment(string workingDirectory, Func<Task<RequestedSelection>> read) =>
        Resolve(DevelopmentSource.Resolve(workingDirectory), read) with { DevelopmentCompile = true };

    internal static LaunchRequest ResolveBundled(Func<Task<RequestedSelection>> read) =>
        Resolve(".", read) with { Bundled = true, SourceVaultPath = "" };

    internal static LaunchRequest Resolve(string vault, Func<Task<RequestedSelection>> read)
    {
        var selection = read().GetAwaiter().GetResult();
        if (selection.Provider != "chatgpt" || !RequestedSelection.Valid(selection.Model) ||
            selection.Model.Length > 256 || selection.Model.Any(char.IsWhiteSpace))
            throw new InvalidOperationException("Unsupported or invalid saved selection.");
        return new(selection, Path.GetFullPath(vault));
    }
}

internal sealed record RequestedSelection(string Provider, string Model)
{
    internal static bool Valid(string value) =>
        !string.IsNullOrWhiteSpace(value) && value == value.Trim() && !value.Any(char.IsControl);
}

internal sealed record LaunchRequest(RequestedSelection Selection, string SourceVaultPath)
{
    internal bool EnableSavedSettings { get; init; }
    internal bool DevelopmentCompile { get; init; }
    internal bool Bundled { get; init; }
    internal static bool TryParse(string[] args, out LaunchRequest request)
    {
        request = null!;
        if (args.Length != 6 || args[0] != "--provider" || args[2] != "--model" ||
            args[4] != "--vault" || !RequestedSelection.Valid(args[1]) ||
            !RequestedSelection.Valid(args[3]) || !RequestedSelection.Valid(args[5])) return false;
        try
        {
            request = new(new(args[1], args[3]), Path.GetFullPath(args[5]));
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}

// The seam keeps consent tests independent of settings, vaults, providers and the UI.
internal interface IHostBackend
{
    // Read-only, no vault compilation and no network. Start must re-check the selection.
    Task<RequestedSelection> ReadSavedSelectionAsync();
    Task<IHostedSession> OpenVerifiedAsync(LaunchRequest request);
}

internal interface IHostedSession : IAsyncDisposable
{
    IInquirySession Session { get; }
}

internal sealed class DesktopBackend(TextReader input, TextWriter output) : IHostBackend
{
    public Task<RequestedSelection> ReadSavedSelectionAsync()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(root)) throw new InvalidOperationException("Settings unavailable.");
        var saved = new ProviderSelectionStore(Path.Combine(root, "Scryer")).Load();
        return Task.FromResult(new RequestedSelection(saved.Provider ?? "", saved.ChatGptModel ?? ""));
    }

    public Task<IHostedSession> OpenVerifiedAsync(LaunchRequest request)
    {
        // Check again before compiling. Start also checks again before opening a session.
        if (ReadSavedSelectionAsync().GetAwaiter().GetResult() != request.Selection ||
            request.Selection.Provider != "chatgpt")
            throw new InvalidOperationException("Saved selection changed or is unsupported.");
        var preferredTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "opencode");
        var lease = KnowledgePackageLease.Compile(request.SourceVaultPath,
            Directory.Exists(preferredTemp) ? preferredTemp : null);
        try
        {
            output.WriteLine($"Compiled {lease.DocumentCount} Markdown files ({lease.SectionCount} sections, {lease.WarningCount} warnings).");
            if (lease.WarningCount > 0)
                output.WriteLine("Compilation reported warnings; use the CLI --compile-vault command to inspect them.");
            var start = new DesktopInquiryStartRequest(lease.Path, request.Selection.Model);
            var host = PackageConfirmation.ApproveAndStart(start, input, output,
                () => DesktopInquiryHost.Start(start, approved: true));
            return Task.FromResult<IHostedSession>(new DesktopHostedSession(host, lease));
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }


}

internal static class PackageConfirmation
{
    internal static T ApproveAndStart<T>(DesktopInquiryStartRequest request, TextReader input,
        TextWriter output, Func<T> start)
    {
        output.WriteLine("Compiled package for the approved source vault:");
        output.WriteLine(request.Disclosure);
        output.Write("Type YES to approve this package and start; anything else exits: ");
        output.Flush();
        if (input.ReadLine() != "YES") throw new InvalidOperationException("Package not approved.");
        return start();
    }
}

internal sealed class DesktopHostedSession(DesktopInquiryHost host, KnowledgePackageLease lease) : IHostedSession
{
    public IInquirySession Session => host.Session;
    public async ValueTask DisposeAsync()
    {
        try { await host.DisposeAsync(); }
        finally { lease.Dispose(); }
    }
}

internal sealed class DisposeOnce(IHostedSession inner) : IHostedSession
{
    private readonly object gate = new();
    private Task? disposal;
    public IInquirySession Session => inner.Session;

    public ValueTask DisposeAsync()
    {
        lock (gate)
            return new ValueTask(disposal ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync() => await inner.DisposeAsync();
}

public sealed class HostApp : Application
{
    internal static IHostedSession? Hosted { get; set; }
    internal static LaunchRequest? Request { get; set; }
    internal static string? StartupError { get; set; }
    internal static bool ShutdownFailed { get; private set; }

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        ShutdownFailed = false;
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (StartupError is not null)
            {
                desktop.MainWindow = new Window
                {
                    Title = "Scryer — startup",
                    Width = 640,
                    Height = 240,
                    Content = new TextBlock { Text = StartupError, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        Margin = new Thickness(24) }
                };
                base.OnFrameworkInitializationCompleted();
                return;
            }
            if (Request is not null)
            {
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                desktop.MainWindow = new StartupWindow(Request, new DesktopStartupBackend(), desktop,
                    () => ShutdownFailed = true);
                base.OnFrameworkInitializationCompleted();
                return;
            }
            var hosted = Hosted ?? throw new InvalidOperationException("No hosted session.");
            var window = new SessionWindow(hosted.Session);
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.MainWindow = window;
            var closing = false;
            var drained = false;
            window.Closing += async (_, e) =>
            {
                if (drained) return;
                e.Cancel = true;
                if (closing) return;
                closing = true;
                window.IsEnabled = false;
                try { await hosted.DisposeAsync(); }
                catch (Exception) { ShutdownFailed = true; }
                finally
                {
                    Hosted = null;
                    drained = true;
                    desktop.Shutdown();
                }
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
