using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Scryer.Desktop.View;
using Scryer;

namespace RealSessionHost;

// All control changes and the ownership handoff occur on the Avalonia UI thread.
internal sealed class StartupWindow : Window
{
    private readonly LaunchRequest request;
    private readonly StartupLifecycle lifecycle;
    private readonly IClassicDesktopStyleApplicationLifetime desktop;
    private readonly Action shutdownFailed;
    private readonly Action shutdown;
    private readonly Func<IHostedSession, Window> createSessionWindow;
    private readonly TextBlock message = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button approve = new() { Content = "Approve and compile", IsEnabled = false };
    private readonly Button decline = new() { Content = "Decline" };
    private bool closing;
    private bool transferred;
    private int approvalStage;

    internal StartupWindow(LaunchRequest request, IStartupBackend backend,
        IClassicDesktopStyleApplicationLifetime desktop, Action shutdownFailed,
        Func<IHostedSession, Window>? createSessionWindow = null, Action? shutdown = null)
    {
        this.request = request;
        this.desktop = desktop;
        this.shutdownFailed = shutdownFailed;
        this.shutdown = shutdown ?? (() => desktop.Shutdown());
        this.createSessionWindow = createSessionWindow ?? (hosted => new SessionWindow(hosted.Session));
        lifecycle = new StartupLifecycle(request, backend);
        Title = "Scryer — startup";
        Width = 760;
        Height = 620;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        buttons.Children.Add(approve);
        buttons.Children.Add(decline);
        var panel = new StackPanel { Margin = new Avalonia.Thickness(24), Spacing = 20 };
        panel.Children.Add(message);
        panel.Children.Add(buttons);
        Content = new ScrollViewer { Content = panel };
        message.Text = request.Selection.Provider == "offline"
            ? "Preparing an explicitly offline session…"
            : "Verifying saved provider and model…";
        Opened += async (_, _) => await PrepareAsync();
        approve.Click += async (_, _) => await ApproveAsync();
        decline.Click += (_, _) => Close();
        Closing += async (_, e) =>
        {
            if (transferred) return;
            e.Cancel = true;
            if (closing) return;
            closing = true;
            IsEnabled = false;
            message.Text = "Closing; waiting for startup work to finish. This cannot be cancelled.";
            try { await lifecycle.DisposeAsync(); }
            catch { shutdownFailed(); }
            finally { this.shutdown(); }
        };
    }

    private async Task PrepareAsync()
    {
        try
        {
            await lifecycle.PrepareAsync();
            if (closing) return;
            message.Text = (request.Bundled ? "Production package: precompiled package embedded in the application\n" :
                $"{(request.DevelopmentCompile ? "Development compile source" : "Source vault")}: {request.SourceVaultPath}\n") +
                $"Provider: {request.Selection.Provider}\n" +
                (request.Selection.Provider == "offline" ? "No provider or model selected.\n\n" : $"Exact model: {request.Selection.Model}\n\n") +
                (request.Bundled ? "The embedded package will be extracted to a temporary plaintext file; no vault is compiled at runtime. " :
                "Compilation reads the source vault and creates a temporary plaintext package. ") +
                "The package is not an access-control boundary.\n\n" +
                (request.Selection.Provider == "offline"
                    ? "Offline session: no provider is connected; model-dependent actions are unavailable." +
                      (request.EnableSavedSettings ? " The experimental provider settings service is enabled: credential-only connection, saved switching, exact-model selection and change, offline and confirmed removal are supported. OpenRouter and ChatGPT model discovery require separate network authorization. ChatGPT discovery may refresh credentials; cancellation or failure during refresh may require recovery. Connection alone does not activate a model; switching or model selection requires separate approval, and removal requires confirmation." : "")
                    : DesktopInquiryHost.StartupDisclosure +
                      "\n\nThe saved selection will be checked again; there is no provider or model fallback.");
            approvalStage = 1;
            if (request.Bundled) approve.Content = "Approve and open bundled package";
            approve.IsEnabled = true;
        }
        catch { ShowError(); }
    }

    private async Task ApproveAsync()
    {
        approve.IsEnabled = false;
        var stage = approvalStage;
        approvalStage = 0;
        try
        {
            if (stage == 1)
            {
                message.Text = request.Bundled ? "Opening the bundled package. Closing waits for startup." :
                    "Compiling the approved source. Closing waits for compilation.";
                await lifecycle.CompileAsync(true);
                if (closing) return;
                var package = lifecycle.PackageDetails ?? throw new InvalidOperationException("No package.");
                var disclosure = request.Selection.Provider == "offline"
                    ? $"Knowledge package: {package.Path}\nOffline session; no provider connected."
                    : new DesktopInquiryStartRequest(package.Path, request.Selection.Model).Disclosure;
                message.Text = request.Bundled
                    ? $"Application-bundled precompiled package\nProvider: {request.Selection.Provider}\n" +
                      "The extracted temporary package is plaintext, not access control.\n\n" +
                      disclosure + "\n\nApprove this package separately to start the session."
                    : $"Compiled source: {request.SourceVaultPath}\nProvider: {request.Selection.Provider}\n" +
                    $"Documents: {package.DocumentCount}; sections: {package.SectionCount}; warnings: {package.WarningCount}.\n" +
                    "For warning details use the CLI --compile-vault command. The temporary package is plaintext, not access control.\n\n" +
                    disclosure + "\n\nApprove this package separately to start the session.";
                approve.Content = "Approve package and start";
                approvalStage = 2;
                approve.IsEnabled = true;
            }
            else if (stage == 2)
            {
                message.Text = "Starting the approved session. Closing waits for startup.";
                await lifecycle.StartAsync(true);
                if (closing) return;
                var hosted = await lifecycle.TakeSessionAsync();
                if (closing) { await hosted.DisposeAsync(); return; }
                try
                {
                    var window = createSessionWindow(hosted);
                    var draining = false;
                    window.Closing += async (_, e) =>
                    {
                        e.Cancel = true;
                        if (draining) return;
                        draining = true;
                        window.IsEnabled = false;
                        try { await hosted.DisposeAsync(); }
                        catch { shutdownFailed(); }
                        finally { this.shutdown(); }
                    };
                    desktop.MainWindow = window;
                    window.Show();
                    transferred = true;
                    Close();
                }
                catch
                {
                    await hosted.DisposeAsync();
                    throw;
                }
            }
        }
        catch { ShowError(); }
    }

    private void ShowError()
    {
        if (closing) return;
        approvalStage = 0;
        approve.IsEnabled = false;
        message.Text = StartupFailureMessage(request);
    }

    internal static string StartupFailureMessage(LaunchRequest request) =>
        (request.Bundled
            ? "Startup could not complete. The bundled package may be missing, corrupt or unsupported; use a correctly built application. "
            : "Startup could not complete. Check the source path. ") +
        (request.EnableSavedSettings || request.Selection.Provider != "offline"
            ? "Desktop provider settings may be unavailable, changed, in use by another instance, or require recovery. " +
              "Close other Scryer instances; use --offline for a local-only session without settings. " +
              "If a recovery marker exists, independently verify the affected credentials and configuration; do not delete the marker or bypass recovery. " +
              "No provider or model fallback was attempted. Close this window to release resources."
            : "No provider was selected. Close this window to release resources.");
}
